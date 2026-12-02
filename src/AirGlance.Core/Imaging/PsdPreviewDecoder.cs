using System.Buffers.Binary;
using System.IO;
using System.Runtime.InteropServices;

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
    private const int MaxDimension = 30_000;
    private const int MaxIccBytes = 4 * 1024 * 1024;
    private const long PreviewSourcePixelBudget = 512_000_000;
    private const long FullRasterPixelBudget = 40_000_000;

    private const int ColorModeGrayscale = 1;
    private const int ColorModeRgb = 3;

    private const int CompressionRaw = 0;
    private const int CompressionRle = 1;

    private const short ResourceIccProfile = 1039;
    private const short ResourceVersionInfo = 1057;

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
            FormatName = "PSD",
            FrameCount = 1,
            BitDepth = header.Depth,
            IccDescription = IccProfile.ReadDescription(layout.IccProfile),
            IccAppliedToPixels = false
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
            throw Failure(
                ImageLoadFailure.NoComposite,
                "The PSD has no merged image to preview.",
                path);
        }

        if (header.Depth is not (8 or 16))
        {
            throw Failure(
                ImageLoadFailure.UnsupportedVariant,
                $"The PSD uses a {header.Depth}-bit composite, which this build does not decode.",
                path);
        }

        if (header.ColorMode is not (ColorModeRgb or ColorModeGrayscale))
        {
            throw Failure(
                ImageLoadFailure.UnsupportedVariant,
                "The PSD color mode is not supported by this build.",
                path);
        }

        var baseChannels = header.ColorMode == ColorModeRgb ? 3 : 1;
        if (header.Channels < baseChannels)
        {
            throw Failure(
                ImageLoadFailure.Corrupt,
                "The PSD has fewer channels than its color mode requires.",
                path);
        }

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
            return DecodeComposite(
                path,
                layout,
                header,
                baseChannels,
                targetWidth,
                targetHeight,
                cancellationToken);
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
                false);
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

    private static DecodedBitmap DecodeComposite(
        string path,
        PsdLayout layout,
        PsdHeader header,
        int baseChannels,
        int targetWidth,
        int targetHeight,
        CancellationToken cancellationToken)
    {
        using var stream = Open(path);
        stream.Position = layout.ImageDataOffset;
        var compression = ReadUInt16(stream);
        if (compression is not (CompressionRaw or CompressionRle))
        {
            throw Failure(
                ImageLoadFailure.UnsupportedVariant,
                "This PSD uses ZIP compression, which this build does not decode.",
                path);
        }

        var bytesPerSample = header.Depth / 8;
        var rowBytes = checked(header.Width * bytesPerSample);
        var dataStart = layout.ImageDataOffset + 2;

        int[]? rowCounts = null;
        long[]? rowOffsets = null;
        if (compression == CompressionRle)
        {
            var rowCount = checked(header.Channels * header.Height);
            var tableBytes = (long)rowCount * 2;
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
                rowCounts[index] = ReadUInt16(stream);
            }

            rowOffsets = new long[rowCount + 1];
            var running = dataStart + tableBytes;
            for (var index = 0; index < rowCount; index++)
            {
                rowOffsets[index] = running;
                running += rowCounts[index];
            }

            rowOffsets[rowCount] = running;
            if (running > layout.FileLength)
            {
                throw Failure(
                    ImageLoadFailure.Corrupt,
                    "The PSD RLE data is truncated.",
                    path);
            }
        }
        else
        {
            var planeBytes = (long)header.Width * header.Height * bytesPerSample;
            if (dataStart + planeBytes * header.Channels > layout.FileLength)
            {
                throw Failure(
                    ImageLoadFailure.Corrupt,
                    "The PSD image data is truncated.",
                    path);
            }
        }

        var planes = new byte[baseChannels][];
        for (var channel = 0; channel < baseChannels; channel++)
        {
            planes[channel] = GC.AllocateUninitializedArray<byte>(checked(targetWidth * targetHeight));
        }

        var row = new byte[rowBytes];
        var compressed = rowCounts is null || rowCounts.Length == 0
            ? Array.Empty<byte>()
            : new byte[rowCounts.Max()];

        for (var channel = 0; channel < baseChannels; channel++)
        {
            var plane = planes[channel];
            var lastSourceRow = -1;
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
                    if (rowCounts is not null && rowOffsets is not null)
                    {
                        var index = channel * header.Height + sourceY;
                        var rowLength = rowCounts[index];
                        if (rowLength <= 0)
                        {
                            throw Failure(
                                ImageLoadFailure.Corrupt,
                                "The PSD has an empty RLE row.",
                                path);
                        }

                        stream.Position = rowOffsets[index];
                        stream.ReadExactly(compressed.AsSpan(0, rowLength));
                        DecodePackBits(compressed.AsSpan(0, rowLength), row, path);
                    }
                    else
                    {
                        var planeStart = dataStart +
                                         (long)channel * header.Width * header.Height * bytesPerSample;
                        stream.Position = planeStart + (long)sourceY * rowBytes;
                        stream.ReadExactly(row);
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

        var pixels = GC.AllocateUninitializedArray<byte>(checked(targetWidth * targetHeight * 4));
        var pixelCount = targetWidth * targetHeight;
        if (header.ColorMode == ColorModeRgb)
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
        }
        else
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
        }

        return new DecodedBitmap(
            targetWidth,
            targetHeight,
            pixels,
            header.Width,
            header.Height,
            targetWidth / (double)header.Width)
        {
            HasAlpha = false
        };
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

            var (iccProfile, hasRealMergedData) = ReadResources(stream, resourcesEnd, path);
            stream.Position = resourcesEnd;

            var layerMaskLength = ReadUInt32(stream);
            var layerMaskEnd = stream.Position + layerMaskLength;
            if (layerMaskEnd > stream.Length)
            {
                throw Failure(ImageLoadFailure.Corrupt, "The PSD layer section is truncated.", path);
            }

            stream.Position = layerMaskEnd;
            var imageDataOffset = stream.Position;
            var hasComposite = hasRealMergedData != false &&
                               imageDataOffset + 2 <= stream.Length;

            return new PsdLayout(
                header,
                iccProfile,
                imageDataOffset,
                stream.Length,
                hasComposite);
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
        if (version == 2)
        {
            throw Failure(ImageLoadFailure.UnsupportedVariant, "PSB files are not supported by this build.", path);
        }

        if (version != 1)
        {
            throw Failure(ImageLoadFailure.Corrupt, "The PSD version is not recognised.", path);
        }

        var channels = BinaryPrimitives.ReadUInt16BigEndian(header[12..14]);
        var height = BinaryPrimitives.ReadUInt32BigEndian(header[14..18]);
        var width = BinaryPrimitives.ReadUInt32BigEndian(header[18..22]);
        var depth = BinaryPrimitives.ReadUInt16BigEndian(header[22..24]);
        var colorMode = BinaryPrimitives.ReadUInt16BigEndian(header[24..26]);

        if (channels is < 1 or > MaxChannels)
        {
            throw Failure(ImageLoadFailure.Corrupt, "The PSD channel count is invalid.", path);
        }

        if (width is 0 or > MaxDimension || height is 0 or > MaxDimension)
        {
            throw Failure(ImageLoadFailure.Corrupt, "The PSD dimensions are invalid.", path);
        }

        if (depth is not (1 or 8 or 16 or 32))
        {
            throw Failure(ImageLoadFailure.Corrupt, "The PSD bit depth is invalid.", path);
        }

        if (colorMode > 9 || colorMode is 5 or 6)
        {
            throw Failure(ImageLoadFailure.Corrupt, "The PSD color mode is invalid.", path);
        }

        return new PsdHeader((int)width, (int)height, (int)channels, (int)depth, (int)colorMode);
    }

    private static (byte[]? IccProfile, bool? HasRealMergedData) ReadResources(
        FileStream stream,
        long resourcesEnd,
        string path)
    {
        byte[]? iccProfile = null;
        bool? hasRealMergedData = null;
        Span<byte> signature = stackalloc byte[4];
        Span<byte> versionInfo = stackalloc byte[5];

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

            stream.Position = dataEnd;
            if ((size & 1) != 0)
            {
                stream.Position++;
            }
        }

        stream.Position = resourcesEnd;
        return (iccProfile, hasRealMergedData);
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

    private static ImageLoadException Failure(
        ImageLoadFailure failure,
        string message,
        string path,
        Exception? inner = null) =>
        new(failure, message, path, ".psd", inner);

    private sealed record PsdHeader(int Width, int Height, int Channels, int Depth, int ColorMode);

    private sealed record PsdLayout(
        PsdHeader Header,
        byte[]? IccProfile,
        long ImageDataOffset,
        long FileLength,
        bool HasComposite);
}
