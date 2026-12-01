using AirGlance.Core.Imaging;
using Xunit;

namespace AirGlance.Core.Tests;

/// <summary>
/// The user's report was about a rotated or cropped export: it must land wherever the dialog
/// resolved, and the original must stay untouched. These tests walk that pipeline without the
/// UI, so a regression in the write step is caught even when the dialog is unchanged.
/// </summary>
public sealed class EditExportWriteTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "airglance-edit-" + Guid.NewGuid().ToString("N"));
    private readonly string _sourceFolder;

    public EditExportWriteTests()
    {
        _sourceFolder = Path.Combine(_root, "photos");
        Directory.CreateDirectory(_sourceFolder);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A decoder may still hold a handle; not a test failure.
        }
    }

    [Fact]
    public void A_rotated_export_writes_only_where_the_plan_says()
    {
        var source = Path.Combine(_sourceFolder, "sample.png");
        WriteSource(source);
        var exports = Path.Combine(_root, "exports");
        Directory.CreateDirectory(exports);

        var target = ExportPathPlan.Resolve(exports, "sample-edited.png", Path.GetFileName(source), ExportFormat.Png);
        Assert.True(target.CanExport);

        var full = ImageDecoder.DecodeFull(source);
        var rotated = ImageTransform.Apply(full, new EditTransform(0, false).RotateClockwise());
        var bytes = ImageExporter.EncodeEdited(rotated, CropRegion.Full, new EditExportOptions(
            ExportFormat.Png, 90, EditResizeMode.Original, 4096, KeepMetadata: false));
        ImageExporter.WriteNewFile(target.Path, bytes);

        Assert.True(File.Exists(target.Path));
        Assert.True(new FileInfo(target.Path).Length > 0);
        Assert.Equal(source, Assert.Single(Directory.GetFiles(_sourceFolder)));
        Assert.Single(Directory.GetFiles(exports));
    }

    [Fact]
    public void A_second_export_to_the_same_folder_gets_a_suffix()
    {
        var source = Path.Combine(_sourceFolder, "sample.png");
        WriteSource(source);
        var exports = Path.Combine(_root, "exports");
        Directory.CreateDirectory(exports);

        var first = ExportPathPlan.Resolve(exports, "sample-edited.png", "sample.png", ExportFormat.Png);
        File.WriteAllBytes(first.Path, [1, 2, 3]);
        var second = ExportPathPlan.Resolve(exports, "sample-edited.png", "sample.png", ExportFormat.Png);

        Assert.Equal("sample-edited-2.png", second.FileName);
        Assert.NotEqual(first.Path, second.Path);
    }

    [Fact]
    public void The_source_folder_is_not_used_when_another_folder_was_chosen()
    {
        var source = Path.Combine(_sourceFolder, "sample.png");
        WriteSource(source);
        var exports = Path.Combine(_root, "exports");
        Directory.CreateDirectory(exports);

        var target = ExportPathPlan.Resolve(exports, "sample-edited.png", "sample.png", ExportFormat.Png);

        Assert.Equal(exports, target.Folder);
        Assert.DoesNotContain(_sourceFolder, target.Path, StringComparison.OrdinalIgnoreCase);
    }

    private static void WriteSource(string path)
    {
        using var bitmap = new SkiaSharp.SKBitmap(40, 20);
        using (var canvas = new SkiaSharp.SKCanvas(bitmap))
        {
            canvas.Clear(new SkiaSharp.SKColor(200, 40, 40));
        }

        using var image = SkiaSharp.SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(path, data.ToArray());
    }
}
