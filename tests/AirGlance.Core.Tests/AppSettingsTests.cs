using AirGlance.Core.Files;
using AirGlance.Core.Imaging;
using AirGlance.Core.Storage;
using Xunit;

namespace AirGlance.Core.Tests;

public sealed class AppSettingsTests
{
    [Fact]
    public void Export_options_round_trip_through_the_settings()
    {
        var settings = new AppSettings();
        var options = new EditExportOptions(
            ExportFormat.WebP,
            77,
            EditResizeMode.FitWithin,
            2048,
            KeepMetadata: false);

        settings.RememberExportOptions(options);

        Assert.Equal(options, settings.ExportOptions());
    }

    [Fact]
    public void Normalize_repairs_invalid_export_values()
    {
        var settings = new AppSettings
        {
            ExportFormatName = "bmp",
            ExportQuality = 500,
            ExportResizeMode = "huge",
            ExportResizeValue = 0
        };

        settings.Normalize();

        Assert.Equal("jpeg", settings.ExportFormatName);
        Assert.Equal(100, settings.ExportQuality);
        Assert.Equal("original", settings.ExportResizeMode);
        Assert.Equal(1, settings.ExportResizeValue);
    }

    [Theory]
    [InlineData("capture", FolderSortField.CaptureDate)]
    [InlineData("capture-date-descending", FolderSortField.CaptureDate)]
    [InlineData("taken", FolderSortField.CaptureDate)]
    [InlineData("date", FolderSortField.DateModified)]
    public void Capture_date_sort_parses_to_the_capture_field(string value, FolderSortField expected)
    {
        var order = FolderSortOrder.Parse(value);

        Assert.Equal(expected, order.Field);
        Assert.Equal(value.EndsWith("-descending", StringComparison.Ordinal), order.Descending);
    }
}
