using SkiaSharp;

namespace AirGlance.Core.Imaging;

/// <summary>
/// RAW support in AirGlance means "show the JPEG the camera embedded", never "develop the
/// sensor data": the preview keeps the camera's white balance, tone curve and lens
/// corrections, and the sensor image is not touched at all. The pixels are marked as a
/// camera preview in the metadata so the interface can say so.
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
                "This RAW file stores no camera preview AirGlance can read. "
                + "CR3 and RAF keep their preview outside the TIFF structure and are not supported yet.",
                path,
                Path.GetExtension(path));
        }

        var preview = RawPreviewScanner.Select(previews, maxWidth, maxHeight) ?? previews[0];
        var jpeg = ReadPreviewBytes(path, preview);
        var orientation = RawPreviewScanner.ReadOrientation(path);

        return DecodeJpegMemory(jpeg, path, orientation, maxWidth, maxHeight, cancellationToken);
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

    /// <summary>
    /// Decodes a JPEG held in memory. It mirrors the file-based path but takes the
    /// orientation from the container instead of the JPEG's own EXIF, because a RAW's IFD0
    /// orientation already describes the whole file; applying both would rotate twice.
    /// </summary>
    private static DecodedBitmap DecodeJpegMemory(
        byte[] jpeg,
        string path,
        ImageOrientation orientation,
        int maxWidth,
        int maxHeight,
        CancellationToken cancellationToken)
    {
        using var memory = new MemoryStream(jpeg, writable: false);
        using var stream = new SKManagedStream(memory);
        using var codec = SKCodec.Create(stream)
            ?? throw new ImageLoadException(
                ImageLoadFailure.Corrupt,
                "The embedded preview is not a JPEG SkiaSharp can read.",
                path,
                Path.GetExtension(path));

        cancellationToken.ThrowIfCancellationRequested();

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

        var decodedWidth = orientation.SwapsAxes() ? scaled.Height : scaled.Width;
        var decoded = new DecodedBitmap(
            scaled.Width,
            scaled.Height,
            pixels,
            orientedWidth,
            orientedHeight,
            decodedWidth / (double)orientedWidth);

        return ImageTransform.ApplyOrientation(decoded, orientation, orientedWidth, orientedHeight);
    }

    private static ImageMetadata ReadRawMetadata(string path)
    {
        var previews = RawPreviewScanner.FindPreviews(path);
        var preview = previews.Count > 0 ? previews[0] : default(RawPreview?);
        var orientation = RawPreviewScanner.ReadOrientation(path);
        var width = preview?.Width ?? 0;
        var height = preview?.Height ?? 0;
        var (displayWidth, displayHeight) = orientation.OrientedSize(width, height);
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
                : $"{extension} (camera preview, {previews.Count} embedded)",
            FrameCount = 1,
            BitDepth = 8,
            IsCameraPreview = preview is not null
        };
    }
}
