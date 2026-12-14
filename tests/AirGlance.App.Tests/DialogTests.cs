using AirGlance.App.Services;
using AirGlance.App.ViewModels;
using AirGlance.App.Views;
using AirGlance.Core.Imaging;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Xunit;

namespace AirGlance.App.Tests;

public sealed class DialogTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "airglance-dialog-" + Guid.NewGuid().ToString("N"));
    private readonly AppServices _services;

    public DialogTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "settings"));
        Directory.CreateDirectory(Path.Combine(_root, "cache"));
        _services = new AppServices(Path.Combine(_root, "settings"), Path.Combine(_root, "cache"));
        _services.SetLanguage(LocalizationService.English);
    }

    public void Dispose()
    {
        _services.Dispose();
        CmykAssumption.UseBuiltIn();

        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch
        {
            // Best effort cleanup.
        }
    }

    [AvaloniaFact]
    public void Settings_window_loads_and_applies_changes()
    {
        var window = new SettingsWindow(_services);
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var viewModel = Assert.IsType<SettingsViewModel>(window.DataContext);
        viewModel.ThemeIndex = 0;
        Assert.Equal("White", _services.Settings.Theme);

        viewModel.ThemeIndex = 1;
        Assert.Equal("Warm", _services.Settings.Theme);

        viewModel.ThemeIndex = 2;
        viewModel.Checkerboard = false;

        Assert.Equal("Dark", _services.Settings.Theme);
        Assert.False(_services.Settings.Checkerboard);

        window.Close();
    }

    /// <summary>The new Color section is compiled into the window and resolves its labels.</summary>
    [AvaloniaFact]
    public void Settings_window_shows_the_assumed_cmyk_space()
    {
        var window = new SettingsWindow(_services);
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var texts = window.GetVisualDescendants()
            .OfType<TextBlock>()
            .Select(block => block.Text ?? string.Empty)
            .ToList();

        Assert.Contains(texts, text => text.Contains("Assumed CMYK space", StringComparison.Ordinal));
        Assert.Contains(texts, text => text.StartsWith("Current:", StringComparison.Ordinal) && text.Contains("CGATS001"));

        window.Close();
    }

    [AvaloniaFact]
    public void Shortcuts_and_message_windows_load()
    {
        var shortcuts = new ShortcutsWindow(_services.Localization);
        shortcuts.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.True(shortcuts.IsVisible);
        shortcuts.Close();

        var message = new MessageWindow("AirGlance 0.1.0", "Command line help");
        message.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.True(message.IsVisible);
        message.Close();
    }
}
