using AirGlance.Core.Imaging;
using Xunit;

namespace AirGlance.Core.Tests;

/// <summary>
/// The diagnostic report is what a user attaches when a camera's files do not open, so the
/// assertions are about the facts it must contain rather than its exact wording.
/// </summary>
public sealed class RawDiagnosticsTests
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
    public void The_report_names_the_directories_and_the_chosen_previews()
    {
        var report = RawDiagnostics.Report(Asset("preview-two-of-them.dng"));

        Assert.Contains("3 directories", report, StringComparison.Ordinal);
        Assert.Contains("photometric=32803", report, StringComparison.Ordinal);
        Assert.Contains("orientation=6", report, StringComparison.Ordinal);
        Assert.Contains("previews: 2", report, StringComparison.Ordinal);
        Assert.Contains("640x427", report, StringComparison.Ordinal);
        Assert.Contains("thumbnail=160x160", report, StringComparison.Ordinal);
        Assert.Contains("decode: ok", report, StringComparison.Ordinal);
    }

    [Fact]
    public void The_report_says_when_no_preview_decodes()
    {
        var decoded = RawDiagnostics.TryReport(Asset("preview-missing.orf"), out var report);

        Assert.False(decoded);
        Assert.Contains("previews: 0", report, StringComparison.Ordinal);
        Assert.Contains("NoCameraPreview", report, StringComparison.Ordinal);
    }

    [Fact]
    public void The_report_and_the_summary_state_the_raw_frame()
    {
        var report = RawDiagnostics.Report(Asset("preview-two-of-them.dng"));

        // The synthetic CFA is 32 x 24, smaller than the preview, so it is still reported
        // but would not be shown next to the preview size in the info panel.
        Assert.Contains("frame: 32 x 24", report, StringComparison.Ordinal);

        var summary = RawDiagnostics.Summary(Asset("preview-two-of-them.dng"));
        Assert.Contains("preview=640x427", summary, StringComparison.Ordinal);
        Assert.Contains("frame=32x24", summary, StringComparison.Ordinal);
        Assert.Contains("decoded 427x640", summary, StringComparison.Ordinal);
    }

    [Fact]
    public void The_summary_reports_a_file_without_a_preview_as_failed()
    {
        var summary = RawDiagnostics.Summary(Asset("preview-missing.orf"));

        Assert.Contains("failed: NoCameraPreview", summary, StringComparison.Ordinal);
    }

    [Fact]
    public void A_supported_and_a_broken_file_both_produce_a_report()
    {
        Assert.True(RawDiagnostics.TryReport(Asset("preview-in-subifd.nef"), out var nef));
        Assert.Contains("sub#0", nef, StringComparison.Ordinal);

        // A non-TIFF file is described rather than throwing, because the command must
        // always print something the user can paste into a report.
        var jpeg = RawDiagnostics.Report(Asset("orientation-1.jpg"));
        Assert.Contains("not a TIFF container", jpeg, StringComparison.Ordinal);
    }
}
