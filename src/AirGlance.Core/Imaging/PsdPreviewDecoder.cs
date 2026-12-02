using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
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
    private const int ColorModeCmyk = 4;
    private const int ColorModeLab = 9;

    private const int CompressionRaw = 0;
    private const int CompressionRle = 1;
    private const int CompressionZip = 2;
    private const int CompressionZipPrediction = 3;

    private const long MaxZipDecompressedBytes = 512L * 1024 * 1024;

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

        if (compression is CompressionZip or CompressionZipPrediction)
        {
            var zipPlanes = DecodeZipPlanes(
                path,
                layout,
                header,
                baseChannels,
                targetWidth,
                targetHeight,
                compression,
                cancellationToken);
            return BuildBitmap(header, targetWidth, targetHeight, zipPlanes);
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

        return BuildBitmap(header, targetWidth, targetHeight, planes);
    }

    private static byte[][] DecodeZipPlanes(
        string path,
        PsdLayout layout,
        PsdHeader header,
        int baseChannels,
        int targetWidth,
        int targetHeight,
        int compression,
        CancellationToken cancellationToken)
    {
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

        if (compression == CompressionZipPrediction && bytesPerSample != 1)
        {
            throw Failure(
                ImageLoadFailure.UnsupportedVariant,
                "16-bit ZIP prediction is not supported by this build.",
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
            DecodePrediction(data, header.Width, header.Height, header.Channels);
        }

        var rowBytes = header.Width * bytesPerSample;
        var planes = new byte[baseChannels][];
        for (var channel = 0; channel < baseChannels; channel++)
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

    private static void DecodePrediction(byte[] data, int width, int height, int channels)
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

    private static DecodedBitmap BuildBitmap(
        PsdHeader header,
        int targetWidth,
        int targetHeight,
        byte[][] planes)
    {
        var pixels = Compose(header, targetWidth, targetHeight, planes);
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

    private static byte[] Compose(
        PsdHeader header,
        int targetWidth,
        int targetHeight,
        byte[][] planes)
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

        return pixels;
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
