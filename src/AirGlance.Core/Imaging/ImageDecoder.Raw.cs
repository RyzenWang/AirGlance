using SkiaSharp;

namespace AirGlance.Core.Imaging;

/// <summary>
/// RAW support in AirGlance means "show the JPEG the camera embedded", never "develop the
/// sensor data": the preview keeps the camera's white balance, tone curve and lens
/// corrections, and the sensor image is not touched at all. The pixels are marked as a
/// camera preview in the metadata so the interface can say where an exported copy came from.
/// </summary>
public static partial class ImageDecoder
{
    private static DecodedBitmap DecodeRawPreview(
        string path,
        int maxWidth,
        int maxHeight,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var previews = RawPreviewScanner.FindPreviews(path);
        if (previews.Count == 0)
        {
            throw new ImageLoadException(
                ImageLoadFailure.NoCameraPreview,
                "This RAW file stores no camera preview AirGlance can read.",
                path,
                Path.GetExtension(path));
        }

        var preview = RawPreviewScanner.Select(previews, maxWidth, maxHeight) ?? previews[0];
        var jpeg = ReadPreviewBytes(path, preview);
        var orientation = RawPreviewScanner.ReadOrientation(path);

        // A 61 or 102 megapixel camera preview would need 250-400 MB as a full raster, so a
        // full-resolution request decodes at the largest scale that fits the same budget the
        // other formats use. The bitmap keeps the preview's true source size and reports a
        // scale below 1, and the metadata says the detail was capped.
        // The budget has to be split across the axes the decoder will actually see, so the
        // limit is computed from the oriented size; using the stored size swapped the axes
        // and capped a 36 MP D810 preview at 14 MP instead of 32.
        var (orientedWidth, orientedHeight) = orientation.OrientedSize(preview.Width, preview.Height);
        var (limitWidth, limitHeight) = maxWidth <= 0
            ? ReducedDecodeLimit(orientedWidth, orientedHeight)
            : (maxWidth, maxHeight);

        return DecodeJpegMemory(
            jpeg,
            path,
            orientation,
            limitWidth,
            limitHeight,
            cancellationToken,
            capped: limitWidth > 0 && maxWidth <= 0);
    }

    /// <summary>
    /// Decodes a JPEG held in memory. The bytes go through <see cref="SKData"/>, which is the
    /// route that decodes the CR2 sample safely: the same decode through a managed stream
    /// (<c>SKManagedStream</c>) killed the process.
    /// </summary>
    private static DecodedBitmap DecodeJpegMemory(
        byte[] jpeg,
        string path,
        ImageOrientation containerOrientation,
        int maxWidth,
        int maxHeight,
        CancellationToken cancellationToken,
        bool capped = false)
    {
        using var data = SKData.CreateCopy(jpeg);
        using var codec = SKCodec.Create(data)
            ?? throw new ImageLoadException(
                ImageLoadFailure.Corrupt,
                "The embedded preview is not a JPEG SkiaSharp can read.",
                path,
                Path.GetExtension(path));

        cancellationToken.ThrowIfCancellationRequested();

        // The preview describes itself when it carries an EXIF orientation (some CR3 and RAF
        // bodies rely on that); the container's IFD0 orientation is the fallback. Applying
        // both would rotate twice.
        var orientation = GetOrientation(codec);
        if (orientation == ImageOrientation.TopLeft)
        {
            orientation = containerOrientation;
        }

        var (orientedWidth, orientedHeight) = orientation.OrientedSize(codec.Info.Width, codec.Info.Height);
        var fullResolution = maxWidth <= 0 || maxHeight <= 0;
        var targetScale = 1.0;

        if (!fullResolution)
        {
            targetScale = Math.Min(
                1.0,
                Math.Min((double)maxWidth / orientedWidth, (double)maxHeight / orientedHeight));
            targetScale = Math.Max(targetScale, 1.0 / 64.0);
        }

        var scaled = NormalizeScaled(codec.GetScaledDimensions((float)targetScale), codec.Info);
        if (!fullResolution && targetScale < 1 && !capped)
        {
            // A JPEG only decodes at its supported subsets (1/2, 1/4, 1/8), so an ordinary
            // fit request is bumped to one the codec will honour, exactly as the file path
            // does. A capped request must not be bumped: bumping it back to full resolution
            // and then software-downscaling is what peaked at 453 MB on the D810 sample.
            scaled = BumpToUsefulScale(codec, scaled, orientation, targetScale, orientedWidth, orientedHeight);
        }

        var info = new SKImageInfo(
            scaled.Width,
            scaled.Height,
            SKColorType.Bgra8888,
            SKAlphaType.Premul,
            SKColorSpace.CreateSrgb());

        var pixels = GC.AllocateUninitializedArray<byte>(checked(scaled.Width * scaled.Height * 4));
        SKCodecResult result;

        unsafe
        {
            fixed (byte* destination = pixels)
            {
                result = codec.GetPixels(info, (IntPtr)destination);
            }
        }

        cancellationToken.ThrowIfCancellationRequested();

        if (result != SKCodecResult.Success)
        {
            throw new ImageLoadException(
                ImageLoadFailure.Corrupt,
                $"The embedded preview could not be decoded ({result}).",
                path,
                Path.GetExtension(path));
        }

        if (!fullResolution &&
            targetScale < 0.99 &&
            scaled.Width == codec.Info.Width &&
            scaled.Height == codec.Info.Height &&
            (scaled.Width > maxWidth || scaled.Height > maxHeight))
        {
            var targetWidth = Math.Max(1, (int)Math.Round(scaled.Width * targetScale));
            var targetHeight = Math.Max(1, (int)Math.Round(scaled.Height * targetScale));
            pixels = Downscale(pixels, scaled.Width, scaled.Height, targetWidth, targetHeight);
            scaled = new SKSizeI(targetWidth, targetHeight);
        }

        var decoded = new DecodedBitmap(
            scaled.Width,
            scaled.Height,
            pixels,
            orientedWidth,
            orientedHeight,
            (orientation.SwapsAxes() ? scaled.Height : scaled.Width) / (double)orientedWidth)
        {
            HasAlpha = FormatMayHaveAlpha(codec.EncodedFormat)
        };

        return ImageTransform.ApplyOrientation(decoded, orientation, orientedWidth, orientedHeight);
    }

    /// <summary>
    /// The widest decode that fits <see cref="FullRasterPixelBudget"/>. Returns (0, 0) when
    /// the preview already fits, which makes the caller pass a full-resolution request.
    /// </summary>
    public static (int Width, int Height) ReducedDecodeLimit(int width, int height)
    {
        if (width <= 0 || height <= 0 || (long)width * height <= FullRasterPixelBudget)
        {
            return (0, 0);
        }

        // A clean halving, because a JPEG decoder only honours 1/2, 1/4 and 1/8 subsets:
        // asking for an arbitrary 0.94 scale made the file path bump the request back to full
        // resolution and then software-downscale the 36 MP raster, which peaked at 453 MB on
        // the D810 sample - worse than not capping at all.
        var targetWidth = width;
        var targetHeight = height;
        while ((long)targetWidth * targetHeight > FullRasterPixelBudget &&
               targetWidth > 1 &&
               targetHeight > 1)
        {
            targetWidth = Math.Max(1, targetWidth / 2);
            targetHeight = Math.Max(1, targetHeight / 2);
        }

        return (targetWidth, targetHeight) == (width, height)
            ? (0, 0)
            : (targetWidth, targetHeight);
    }

    private static byte[] ReadPreviewBytes(string path, RawPreview preview)
    {
        var buffer = GC.AllocateUninitializedArray<byte>(preview.Length);
        using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite,
            bufferSize: 64 * 1024,
            FileOptions.SequentialScan);

        if (preview.Offset < 0 || preview.Offset + preview.Length > stream.Length)
        {
            throw new ImageLoadException(
                ImageLoadFailure.Corrupt,
                "The embedded preview points outside the file.",
                path,
                Path.GetExtension(path));
        }

        stream.Seek(preview.Offset, SeekOrigin.Begin);
        stream.ReadExactly(buffer);
        return buffer;
    }

    private static ImageMetadata ReadRawMetadata(string path)
    {
        var previews = RawPreviewScanner.FindPreviews(path);
        var preview = previews.Count > 0 ? previews[0] : default(RawPreview?);
        var orientation = RawPreviewScanner.ReadOrientation(path);
        var width = preview?.Width ?? 0;
        var height = preview?.Height ?? 0;
        var (displayWidth, displayHeight) = orientation.OrientedSize(width, height);
        var (frameWidth, frameHeight) = RawPreviewScanner.FindRawFrame(path);
        var file = new FileInfo(path);
        var extension = Path.GetExtension(path).TrimStart('.').ToUpperInvariant();

        return new ImageMetadata
        {
            FilePath = path,
            FileName = Path.GetFileName(path),
            FileSizeBytes = file.Exists ? file.Length : 0,
            LastWriteTime = file.Exists ? file.LastWriteTime : default,
            RawWidth = width,
            RawHeight = height,
            DisplayWidth = displayWidth,
            DisplayHeight = displayHeight,
            Orientation = orientation,
            FormatName = preview is null
                ? extension + " (no camera preview)"
                : preview.Value.PixelCount > FullRasterPixelBudget
                    ? $"{extension} (camera preview, {previews.Count} embedded, decoded at half size for memory)"
                    : $"{extension} (camera preview, {previews.Count} embedded)",
            FrameCount = 1,
            BitDepth = 8,
            IsCameraPreview = preview is not null,
            RawFrameWidth = frameWidth,
            RawFrameHeight = frameHeight,
            Exif = RawExifReader.Read(path)
        };
    }
}
