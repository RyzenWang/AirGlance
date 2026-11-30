using AirGlance.Core.Imaging;
using Xunit;

namespace AirGlance.Core.Tests;

/// <summary>
/// A Canon CR3 is ISO-BMFF, not TIFF: its metadata lives in CMT1 (IFD0) and CMT2 (Exif IFD)
/// boxes whose payloads are self-contained little-endian TIFF blobs, and the preview sits in
/// a PRVW box. The fixture has both, so the box walk, the merged EXIF and the orientation
/// are all covered without a real camera file.
/// </summary>
public sealed class RawCr3Tests
{
    private static string Asset(string name) =>
        Path.Combine(FindAssetsDirectory(), name);

    [Fact]
    public void The_preview_is_found_in_a_prvw_box()
    {
        var previews = RawPreviewScanner.FindPreviews(Asset("preview-in-box.cr3"));

        var preview = Assert.Single(previews);
        Assert.Equal(200, preview.Width);
        Assert.Equal(150, preview.Height);
    }

    [Fact]
    public void Metadata_comes_from_the_cmt_boxes()
    {
        var exif = RawExifReader.Read(Asset("preview-in-box.cr3"));

        Assert.Equal("Canon EOS Synthetic", exif.Camera);
        Assert.Equal("Test 85mm F1.4", exif.LensModel);
        Assert.Equal(0.008, exif.ExposureSeconds!.Value, 6);
        Assert.Equal(4.0, exif.FNumber!.Value, 6);
        Assert.Equal(200, exif.Iso);
        Assert.Equal(85, exif.FocalLengthMillimeters!.Value, 3);
        Assert.Equal(new DateTime(2026, 11, 30, 10, 0, 0), exif.TakenAt);
    }

    [Fact]
    public void Orientation_comes_from_cmt1_rather_than_an_ifd()
    {
        Assert.Equal(ImageOrientation.RightTop, RawPreviewScanner.ReadOrientation(Asset("preview-in-box.cr3")));
    }

    [Fact]
    public void The_decoded_preview_is_rotated_once()
    {
        var bitmap = ImageDecoder.DecodeFull(Asset("preview-in-box.cr3"));

        // 200 x 150 stored, orientation 6, so 150 x 200 displayed.
        Assert.Equal(150, bitmap.SourceWidth);
        Assert.Equal(200, bitmap.SourceHeight);
        Assert.Equal(150, bitmap.Width);
        Assert.Equal(200, bitmap.Height);

        var metadata = ImageDecoder.ReadMetadata(Asset("preview-in-box.cr3"));
        Assert.Equal(ImageOrientation.RightTop, metadata.Orientation);
        Assert.Equal(150, metadata.DisplayWidth);
        Assert.Equal(200, metadata.DisplayHeight);
        Assert.Equal("Canon EOS Synthetic", metadata.Exif.Camera);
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
