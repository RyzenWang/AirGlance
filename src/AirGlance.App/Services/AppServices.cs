using System.Diagnostics;
using AirGlance.Core.Imaging;
using AirGlance.Core.Storage;

namespace AirGlance.App.Services;

/// <summary>
/// Process-wide services: one settings file, one language, one theme and one thumbnail
/// cache. Windows own their own view models.
/// </summary>
public sealed class AppServices : IDisposable
{
    private bool _disposed;

    public AppServices(
        string? settingsDirectory = null,
        string? cacheDirectory = null,
        ITrashService? trash = null)
    {
        SettingsStore = new SettingsService(settingsDirectory);
        Settings = SettingsStore.Load();
        Thumbnails = new ThumbnailCache(cacheDirectory);
        Trash = trash ?? new SystemTrashService();

        Localization = new LocalizationService();
        Localization.Apply(Settings.Language);

        Theme = new ThemeService(Settings.Theme);
        ApplyAssumedCmykProfile();

        // Old thumbnails are removed in the background; startup never waits for it.
        _ = Task.Run(() => Thumbnails.Cleanup(TimeSpan.FromDays(30)));
    }

    public SettingsService SettingsStore { get; }

    public AppSettings Settings { get; }

    public LocalizationService Localization { get; }

    public ThemeService Theme { get; }

    public ThumbnailCache Thumbnails { get; }

    public ITrashService Trash { get; }

    /// <summary>
    /// Process-wide preview cache. The main window and the dual canvas share it, so
    /// switching between them or revisiting a pane does not decode the same file again.
    /// </summary>
    public ImageLoadService Images { get; } = new();

    /// <summary>Benchmark runs must not leave settings behind for the next run.</summary>
    public bool SaveSettingsOnDispose { get; set; } = true;

    public event EventHandler? SettingsChanged;

    public void SaveSettings()
    {
        SettingsStore.Save(Settings);
        SettingsChanged?.Invoke(this, EventArgs.Empty);
    }

    public void SetLanguage(string language)
    {
        Settings.Language = language;
        Localization.Apply(language);
        SaveSettings();
    }

    public void SetTheme(string mode)
    {
        Settings.Theme = ThemeService.Normalize(mode);
        Theme.Set(Settings.Theme);
        SaveSettings();
    }

    /// <summary>
    /// Makes <paramref name="path"/> the assumed press space for CMYK images without a
    /// profile. On failure nothing changes: the settings file and the active space keep
    /// their previous values, and the caller shows the reason.
    /// </summary>
    public CmykAssumptionFailure SetAssumedCmykProfile(string path)
    {
        var failure = CmykAssumption.TryUseFile(path, out var applied);
        if (failure != CmykAssumptionFailure.None || applied is null)
        {
            return failure == CmykAssumptionFailure.None ? CmykAssumptionFailure.Unreadable : failure;
        }

        Settings.AssumedCmykProfile = applied.SourcePath ?? string.Empty;
        SaveSettings();
        return CmykAssumptionFailure.None;
    }

    public void ResetAssumedCmykProfile()
    {
        Settings.AssumedCmykProfile = string.Empty;
        CmykAssumption.UseBuiltIn();
        SaveSettings();
    }

    /// <summary>
    /// Activates the profile remembered in the settings file, or the built-in CGATS001
    /// space when there is none or the file can no longer be used.
    /// </summary>
    private void ApplyAssumedCmykProfile()
    {
        if (string.IsNullOrWhiteSpace(Settings.AssumedCmykProfile) ||
            CmykAssumption.TryUseFile(Settings.AssumedCmykProfile, out _) != CmykAssumptionFailure.None)
        {
            CmykAssumption.UseBuiltIn();
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (SaveSettingsOnDispose)
        {
            SaveSettings();
        }

        Localization.Dispose();
    }

    public static string Version
    {
        get
        {
            var assembly = typeof(AppServices).Assembly;
            var informational = assembly
                .GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
                .OfType<System.Reflection.AssemblyInformationalVersionAttribute>()
                .FirstOrDefault()?.InformationalVersion;

            if (!string.IsNullOrWhiteSpace(informational))
            {
                var metadata = informational.IndexOf('+');
                return metadata > 0 ? informational[..metadata] : informational;
            }

            return assembly.GetName().Version?.ToString(3) ?? "0.1.0";
        }
    }

    public static void OpenExternalUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch
        {
            // Opening a browser is best effort; the app itself never uses the network.
        }
    }
}
