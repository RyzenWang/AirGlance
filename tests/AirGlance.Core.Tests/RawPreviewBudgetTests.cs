using AirGlance.Core.Imaging;
using Xunit;

namespace AirGlance.Core.Tests;

/// <summary>
/// A full-resolution decode never allocates more than the raster budget the other formats
/// use, and RAW decoding no longer materialises previews on disk.
/// </summary>
public sealed class RawPreviewBudgetTests
{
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
    public void Decoding_a_preview_keeps_nothing_on_disk()
    {
        var path = Path.Combine(FindAssetsDirectory(), "preview-two-of-them.dng");
        var cache = AirGlance.Core.Storage.AppPaths.CacheDirectory;
        var before = Directory.Exists(cache)
            ? Directory.GetFiles(cache, "*.jpg", SearchOption.AllDirectories).Length
            : 0;

        var bitmap = ImageDecoder.DecodeFull(path);

        // The largest preview (640 x 427) rotated by orientation 6.
        Assert.Equal(427, bitmap.Width);
        Assert.Equal(640, bitmap.Height);

        var after = Directory.Exists(cache)
            ? Directory.GetFiles(cache, "*.jpg", SearchOption.AllDirectories).Length
            : 0;
        Assert.Equal(before, after);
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
