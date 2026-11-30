using AirGlance.Core.Imaging;
using AirGlance.Core.Storage;
using Xunit;

namespace AirGlance.Core.Tests;

/// <summary>
/// The materialised camera previews are a cache like thumbnails: they live in the
/// application cache directory, "clear cache" removes them, and a full-resolution decode
/// never allocates more than the raster budget the other formats use.
/// </summary>
public sealed class RawPreviewCacheTests
{
    [Fact]
    public void Previews_live_inside_the_application_cache_directory()
    {
        Assert.StartsWith(
            Path.GetFullPath(AppPaths.CacheDirectory) + Path.DirectorySeparatorChar,
            Path.GetFullPath(ImageDecoder.PreviewCacheDirectory),
            StringComparison.OrdinalIgnoreCase);
        Assert.EndsWith("raw-previews", ImageDecoder.PreviewCacheDirectory, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void A_preview_inside_the_budget_keeps_full_resolution()
    {
        var (width, height) = ImageDecoder.ReducedDecodeLimit(4000, 3000);

        Assert.Equal(0, width);
        Assert.Equal(0, height);
    }

    [Theory]
    [InlineData(12000, 9000)]
    [InlineData(11648, 8736)]
    [InlineData(8192, 6144)]
    public void An_oversized_preview_is_capped_at_the_raster_budget(int width, int height)
    {
        var (limitWidth, limitHeight) = ImageDecoder.ReducedDecodeLimit(width, height);

        Assert.True(limitWidth > 0 && limitHeight > 0);
        Assert.True((long)limitWidth * limitHeight <= 32_000_000);
        Assert.True(limitWidth >= width * 0.4);

        // The aspect ratio survives, so the viewer's scale maths stays honest.
        var sourceAspect = width / (double)height;
        var limitAspect = limitWidth / (double)limitHeight;
        Assert.InRange(limitAspect, sourceAspect * 0.99, sourceAspect * 1.01);
    }

    [Fact]
    public void A_preview_cache_is_written_next_to_the_thumbnails()
    {
        // Decoding a RAW fixture materialises its preview; the size report and the clear
        // command both go through the same directory.
        var path = Path.Combine(FindAssetsDirectory(), "preview-two-of-them.dng");
        var before = ImageDecoder.GetRawPreviewCacheSize();

        _ = ImageDecoder.DecodeFull(path);
        Assert.True(ImageDecoder.GetRawPreviewCacheSize() >= before);

        var materialized = Directory.Exists(ImageDecoder.PreviewCacheDirectory)
            ? Directory.GetFiles(ImageDecoder.PreviewCacheDirectory, "*.jpg")
            : [];
        Assert.Contains(materialized, file => file.Contains("preview-two-of-them", StringComparison.OrdinalIgnoreCase));

        ImageDecoder.ClearRawPreviewCache();
        Assert.Equal(0, ImageDecoder.GetRawPreviewCacheSize());
    }

    private static string FindAssetsDirectory()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "tests", "Assets");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("tests/Assets was not found above the test binary.");
    }
}
