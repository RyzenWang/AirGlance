using AirGlance.App.Services;
using AirGlance.App.Views;
using AirGlance.Core.Imaging;
using Avalonia.Headless.XUnit;
using Xunit;

namespace AirGlance.App.Tests;

/// <summary>
/// The export dialog used to write next to the original with no way to change it. These tests
/// drive the new Save to row through a fake folder picker and check what the user is told
/// before pressing Export.
/// </summary>
public sealed class EditExportDialogTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "airglance-dialog-" + Guid.NewGuid().ToString("N"));
    private readonly string _sourceFolder;
    private readonly AppServices _services;

    public EditExportDialogTests()
    {
        _sourceFolder = Path.Combine(_root, "photos");
        Directory.CreateDirectory(_sourceFolder);
        _services = new AppServices(Path.Combine(_root, "settings"), Path.Combine(_root, "cache"));
    }

    public void Dispose()
    {
        _services.Dispose();
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // Not a test failure: a closing window can still hold a handle.
        }
    }

    [AvaloniaFact]
    public void The_default_target_is_the_source_folder()
    {
        var dialog = CreateDialog();
        try
        {
            Assert.Equal(_sourceFolder, dialog.CurrentFolder);
            Assert.Equal(
                _services.Localization.Format("L.EditExportWillSaveAsSame", "holiday-edited.jpg"),
                dialog.TargetNoteText);
            Assert.True(dialog.CanExport);
        }
        finally
        {
            dialog.Close();
        }
    }

    [AvaloniaFact]
    public async Task Choosing_another_folder_updates_the_note()
    {
        var other = Path.Combine(_root, "exports");
        Directory.CreateDirectory(other);
        var dialog = CreateDialog(pickResult: other);
        try
        {
            await dialog.ChangeFolderAsync();

            Assert.Equal(other, dialog.CurrentFolder);
            Assert.Equal(
                _services.Localization.Format("L.EditExportWillSaveAs", "holiday-edited.jpg"),
                dialog.TargetNoteText);
            Assert.True(dialog.CanExport);
            Assert.Equal(Path.Combine(other, "holiday-edited.jpg"), dialog.Target.Path);
        }
        finally
        {
            dialog.Close();
        }
    }

    [AvaloniaFact]
    public async Task A_missing_folder_disables_export()
    {
        var dialog = CreateDialog(pickResult: Path.Combine(_root, "gone"));
        try
        {
            await dialog.ChangeFolderAsync();

            Assert.False(dialog.CanExport);
            Assert.Equal(_services.Localization.T("L.EditExportFolderMissing"), dialog.TargetNoteText);
        }
        finally
        {
            dialog.Close();
        }
    }

    [AvaloniaFact]
    public void An_existing_file_is_named_with_the_suffix_before_exporting()
    {
        File.WriteAllBytes(Path.Combine(_sourceFolder, "holiday-edited.jpg"), [1, 2, 3]);
        var dialog = CreateDialog();
        try
        {
            Assert.True(dialog.CanExport);
            Assert.Equal(
                _services.Localization.Format("L.EditExportNameTaken", "holiday-edited-2.jpg"),
                dialog.TargetNoteText);
        }
        finally
        {
            dialog.Close();
        }
    }

    [AvaloniaFact]
    public async Task Cancelling_the_picker_keeps_the_current_folder()
    {
        var dialog = CreateDialog(pickResult: null);
        try
        {
            await dialog.ChangeFolderAsync();

            Assert.Equal(_sourceFolder, dialog.CurrentFolder);
        }
        finally
        {
            dialog.Close();
        }
    }

    [AvaloniaFact]
    public void A_long_path_is_shortened_from_the_middle()
    {
        var longPath = Path.Combine(
            Path.GetTempPath(),
            "someone",
            "Pictures",
            "2010",
            "A very long folder name",
            "2010-04-29");

        var compact = EditExportDialog.Compact(longPath);

        Assert.Contains("…", compact, StringComparison.Ordinal);
        Assert.EndsWith("2010-04-29", compact, StringComparison.Ordinal);
        Assert.Contains(Path.DirectorySeparatorChar, compact);
        Assert.True(compact.Length <= 42, $"compact length was {compact.Length}: {compact}");
        Assert.True(compact.Length < longPath.Length);
    }

    [AvaloniaFact]
    public void A_short_path_is_left_alone()
    {
        Assert.Equal(@"C:\photos", EditExportDialog.Compact(@"C:\photos"));
    }

    [AvaloniaFact]
    public void Batch_mode_explains_the_suffix_and_enables_export()
    {
        var dialog = CreateDialog(batchCount: 4);
        try
        {
            Assert.True(dialog.CanExport);
            Assert.Equal(
                _services.Localization.Format("L.BatchExportHint", 4),
                dialog.TargetNoteText);
        }
        finally
        {
            dialog.Close();
        }
    }

    private EditExportDialog CreateDialog(string? pickResult = "", int batchCount = 0)
    {
        var source = Path.Combine(_sourceFolder, "holiday.jpg");
        if (!File.Exists(source))
        {
            File.WriteAllBytes(source, [1, 2, 3]);
        }

        return new EditExportDialog(
            _services,
            source,
            preview: null,
            CropRegion.Full,
            4000,
            3000,
            new EditExportOptions(ExportFormat.Jpeg, 90, EditResizeMode.Original, 4096, KeepMetadata: true),
            (_, target) => Task.FromResult(target),
            sourceNote: null,
            folderPicker: new FakePicker(pickResult),
            batchCount: batchCount);
    }

    private sealed class FakePicker(string? result) : IFolderPicker
    {
        public Task<string?> PickAsync(string title) => Task.FromResult(result);
    }
}
