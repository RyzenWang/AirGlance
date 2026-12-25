using AirGlance.Core.Files;
using AirGlance.Core.Imaging;

namespace AirGlance.Core.Storage;

/// <summary>
/// Everything AirGlance remembers between runs. The defaults are the values a first
/// launch should have; <see cref="Normalize"/> repairs a hand-edited or older file.
/// </summary>
public sealed class AppSettings
{
    /// <summary>How many folders the recent list keeps.</summary>
    public const int RecentFolderLimit = 10;

    public string Language { get; set; } = AppPaths.DefaultLanguage;

    /// <summary>
    /// <c>White</c> (neutral light, UI label Light), <c>Warm</c> (paper, UI label Warm)
    /// or <c>Dark</c>. The legacy <c>Light</c> value is migrated to <c>Warm</c>; the removed
    /// <c>System</c> value also resolves to <c>Warm</c>, so older installs keep the warm
    /// appearance.
    /// </summary>
    public string Theme { get; set; } = "White";

    /// <summary>
    /// <c>name</c>, <c>date</c>, <c>size</c> or <c>type</c>, each optionally suffixed with
    /// <c>-descending</c>.
    /// </summary>
    public string Sort { get; set; } = "name";

    /// <summary>Folders opened recently, newest first. Not a library: paths only.</summary>
    public List<string> RecentFolders { get; set; } = [];

    /// <summary>Slideshow interval in seconds: 3, 5 or 10.</summary>
    public int SlideshowSeconds { get; set; } = 5;

    public bool RememberZoom { get; set; } = true;

    /// <summary>
    /// Keep the zoom the user chose when stepping to another image, instead of fitting
    /// every image to the window.
    /// </summary>
    public bool LockZoom { get; set; }

    /// <summary>
    /// Keep the single-image window in its distraction-free presentation, hiding
    /// the top info chips, window controls, dock, navigation arrows and frame.
    /// </summary>
    public bool MinimalMode { get; set; }

    /// <summary><c>fit</c>, <c>fit-width</c>, <c>fit-height</c>, <c>actual</c> or <c>manual</c>.</summary>
    public string ZoomMode { get; set; } = "fit";

    /// <summary>The format the export dialog starts on: <c>jpeg</c>, <c>png</c> or <c>webp</c>.</summary>
    public string ExportFormatName { get; set; } = "jpeg";

    public int ExportQuality { get; set; } = 90;

    /// <summary><c>original</c>, <c>long-edge</c> or <c>fit-within</c>.</summary>
    public string ExportResizeMode { get; set; } = "original";

    public int ExportResizeValue { get; set; } = 4096;

    public bool ExportKeepMetadata { get; set; } = true;

    public double ZoomFactor { get; set; } = 1.0;

    public bool Checkerboard { get; set; } = true;

    /// <summary>
    /// ICC profile file used as the assumed press space for a CMYK image that carries no
    /// profile of its own. Empty — the default — means the built-in CGATS001 space. The
    /// path is not validated here: a file that has gone missing falls back to the built-in
    /// space at startup, and the settings window says so.
    /// </summary>
    public string AssumedCmykProfile { get; set; } = string.Empty;

    public double WindowWidth { get; set; } = 1240;

    public double WindowHeight { get; set; } = 860;

    public bool WindowMaximized { get; set; }

    public bool SortDescending => FolderSortOrder.Parse(Sort).Descending;

    public FolderSortOrder SortOrder => FolderSortOrder.Parse(Sort);

    /// <summary>The defaults the export dialog opens with, remembered from the last export.</summary>
    public EditExportOptions ExportOptions()
    {
        var format = ExportFormatName switch
        {
            "png" => ExportFormat.Png,
            "webp" => ExportFormat.WebP,
            _ => ExportFormat.Jpeg
        };
        var resize = ExportResizeMode switch
        {
            "long-edge" => EditResizeMode.LongEdge,
            "fit-within" => EditResizeMode.FitWithin,
            _ => EditResizeMode.Original
        };

        return new EditExportOptions(
            format,
            Math.Clamp(ExportQuality, 40, 100),
            resize,
            Math.Clamp(ExportResizeValue, 1, 1_000_000),
            ExportKeepMetadata);
    }

    public void RememberExportOptions(EditExportOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        ExportFormatName = options.Format switch
        {
            ExportFormat.Png => "png",
            ExportFormat.WebP => "webp",
            _ => "jpeg"
        };
        ExportQuality = options.NormalizedQuality;
        ExportResizeMode = options.ResizeMode switch
        {
            EditResizeMode.LongEdge => "long-edge",
            EditResizeMode.FitWithin => "fit-within",
            _ => "original"
        };
        ExportResizeValue = Math.Clamp(options.ResizeValue, 1, 1_000_000);
        ExportKeepMetadata = options.KeepMetadata;
    }

    /// <summary>
    /// Records a folder at the top of the recent list, keeping one entry per path and the
    /// list bounded. Returns true when the list changed, so callers can skip a save.
    /// </summary>
    public bool RememberFolder(string? folder)
    {
        if (string.IsNullOrWhiteSpace(folder))
        {
            return false;
        }

        var path = folder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (path.Length == 0)
        {
            path = folder;
        }

        if (RecentFolders.Count > 0 &&
            string.Equals(RecentFolders[0], path, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        RecentFolders.RemoveAll(
            entry => string.Equals(entry, path, StringComparison.OrdinalIgnoreCase));
        RecentFolders.Insert(0, path);
        if (RecentFolders.Count > RecentFolderLimit)
        {
            RecentFolders.RemoveRange(
                RecentFolderLimit,
                RecentFolders.Count - RecentFolderLimit);
        }

        return true;
    }

    public AppSettings Normalize()
    {
        Language = string.Equals(Language, "zh-CN", StringComparison.OrdinalIgnoreCase) ||
                   (Language?.StartsWith("zh", StringComparison.OrdinalIgnoreCase) ?? false)
            ? "zh-CN"
            : "en";

        Theme = Theme switch
        {
            "Warm" => "Warm",
            "White" => "White",
            "Dark" => "Dark",
            "Light" => "Warm",
            "System" => "Warm",
            _ => "White"
        };

        Sort = FolderSortOrder.Parse(Sort).ToSettingValue();

        var recent = new List<string>(RecentFolderLimit);
        foreach (var folder in RecentFolders ?? [])
        {
            if (string.IsNullOrWhiteSpace(folder))
            {
                continue;
            }

            if (recent.Any(entry => string.Equals(entry, folder, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            recent.Add(folder);
            if (recent.Count == RecentFolderLimit)
            {
                break;
            }
        }

        RecentFolders = recent;
        AssumedCmykProfile = (AssumedCmykProfile ?? string.Empty).Trim();

        if (SlideshowSeconds is not (3 or 5 or 10))
        {
            SlideshowSeconds = 5;
        }

        ZoomMode = ZoomMode switch
        {
            "fit-width" => "fit-width",
            "fit-height" => "fit-height",
            "actual" => "actual",
            "manual" => "manual",
            _ => "fit"
        };

        if (double.IsNaN(ZoomFactor) || double.IsInfinity(ZoomFactor))
        {
            ZoomFactor = 1.0;
        }

        ExportFormatName = ExportFormatName switch
        {
            "png" => "png",
            "webp" => "webp",
            _ => "jpeg"
        };

        ExportQuality = Math.Clamp(ExportQuality, 40, 100);

        ExportResizeMode = ExportResizeMode switch
        {
            "long-edge" => "long-edge",
            "fit-within" => "fit-within",
            _ => "original"
        };

        ExportResizeValue = Math.Clamp(ExportResizeValue, 1, 1_000_000);

        ZoomFactor = Math.Clamp(ZoomFactor, 0.01, 32.0);

        if (double.IsNaN(WindowWidth) || WindowWidth < 480)
        {
            WindowWidth = 1240;
        }

        if (double.IsNaN(WindowHeight) || WindowHeight < 360)
        {
            WindowHeight = 860;
        }

        WindowWidth = Math.Clamp(WindowWidth, 480, 10000);
        WindowHeight = Math.Clamp(WindowHeight, 360, 10000);

        return this;
    }
}
