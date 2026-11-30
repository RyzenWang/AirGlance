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
    /// <summary>
    /// The preview is decoded through the ordinary JPEG path by materialising it once as a
    /// file. Decoding the same bytes from memory crashed the process on a Canon CR2 preview
    /// (a scaled SkiaSharp codec over a managed stream), and the file path is the one that
    /// every JPEG in the project already exercises.
    /// </summary>
    /// <summary>
    /// Where the materialised previews live: inside the application cache directory, so
    /// "clear cache" and the startup prune handle them like thumbnails.
    /// </summary>
    public static string PreviewCacheDirectory =>
        Path.Combine(AirGlance.Core.Storage.AppPaths.CacheDirectory, "raw-previews");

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
        var jpegPath = MaterializePreview(path, preview);

        // A 61 or 102 megapixel camera preview would need 250-400 MB as a full raster, so a
        // full-resolution request decodes it at the largest scale that fits the same budget
        // the other formats use. The bitmap keeps the preview's true source size and
        // reports a scale below 1, which is how the viewer already describes a reduced
        // decode; the metadata says the detail was capped.
        var (limitWidth, limitHeight) = maxWidth <= 0
            ? ReducedDecodeLimit(preview.Width, preview.Height)
            : (maxWidth, maxHeight);
        var decoded = Decode(jpegPath, limitWidth, limitHeight, cancellationToken);

        // The container's orientation applies to the preview as well, but only when the
        // embedded JPEG does not already describe itself: applying both rotates twice.
        var orientation = RawPreviewScanner.ReadOrientation(path);
        if (orientation == ImageOrientation.TopLeft ||
            ImageHeaderReader.Read(jpegPath).Exif.Orientation is >= 1 and <= 8)
        {
            return decoded;
        }

        var (width, height) = orientation.OrientedSize(decoded.SourceWidth, decoded.SourceHeight);
        return ImageTransform.ApplyOrientation(decoded, orientation, width, height);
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

        var scale = Math.Sqrt((double)FullRasterPixelBudget / ((long)width * height));
        var limitWidth = Math.Max(1, (int)Math.Floor(width * scale));
        var limitHeight = Math.Max(1, (int)Math.Floor(height * scale));
        return (limitWidth, limitHeight);
    }

    private static string MaterializePreview(string sourcePath, RawPreview preview)
    {
        var directory = PreviewCacheDirectory;
        var name = string.Concat(
            Path.GetFileNameWithoutExtension(sourcePath),
            "-", preview.Offset.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "-", preview.Length.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ".jpg");
        var target = Path.Combine(directory, SanitizeFileName(name));

        try
        {
            if (File.Exists(target) && new FileInfo(target).Length == preview.Length)
            {
                return target;
            }
        }
        catch (IOException)
        {
            // Fall through and write a fresh copy.
        }

        Directory.CreateDirectory(directory);
        var bytes = ReadPreviewBytes(sourcePath, preview);
        var temporary = target + ".tmp";
        File.WriteAllBytes(temporary, bytes);
        File.Move(temporary, target, overwrite: true);
        return target;
    }

    private static string SanitizeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        Span<char> buffer = stackalloc char[name.Length];
        for (var index = 0; index < name.Length; index++)
        {
            buffer[index] = Array.IndexOf(invalid, name[index]) >= 0 ? '_' : name[index];
        }

        return new string(buffer);
    }

    /// <summary>Total size of the materialised previews, for the settings window.</summary>
    public static long GetRawPreviewCacheSize()
    {
        try
        {
            var directory = PreviewCacheDirectory;
            if (!Directory.Exists(directory))
            {
                return 0;
            }

            long total = 0;
            foreach (var file in Directory.EnumerateFiles(directory, "*.jpg"))
            {
                total += new FileInfo(file).Length;
            }

            return total;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    /// <summary>Drops every materialised preview; called by "clear cache".</summary>
    public static void ClearRawPreviewCache() => CleanupRawPreviewCache(TimeSpan.Zero);

    /// <summary>Removes preview files left behind by earlier runs.</summary>
    public static void CleanupRawPreviewCache(TimeSpan maxAge)
    {
        try
        {
            var directory = PreviewCacheDirectory;
            if (!Directory.Exists(directory))
            {
                return;
            }

            var cutoff = maxAge <= TimeSpan.Zero ? DateTime.MaxValue : DateTime.UtcNow - maxAge;
            foreach (var file in Directory.EnumerateFiles(directory, "*.jpg"))
            {
                if (maxAge <= TimeSpan.Zero || File.GetLastWriteTimeUtc(file) < cutoff)
                {
                    File.Delete(file);
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A cache that cannot be pruned is not a reason to fail an open.
        }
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
                    ? $"{extension} (camera preview, {previews.Count} embedded, detail capped at 32 MP)"
                    : $"{extension} (camera preview, {previews.Count} embedded)",
            FrameCount = 1,
            BitDepth = 8,
            IsCameraPreview = preview is not null
        };
    }
}
