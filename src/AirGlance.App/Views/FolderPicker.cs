using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace AirGlance.App.Views;

/// <summary>
/// The one thing the export dialog needs from the platform. It exists as an interface so a
/// headless test can answer without a real folder panel.
/// </summary>
internal interface IFolderPicker
{
    /// <summary>The chosen folder, or null when the user cancelled.</summary>
    Task<string?> PickAsync(string title);
}

/// <summary>Opens the platform's own folder panel through the window's storage provider.</summary>
internal sealed class StorageFolderPicker(TopLevel owner) : IFolderPicker
{
    public async Task<string?> PickAsync(string title)
    {
        var folders = await owner.StorageProvider.OpenFolderPickerAsync(
            new FolderPickerOpenOptions
            {
                Title = title,
                AllowMultiple = false
            });

        return folders.FirstOrDefault()?.TryGetLocalPath();
    }
}
