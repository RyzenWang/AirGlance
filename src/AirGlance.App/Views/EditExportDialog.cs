using AirGlance.App.Controls;
using AirGlance.App.Services;
using AirGlance.App.Styles;
using AirGlance.Core.Imaging;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

namespace AirGlance.App.Views;

/// <summary>
/// Full-window export modal. It intentionally uses the same paper panel and
/// segmented controls as the edit drawer instead of the platform title bar.
/// </summary>
internal sealed class EditExportDialog : Window
{
    private readonly AppServices _services;
    private readonly string _sourcePath;
    private readonly Func<EditExportOptions, string, Task<string>> _export;
    private readonly ComboBox _resize;
    private readonly TextBox _resizeValue;
    private readonly TextBox _fileName;
    private readonly CheckBox _metadata;
    private readonly CoralSlider _quality;
    private readonly TextBlock _qualityValue;
    private readonly TextBlock _hint;
    private readonly TextBlock _status;
    private readonly Button _exportButton;
    private readonly Button[] _formatButtons;
    private readonly TextBox _folderBox;
    private readonly Button _changeFolder;
    private readonly TextBlock _targetNote;
    private readonly IFolderPicker _folderPicker;
    private readonly string _sourceFolder;
    private string _folder;
    private FolderAvailability _folderAvailability;
    private ExportTarget _target;
    private int _formatIndex;
    private bool _busy;
    private readonly int _batchCount;

    private static readonly ExportFormat[] Formats = [ExportFormat.Jpeg, ExportFormat.Png, ExportFormat.WebP];

    public EditExportDialog(
        AppServices services,
        string sourcePath,
        IImageBrushSource? preview,
        CropRegion crop,
        int cropWidth,
        int cropHeight,
        EditExportOptions defaults,
        Func<EditExportOptions, string, Task<string>> export,
        string? sourceNote = null,
        IFolderPicker? folderPicker = null,
        int batchCount = 0)
    {
        _services = services;
        _sourcePath = sourcePath;
        _export = export;
        _batchCount = batchCount < 2 ? 1 : batchCount;
        _sourceFolder = Path.GetDirectoryName(Path.GetFullPath(sourcePath)) ?? Environment.CurrentDirectory;
        _folder = _sourceFolder;
        _folderAvailability = ExportPathPlan.Probe(_folder);
        _folderPicker = folderPicker ?? new StorageFolderPicker(this);

        SystemDecorations = SystemDecorations.None;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent };
        Background = Brushes.Transparent;
        Width = 790;
        Height = 596;
        Focusable = true;
        Foreground = Res("Ink");

        var coral = Res("Coral");
        var accentHover = Res("AccentHover");
        var accentPressed = Res("AccentPressed");
        Resources["SystemAccentColor"] = ColorOf(coral, Color.Parse("#FF6B4E"));
        Resources["SystemAccentColorLight1"] = ColorOf(accentHover, Color.Parse("#FF8168"));
        Resources["SystemAccentColorDark1"] = ColorOf(accentPressed, Color.Parse("#E85A40"));
        Resources["SliderTrackValueFill"] = coral;
        Resources["SliderTrackValueFillPointerOver"] = accentHover;
        Resources["SliderThumbBackground"] = coral;
        Resources["SliderThumbBackgroundPointerOver"] = accentHover;
        Resources["CheckBoxCheckBackgroundFillChecked"] = coral;
        Resources["CheckBoxCheckBackgroundStrokeChecked"] = coral;
        Resources["CheckBoxCheckGlyphForegroundChecked"] = Res("OnCoral");

        var loc = services.Localization;
        var title = new TextBlock
        {
            Text = loc.T("L.EditExportReady"),
            FontSize = 23,
            FontWeight = FontWeight.SemiBold,
            LetterSpacing = -0.4,
            Foreground = Res("Ink")
        };
        var subtitle = new TextBlock
        {
            Text = loc.T("L.EditExportSub"),
            FontSize = 11.5,
            Foreground = Res("InkSecondary"),
            Margin = new Thickness(0, 4, 0, 0)
        };
        var close = new Button
        {
            Content = new IconPath
            {
                Data = FindGeometry("IconClose"),
                Width = 15,
                Height = 15,
                Stroke = Res("InkSecondary"),
                StrokeThickness = 1.7
            },
            Classes = { "icon" },
            Width = 30,
            Height = 30,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center
        };
        close.Click += (_, _) => Close();

        var headerText = new StackPanel
        {
            Children =
            {
                new TextBlock
                {
                    Text = loc.T("L.EditExportTitle").ToUpperInvariant(),
                    FontSize = 10,
                    FontWeight = FontWeight.Bold,
                    LetterSpacing = 1.4,
                    Foreground = Res("Coral")
                },
                title,
                subtitle,
                new TextBlock
                {
                    Text = sourceNote ?? string.Empty,
                    IsVisible = !string.IsNullOrWhiteSpace(sourceNote),
                    FontSize = 11.5,
                    TextWrapping = TextWrapping.Wrap,
                    MaxWidth = 520,
                    Foreground = Res("Coral"),
                    Margin = new Thickness(0, 6, 0, 0)
                }
            }
        };
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        header.Children.Add(headerText);
        Grid.SetColumn(close, 1);
        header.Children.Add(close);

        var body = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("270,*"),
            ColumnSpacing = 25,
            Margin = new Thickness(0, 23, 0, 0),
            VerticalAlignment = VerticalAlignment.Top
        };
        body.Children.Add(BuildPreview(preview, crop, cropWidth, cropHeight, loc));

        var settings = new StackPanel
        {
            Spacing = 13,
            VerticalAlignment = VerticalAlignment.Top
        };
        _formatButtons = new Button[3];
        var segmentGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,*,*"),
            ColumnSpacing = 3
        };
        var segmented = new Border
        {
            Height = 30,
            Padding = new Thickness(3),
            CornerRadius = new CornerRadius(9),
            Background = Res("SurfaceSunken"),
            BorderBrush = Res("Border"),
            BorderThickness = new Thickness(1),
            ClipToBounds = true,
            Child = segmentGrid
        };
        for (var index = 0; index < Formats.Length; index++)
        {
            var formatIndex = index;
            var button = new Button
            {
                Content = Centered(Formats[index].DisplayName(), 11, FontWeight.SemiBold),
                Classes = { "export-segment" },
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch
            };
            button.Click += (_, _) => SelectFormat(formatIndex);
            Grid.SetColumn(button, index);
            _formatButtons[index] = button;
            segmentGrid.Children.Add(button);
        }

        _quality = new CoralSlider
        {
            Value = defaults.NormalizedQuality,
            Margin = new Thickness(0, 2, 0, 0)
        };
        _qualityValue = new TextBlock
        {
            Text = defaults.NormalizedQuality.ToString(),
            FontSize = 11,
            Foreground = Res("Ink")
        };
        var qualityHeader = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        qualityHeader.Children.Add(Label(loc.T("L.EditQuality")));
        Grid.SetColumn(_qualityValue, 1);
        qualityHeader.Children.Add(_qualityValue);

        _resize = new ComboBox
        {
            ItemsSource = new[]
            {
                loc.T("L.EditOriginalPixels"),
                loc.T("L.EditLongEdge"),
                loc.T("L.EditFitWithin")
            },
            SelectedIndex = defaults.ResizeMode switch
            {
                EditResizeMode.LongEdge => 1,
                EditResizeMode.FitWithin => 2,
                _ => 0
            },
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Classes = { "export-input" }
        };
        _resizeValue = new TextBox
        {
            Text = Math.Max(64, defaults.ResizeValue).ToString(),
            Width = 92,
            IsEnabled = _resize.SelectedIndex != 0,
            Opacity = _resize.SelectedIndex == 0 ? 0.45 : 1,
            HorizontalAlignment = HorizontalAlignment.Right,
            Classes = { "export-input" }
        };
        var resizeRow = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            ColumnSpacing = 8
        };
        resizeRow.Children.Add(_resize);
        Grid.SetColumn(_resizeValue, 1);
        resizeRow.Children.Add(_resizeValue);

        _fileName = new TextBox
        {
            Text = _batchCount > 1
                ? loc.Format("L.BatchExportCount", _batchCount)
                : Path.GetFileNameWithoutExtension(sourcePath) + "-edited.jpg",
            IsEnabled = _batchCount <= 1,
            Classes = { "export-input" }
        };
        _folderBox = new TextBox
        {
            Text = Compact(_folder),
            IsReadOnly = true,
            Classes = { "export-input" }
        };
        ToolTip.SetTip(_folderBox, _folder);
        _folderBox.PointerReleased += (_, _) => _ = ChangeFolderAsync();
        _changeFolder = new Button
        {
            Content = Centered(loc.T("L.EditExportChangeFolder"), 11, FontWeight.SemiBold),
            Width = 92,
            Height = 30,
            Padding = new Thickness(10, 0),
            Classes = { "secondary" },
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
        _changeFolder.Click += (_, _) => _ = ChangeFolderAsync();
        var folderRow = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            ColumnSpacing = 8
        };
        folderRow.Children.Add(_folderBox);
        Grid.SetColumn(_changeFolder, 1);
        folderRow.Children.Add(_changeFolder);
        _targetNote = new TextBlock
        {
            Text = string.Empty,
            FontSize = 10.5,
            TextWrapping = TextWrapping.Wrap,
            Foreground = Res("InkMuted"),
            Margin = new Thickness(0, 5, 0, 0)
        };
        AutomationProperties.SetName(_folderBox, loc.T("L.EditExportFolder"));
        AutomationProperties.SetName(_changeFolder, loc.T("L.EditExportChangeFolder"));
        AutomationProperties.SetLiveSetting(_targetNote, AutomationLiveSetting.Polite);
        _metadata = new CheckBox
        {
            Content = loc.T("L.EditKeepMetadata"),
            IsChecked = defaults.KeepMetadata,
            Classes = { "export-check" }
        };
        _hint = new TextBlock
        {
            FontSize = 10.5,
            Foreground = Res("InkMuted"),
            VerticalAlignment = VerticalAlignment.Center
        };
        _status = new TextBlock
        {
            FontSize = 10.5,
            Foreground = Res("InkSecondary"),
            VerticalAlignment = VerticalAlignment.Center
        };

        settings.Children.Add(new StackPanel { Children = { Label(loc.T("L.EditFormat")), segmented } });
        settings.Children.Add(new StackPanel { Children = { qualityHeader, _quality } });
        settings.Children.Add(new StackPanel
        {
            Children = { Label(loc.T("L.EditResize")), resizeRow }
        });
        settings.Children.Add(new StackPanel
        {
            Children = { Label(loc.T("L.EditFileName")), _fileName }
        });
        settings.Children.Add(new StackPanel
        {
            Children =
            {
                Label(loc.T("L.EditExportFolder")),
                folderRow,
                _targetNote
            }
        });
        settings.Children.Add(_metadata);
        body.Children.Add(settings);
        Grid.SetColumn(settings, 1);

        var cancelLabel = Centered(loc.T("L.EditCancel"), 12, FontWeight.Normal);
        cancelLabel.Width = 118;
        var cancel = new Button
        {
            Content = cancelLabel,
            Classes = { "edit-action" },
            Width = 118,
            HorizontalContentAlignment = HorizontalAlignment.Stretch
        };
        cancel.Click += (_, _) => Close();
        var exportLabel = Centered(loc.T("L.EditExportCopy"), 12, FontWeight.SemiBold);
        exportLabel.Width = 134;
        _exportButton = new Button
        {
            Content = exportLabel,
            Classes = { "edit-primary" },
            Width = 134,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            IsDefault = true
        };
        _exportButton.Click += OnExportClick;

        var footer = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            Margin = new Thickness(0, 18, 0, 0)
        };
        var hintPanel = new StackPanel
        {
            Spacing = 2,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { _status, _hint }
        };
        footer.Children.Add(hintPanel);
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children = { cancel, _exportButton }
        };
        Grid.SetColumn(buttons, 1);
        footer.Children.Add(buttons);

        var content = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,*,Auto")
        };
        content.Children.Add(header);
        Grid.SetRow(body, 1);
        content.Children.Add(body);
        Grid.SetRow(footer, 2);
        content.Children.Add(footer);

        var modal = new Border
        {
            Width = 790,
            Height = 596,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Padding = new Thickness(26, 24, 26, 20),
            Background = Res("SurfaceRaised"),
            BorderBrush = Res("BorderEmphasis"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(20),
            BoxShadow = new BoxShadows(new BoxShadow
            {
                Blur = 70,
                OffsetY = 24,
                Color = Color.FromArgb(150, 0, 0, 0)
            }),
            Child = content
        };

        Content = new Grid { Children = { modal } };

        _quality.ValueChanged += (_, _) =>
        {
            _qualityValue.Text = ((int)Math.Round(_quality.Value)).ToString();
            SyncHint();
        };
        _resize.SelectionChanged += (_, _) =>
        {
            var original = _resize.SelectedIndex == 0;
            _resizeValue.IsEnabled = !original;
            _resizeValue.Opacity = original ? 0.45 : 1;
            SyncHint();
        };
        _resizeValue.TextChanged += (_, _) => SyncHint();
        _fileName.TextChanged += (_, _) =>
        {
            SyncHint();
            SyncTarget();
        };
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                Close();
                e.Handled = true;
            }
        };

        var defaultFormatIndex = Array.IndexOf(Formats, defaults.Format);
        SelectFormat(defaultFormatIndex >= 0 ? defaultFormatIndex : 0);
        SyncTarget();
    }

    public string? ExportedPath { get; private set; }

    /// <summary>
    /// The options of the last export attempt, so the caller can remember the choices the
    /// next dialog should open with.
    /// </summary>
    public EditExportOptions LastOptions { get; private set; } =
        new(ExportFormat.Jpeg, 90, EditResizeMode.Original, 4096, KeepMetadata: true);

    /// <summary>The note under the folder field, exposed so a headless test can read it.</summary>
    internal string TargetNoteText => _targetNote.Text ?? string.Empty;

    /// <summary>Whether the Export button is enabled right now.</summary>
    internal bool CanExport => _exportButton.IsEnabled;

    /// <summary>The folder the dialog would write to.</summary>
    internal string CurrentFolder => _folder;

    /// <summary>The target the Export button would write, suffix included.</summary>
    internal ExportTarget Target => _target;

    /// <summary>Runs the same path the Change button uses, so a test can fake the picker.</summary>
    internal async Task ChangeFolderAsync()
    {
        if (_busy)
        {
            return;
        }

        string? chosen;
        try
        {
            chosen = await _folderPicker.PickAsync(_services.Localization.T("L.EditExportChangeFolder"));
        }
        catch (Exception error) when (error is InvalidOperationException or NotSupportedException)
        {
            // A platform without a storage provider keeps the current folder; the note line
            // still says where the file will go.
            return;
        }

        if (string.IsNullOrWhiteSpace(chosen))
        {
            _changeFolder.Focus();
            return;
        }

        SetFolder(chosen);
        _changeFolder.Focus();
    }

    /// <summary>Points the dialog at another folder and re-checks it.</summary>
    internal void SetFolder(string folder)
    {
        _folder = folder;
        _folderAvailability = ExportPathPlan.Probe(folder);
        _folderBox.Text = Compact(folder);
        ToolTip.SetTip(_folderBox, folder);
        SyncTarget();
    }

    /// <summary>Recomputes the resolved target and the note under the folder field.</summary>
    internal void SyncTarget()
    {
        var format = Formats[_formatIndex];
        _target = ExportPathPlan.Resolve(
            _folder,
            _fileName.Text,
            Path.GetFileName(_sourcePath),
            format,
            _ => _folderAvailability);

        var loc = _services.Localization;
        switch (_target.Availability)
        {
            case FolderAvailability.Missing:
                _targetNote.Text = loc.T("L.EditExportFolderMissing");
                _targetNote.Foreground = Res("Danger");
                _exportButton.IsEnabled = false;
                return;
            case FolderAvailability.NotWritable:
                _targetNote.Text = loc.T("L.EditExportFolderReadOnly");
                _targetNote.Foreground = Res("Danger");
                _exportButton.IsEnabled = false;
                return;
        }

        _targetNote.Foreground = _target.Renamed ? Res("Caution") : Res("InkMuted");
        if (_batchCount > 1)
        {
            _targetNote.Foreground = Res("InkMuted");
            _targetNote.Text = loc.Format("L.BatchExportHint", _batchCount);
            _exportButton.IsEnabled = true;
            return;
        }

        if (_target.Renamed)
        {
            _targetNote.Text = loc.Format("L.EditExportNameTaken", _target.FileName);
        }
        else
        {
            var sameFolder = string.Equals(
                Path.GetFullPath(_folder).TrimEnd(Path.DirectorySeparatorChar),
                Path.GetFullPath(_sourceFolder).TrimEnd(Path.DirectorySeparatorChar),
                StringComparison.OrdinalIgnoreCase);
            _targetNote.Text = sameFolder
                ? loc.Format("L.EditExportWillSaveAsSame", _target.FileName)
                : loc.Format("L.EditExportWillSaveAs", _target.FileName);
        }

        _exportButton.IsEnabled = !_busy;
    }

    /// <summary>
    /// Shortens a long path from the middle so the last two segments stay visible; the full
    /// path is always available as the tooltip.
    /// </summary>
    internal static string Compact(string folder)
    {
        const int limit = 42;
        if (folder.Length <= limit)
        {
            return folder;
        }

        var separator = Path.DirectorySeparatorChar;
        var parts = folder.Split(separator, Path.AltDirectorySeparatorChar);
        if (parts.Length <= 2)
        {
            return folder;
        }

        // Grow the tail from the last segment outwards, so the folder the file lands in stays
        // visible instead of being clipped by the field. The full path is the tooltip.
        var root = parts[0] + separator;
        var tail = parts[^1];
        for (var index = parts.Length - 2; index >= 1; index--)
        {
            var candidate = parts[index] + separator + tail;
            if (root.Length + 2 + candidate.Length > limit)
            {
                break;
            }

            tail = candidate;
        }

        return root + "…" + separator + tail;
    }

    private Control BuildPreview(
        IImageBrushSource? preview,
        CropRegion crop,
        int cropWidth,
        int cropHeight,
        LocalizationService loc)
    {
        var image = new Border
        {
            Height = 250,
            CornerRadius = new CornerRadius(7),
            ClipToBounds = true,
            Background = Res("SurfaceSunken")
        };
        if (preview is not null)
        {
            image.Background = new ImageBrush(preview)
            {
                Stretch = Stretch.Uniform,
                SourceRect = new RelativeRect(
                    crop.X,
                    crop.Y,
                    crop.Width,
                    crop.Height,
                    RelativeUnit.Relative)
            };
        }

        var caption = new TextBlock
        {
            Text = $"{cropWidth} × {cropHeight} · cropped preview",
            FontSize = 10,
            Foreground = Res("InkMuted"),
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 8, 0, 0)
        };
        var frame = new Border
        {
            Background = Res("SurfaceAlt"),
            CornerRadius = new CornerRadius(12),
            VerticalAlignment = VerticalAlignment.Top,
            Padding = new Thickness(9),
            Child = new StackPanel { Children = { image, caption } }
        };
        return frame;
    }

    private void SelectFormat(int index)
    {
        _formatIndex = Math.Clamp(index, 0, 2);
        for (var i = 0; i < _formatButtons.Length; i++)
        {
            _formatButtons[i].Classes.Set("active", i == _formatIndex);
        }

        var extension = Formats[_formatIndex].Extension();
        if (_batchCount <= 1)
        {
            _fileName.Text = Path.GetFileNameWithoutExtension(_fileName.Text) + extension;
        }

        SyncTarget();
        var isPng = Formats[_formatIndex] == ExportFormat.Png;
        _quality.IsEnabled = !isPng;
        _quality.Opacity = isPng ? 0.4 : 1;
        SyncHint();
    }

    private void SyncHint()
    {
        var format = Formats[_formatIndex];
        var mode = _resize.SelectedIndex switch
        {
            1 => _services.Localization.T("L.EditLongEdge"),
            2 => _services.Localization.T("L.EditFitWithin"),
            _ => _services.Localization.T("L.EditOriginalPixels")
        };
        _hint.Text = format == ExportFormat.Png
            ? $"{format.DisplayName()} · {mode}"
            : $"{format.DisplayName()} · quality {(int)Math.Round(_quality.Value)} · {mode}";
        _status.Text = string.Empty;
    }

    private async void OnExportClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (_busy)
        {
            return;
        }

        var format = Formats[_formatIndex];
        var name = Path.GetFileNameWithoutExtension((_fileName.Text ?? string.Empty).Trim());
        if (string.IsNullOrWhiteSpace(name))
        {
            name = Path.GetFileNameWithoutExtension(_sourcePath) + "-edited";
        }

        // Re-check the folder: it can be deleted or disconnected while the dialog is open.
        _folderAvailability = ExportPathPlan.Probe(_folder);
        SyncTarget();
        if (!_target.CanExport)
        {
            return;
        }

        var target = _batchCount > 1 ? _folder : _target.Path;
        var resizeValue = int.TryParse(_resizeValue.Text, out var parsed)
            ? Math.Clamp(parsed, 64, 200_000)
            : 4096;
        var options = new EditExportOptions(
            format,
            (int)Math.Round(_quality.Value),
            _resize.SelectedIndex == 1
                ? EditResizeMode.LongEdge
                : _resize.SelectedIndex == 2
                    ? EditResizeMode.FitWithin
                    : EditResizeMode.Original,
            resizeValue,
            _metadata.IsChecked == true);

        _busy = true;
        _exportButton.IsEnabled = false;
        _status.Text = _services.Localization.T("L.EditExporting");
        LastOptions = options;
        try
        {
            ExportedPath = await _export(options, target);
            Close(ExportedPath);
        }
        catch (OperationCanceledException)
        {
            _status.Text = string.Empty;
        }
        catch
        {
            _status.Text = _services.Localization.T("L.EditExportFailed");
        }
        finally
        {
            _busy = false;
            _exportButton.IsEnabled = true;
        }
    }

    private TextBlock Label(string text) => new()
    {
        Text = text,
        FontSize = 10,
        FontWeight = FontWeight.SemiBold,
        LetterSpacing = 0.8,
        Foreground = Res("InkMuted"),
        Margin = new Thickness(0, 0, 0, 5)
    };

    private static TextBlock Centered(string text, double size, FontWeight weight) => new()
    {
        Text = text,
        FontSize = size,
        FontWeight = weight,
        TextAlignment = TextAlignment.Center,
        HorizontalAlignment = HorizontalAlignment.Stretch,
        VerticalAlignment = VerticalAlignment.Center
    };

    private static IBrush Res(string key) =>
        ThemeResources.Brush(key, Colors.Transparent);

    private static Color ColorOf(IBrush brush, Color fallback) =>
        brush is ISolidColorBrush solid ? solid.Color : fallback;

    private static Geometry FindGeometry(string key) =>
        Application.Current?.FindResource(key) as Geometry
        ?? StreamGeometry.Parse("M 0 0");
}
