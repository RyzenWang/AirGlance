using AirGlance.Core.Imaging;
using Xunit;

namespace AirGlance.Core.Tests;

/// <summary>
/// Camera RAW carries its EXIF in two places depending on the brand: the container's IFD0
/// plus an Exif sub-IFD (every TIFF-family body), or the Exif APP1 segment of the embedded
/// preview (Fujifilm RAF). Both fixtures were built to exercise one path each.
/// </summary>
public sealed class RawExifTests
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
    public void The_container_exif_sub_ifd_is_read()
    {
        var exif = RawExifReader.Read(Asset("preview-two-of-them.dng"));

        Assert.False(exif.IsEmpty);
        Assert.Equal("AirGlance Synthetic RAW CAM", exif.Camera);
        Assert.Equal("Test 50mm F1.8", exif.LensModel);
        Assert.Equal(0.004, exif.ExposureSeconds!.Value, 6);
        Assert.Equal(2.8, exif.FNumber!.Value, 6);
        Assert.Equal(200, exif.Iso);
        Assert.Equal(50, exif.FocalLengthMillimeters!.Value, 3);
        Assert.Equal(new DateTime(2026, 11, 30, 10, 0, 0), exif.TakenAt);
    }

    [Fact]
    public void The_preview_app1_is_used_when_the_container_has_none()
    {
        var exif = RawExifReader.Read(Asset("preview-in-subifd.nef"));

        Assert.Equal("AirGlance Synthetic RAF CAM", exif.Camera);
        Assert.Equal("Test 32-64mm", exif.LensModel);
        Assert.Equal(400, exif.Iso);
        Assert.Equal("2026:11:30 10:00:00", exif.TakenAtRaw);
    }

    [Fact]
    public void Metadata_carries_the_exif_for_the_information_panel()
    {
        var metadata = ImageDecoder.ReadMetadata(Asset("preview-two-of-them.dng"));

        Assert.Equal("AirGlance Synthetic RAW CAM", metadata.Exif.Camera);
        Assert.Equal(200, metadata.Exif.Iso);
    }

    [Fact]
    public void A_file_without_exif_reports_an_empty_block()
    {
        var exif = RawExifReader.Read(Asset("preview-missing.orf"));

        Assert.True(exif.IsEmpty);
        Assert.Null(exif.Camera);
    }
}
