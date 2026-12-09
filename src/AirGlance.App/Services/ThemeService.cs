using Avalonia;
using Avalonia.Styling;

namespace AirGlance.App.Services;

/// <summary>
/// Owns the application theme. The neutral light, warm paper and dark themes are the only
/// choices; the theme is always explicit, never inherited from the OS. Switching never
/// restarts a window.
/// </summary>
public sealed class ThemeService
{
    /// <summary>
    /// Persisted value for the warm paper palette. The UI labels it "Warm / 暖色".
    /// </summary>
    public const string PaperMode = "Warm";

    /// <summary>
    /// Persisted value for the neutral light palette. The UI labels it "Light / 浅色".
    /// </summary>
    public const string LightMode = "White";

    public const string DarkMode = "Dark";

    /// <summary>
    /// The value older settings files use for the warm palette. It is migrated to
    /// <see cref="PaperMode"/> on load so existing installs keep the warm appearance.
    /// </summary>
    private const string LegacyPaperMode = "Light";

    /// <summary>The removed follow-system choice also resolves to Warm on migration.</summary>
    private const string LegacySystemMode = "System";

    /// <summary>
    /// The custom warm variant. It inherits the light variant so stock Fluent resources
    /// keep resolving, while <c>Colors.axaml</c> defines the paper palette for it.
    /// </summary>
    public static readonly ThemeVariant WarmVariant = new("Warm", ThemeVariant.Light);

    public ThemeService(string? initialMode = null)
    {
        Mode = Normalize(initialMode);
        ApplyToApplication();
    }

    public string Mode { get; private set; }

    public bool IsDark => string.Equals(Mode, DarkMode, StringComparison.Ordinal);

    public event EventHandler? Changed;

    public static string Normalize(string? mode) => mode switch
    {
        LightMode => LightMode,
        PaperMode => PaperMode,
        DarkMode => DarkMode,
        LegacyPaperMode => PaperMode,
        LegacySystemMode => PaperMode,
        _ => LightMode
    };

    /// <summary>Returns the next theme when the window-chip button is clicked.</summary>
    public static string NextMode(string mode) => Normalize(mode) switch
    {
        LightMode => DarkMode,
        DarkMode => PaperMode,
        _ => LightMode
    };

    public void Set(string mode)
    {
        Mode = Normalize(mode);
        ApplyToApplication();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void ApplyToApplication()
    {
        if (Application.Current is not { } application)
        {
            return;
        }

        application.RequestedThemeVariant = Mode switch
        {
            LightMode => ThemeVariant.Light,
            PaperMode => WarmVariant,
            _ => ThemeVariant.Dark
        };
    }
}
