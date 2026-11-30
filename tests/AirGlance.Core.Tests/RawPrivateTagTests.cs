using AirGlance.Core.Imaging;
using Xunit;

namespace AirGlance.Core.Tests;

/// <summary>
/// Panasonic RW2 keeps two things in private IFD0 tags instead of the standard ones: the
/// preview as the value of tag 0x002e (offset in the value, length in the count) and the ISO
/// as tag 0x0017. Both were invisible until the real GF1 sample was inspected.
/// </summary>
public sealed class RawPrivateTagTests
{
    private static string Asset(string name) =>
        Path.Combine(FindAssetsDirectory(), name);

    [Fact]
    public void The_private_tag_preview_is_found()
    {
        var previews = RawPreviewScanner.FindPreviews(Asset("preview-private-tag.rw2"));

        var preview = Assert.Single(previews);
        Assert.Equal(240, preview.Width);
        Assert.Equal(180, preview.Height);
        Assert.True(preview.Length > 0);
    }

    [Fact]
    public void The_private_iso_tag_is_read()
    {
        var exif = RawExifReader.Read(Asset("preview-private-tag.rw2"));

        Assert.Equal(100, exif.Iso);
        Assert.Equal("Panasonic DMC-Synthetic", exif.Camera);
    }

    [Fact]
    public void The_decoded_preview_matches_the_container()
    {
        var bitmap = ImageDecoder.DecodeFull(Asset("preview-private-tag.rw2"));

        Assert.Equal(240, bitmap.SourceWidth);
        Assert.Equal(180, bitmap.SourceHeight);
        Assert.Equal(240, bitmap.Width);
        Assert.Equal(180, bitmap.Height);
    }

    [Fact]
    public void A_standard_tiff_still_wins_the_standard_tags()
    {
        // The private-tag reader must not change how a normal container is read.
        var exif = RawExifReader.Read(Asset("preview-two-of-them.dng"));

        Assert.Equal(200, exif.Iso);
        Assert.Equal("AirGlance Synthetic RAW CAM", exif.Camera);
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
