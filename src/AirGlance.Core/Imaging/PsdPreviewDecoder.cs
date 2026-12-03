using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace AirGlance.Core.Imaging;

/// <summary>
/// Reads the flattened composite image that Photoshop writes at the end of a PSD file.
/// The layer and mask section is skipped by its declared length, so a file with hundreds
/// of layers costs one seek rather than a layer decode. Only the composite is read: there
/// is no layer compositing, and no PSD writing.
/// </summary>
internal static class PsdPreviewDecoder
{
    private const int HeaderLength = 26;
    private const int MaxChannels = 56;
    private const int MaxPsdDimension = 30_000;
    private const int MaxPsbDimension = 300_000;
    private const int MaxIccBytes = 4 * 1024 * 1024;
    private const long PreviewSourcePixelBudget = 512_000_000;
    private const long FullRasterPixelBudget = 40_000_000;

    private const int ColorModeGrayscale = 1;
    private const int ColorModeRgb = 3;
    private const int ColorModeCmyk = 4;
    private const int ColorModeLab = 9;

    private const int CompressionRaw = 0;
    private const int CompressionRle = 1;
    private const int CompressionZip = 2;
    private const int CompressionZipPrediction = 3;

    private const long MaxZipDecompressedBytes = 512L * 1024 * 1024;

    private const short ResourceIccProfile = 1039;
    private const short ResourceThumbnail = 1036;
    private const short ResourceVersionInfo = 1057;
    private const int MaxThumbnailBytes = 4 * 1024 * 1024;

    public static ImageMetadata ReadMetadata(string path)
    {
        var layout = ReadLayout(path);
        var header = layout.Header;
        var file = new FileInfo(path);

        return new ImageMetadata
        {
            FilePath = path,
            FileName = Path.GetFileName(path),
            FileSizeBytes = file.Length,
            LastWriteTime = file.LastWriteTimeUtc,
            RawWidth = header.Width,
            RawHeight = header.Height,
            DisplayWidth = header.Width,
            DisplayHeight = header.Height,
            Orientation = ImageOrientation.TopLeft,
            FormatName = !layout.HasComposite && layout.Thumbnail is not null
                ? header.Version == 2 ? "PSB thumbnail" : "PSD thumbnail"
                : header.Version == 2 ? "PSB" : "PSD",
            FrameCount = 1,
            BitDepth = header.Depth,
            IccDescription = IccProfile.ReadDescription(layout.IccProfile),
            IccAppliedToPixels = layout.HasComposite &&
                                 CanApplyRgbIcc(header, layout.IccProfile)
        };
    }

    public static DecodedBitmap Decode(
        string path,
        int maxWidth,
        int maxHeight,
        CancellationToken cancellationToken)
    {
        var layout = ReadLayout(path);
        var header = layout.Header;

        if (!layout.HasComposite)
        {
            if (maxWidth > 0 && maxHeight > 0 && layout.Thumbnail is not null)
            {
                return DecodeThumbnail(path, layout, cancellationToken);
            }

            throw Failure(
                ImageLoadFailure.NoComposite,
                "The PSD has no merged image to preview.",
                path);
        }

        if (header.Depth is not (8 or 16 or 32))
        {
            throw Failure(
                ImageLoadFailure.UnsupportedVariant,
                $"The PSD uses a {header.Depth}-bit composite, which this build does not decode.",
                path);
        }

        if (header.Depth == 32 &&
            header.ColorMode is not (ColorModeRgb or ColorModeGrayscale))
        {
            throw Failure(
                ImageLoadFailure.UnsupportedVariant,
                "32-bit CMYK and Lab PSD files are not supported by this build.",
                path);
        }

        if (header.ColorMode is not (ColorModeRgb or ColorModeGrayscale or ColorModeCmyk or ColorModeLab))
        {
            throw Failure(
                ImageLoadFailure.UnsupportedVariant,
                "The PSD color mode is not supported by this build.",
                path);
        }

        var baseChannels = header.ColorMode switch
        {
            ColorModeRgb => 3,
            ColorModeCmyk => 4,
            ColorModeLab => 3,
            _ => 1
        };
        if (header.Channels < baseChannels)
        {
            throw Failure(
                ImageLoadFailure.Corrupt,
                "The PSD has fewer channels than its color mode requires.",
                path);
        }

        var hasAlpha = layout.HasMergedTransparency && header.Channels > baseChannels;

        var sourcePixels = (long)header.Width * header.Height;
        if (sourcePixels > PreviewSourcePixelBudget)
        {
            throw Failure(
                ImageLoadFailure.TooLarge,
                "The PSD is too large to preview.",
                path);
        }

        var full = maxWidth <= 0 || maxHeight <= 0;
        if (full && sourcePixels > FullRasterPixelBudget)
        {
            throw Failure(
                ImageLoadFailure.TooLarge,
                "The PSD is too large to decode at full resolution.",
                path);
        }

        var scale = full
            ? 1.0
            : Math.Min(1.0, Math.Min((double)maxWidth / header.Width, (double)maxHeight / header.Height));
        scale = Math.Max(scale, 1.0 / 64.0);

        var targetWidth = full
            ? header.Width
            : Math.Clamp((int)Math.Round(header.Width * scale), 1, header.Width);
        var targetHeight = full
            ? header.Height
            : Math.Clamp((int)Math.Round(header.Height * scale), 1, header.Height);
        var targetPixels = (long)targetWidth * targetHeight;
        if (targetPixels <= 0 || targetPixels > int.MaxValue / 4)
        {
            throw Failure(
                ImageLoadFailure.TooLarge,
                "The decoded PSD would be too large.",
                path);
        }

        try
        {
            var bitmap = header.Depth == 32
                ? DecodeComposite32(
                    path,
                    layout,
                    header,
                    baseChannels,
                    hasAlpha,
                    targetWidth,
                    targetHeight,
                    cancellationToken)
                : DecodeComposite(
                    path,
                    layout,
                    header,
                    baseChannels,
                    hasAlpha,
                    targetWidth,
                    targetHeight,
                    cancellationToken);
            if (CanApplyRgbIcc(header, layout.IccProfile))
            {
                bitmap = ApplyRgbIcc(bitmap, layout.IccProfile!);
            }

            return bitmap;
        }
        catch (ImageLoadException)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (EndOfStreamException exception)
        {
            throw Failure(ImageLoadFailure.Corrupt, "The PSD is truncated.", path, exception);
        }
        catch (InvalidDataException exception)
        {
            throw Failure(ImageLoadFailure.Corrupt, "The PSD ZIP data is invalid.", path, exception);
        }
    }

    public static DecodedImageBuffer DecodeRaw(string path, CancellationToken cancellationToken)
    {
        var bitmap = Decode(path, 0, 0, cancellationToken);
        IntPtr pixels = IntPtr.Zero;
        try
        {
            var length = bitmap.Pixels.Length;
            unsafe
            {
                pixels = (IntPtr)NativeMemory.Alloc((nuint)length);
                fixed (byte* source = bitmap.Pixels)
                {
                    Buffer.MemoryCopy(source, (void*)pixels, length, length);
                }
            }

            var buffer = new DecodedImageBuffer(
                pixels,
                bitmap.Width,
                bitmap.Height,
                bitmap.SourceWidth,
                bitmap.SourceHeight,
                ImageOrientation.TopLeft,
                bitmap.HasAlpha);
            pixels = IntPtr.Zero;
            return buffer;
        }
        finally
        {
            if (pixels != IntPtr.Zero)
            {
                unsafe
                {
                    NativeMemory.Free((void*)pixels);
                }
            }
        }
    }

    private static DecodedBitmap DecodeThumbnail(
        string path,
        PsdLayout layout,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var thumbnail = layout.Thumbnail!;
        try
        {
            using var data = SKData.CreateCopy(thumbnail.Jpeg);
            var info = new SKImageInfo(
                thumbnail.Width,
                thumbnail.Height,
                SKColorType.Bgra8888,
                SKAlphaType.Premul,
                SKColorSpace.CreateSrgb());
            using var bitmap = SKBitmap.Decode(data, info);
            if (bitmap is null)
            {
                throw Failure(
                    ImageLoadFailure.Corrupt,
                    "The PSD thumbnail could not be decoded.",
                    path);
            }

            var pixels = bitmap.GetPixelSpan()
                .Slice(0, checked(thumbnail.Width * thumbnail.Height * 4))
                .ToArray();
            return new DecodedBitmap(
                thumbnail.Width,
                thumbnail.Height,
                pixels,
                layout.Header.Width,
                layout.Header.Height,
                thumbnail.Width / (double)layout.Header.Width,
                isProxy: true)
            {
                HasAlpha = false
            };
        }
        catch (ImageLoadException)
        {
            throw;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            throw Failure(
                ImageLoadFailure.Corrupt,
                "The PSD thumbnail could not be decoded.",
                path,
                exception);
        }
    }

    private static DecodedBitmap DecodeComposite(
        string path,
        PsdLayout layout,
        PsdHeader header,
        int baseChannels,
        bool hasAlpha,
        int targetWidth,
        int targetHeight,
        CancellationToken cancellationToken)
    {
        var decodeChannels = baseChannels + (hasAlpha ? 1 : 0);
        using var stream = Open(path);
        stream.Position = layout.ImageDataOffset;
        var compression = ReadUInt16(stream);

        if (compression is CompressionZip or CompressionZipPrediction)
        {
            var zipPlanes = DecodeZipPlanes(
                path,
                layout,
                header,
                baseChannels,
                hasAlpha,
                targetWidth,
                targetHeight,
                compression,
                cancellationToken);
            return BuildBitmap(header, targetWidth, targetHeight, zipPlanes, hasAlpha);
        }

        if (compression is not (CompressionRaw or CompressionRle))
        {
            throw Failure(
                ImageLoadFailure.UnsupportedVariant,
                "This PSD uses a compression method this build does not decode.",
                path);
        }

        var bytesPerSample = header.Depth / 8;
        var rowBytes = checked(header.Width * bytesPerSample);
        var dataStart = layout.ImageDataOffset + 2;
        var planeBytes = (long)header.Width * header.Height * bytesPerSample;

        int[]? rowCounts = null;
        long[]? rowOffsets = null;
        if (compression == CompressionRle)
        {
            var rowCount = checked(header.Channels * header.Height);
            var rowCountBytes = header.Version == 2 ? 4 : 2;
            var maxRowBytes = rowBytes + (rowBytes >> 7) + 2;
            var tableBytes = (long)rowCount * rowCountBytes;
            if (dataStart + tableBytes > layout.FileLength)
            {
                throw Failure(
                    ImageLoadFailure.Corrupt,
                    "The PSD RLE row table is truncated.",
                    path);
            }

            rowCounts = new int[rowCount];
            for (var index = 0; index < rowCount; index++)
            {
                var rowCountValue = header.Version == 2
                    ? ReadUInt32(stream)
                    : ReadUInt16(stream);
                if (rowCountValue > (uint)maxRowBytes)
                {
                    throw Failure(
                        ImageLoadFailure.Corrupt,
                        "The PSD RLE row is larger than one scanline.",
                        path);
                }

                rowCounts[index] = (int)rowCountValue;
            }

            rowOffsets = new long[rowCount + 1];
            var running = dataStart + tableBytes;
            for (var index = 0; index < rowCount; index++)
            {
                rowOffsets[index] = running;
                running += rowCounts[index];
            }

            rowOffsets[rowCount] = running;
        }

        var planes = new byte[decodeChannels][];
        for (var channel = 0; channel < decodeChannels; channel++)
        {
            planes[channel] = GC.AllocateUninitializedArray<byte>(checked(targetWidth * targetHeight));
        }

        var row = new byte[rowBytes];
        var compressed = rowCounts is null || rowCounts.Length == 0
            ? Array.Empty<byte>()
            : new byte[rowCounts.Max()];

        for (var channel = 0; channel < decodeChannels; channel++)
        {
            var plane = planes[channel];
            var lastSourceRow = -1;
            var truncated = false;
            for (var targetY = 0; targetY < targetHeight; targetY++)
            {
                if ((targetY & 63) == 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                }

                var sourceY = Math.Min(
                    header.Height - 1,
                    (int)((long)targetY * header.Height / targetHeight));

                if (sourceY != lastSourceRow)
                {
                    if (truncated)
                    {
                        Array.Clear(row);
                    }
                    else if (rowCounts is not null && rowOffsets is not null)
                    {
                        var index = channel * header.Height + sourceY;
                        var rowLength = rowCounts[index];
                        var rowOffset = rowOffsets[index];
                        var available = layout.FileLength - rowOffset;
                        if (rowLength <= 0 || rowOffset < 0 || available < rowLength)
                        {
                            Array.Clear(row);
                            truncated = true;
                        }
                        else
                        {
                            stream.Position = rowOffset;
                            stream.ReadExactly(compressed.AsSpan(0, rowLength));
                            DecodePackBits(compressed.AsSpan(0, rowLength), row, path);
                        }
                    }
                    else
                    {
                        var rowOffset = dataStart + (long)channel * planeBytes + (long)sourceY * rowBytes;
                        if (rowOffset < 0 || rowOffset + rowBytes > layout.FileLength)
                        {
                            Array.Clear(row);
                            truncated = true;
                        }
                        else
                        {
                            stream.Position = rowOffset;
                            stream.ReadExactly(row);
                        }
                    }

                    lastSourceRow = sourceY;
                }

                var targetRow = targetY * targetWidth;
                for (var targetX = 0; targetX < targetWidth; targetX++)
                {
                    var sourceX = Math.Min(
                        header.Width - 1,
                        (int)((long)targetX * header.Width / targetWidth));
                    plane[targetRow + targetX] = bytesPerSample == 1
                        ? row[sourceX]
                        : row[sourceX * 2];
                }
            }
        }

        return BuildBitmap(header, targetWidth, targetHeight, planes, hasAlpha);
    }

    private static DecodedBitmap DecodeComposite32(
        string path,
        PsdLayout layout,
        PsdHeader header,
        int baseChannels,
        bool hasAlpha,
        int targetWidth,
        int targetHeight,
        CancellationToken cancellationToken)
    {
        var decodeChannels = baseChannels + (hasAlpha ? 1 : 0);
        var useIcc = CanApplyRgbIcc(header, layout.IccProfile);
        using var stream = Open(path);
        stream.Position = layout.ImageDataOffset;
        var compression = ReadUInt16(stream);

        if (compression is CompressionZip or CompressionZipPrediction)
        {
            var zipPlanes = DecodeZipPlanes32(
                path,
                layout,
                header,
                baseChannels,
                hasAlpha,
                targetWidth,
                targetHeight,
                compression,
                useIcc,
                cancellationToken);
            return BuildBitmap(header, targetWidth, targetHeight, zipPlanes, hasAlpha);
        }

        if (compression is not (CompressionRaw or CompressionRle))
        {
            throw Failure(
                ImageLoadFailure.UnsupportedVariant,
                "This PSD uses a compression method this build does not decode.",
                path);
        }

        var rowBytes = checked(header.Width * 4);
        var dataStart = layout.ImageDataOffset + 2;
        var planeBytes = (long)header.Width * header.Height * 4;
        var maxRowBytes = rowBytes + (rowBytes >> 7) + 2;

        int[]? rowCounts = null;
        long[]? rowOffsets = null;
        if (compression == CompressionRle)
        {
            var rowCount = checked(header.Channels * header.Height);
            var rowCountBytes = header.Version == 2 ? 4 : 2;
            var tableBytes = (long)rowCount * rowCountBytes;
            if (dataStart + tableBytes > layout.FileLength)
            {
                throw Failure(
                    ImageLoadFailure.Corrupt,
                    "The PSD RLE row table is truncated.",
                    path);
            }

            rowCounts = new int[rowCount];
            for (var index = 0; index < rowCount; index++)
            {
                var rowCountValue = header.Version == 2
                    ? ReadUInt32(stream)
                    : ReadUInt16(stream);
                if (rowCountValue > (uint)maxRowBytes)
                {
                    throw Failure(
                        ImageLoadFailure.Corrupt,
                        "The PSD RLE row is larger than one scanline.",
                        path);
                }

                rowCounts[index] = (int)rowCountValue;
            }

            rowOffsets = new long[rowCount + 1];
            var running = dataStart + tableBytes;
            for (var index = 0; index < rowCount; index++)
            {
                rowOffsets[index] = running;
                running += rowCounts[index];
            }

            rowOffsets[rowCount] = running;
        }

        var planes = new byte[decodeChannels][];
        for (var channel = 0; channel < decodeChannels; channel++)
        {
            planes[channel] = GC.AllocateUninitializedArray<byte>(checked(targetWidth * targetHeight));
        }

        var compressed = rowCounts is null || rowCounts.Length == 0
            ? Array.Empty<byte>()
            : new byte[rowCounts.Max()];
        var row = new byte[rowBytes];
        for (var channel = 0; channel < decodeChannels; channel++)
        {
            var plane = planes[channel];
            var lastSourceRow = -1;
            var truncated = false;
            for (var targetY = 0; targetY < targetHeight; targetY++)
            {
                if ((targetY & 63) == 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                }

                var sourceY = Math.Min(
                    header.Height - 1,
                    (int)((long)targetY * header.Height / targetHeight));

                if (sourceY != lastSourceRow)
                {
                    if (truncated)
                    {
                        Array.Clear(row);
                    }
                    else if (rowCounts is not null && rowOffsets is not null)
                    {
                        var index = channel * header.Height + sourceY;
                        var rowLength = rowCounts[index];
                        var rowOffset = rowOffsets[index];
                        var available = layout.FileLength - rowOffset;
                        if (rowLength <= 0 || rowOffset < 0 || available < rowLength)
                        {
                            Array.Clear(row);
                            truncated = true;
                        }
                        else
                        {
                            stream.Position = rowOffset;
                            stream.ReadExactly(compressed, 0, rowLength);
                            DecodePackBits(compressed.AsSpan(0, rowLength), row, path);
                        }
                    }
                    else
                    {
                        var rowOffset = dataStart + channel * planeBytes + (long)sourceY * rowBytes;
                        var available = layout.FileLength - rowOffset;
                        if (rowOffset < 0 || available < rowBytes)
                        {
                            Array.Clear(row);
                            truncated = true;
                        }
                        else
                        {
                            stream.Position = rowOffset;
                            stream.ReadExactly(row);
                        }
                    }

                    lastSourceRow = sourceY;
                }

                var targetRow = targetY * targetWidth;
                for (var targetX = 0; targetX < targetWidth; targetX++)
                {
                    var sourceX = Math.Min(
                        header.Width - 1,
                        (int)((long)targetX * header.Width / targetWidth));
                    var value = ReadSingleBigEndian(row.AsSpan(sourceX * 4, 4));
                    plane[targetRow + targetX] = ConvertFloatSample(
                        value,
                        channel < baseChannels && useIcc,
                        hasAlpha && channel == baseChannels);
                }
            }
        }

        return BuildBitmap(header, targetWidth, targetHeight, planes, hasAlpha);
    }

    private static byte[][] DecodeZipPlanes32(
        string path,
        PsdLayout layout,
        PsdHeader header,
        int baseChannels,
        bool hasAlpha,
        int targetWidth,
        int targetHeight,
        int compression,
        bool useIcc,
        CancellationToken cancellationToken)
    {
        var decodeChannels = baseChannels + (hasAlpha ? 1 : 0);
        var rowBytes = header.Width * 4;
        var planeBytes = (long)header.Width * header.Height * 4;
        var totalBytes = planeBytes * header.Channels;
        if (totalBytes <= 0 || totalBytes > MaxZipDecompressedBytes || totalBytes > int.MaxValue)
        {
            throw Failure(
                ImageLoadFailure.TooLarge,
                "This PSD is too large to decompress for a preview.",
                path);
        }

        using var stream = Open(path);
        stream.Position = layout.ImageDataOffset + 2;
        var data = GC.AllocateUninitializedArray<byte>((int)totalBytes);
        using var zlib = new ZLibStream(stream, CompressionMode.Decompress, leaveOpen: true);
        var read = 0;
        while (read < data.Length)
        {
            var count = zlib.Read(data, read, data.Length - read);
            if (count <= 0)
            {
                break;
            }

            read += count;
        }

        if (read < data.Length)
        {
            Array.Clear(data, read, data.Length - read);
        }
        else
        {
            Span<byte> extra = stackalloc byte[1];
            if (zlib.Read(extra) > 0)
            {
                throw Failure(
                    ImageLoadFailure.Corrupt,
                    "The PSD ZIP stream is larger than the image.",
                    path);
            }
        }

        if (compression == CompressionZipPrediction)
        {
            DecodePrediction32(data, header.Width, header.Height, header.Channels);
        }

        var planes = new byte[decodeChannels][];
        Span<byte> sample = stackalloc byte[4];
        for (var channel = 0; channel < decodeChannels; channel++)
        {
            var plane = GC.AllocateUninitializedArray<byte>(checked(targetWidth * targetHeight));
            var channelOffset = (long)channel * planeBytes;
            for (var targetY = 0; targetY < targetHeight; targetY++)
            {
                if ((targetY & 63) == 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                }

                var sourceY = Math.Min(
                    header.Height - 1,
                    (int)((long)targetY * header.Height / targetHeight));
                var sourceRow = channelOffset + (long)sourceY * rowBytes;
                var targetRow = targetY * targetWidth;
                for (var targetX = 0; targetX < targetWidth; targetX++)
                {
                    var sourceX = Math.Min(
                        header.Width - 1,
                        (int)((long)targetX * header.Width / targetWidth));
                    if (compression == CompressionZipPrediction)
                    {
                        sample[0] = data[checked((int)(sourceRow + sourceX))];
                        sample[1] = data[checked((int)(sourceRow + header.Width + sourceX))];
                        sample[2] = data[checked((int)(sourceRow + 2L * header.Width + sourceX))];
                        sample[3] = data[checked((int)(sourceRow + 3L * header.Width + sourceX))];
                    }
                    else
                    {
                        data.AsSpan(checked((int)(sourceRow + (long)sourceX * 4)), 4).CopyTo(sample);
                    }

                    var value = ReadSingleBigEndian(sample);
                    plane[targetRow + targetX] = ConvertFloatSample(
                        value,
                        channel < baseChannels && useIcc,
                        hasAlpha && channel == baseChannels);
                }
            }

            planes[channel] = plane;
        }

        return planes;
    }

    private static void DecodePrediction32(byte[] data, int width, int height, int channels)
    {
        var rowBytes = width * 4;
        for (var channel = 0; channel < channels; channel++)
        {
            for (var y = 0; y < height; y++)
            {
                var rowStart = (channel * height + y) * rowBytes;
                for (var index = 1; index < rowBytes; index++)
                {
                    data[rowStart + index] = (byte)(data[rowStart + index] + data[rowStart + index - 1]);
                }
            }
        }
    }

    private static byte ConvertFloatSample(float value, bool keepLinear, bool alpha)
    {
        if (!float.IsFinite(value))
        {
            return 0;
        }

        value = Math.Clamp(value, 0f, 1f);
        if (alpha || keepLinear)
        {
            return (byte)Math.Clamp((int)MathF.Round(value * 255f), 0, 255);
        }

        var encoded = value <= 0.0031308f
            ? value * 12.92f
            : 1.055f * MathF.Pow(value, 1f / 2.4f) - 0.055f;
        return (byte)Math.Clamp((int)MathF.Round(encoded * 255f), 0, 255);
    }

    private static float ReadSingleBigEndian(ReadOnlySpan<byte> source) =>
        BinaryPrimitives.ReadSingleBigEndian(source);

    private static byte[][] DecodeZipPlanes(
        string path,
        PsdLayout layout,
        PsdHeader header,
        int baseChannels,
        bool hasAlpha,
        int targetWidth,
        int targetHeight,
        int compression,
        CancellationToken cancellationToken)
    {
        var decodeChannels = baseChannels + (hasAlpha ? 1 : 0);
        var bytesPerSample = header.Depth / 8;
        var planeBytes = (long)header.Width * header.Height * bytesPerSample;
        var totalBytes = planeBytes * header.Channels;
        if (totalBytes <= 0 || totalBytes > MaxZipDecompressedBytes || totalBytes > int.MaxValue)
        {
            throw Failure(
                ImageLoadFailure.TooLarge,
                "This PSD is too large to decompress for a preview.",
                path);
        }

        if (compression == CompressionZipPrediction && bytesPerSample > 2)
        {
            throw Failure(
                ImageLoadFailure.UnsupportedVariant,
                "32-bit ZIP prediction is not supported by this build.",
                path);
        }

        using var stream = Open(path);
        stream.Position = layout.ImageDataOffset + 2;
        var data = GC.AllocateUninitializedArray<byte>((int)totalBytes);
        using var zlib = new ZLibStream(stream, CompressionMode.Decompress, leaveOpen: true);
        var read = 0;
        while (read < data.Length)
        {
            var count = zlib.Read(data, read, data.Length - read);
            if (count <= 0)
            {
                break;
            }

            read += count;
        }

        if (read < data.Length)
        {
            // A truncated ZIP stream is treated like a truncated RLE row: preview the
            // rows that arrived and leave the missing tail black rather than failing.
            Array.Clear(data, read, data.Length - read);
        }
        else
        {
            Span<byte> extra = stackalloc byte[1];
            if (zlib.Read(extra) > 0)
            {
                throw Failure(
                    ImageLoadFailure.Corrupt,
                    "The PSD ZIP stream is larger than the image.",
                    path);
            }
        }

        if (compression == CompressionZipPrediction)
        {
            if (bytesPerSample == 1)
            {
                DecodePrediction8(data, header.Width, header.Height, header.Channels);
            }
            else
            {
                DecodePrediction16(data, header.Width, header.Height, header.Channels);
            }
        }

        var rowBytes = header.Width * bytesPerSample;
        var planes = new byte[decodeChannels][];
        for (var channel = 0; channel < decodeChannels; channel++)
        {
            var plane = GC.AllocateUninitializedArray<byte>(checked(targetWidth * targetHeight));
            var channelOffset = (long)channel * planeBytes;
            for (var targetY = 0; targetY < targetHeight; targetY++)
            {
                if ((targetY & 63) == 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                }

                var sourceY = Math.Min(
                    header.Height - 1,
                    (int)((long)targetY * header.Height / targetHeight));
                var sourceRow = channelOffset + (long)sourceY * rowBytes;
                var targetRow = targetY * targetWidth;
                for (var targetX = 0; targetX < targetWidth; targetX++)
                {
                    var sourceX = Math.Min(
                        header.Width - 1,
                        (int)((long)targetX * header.Width / targetWidth));
                    plane[targetRow + targetX] = bytesPerSample == 1
                        ? data[sourceRow + sourceX]
                        : data[sourceRow + sourceX * 2];
                }
            }

            planes[channel] = plane;
        }

        return planes;
    }

    private static void DecodePrediction8(byte[] data, int width, int height, int channels)
    {
        for (var channel = 0; channel < channels; channel++)
        {
            for (var y = 0; y < height; y++)
            {
                var offset = (channel * height + y) * width;
                for (var x = 1; x < width; x++)
                {
                    data[offset + x] = (byte)(data[offset + x] + data[offset + x - 1]);
                }
            }
        }
    }

    private static void DecodePrediction16(byte[] data, int width, int height, int channels)
    {
        var rowBytes = width * 2;
        for (var channel = 0; channel < channels; channel++)
        {
            for (var y = 0; y < height; y++)
            {
                var rowStart = (channel * height + y) * rowBytes;
                for (var x = 1; x < width; x++)
                {
                    var offset = rowStart + x * 2;
                    var previous = (data[offset - 2] << 8) | data[offset - 1];
                    var value = (data[offset] << 8) | data[offset + 1];
                    var sum = (value + previous) & 0xFFFF;
                    data[offset] = (byte)(sum >> 8);
                    data[offset + 1] = (byte)sum;
                }
            }
        }
    }

    private static DecodedBitmap BuildBitmap(
        PsdHeader header,
        int targetWidth,
        int targetHeight,
        byte[][] planes,
        bool hasAlpha)
    {
        var pixels = Compose(header, targetWidth, targetHeight, planes, hasAlpha);
        return new DecodedBitmap(
            targetWidth,
            targetHeight,
            pixels,
            header.Width,
            header.Height,
            targetWidth / (double)header.Width)
        {
            HasAlpha = hasAlpha
        };
    }

    private static byte[] Compose(
        PsdHeader header,
        int targetWidth,
        int targetHeight,
        byte[][] planes,
        bool hasAlpha)
    {
        var pixels = GC.AllocateUninitializedArray<byte>(checked(targetWidth * targetHeight * 4));
        var pixelCount = targetWidth * targetHeight;
        switch (header.ColorMode)
        {
            case ColorModeRgb:
            {
                var red = planes[0];
                var green = planes[1];
                var blue = planes[2];
                for (var index = 0; index < pixelCount; index++)
                {
                    var offset = index * 4;
                    pixels[offset] = blue[index];
                    pixels[offset + 1] = green[index];
                    pixels[offset + 2] = red[index];
                    pixels[offset + 3] = 255;
                }

                break;
            }

            case ColorModeCmyk:
            {
                var cyan = planes[0];
                var magenta = planes[1];
                var yellow = planes[2];
                var black = planes[3];
                for (var index = 0; index < pixelCount; index++)
                {
                    var c = 255 - cyan[index];
                    var m = 255 - magenta[index];
                    var y = 255 - yellow[index];
                    var k = 255 - black[index];
                    var offset = index * 4;
                    pixels[offset] = (byte)(255 - Math.Min(255, y + k));
                    pixels[offset + 1] = (byte)(255 - Math.Min(255, m + k));
                    pixels[offset + 2] = (byte)(255 - Math.Min(255, c + k));
                    pixels[offset + 3] = 255;
                }

                break;
            }

            case ColorModeLab:
            {
                var lightness = planes[0];
                var greenRed = planes[1];
                var blueYellow = planes[2];
                for (var index = 0; index < pixelCount; index++)
                {
                    LabToRgb(
                        lightness[index],
                        greenRed[index],
                        blueYellow[index],
                        out var red,
                        out var green,
                        out var blue);
                    var offset = index * 4;
                    pixels[offset] = blue;
                    pixels[offset + 1] = green;
                    pixels[offset + 2] = red;
                    pixels[offset + 3] = 255;
                }

                break;
            }

            default:
            {
                var gray = planes[0];
                for (var index = 0; index < pixelCount; index++)
                {
                    var offset = index * 4;
                    var value = gray[index];
                    pixels[offset] = value;
                    pixels[offset + 1] = value;
                    pixels[offset + 2] = value;
                    pixels[offset + 3] = 255;
                }

                break;
            }
        }

        if (hasAlpha)
        {
            var alpha = planes[planes.Length - 1];
            for (var index = 0; index < pixelCount; index++)
            {
                var value = alpha[index];
                var offset = index * 4;
                if (value == 255)
                {
                    continue;
                }

                if (value == 0)
                {
                    pixels[offset] = 0;
                    pixels[offset + 1] = 0;
                    pixels[offset + 2] = 0;
                }
                else
                {
                    pixels[offset] = (byte)((pixels[offset] * value + 127) / 255);
                    pixels[offset + 1] = (byte)((pixels[offset + 1] * value + 127) / 255);
                    pixels[offset + 2] = (byte)((pixels[offset + 2] * value + 127) / 255);
                }

                pixels[offset + 3] = value;
            }
        }

        return pixels;
    }

    private static bool CanApplyRgbIcc(PsdHeader header, byte[]? profile)
    {
        if (header.ColorMode != ColorModeRgb || profile is null || profile.Length < 132)
        {
            return false;
        }

        try
        {
            using var colorSpace = SKColorSpace.CreateIcc(profile);
            return colorSpace is not null;
        }
        catch
        {
            return false;
        }
    }

    private static DecodedBitmap ApplyRgbIcc(DecodedBitmap bitmap, byte[] profile)
    {
        try
        {
            using var sourceSpace = SKColorSpace.CreateIcc(profile);
            if (sourceSpace is null)
            {
                return bitmap;
            }

            var sourceInfo = new SKImageInfo(
                bitmap.Width,
                bitmap.Height,
                SKColorType.Bgra8888,
                SKAlphaType.Premul,
                sourceSpace);
            using var source = new SKBitmap();
            unsafe
            {
                fixed (byte* pixels = bitmap.Pixels)
                {
                    if (!source.InstallPixels(sourceInfo, (IntPtr)pixels, bitmap.Stride))
                    {
                        return bitmap;
                    }

                    var destinationInfo = new SKImageInfo(
                        bitmap.Width,
                        bitmap.Height,
                        SKColorType.Bgra8888,
                        SKAlphaType.Premul,
                        SKColorSpace.CreateSrgb());
                    using var destination = new SKBitmap(destinationInfo);
                    using (var canvas = new SKCanvas(destination))
                    {
                        canvas.DrawBitmap(
                            source,
                            new SKRect(0, 0, bitmap.Width, bitmap.Height),
                            SKSamplingOptions.Default,
                            null);
                    }

                    var converted = destination.GetPixelSpan()
                        .Slice(0, checked(bitmap.Width * bitmap.Height * 4))
                        .ToArray();
                    return new DecodedBitmap(
                        bitmap.Width,
                        bitmap.Height,
                        converted,
                        bitmap.SourceWidth,
                        bitmap.SourceHeight,
                        bitmap.Scale,
                        bitmap.IsProxy)
                    {
                        HasAlpha = bitmap.HasAlpha
                    };
                }
            }
        }
        catch
        {
            // A bad profile or a failed draw leaves the untransformed pixels in place.
            return bitmap;
        }
    }

    private static void LabToRgb(
        byte lightness,
        byte greenRed,
        byte blueYellow,
        out byte red,
        out byte green,
        out byte blue)
    {
        var l = lightness * 100.0 / 255.0;
        var a = greenRed - 128.0;
        var b = blueYellow - 128.0;

        var fy = (l + 16.0) / 116.0;
        var fx = fy + a / 500.0;
        var fz = fy - b / 200.0;
        var xr = LabInverse(fx);
        var yr = LabInverse(fy);
        var zr = LabInverse(fz);

        // PSD Lab is D50. The Bradford matrix adapts to D65 before the sRGB matrix.
        const double referenceX = 0.96422;
        const double referenceY = 1.0;
        const double referenceZ = 0.82521;
        var x = xr * referenceX;
        var y = yr * referenceY;
        var z = zr * referenceZ;

        var d65X = 0.9555766 * x - 0.0230393 * y + 0.0631636 * z;
        var d65Y = -0.0282895 * x + 1.0099416 * y + 0.0210077 * z;
        var d65Z = 0.0122982 * x - 0.0204830 * y + 1.3299098 * z;

        var linearRed = 3.2404542 * d65X - 1.5371385 * d65Y - 0.4985314 * d65Z;
        var linearGreen = -0.9692660 * d65X + 1.8760108 * d65Y + 0.0415560 * d65Z;
        var linearBlue = 0.0556434 * d65X - 0.2040259 * d65Y + 1.0572252 * d65Z;

        red = ToSrgbByte(linearRed);
        green = ToSrgbByte(linearGreen);
        blue = ToSrgbByte(linearBlue);
    }

    private static double LabInverse(double value)
    {
        var cube = value * value * value;
        return cube > 0.008856 ? cube : (value - 16.0 / 116.0) / 7.787;
    }

    private static byte ToSrgbByte(double linear)
    {
        var clamped = Math.Clamp(linear, 0.0, 1.0);
        var encoded = clamped <= 0.0031308
            ? 12.92 * clamped
            : 1.055 * Math.Pow(clamped, 1.0 / 2.4) - 0.055;
        return (byte)Math.Clamp(Math.Round(encoded * 255.0), 0, 255);
    }

    private static void DecodePackBits(ReadOnlySpan<byte> source, Span<byte> destination, string path)
    {
        var sourceIndex = 0;
        var destinationIndex = 0;
        while (sourceIndex < source.Length)
        {
            var control = (sbyte)source[sourceIndex++];
            if (control >= 0)
            {
                var count = control + 1;
                if (sourceIndex + count > source.Length || destinationIndex + count > destination.Length)
                {
                    throw Failure(ImageLoadFailure.Corrupt, "The PSD RLE row overflows.", path);
                }

                source.Slice(sourceIndex, count).CopyTo(destination[destinationIndex..]);
                sourceIndex += count;
                destinationIndex += count;
            }
            else if (control != -128)
            {
                var count = 1 - control;
                if (sourceIndex >= source.Length || destinationIndex + count > destination.Length)
                {
                    throw Failure(ImageLoadFailure.Corrupt, "The PSD RLE row overflows.", path);
                }

                destination.Slice(destinationIndex, count).Fill(source[sourceIndex++]);
                destinationIndex += count;
            }
        }

        if (destinationIndex != destination.Length)
        {
            throw Failure(ImageLoadFailure.Corrupt, "The PSD RLE row is short.", path);
        }
    }

    private static PsdLayout ReadLayout(string path)
    {
        try
        {
            using var stream = Open(path);
            var header = ReadHeader(stream, path);

            var colorModeLength = ReadUInt32(stream);
            if (colorModeLength > stream.Length - stream.Position)
            {
                throw Failure(ImageLoadFailure.Corrupt, "The PSD color mode section is truncated.", path);
            }

            stream.Position += colorModeLength;

            var resourcesLength = ReadUInt32(stream);
            var resourcesEnd = stream.Position + resourcesLength;
            if (resourcesEnd > stream.Length)
            {
                throw Failure(ImageLoadFailure.Corrupt, "The PSD image resources are truncated.", path);
            }

            var (iccProfile, hasRealMergedData, thumbnail) = ReadResources(stream, resourcesEnd, path);
            stream.Position = resourcesEnd;

            var layerMaskLength = header.Version == 2
                ? ReadUInt64(stream)
                : ReadUInt32(stream);
            var layerMaskStart = stream.Position;
            if (layerMaskLength > (ulong)(stream.Length - layerMaskStart))
            {
                throw Failure(ImageLoadFailure.Corrupt, "The PSD layer section is truncated.", path);
            }

            var layerMaskEnd = layerMaskStart + (long)layerMaskLength;
            var hasMergedTransparency = ReadMergedTransparency(
                stream,
                layerMaskStart,
                layerMaskEnd,
                header.Version);
            stream.Position = layerMaskEnd;
            var imageDataOffset = stream.Position;
            var hasComposite = hasRealMergedData != false &&
                               imageDataOffset + 2 <= stream.Length;

            return new PsdLayout(
                header,
                iccProfile,
                imageDataOffset,
                stream.Length,
                hasComposite,
                hasMergedTransparency,
                thumbnail);
        }
        catch (ImageLoadException)
        {
            throw;
        }
        catch (EndOfStreamException exception)
        {
            throw Failure(ImageLoadFailure.Corrupt, "The PSD is truncated.", path, exception);
        }
    }

    private static bool ReadMergedTransparency(
        FileStream stream,
        long sectionStart,
        long sectionEnd,
        int version)
    {
        var minimumSection = version == 2 ? 12 : 8;
        if (sectionEnd - sectionStart < minimumSection)
        {
            return false;
        }

        try
        {
            stream.Position = sectionStart;
            var layerInfoLength = version == 2
                ? ReadUInt64(stream)
                : ReadUInt32(stream);
            if (layerInfoLength > (ulong)(sectionEnd - stream.Position))
            {
                return false;
            }

            stream.Position += (long)layerInfoLength;
            if (stream.Position + 4 > sectionEnd)
            {
                return false;
            }

            var globalMaskLength = ReadUInt32(stream);
            if (globalMaskLength > sectionEnd - stream.Position)
            {
                return false;
            }

            stream.Position += globalMaskLength;
            Span<byte> signature = stackalloc byte[4];
            Span<byte> key = stackalloc byte[4];
            while (stream.Position + 8 <= sectionEnd)
            {
                stream.ReadExactly(signature);
                if (!signature.SequenceEqual("8BIM"u8) && !signature.SequenceEqual("8B64"u8))
                {
                    return false;
                }

                stream.ReadExactly(key);
                var bigLength = version == 2 &&
                                (signature.SequenceEqual("8B64"u8) || IsBigKey(key));
                long dataLength = bigLength ? (long)ReadUInt64(stream) : ReadUInt32(stream);
                if (dataLength < 0 || dataLength > sectionEnd - stream.Position)
                {
                    return false;
                }

                if (key.SequenceEqual("Mtrn"u8) ||
                    key.SequenceEqual("Mt16"u8) ||
                    key.SequenceEqual("Mt32"u8))
                {
                    return true;
                }

                stream.Position += dataLength;
                var padding = (4 - (dataLength % 4)) % 4;
                stream.Position += padding;
            }
        }
        catch (EndOfStreamException)
        {
            return false;
        }

        return false;
    }

    private static bool IsBigKey(ReadOnlySpan<byte> key) =>
        key.SequenceEqual("LMsk"u8) ||
        key.SequenceEqual("Lr16"u8) ||
        key.SequenceEqual("Lr32"u8) ||
        key.SequenceEqual("Mt16"u8) ||
        key.SequenceEqual("Mt32"u8) ||
        key.SequenceEqual("Mtrn"u8) ||
        key.SequenceEqual("Alph"u8) ||
        key.SequenceEqual("FMsk"u8) ||
        key.SequenceEqual("Lnk2"u8) ||
        key.SequenceEqual("FEid"u8) ||
        key.SequenceEqual("Fxid"u8) ||
        key.SequenceEqual("PxSD"u8);

    private static PsdHeader ReadHeader(FileStream stream, string path)
    {
        Span<byte> header = stackalloc byte[HeaderLength];
        stream.ReadExactly(header);

        if (header[0] != (byte)'8' ||
            header[1] != (byte)'B' ||
            header[2] != (byte)'P' ||
            header[3] != (byte)'S')
        {
            throw Failure(ImageLoadFailure.Corrupt, "The PSD signature is missing.", path);
        }

        var version = BinaryPrimitives.ReadUInt16BigEndian(header[4..6]);
        if (version is not (1 or 2))
        {
            throw Failure(ImageLoadFailure.Corrupt, "The PSD version is not recognised.", path);
        }

        var maxDimension = version == 2 ? MaxPsbDimension : MaxPsdDimension;
        var channels = BinaryPrimitives.ReadUInt16BigEndian(header[12..14]);
        var height = BinaryPrimitives.ReadUInt32BigEndian(header[14..18]);
        var width = BinaryPrimitives.ReadUInt32BigEndian(header[18..22]);
        var depth = BinaryPrimitives.ReadUInt16BigEndian(header[22..24]);
        var colorMode = BinaryPrimitives.ReadUInt16BigEndian(header[24..26]);

        if (channels is < 1 or > MaxChannels)
        {
            throw Failure(ImageLoadFailure.Corrupt, "The PSD channel count is invalid.", path);
        }

        if (width is 0 or > 300_000 || height is 0 or > 300_000)
        {
            throw Failure(ImageLoadFailure.Corrupt, "The PSD dimensions are invalid.", path);
        }

        if (width > (uint)maxDimension || height > (uint)maxDimension)
        {
            throw Failure(
                ImageLoadFailure.Corrupt,
                version == 2
                    ? "The PSB dimensions exceed the 300,000 pixel limit."
                    : "The PSD dimensions exceed the 30,000 pixel limit.",
                path);
        }

        if (depth is not (1 or 8 or 16 or 32))
        {
            throw Failure(ImageLoadFailure.Corrupt, "The PSD bit depth is invalid.", path);
        }

        if (colorMode > 9 || colorMode is 5 or 6)
        {
            throw Failure(ImageLoadFailure.Corrupt, "The PSD color mode is invalid.", path);
        }

        return new PsdHeader((int)width, (int)height, (int)channels, (int)depth, (int)colorMode, version);
    }

    private static (byte[]? IccProfile, bool? HasRealMergedData, PsdThumbnail? Thumbnail) ReadResources(
        FileStream stream,
        long resourcesEnd,
        string path)
    {
        byte[]? iccProfile = null;
        bool? hasRealMergedData = null;
        PsdThumbnail? thumbnail = null;
        Span<byte> signature = stackalloc byte[4];
        Span<byte> versionInfo = stackalloc byte[5];
        Span<byte> thumbnailHeader = stackalloc byte[28];

        while (stream.Position + 12 <= resourcesEnd)
        {
            stream.ReadExactly(signature);
            if (signature[0] != (byte)'8' ||
                signature[1] != (byte)'B' ||
                signature[2] != (byte)'I' ||
                signature[3] != (byte)'M')
            {
                // Unknown data in the resource section is not worth failing the image for.
                break;
            }

            var id = (short)ReadUInt16(stream);
            var nameLength = stream.ReadByte();
            if (nameLength < 0)
            {
                throw Failure(ImageLoadFailure.Corrupt, "The PSD image resource name is truncated.", path);
            }

            var nameAndPadding = 1 + nameLength;
            if ((nameAndPadding & 1) != 0)
            {
                nameAndPadding++;
            }

            if (stream.Position + (nameAndPadding - 1) > resourcesEnd)
            {
                throw Failure(ImageLoadFailure.Corrupt, "The PSD image resource name is truncated.", path);
            }

            stream.Position += nameAndPadding - 1;

            var size = ReadUInt32(stream);
            var dataEnd = stream.Position + size;
            if (dataEnd > resourcesEnd)
            {
                throw Failure(ImageLoadFailure.Corrupt, "The PSD image resource is truncated.", path);
            }

            if (id == ResourceIccProfile && iccProfile is null && size <= MaxIccBytes)
            {
                iccProfile = new byte[(int)size];
                stream.ReadExactly(iccProfile);
            }
            else if (id == ResourceVersionInfo && size >= 5)
            {
                stream.ReadExactly(versionInfo);
                hasRealMergedData = versionInfo[4] != 0;
            }
            else if (id == ResourceThumbnail && thumbnail is null && size >= 28)
            {
                var headerStart = stream.Position;
                stream.ReadExactly(thumbnailHeader);
                var format = BinaryPrimitives.ReadUInt32BigEndian(thumbnailHeader[..4]);
                var width = BinaryPrimitives.ReadUInt32BigEndian(thumbnailHeader[4..8]);
                var height = BinaryPrimitives.ReadUInt32BigEndian(thumbnailHeader[8..12]);
                var jpegSize = BinaryPrimitives.ReadUInt32BigEndian(thumbnailHeader[20..24]);
                if (format == 1 &&
                    width is > 0 and <= int.MaxValue &&
                    height is > 0 and <= int.MaxValue &&
                    jpegSize is > 0 and <= MaxThumbnailBytes &&
                    28L + jpegSize <= size)
                {
                    var jpeg = new byte[(int)jpegSize];
                    stream.ReadExactly(jpeg);
                    thumbnail = new PsdThumbnail((int)width, (int)height, jpeg);
                }

                stream.Position = headerStart;
            }

            stream.Position = dataEnd;
            if ((size & 1) != 0)
            {
                stream.Position++;
            }
        }

        stream.Position = resourcesEnd;
        return (iccProfile, hasRealMergedData, thumbnail);
    }

    private static FileStream Open(string path) =>
        new(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete,
            bufferSize: 64 * 1024,
            FileOptions.RandomAccess);

    private static ushort ReadUInt16(FileStream stream)
    {
        Span<byte> buffer = stackalloc byte[2];
        stream.ReadExactly(buffer);
        return BinaryPrimitives.ReadUInt16BigEndian(buffer);
    }

    private static uint ReadUInt32(FileStream stream)
    {
        Span<byte> buffer = stackalloc byte[4];
        stream.ReadExactly(buffer);
        return BinaryPrimitives.ReadUInt32BigEndian(buffer);
    }

    private static ulong ReadUInt64(FileStream stream)
    {
        Span<byte> buffer = stackalloc byte[8];
        stream.ReadExactly(buffer);
        return BinaryPrimitives.ReadUInt64BigEndian(buffer);
    }

    private static ImageLoadException Failure(
        ImageLoadFailure failure,
        string message,
        string path,
        Exception? inner = null) =>
        new(
            failure,
            message,
            path,
            Path.GetExtension(path) is { Length: > 0 } extension ? extension : ".psd",
            inner);

    private sealed record PsdHeader(
        int Width,
        int Height,
        int Channels,
        int Depth,
        int ColorMode,
        int Version);

    private sealed record PsdThumbnail(int Width, int Height, byte[] Jpeg);

    private sealed record PsdLayout(
        PsdHeader Header,
        byte[]? IccProfile,
        long ImageDataOffset,
        long FileLength,
        bool HasComposite,
        bool HasMergedTransparency,
        PsdThumbnail? Thumbnail);
}
