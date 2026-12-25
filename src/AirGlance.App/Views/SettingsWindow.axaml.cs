using AirGlance.App.Services;
using AirGlance.App.ViewModels;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

namespace AirGlance.App.Views;

public partial class SettingsWindow : Window
{
    private readonly AppServices _services;

    public SettingsWindow(AppServices services, bool minimalModeAvailable = true)
    {
        _services = services;
        InitializeComponent();
        DataContext = new SettingsViewModel(services, minimalModeAvailable);
        DialogChrome.Apply(this, HeaderGrid, HeaderCloseButton);
    }

    private void OnDoneClick(object? sender, RoutedEventArgs e) => Close();

    private async void OnPickCmykProfileClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not SettingsViewModel viewModel)
        {
            return;
        }

        var files = await StorageProvider.OpenFilePickerAsync(
            new FilePickerOpenOptions
            {
                Title = _services.Localization.T("L.AssumedCmykPickTitle"),
                AllowMultiple = false,
                FileTypeFilter =
                [
                    new FilePickerFileType("ICC profile")
                    {
                        Patterns = ["*.icc", "*.icm", "*.ICC", "*.ICM"]
                    }
                ]
            });

        var path = files.FirstOrDefault()?.TryGetLocalPath();
        if (!string.IsNullOrWhiteSpace(path))
        {
            viewModel.SetAssumedCmykProfile(path);
        }
    }

    private void OnGitHubClick(object? sender, RoutedEventArgs e) =>
        AppServices.OpenExternalUrl("https://github.com/RyzenWang/AirGlance");

    private void OnThirdPartyClick(object? sender, RoutedEventArgs e) =>
        AppServices.OpenExternalUrl("https://github.com/RyzenWang/AirGlance/blob/main/THIRD-PARTY-NOTICES.md");
}
