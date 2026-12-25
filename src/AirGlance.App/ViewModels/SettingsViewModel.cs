using AirGlance.App.Services;
using AirGlance.Core.Files;
using AirGlance.Core.Imaging;
using AirGlance.Core.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AirGlance.App.ViewModels;

/// <summary>
/// Settings apply as soon as they are changed; there is no OK button to forget. Every
/// value is normalised by <see cref="AppSettings"/> before it is saved.
/// </summary>
public sealed partial class SettingsViewModel : ObservableObject
{
    private static readonly int[] SlideIntervals = [3, 5, 10];
    private readonly AppServices _services;
    private bool _initializing = true;

    public SettingsViewModel(AppServices services, bool minimalModeAvailable = true)
    {
        _services = services;
        IsMinimalModeAvailable = minimalModeAvailable;
        var settings = services.Settings;

        _themeIndex = settings.Theme switch
        {
            ThemeService.PaperMode => 1,
            ThemeService.DarkMode => 2,
            _ => 0
        };
        _languageIndex = settings.Language == LocalizationService.ChineseSimplified ? 1 : 0;
        var intervalIndex = Array.IndexOf(SlideIntervals, settings.SlideshowSeconds);
        _slideshowIndex = intervalIndex >= 0 ? intervalIndex : 1;
        var sortOrder = settings.SortOrder;
        _sortIndex = (int)sortOrder.Field * 2 + (sortOrder.Descending ? 1 : 0);
        _checkerboard = settings.Checkerboard;
        _rememberZoom = settings.RememberZoom;
        _lockZoom = settings.LockZoom;
        _minimalMode = settings.MinimalMode;
        _cacheSizeText = FormatCacheSize();

        // AppServices already fell back to the built-in space when the remembered profile
        // could not be loaded; say so instead of silently showing CGATS001.
        if (!string.IsNullOrWhiteSpace(settings.AssumedCmykProfile) && CmykAssumption.Current.IsBuiltIn)
        {
            _assumedCmykMessage = _services.Localization.T("L.AssumedCmykMissing");
        }

        _initializing = false;
    }

    public string VersionText => _services.Localization.Format("L.AboutVersion", AppServices.Version);

    public bool IsMinimalModeAvailable { get; }

    public string GitHubUrl => "https://github.com/RyzenWang/AirGlance";

    public string CacheDescription => _services.Localization.T("L.CacheDescription");

    [ObservableProperty]
    private int _themeIndex;

    [ObservableProperty]
    private int _languageIndex;

    [ObservableProperty]
    private int _slideshowIndex;

    [ObservableProperty]
    private int _sortIndex;

    [ObservableProperty]
    private bool _checkerboard;

    [ObservableProperty]
    private bool _rememberZoom;

    [ObservableProperty]
    private bool _lockZoom;

    [ObservableProperty]
    private bool _minimalMode;

    [ObservableProperty]
    private string _cacheSizeText = string.Empty;

    [ObservableProperty]
    private string? _cacheMessage;

    /// <summary>Outcome of the last attempt to pick or reset the assumed CMYK profile.</summary>
    [ObservableProperty]
    private string? _assumedCmykMessage;

    public string AssumedCmykStatus
    {
        get
        {
            var space = CmykAssumption.Current;
            return _services.Localization.Format(
                "L.AssumedCmykCurrentFormat",
                space.IsBuiltIn
                    ? _services.Localization.T("L.AssumedCmykBuiltIn")
                    : space.Description);
        }
    }

    public string AssumedCmykSource => CmykAssumption.Current.SourcePath ?? string.Empty;

    public bool HasCustomCmykProfile => !CmykAssumption.Current.IsBuiltIn;

    /// <summary>
    /// Called by the window once the file picker returned a profile. A file that is not a
    /// CMYK lut16Type profile leaves the current space and the saved setting untouched.
    /// </summary>
    public void SetAssumedCmykProfile(string path)
    {
        var failure = _services.SetAssumedCmykProfile(path);
        AssumedCmykMessage = failure switch
        {
            CmykAssumptionFailure.None =>
                _services.Localization.Format("L.AssumedCmykAppliedFormat", CmykAssumption.Current.Description),
            CmykAssumptionFailure.NotAnIccProfile => _services.Localization.T("L.AssumedCmykNotIcc"),
            CmykAssumptionFailure.NotCmyk => _services.Localization.T("L.AssumedCmykNotCmyk"),
            CmykAssumptionFailure.UnsupportedProfileForm => _services.Localization.T("L.AssumedCmykUnsupported"),
            _ => _services.Localization.T("L.AssumedCmykUnreadable")
        };

        if (failure == CmykAssumptionFailure.None)
        {
            RefreshAssumedCmykState();
        }
    }

    [RelayCommand]
    private void ResetAssumedCmykProfile()
    {
        _services.ResetAssumedCmykProfile();
        AssumedCmykMessage = _services.Localization.T("L.AssumedCmykResetDone");
        RefreshAssumedCmykState();
    }

    private void RefreshAssumedCmykState()
    {
        OnPropertyChanged(nameof(AssumedCmykStatus));
        OnPropertyChanged(nameof(AssumedCmykSource));
        OnPropertyChanged(nameof(HasCustomCmykProfile));
    }

    partial void OnThemeIndexChanged(int value)
    {
        if (_initializing)
        {
            return;
        }

        _services.SetTheme(value switch
        {
            1 => ThemeService.PaperMode,
            2 => ThemeService.DarkMode,
            _ => ThemeService.LightMode
        });
    }

    partial void OnLanguageIndexChanged(int value)
    {
        if (_initializing)
        {
            return;
        }

        _services.SetLanguage(value == 1 ? LocalizationService.ChineseSimplified : LocalizationService.English);
        OnPropertyChanged(nameof(VersionText));
        OnPropertyChanged(nameof(CacheDescription));
        OnPropertyChanged(nameof(AssumedCmykStatus));
        OnPropertyChanged(nameof(AssumedCmykMessage));
        AssumedCmykMessage = string.Empty;
    }

    partial void OnSlideshowIndexChanged(int value)
    {
        if (_initializing)
        {
            return;
        }

        _services.Settings.SlideshowSeconds = SlideIntervals[Math.Clamp(value, 0, SlideIntervals.Length - 1)];
        _services.SaveSettings();
    }

    partial void OnSortIndexChanged(int value)
    {
        if (_initializing)
        {
            return;
        }

        // The combo lists each field twice, ascending then descending, so the index maps
        // straight onto the order without a lookup table.
        var order = new FolderSortOrder((FolderSortField)(value / 2), value % 2 == 1);
        _services.Settings.Sort = order.ToSettingValue();
        _services.SaveSettings();
    }

    partial void OnCheckerboardChanged(bool value)
    {
        if (_initializing)
        {
            return;
        }

        _services.Settings.Checkerboard = value;
        _services.SaveSettings();
    }

    partial void OnLockZoomChanged(bool value)
    {
        if (_initializing)
        {
            return;
        }

        _services.Settings.LockZoom = value;
        _services.SaveSettings();
    }

    partial void OnMinimalModeChanged(bool value)
    {
        if (_initializing)
        {
            return;
        }

        _services.Settings.MinimalMode = value;
        _services.SaveSettings();
    }

    partial void OnRememberZoomChanged(bool value)
    {
        if (_initializing)
        {
            return;
        }

        _services.Settings.RememberZoom = value;
        _services.SaveSettings();
    }

    [RelayCommand]
    private void ClearCache()
    {
        _services.Thumbnails.Clear();
        CacheSizeText = FormatCacheSize();
        CacheMessage = _services.Localization.T("L.CacheCleared");
        OnPropertyChanged(nameof(CacheSizeText));
    }

    private string FormatCacheSize()
    {
        var megabytes = _services.Thumbnails.GetSizeBytes() / (1024.0 * 1024.0);
        return _services.Localization.Format(
            "L.CacheSizeFormat",
            megabytes.ToString("0.0", _services.Localization.Culture));
    }
}
