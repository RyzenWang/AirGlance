using AirGlance.Core.Imaging;
using Xunit;

namespace AirGlance.Core.Tests;

/// <summary>
/// The info panel shows the raw frame next to the preview size only when the difference
/// explains something: a 6080 x 4044 frame for a 6048 x 4032 preview is noise, a 9600 x 6376
/// frame for a 1616 x 1080 preview is the reason the view looks soft.
/// </summary>
public sealed class RawFrameTests
{
    private static string Asset(string name) =>
        Path.Combine(FindAssetsDirectory(), name);

    [Fact]
    public void The_synthetic_cfa_frame_is_detected()
    {
        var (width, height) = RawPreviewScanner.FindRawFrame(Asset("preview-two-of-them.dng"));

        Assert.Equal(32, width);
        Assert.Equal(24, height);
    }

    [Fact]
    public void A_file_that_is_not_a_container_reports_zero()
    {
        var (width, height) = RawPreviewScanner.FindRawFrame(Asset("orientation-1.jpg"));

        Assert.Equal(0, width);
        Assert.Equal(0, height);
    }

    [Theory]
    [InlineData(1616, 1080, 9600, 6376, true)]
    [InlineData(6048, 4032, 6080, 4044, false)]
    [InlineData(4000, 3000, 4064, 3000, false)]
    [InlineData(1600, 1200, 3720, 2800, true)]
    [InlineData(1616, 1080, 0, 0, false)]
    public void The_frame_is_shown_only_when_it_explains_the_softness(
        int previewWidth,
        int previewHeight,
        int frameWidth,
        int frameHeight,
        bool expected)
    {
        var metadata = new ImageMetadata
        {
            FilePath = "x.dng",
            FileName = "x.dng",
            FileSizeBytes = 1,
            LastWriteTime = default,
            RawWidth = previewWidth,
            RawHeight = previewHeight,
            DisplayWidth = previewWidth,
            DisplayHeight = previewHeight,
            FormatName = "DNG (camera preview)",
            RawFrameWidth = frameWidth,
            RawFrameHeight = frameHeight
        };

        Assert.Equal(expected, metadata.HasLargerRawFrame);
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
