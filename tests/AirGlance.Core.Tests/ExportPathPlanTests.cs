using AirGlance.Core.Imaging;
using Xunit;

namespace AirGlance.Core.Tests;

/// <summary>
/// The export dialog used to write next to the original with no way to change it. These tests
/// cover the rules that decide where a copy goes, which the dialog now only renders.
/// </summary>
public sealed class ExportPathPlanTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "airglance-export-" + Guid.NewGuid().ToString("N"));

    public ExportPathPlanTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A locked temporary file is not a reason to fail the suite.
        }
    }

    [Fact]
    public void The_typed_name_keeps_the_format_extension()
    {
        var target = ExportPathPlan.Resolve(_root, "holiday.png", "source.CR3", ExportFormat.Jpeg);

        Assert.Equal("holiday.jpg", target.RequestedFileName);
        Assert.Equal("holiday.jpg", target.FileName);
        Assert.Equal(Path.Combine(_root, "holiday.jpg"), target.Path);
        Assert.False(target.Renamed);
        Assert.True(target.CanExport);
    }

    [Fact]
    public void An_empty_name_falls_back_to_the_source_name()
    {
        var target = ExportPathPlan.Resolve(_root, "   ", "DSCF0001.NEF", ExportFormat.Png);

        Assert.Equal("DSCF0001.png", target.FileName);
    }

    [Fact]
    public void A_typed_path_cannot_escape_the_chosen_folder()
    {
        // A separator is a directory separator on every platform, so a name typed with one must
        // not turn into a nested path or climb out of the target folder.
        var target = ExportPathPlan.Resolve(_root, "../../escape.jpg", "source.jpg", ExportFormat.Jpeg);

        Assert.Equal(_root, target.Folder);
        Assert.Equal(Path.Combine(_root, "escape.jpg"), target.Path);
        Assert.DoesNotContain(Path.DirectorySeparatorChar, target.FileName);
    }

    [Fact]
    public void Platform_specific_illegal_characters_become_dashes()
    {
        var invalid = Path.GetInvalidFileNameChars()
            .FirstOrDefault(character => character is not ('/' or '\\' or '\0'));
        if (invalid == default)
        {
            return; // Nothing usable on this platform; the separator case above still applies.
        }

        var target = ExportPathPlan.Resolve(_root, $"a{invalid}b.jpg", "source.jpg", ExportFormat.Jpeg);

        Assert.DoesNotContain(invalid, target.FileName);
        Assert.EndsWith(".jpg", target.FileName, StringComparison.Ordinal);
    }

    [Fact]
    public void An_existing_file_gets_the_suffix_and_is_reported_as_renamed()
    {
        var existing = Path.Combine(_root, "holiday.jpg");
        File.WriteAllBytes(existing, [1, 2, 3]);

        var target = ExportPathPlan.Resolve(_root, "holiday.jpg", "source.jpg", ExportFormat.Jpeg);

        Assert.True(target.Renamed);
        Assert.Equal("holiday-2.jpg", target.FileName);
        Assert.Equal(Path.Combine(_root, "holiday-2.jpg"), target.Path);
        Assert.True(target.CanExport);
        Assert.Single(Directory.GetFiles(_root));
    }

    [Fact]
    public void A_missing_folder_is_reported_and_cannot_export()
    {
        var missing = Path.Combine(_root, "gone");

        var target = ExportPathPlan.Resolve(missing, "holiday.jpg", "source.jpg", ExportFormat.Jpeg);

        Assert.Equal(FolderAvailability.Missing, target.Availability);
        Assert.False(target.CanExport);
        Assert.False(target.Renamed);
    }

    [Fact]
    public void A_writable_folder_probes_ready_and_leaves_nothing_behind()
    {
        var availability = ExportPathPlan.Probe(_root);

        Assert.Equal(FolderAvailability.Ready, availability);
        Assert.Empty(Directory.GetFiles(_root));
    }

    [Fact]
    public void A_file_where_a_folder_is_expected_is_missing_not_writable()
    {
        var file = Path.Combine(_root, "not-a-folder.jpg");
        File.WriteAllBytes(file, [1]);

        Assert.Equal(FolderAvailability.Missing, ExportPathPlan.Probe(file));
    }

    [Fact]
    public void An_unwritable_folder_cannot_export()
    {
        // Probed through the injectable hook so the test does not depend on the host's
        // permissions: a real read-only folder is exercised manually on Windows and macOS.
        var target = ExportPathPlan.Resolve(
            _root,
            "holiday.jpg",
            "source.jpg",
            ExportFormat.Jpeg,
            _ => FolderAvailability.NotWritable);

        Assert.Equal(FolderAvailability.NotWritable, target.Availability);
        Assert.False(target.CanExport);
    }
}
