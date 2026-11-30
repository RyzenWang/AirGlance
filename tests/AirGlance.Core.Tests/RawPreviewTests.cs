using AirGlance.Core.Files;
using AirGlance.Core.Imaging;
using Xunit;

namespace AirGlance.Core.Tests;

/// <summary>
/// RAW support shows the JPEG the camera embedded; these fixtures are synthetic TIFF
/// containers with a CFA IFD plus one or more previews, so the tests pin the plumbing
/// (IFD walk, byte range, orientation, preview choice) rather than any vendor's quirks.
/// </summary>
public sealed class RawPreviewTests
{
    private static string Asset(string name) =>
        Path.Combine(FindAssetsDirectory(), name);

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

    [Fact]
    public void Both_ifd_level_previews_are_found_largest_first()
    {
        var previews = RawPreviewScanner.FindPreviews(Asset("preview-two-of-them.dng"));

        Assert.Equal(2, previews.Count);
        Assert.Equal(new long[] { 640L * 427, 160L * 160 }, previews.Select(preview => preview.PixelCount));
        Assert.All(previews, preview => Assert.Equal(RawPreviewKind.JpegInterchange, preview.Kind));
        Assert.All(previews, preview => Assert.True(preview.Length > 0));
    }

    [Fact]
    public void A_preview_in_a_sub_ifd_is_found_as_a_jpeg_strip()
    {
        var previews = RawPreviewScanner.FindPreviews(Asset("preview-in-subifd.nef"));

        var preview = Assert.Single(previews);
        Assert.Equal(320, preview.Width);
        Assert.Equal(213, preview.Height);
        Assert.Equal(RawPreviewKind.JpegStrip, preview.Kind);
    }

    [Fact]
    public void A_file_without_a_preview_reports_none()
    {
        Assert.Empty(RawPreviewScanner.FindPreviews(Asset("preview-missing.orf")));
    }

    [Theory]
    [InlineData(160, 160, 160, 160)]
    [InlineData(200, 200, 640, 427)]
    [InlineData(0, 0, 640, 427)]
    public void Selection_matches_the_requested_size(int maxWidth, int maxHeight, int width, int height)
    {
        var previews = RawPreviewScanner.FindPreviews(Asset("preview-two-of-them.dng"));

        var selected = RawPreviewScanner.Select(previews, maxWidth, maxHeight);

        Assert.NotNull(selected);
        Assert.Equal(width, selected.Value.Width);
        Assert.Equal(height, selected.Value.Height);
    }

    [Fact]
    public void Orientation_comes_from_the_container()
    {
        Assert.Equal(ImageOrientation.RightTop, RawPreviewScanner.ReadOrientation(Asset("preview-two-of-them.dng")));
        Assert.Equal(ImageOrientation.TopLeft, RawPreviewScanner.ReadOrientation(Asset("preview-in-subifd.nef")));
    }

    [Fact]
    public void A_full_decode_returns_the_largest_preview_rotated_once()
    {
        var bitmap = ImageDecoder.DecodeFull(Asset("preview-two-of-them.dng"));

        // The stored preview is 640 x 427; orientation 6 swaps the axes exactly once.
        Assert.Equal(427, bitmap.SourceWidth);
        Assert.Equal(640, bitmap.SourceHeight);
        Assert.Equal(427, bitmap.Width);
        Assert.Equal(640, bitmap.Height);
    }

    [Fact]
    public void A_preview_request_takes_the_small_embedded_preview()
    {
        var bitmap = ImageDecoder.Decode(Asset("preview-two-of-them.dng"), 160, 160);

        // The 160 x 160 preview is chosen instead of the 640 x 427 one, so the source size
        // reported to the window is the small preview's own size.
        Assert.Equal(160, bitmap.SourceWidth);
        Assert.Equal(160, bitmap.SourceHeight);
        Assert.True(bitmap.Width <= 160);
        Assert.True(bitmap.Height <= 160);
    }

    [Fact]
    public void A_strip_preview_decodes_upright()
    {
        var bitmap = ImageDecoder.DecodeFull(Asset("preview-in-subifd.nef"));

        Assert.Equal(320, bitmap.SourceWidth);
        Assert.Equal(213, bitmap.SourceHeight);
        Assert.Equal(320, bitmap.Width);
        Assert.Equal(213, bitmap.Height);
    }

    [Fact]
    public void Metadata_says_the_pixels_are_a_camera_preview()
    {
        var metadata = ImageDecoder.ReadMetadata(Asset("preview-two-of-them.dng"));

        Assert.Contains("camera preview", metadata.FormatName, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(2, RawPreviewScanner.FindPreviews(Asset("preview-two-of-them.dng")).Count);
        Assert.Equal(640, metadata.RawWidth);
        Assert.Equal(427, metadata.RawHeight);
        // Orientation 6 is applied to the reported size, as for every other format.
        Assert.Equal(427, metadata.DisplayWidth);
        Assert.Equal(640, metadata.DisplayHeight);
        Assert.Equal(ImageOrientation.RightTop, metadata.Orientation);
    }

    [Fact]
    public void A_preview_less_file_fails_with_an_explanation()
    {
        var exception = Assert.Throws<ImageLoadException>(
            () => ImageDecoder.DecodeFull(Asset("preview-missing.orf")));

        Assert.Equal(ImageLoadFailure.NoCameraPreview, exception.Failure);
        Assert.Contains("preview", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void The_raw_extensions_are_supported()
    {
        foreach (var extension in new[] { ".dng", ".cr2", ".nef", ".arw", ".raf", ".orf", ".rw2" })
        {
            Assert.True(SupportedFormats.IsRawExtension(extension));
            Assert.True(SupportedFormats.IsSupportedExtension(extension));
            Assert.Null(SupportedFormats.DescribeUnsupported("x" + extension));
        }

        Assert.False(SupportedFormats.IsRawExtension(".jpg"));
        Assert.False(SupportedFormats.IsSupportedExtension(".heic"));
        Assert.Equal("HEIC", SupportedFormats.DescribeUnsupported("x.heic"));
    }
}
