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
using Avalonia.Threading;

namespace AirGlance.App.Views;

/// <summary>
/// Small, modal confirmation for moving one image to the operating system's Trash.
/// It stays open while the move is in progress and turns into an inline error state
/// when the shell refuses; nothing on disk is changed by this dialog itself.
/// </summary>
internal sealed class TrashConfirmDialog : Window
{
    private readonly AppServices _services;
    private readonly string _path;
    private readonly string _trashName;
    private readonly Button _closeButton;
    private readonly Button _cancelButton;
    private readonly Button _confirmButton;
    private readonly Border _confirmFocusRing;
    private readonly IconPath _confirmIcon;
    private readonly IconPath _spinner;
    private readonly RotateTransform _spinnerRotation = new();
    private readonly TextBlock _confirmLabel;
    private readonly TextBlock _title;
    private readonly Border _errorPanel;
    private readonly TextBlock _errorTitle;
    private readonly TextBlock _errorDetail;
    private readonly DispatcherTimer _spinnerTimer;
    private bool _busy;
    private bool _terminalFailure;
    private bool _errorShown;
    private double _spinnerAngle;

    public TrashConfirmDialog(
        AppServices services,
        string path,
        ImageMetadata? metadata,
        IImageBrushSource? preview = null,
        string? paneLabel = null)
    {
        _services = services;
        _path = path;
        _trashName = services.Localization.TrashName;

        Title = services.Localization.Format("L.TrashConfirmTitle", _trashName);
        Width = 520;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        SystemDecorations = SystemDecorations.None;
        TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent };
        Background = Brushes.Transparent;
        Foreground = Res("Ink");

        var loc = services.Localization;
        var fileName = Path.GetFileName(path);
        if (string.IsNullOrWhiteSpace(fileName))
        {
            fileName = path;
        }

        var eyebrow = new TextBlock
        {
            Text = loc.T("L.TrashEyebrow"),
            FontSize = 10,
            FontWeight = FontWeight.Bold,
            LetterSpacing = 1.4,
            Foreground = Res("Coral")
        };
        _title = new TextBlock
        {
            Text = loc.Format("L.TrashConfirmTitle", _trashName),
            FontSize = 23,
            FontWeight = FontWeight.SemiBold,
            LetterSpacing = -0.4,
            Foreground = Res("Ink"),
            Margin = new Thickness(0, 6, 0, 0)
        };
        var heading = new StackPanel { Children = { eyebrow, _title } };
        _closeButton = BuildCloseButton();
        _closeButton.Click += (_, _) => Cancel();
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 12 };
        header.Children.Add(heading);
        Grid.SetColumn(_closeButton, 1);
        header.Children.Add(_closeButton);

        var fileCard = BuildFileCard(fileName, metadata, preview, paneLabel);

        var bodyCopy = new TextBlock
        {
            Text = paneLabel is null
                ? loc.Format("L.TrashConfirmBody", _trashName)
                : loc.Format("L.TrashConfirmBodyPane", paneLabel, fileName, _trashName),
            FontSize = 13,
            LineHeight = 19,
            Foreground = Res("InkSecondary"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(2, 16, 2, 0)
        };

        _errorTitle = new TextBlock
        {
            FontSize = 12.5,
            FontWeight = FontWeight.SemiBold,
            Foreground = Res("Danger"),
            LineHeight = 18
        };
        _errorDetail = new TextBlock
        {
            FontSize = 11.5,
            LineHeight = 17,
            Foreground = Res("InkSecondary"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 1, 0, 0)
        };
        AutomationProperties.SetLiveSetting(_errorTitle, AutomationLiveSetting.Assertive);
        var errorText = new StackPanel { Children = { _errorTitle, _errorDetail } };
        var errorGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 10 };
        errorGrid.Children.Add(new IconPath
        {
            Data = FindGeometry("IconWarning"),
            Width = 18,
            Height = 18,
            Stroke = Res("Danger"),
            StrokeThickness = 1.7,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 1, 0, 0)
        });
        Grid.SetColumn(errorText, 1);
        errorGrid.Children.Add(errorText);
        _errorPanel = new Border
        {
            IsVisible = false,
            Margin = new Thickness(0, 14, 0, 0),
            Padding = new Thickness(12, 10, 12, 10),
            CornerRadius = new CornerRadius(12),
            Background = Res("AccentSoft"),
            BorderBrush = WithAlpha(Res("Danger"), 0.24),
            BorderThickness = new Thickness(1),
            Child = errorGrid
        };

        _cancelButton = new Button
        {
            Content = loc.T("L.Cancel"),
            Classes = { "secondary" },
            MinWidth = 96
        };
        _cancelButton.Click += (_, _) => Cancel();

        _confirmIcon = new IconPath
        {
            Data = FindGeometry("IconTrash"),
            Width = 15,
            Height = 15,
            Stroke = Res("OnCoral"),
            StrokeThickness = 1.8,
            VerticalAlignment = VerticalAlignment.Center
        };
        _confirmLabel = new TextBlock
        {
            Text = loc.Format("L.TrashConfirm", _trashName),
            FontSize = 14,
            FontWeight = FontWeight.SemiBold,
            Foreground = Res("OnCoral"),
            VerticalAlignment = VerticalAlignment.Center
        };

        _spinner = new IconPath
        {
            Data = StreamGeometry.Parse("M 12 4 A 8 8 0 1 1 4 12"),
            Width = 14,
            Height = 14,
            Stroke = Res("OnCoral"),
            StrokeThickness = 2.1,
            IsVisible = false,
            RenderTransform = _spinnerRotation,
            RenderTransformOrigin = RelativePoint.Center
        };

        var confirmContent = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { _confirmIcon, _confirmLabel, _spinner }
        };
        _confirmButton = new Button
        {
            Content = confirmContent,
            Classes = { "destructive" },
            MinWidth = 148
        };
        AutomationProperties.SetName(_confirmButton, _confirmLabel.Text ?? string.Empty);
        _confirmButton.Click += OnConfirmClick;

        // The Fluent focus adorner is a black double rectangle that fights the
        // destructive red button. Draw the design's 2 px translucent FocusRing
        // outside the control instead, leaving the same 2 px offset as the draft.
        _confirmFocusRing = new Border
        {
            CornerRadius = new CornerRadius(14),
            BorderThickness = new Thickness(2),
            Margin = new Thickness(-4),
            BorderBrush = Res("FocusRing"),
            IsHitTestVisible = false,
            IsVisible = false
        };
        var confirmHost = new Grid
        {
            Children = { _confirmButton, _confirmFocusRing }
        };
        _confirmButton.GotFocus += (_, _) => _confirmFocusRing.IsVisible = !_busy;
        _confirmButton.LostFocus += (_, _) => _confirmFocusRing.IsVisible = false;

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            HorizontalAlignment = HorizontalAlignment.Right,
            Children = { _cancelButton, confirmHost }
        };
        var footer = new Border
        {
            Margin = new Thickness(0, 20, 0, 0),
            Padding = new Thickness(0, 16, 0, 0),
            BorderBrush = Res("Border"),
            BorderThickness = new Thickness(0, 1, 0, 0),
            Child = buttons
        };

        var content = new StackPanel
        {
            Children = { header, fileCard, bodyCopy, _errorPanel, footer }
        };
        var dialog = new Border
        {
            Width = 480,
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
        Content = new Grid
        {
            Margin = new Thickness(20),
            Children = { dialog }
        };

        _spinnerTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
        _spinnerTimer.Tick += (_, _) =>
        {
            _spinnerAngle = (_spinnerAngle + 28) % 360;
            _spinnerRotation.Angle = _spinnerAngle;
        };

        Opened += (_, _) =>
        {
            _confirmButton.Focus(NavigationMethod.Tab);
            _confirmFocusRing.IsVisible = _confirmButton.IsFocused;
        };
        Closed += (_, _) => _spinnerTimer.Stop();
        Closing += (_, args) =>
        {
            if (_busy)
            {
                args.Cancel = true;
            }
        };
        KeyDown += (_, args) =>
        {
            if (args.Key == Key.Escape)
            {
                args.Handled = true;
                Cancel();
            }
        };
    }

    internal bool IsBusy => _busy;

    internal bool ErrorShown => _errorPanel.IsVisible;

    internal bool IsTerminalFailure => _terminalFailure;

    internal Button ConfirmButton => _confirmButton;

    internal bool ConfirmFocusRingVisible => _confirmFocusRing.IsVisible;

    internal Button CancelButton => _cancelButton;

    internal Button CloseButton => _closeButton;

    internal string ConfirmText => _confirmLabel.Text ?? string.Empty;

    internal string ErrorTitleText => _errorTitle.Text ?? string.Empty;

    internal string ErrorDetailText => _errorDetail.Text ?? string.Empty;

    internal string TitleText => _title.Text ?? string.Empty;

    internal string FileMetaText { get; private set; } = string.Empty;

    internal static string FormatFileMeta(ImageMetadata? metadata, string path)
    {
        var parts = new List<string>(3);
        if (!string.IsNullOrWhiteSpace(metadata?.FormatName))
        {
            parts.Add(metadata!.FormatName);
        }
        else
        {
            var extension = Path.GetExtension(path).TrimStart('.');
            if (!string.IsNullOrWhiteSpace(extension))
            {
                parts.Add(extension.ToUpperInvariant());
            }
        }

        if (metadata is not null && metadata.DisplayWidth > 0 && metadata.DisplayHeight > 0)
        {
            parts.Add($"{metadata.DisplayWidth} × {metadata.DisplayHeight}");
        }

        if (!string.IsNullOrWhiteSpace(metadata?.ColorModeName))
        {
            parts.Add(metadata.ColorModeName!);
        }

        return string.Join(" · ", parts);
    }

    private Border BuildFileCard(
        string fileName,
        ImageMetadata? metadata,
        IImageBrushSource? preview,
        string? paneLabel)
    {
        var thumbnail = new Border
        {
            Width = 96,
            Height = 64,
            CornerRadius = new CornerRadius(8),
            ClipToBounds = true,
            Background = Res("SurfaceSunken"),
            BorderBrush = Res("Border"),
            BorderThickness = new Thickness(1)
        };
        if (preview is not null)
        {
            thumbnail.Background = new ImageBrush(preview) { Stretch = Stretch.UniformToFill };
        }
        else
        {
            thumbnail.Child = new IconPath
            {
                Data = FindGeometry("IconImage"),
                Width = 24,
                Height = 24,
                Stroke = Res("InkTertiary"),
                StrokeThickness = 1.5,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        var nameRow = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*"),
            ColumnSpacing = 8
        };
        if (!string.IsNullOrWhiteSpace(paneLabel))
        {
            var badge = new Border
            {
                Width = 24,
                Height = 24,
                CornerRadius = new CornerRadius(8),
                Background = Res(paneLabel == "B" ? "Teal" : "Coral"),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = paneLabel,
                    FontFamily = new FontFamily("JetBrains Mono, Cascadia Mono, Consolas"),
                    FontSize = 11,
                    FontWeight = FontWeight.Bold,
                    Foreground = Res("OnIdentity"),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            nameRow.Children.Add(badge);
        }

        var fileLabel = new TextBlock
        {
            Text = fileName,
            FontSize = 15,
            FontWeight = FontWeight.SemiBold,
            Foreground = Res("Ink"),
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(fileLabel, 1);
        nameRow.Children.Add(fileLabel);

        FileMetaText = FormatFileMeta(metadata, _path);
        var info = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                nameRow,
                new TextBlock
                {
                    Text = FileMetaText,
                    FontFamily = new FontFamily("JetBrains Mono, Cascadia Mono, Consolas"),
                    FontSize = 10.5,
                    Foreground = Res("InkSecondary"),
                    Margin = new Thickness(0, 4, 0, 0),
                    TextTrimming = TextTrimming.CharacterEllipsis
                },
                new TextBlock
                {
                    Text = FolderLabel(_path),
                    FontSize = 11.5,
                    Foreground = Res("InkTertiary"),
                    Margin = new Thickness(0, 2, 0, 0),
                    TextTrimming = TextTrimming.CharacterEllipsis
                }
            }
        };
        Grid.SetColumn(info, 1);

        var cardGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("96,*"),
            ColumnSpacing = 14
        };
        cardGrid.Children.Add(thumbnail);
        cardGrid.Children.Add(info);

        return new Border
        {
            Margin = new Thickness(0, 18, 0, 0),
            Padding = new Thickness(10),
            CornerRadius = new CornerRadius(12),
            Background = Res("SurfaceAlt"),
            BorderBrush = Res("Border"),
            BorderThickness = new Thickness(1),
            Child = cardGrid
        };
    }

    private Button BuildCloseButton()
    {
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
            Padding = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, -1, 0, 0)
        };
        AutomationProperties.SetName(close, _services.Localization.T("L.Close"));
        ToolTip.SetTip(close, _services.Localization.T("L.Close"));
        return close;
    }

    private async void OnConfirmClick(object? sender, Avalonia.Interactivity.RoutedEventArgs args)
    {
        if (_busy)
        {
            return;
        }

        if (_terminalFailure)
        {
            Close(false);
            return;
        }

        _busy = true;
        _errorPanel.IsVisible = false;
        _errorShown = false;
        UpdateButtonState();

        TrashResult result;
        try
        {
            result = await _services.Trash.MoveToTrashAsync(_path);
        }
        catch (Exception exception)
        {
            result = TrashResult.Failed(SystemTrashService.Classify(exception));
        }

        if (!IsVisible)
        {
            return;
        }

        _busy = false;
        if (result.Succeeded)
        {
            Close(true);
            return;
        }

        ShowFailure(result);
        _confirmButton.Focus(NavigationMethod.Tab);
        _confirmFocusRing.IsVisible = _confirmButton.IsFocused;
    }

    private void ShowFailure(TrashResult result)
    {
        _errorShown = true;
        _terminalFailure = !result.CanRetry;
        _errorPanel.IsVisible = true;
        _errorTitle.Text = _services.Localization.Format("L.TrashFailed", _trashName);
        _errorDetail.Text = result.Failure switch
        {
            TrashFailure.InUse => _services.Localization.T("L.TrashFailedInUse"),
            TrashFailure.AccessDenied => _services.Localization.T("L.TrashFailedAccess"),
            TrashFailure.NotFound => _services.Localization.T("L.TrashFailedNotFound"),
            TrashFailure.Unsupported => _services.Localization.Format("L.TrashFailedUnsupported", _trashName),
            _ => _services.Localization.T("L.TrashFailedUnknown")
        };
        _cancelButton.IsVisible = !_terminalFailure;
        UpdateButtonState();
    }

    private void UpdateButtonState()
    {
        var loc = _services.Localization;
        _closeButton.IsEnabled = !_busy;
        _cancelButton.IsEnabled = !_busy;
        _confirmButton.IsEnabled = !_busy;
        _closeButton.Opacity = _busy ? 0.42 : 1;
        _cancelButton.Opacity = _busy ? 0.42 : 1;
        _confirmButton.Opacity = _busy ? 0.42 : 1;
        _spinner.IsVisible = _busy;
        _confirmIcon.IsVisible = !_busy && !_errorShown;
        _confirmFocusRing.IsVisible = !_busy && _confirmButton.IsFocused;

        if (_busy)
        {
            _confirmLabel.Text = loc.Format("L.TrashMoving", _trashName);
            _spinnerTimer.Start();
        }
        else
        {
            _spinnerTimer.Stop();
            _confirmLabel.Text = _errorShown
                ? _terminalFailure ? loc.T("L.Close") : loc.T("L.TrashRetry")
                : loc.Format("L.TrashConfirm", _trashName);
        }

        AutomationProperties.SetName(_confirmButton, _confirmLabel.Text ?? string.Empty);
    }

    private void Cancel()
    {
        if (_busy)
        {
            return;
        }

        Close(false);
    }

    private static string FolderLabel(string path)
    {
        var folder = Path.GetDirectoryName(path);
        if (string.IsNullOrEmpty(folder))
        {
            return path;
        }

        var name = Path.GetFileName(folder);
        return string.IsNullOrEmpty(name) ? folder : name;
    }

    private static IBrush WithAlpha(IBrush brush, double alpha) =>
        brush is ISolidColorBrush solid
            ? new SolidColorBrush(Color.FromArgb(
                (byte)Math.Round(alpha * 255),
                solid.Color.R,
                solid.Color.G,
                solid.Color.B))
            : brush;

    private static IBrush Res(string key) =>
        ThemeResources.Brush(key, Colors.Transparent);

    private static Geometry FindGeometry(string key) =>
        Application.Current?.FindResource(key) as Geometry
        ?? StreamGeometry.Parse("M 0 0");
}
