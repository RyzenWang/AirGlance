using AirGlance.App.Styles;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace AirGlance.App.Views;

public partial class MainWindow
{
    private readonly DispatcherTimer _minimalHintTimer;

    private readonly List<Border> _minimalResizeHandles = [];

    private bool _minimalMode;

    private Border MinimalHint = null!;

    private Button MinimalButton = null!;

    private MenuItem? _minimalMenuItem;

    private TextBlock _minimalHintLabel = null!;

    private TextBlock _minimalHintPress = null!;

    private TextBlock _minimalHintOr = null!;

    private TextBlock _minimalHintExit = null!;

    internal bool IsMinimalMode => _minimalMode;

    private Border BuildMinimalHint()
    {
        var hint = new Border { IsVisible = false, Height = 34 };
        hint.Classes.Add("minimal-hint");
        hint.SetValue(Panel.ZIndexProperty, 54);

        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 7,
            VerticalAlignment = VerticalAlignment.Center
        };
        var dot = new Border { Width = 5, Height = 5, CornerRadius = new CornerRadius(3) };
        ThemeResources.SetDynamic(dot, Border.BackgroundProperty, "ChromeActiveInk");
        row.Children.Add(dot);

        var localization = _services.Localization;
        _minimalHintLabel = CreateMinimalHintText(localization.T("L.MinimalMode"));
        row.Children.Add(_minimalHintLabel);
        var separator = CreateMinimalHintText("·");
        separator.Opacity = 0.55;
        row.Children.Add(separator);
        _minimalHintPress = CreateMinimalHintText(localization.T("L.MinimalModeHintPress"));
        row.Children.Add(_minimalHintPress);
        row.Children.Add(CreateMinimalKeycap("M"));
        _minimalHintOr = CreateMinimalHintText(localization.T("L.MinimalModeHintOr"));
        row.Children.Add(_minimalHintOr);
        row.Children.Add(CreateMinimalKeycap("Esc"));
        _minimalHintExit = CreateMinimalHintText(localization.T("L.MinimalModeHintExit"));
        row.Children.Add(_minimalHintExit);

        hint.Child = row;
        AutomationProperties.SetName(hint, localization.T("L.MinimalModeHint"));
        AutomationProperties.SetLiveSetting(hint, AutomationLiveSetting.Polite);
        return hint;
    }

    private static TextBlock CreateMinimalHintText(string text)
    {
        var block = new TextBlock
        {
            Text = text,
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center
        };
        ThemeResources.SetDynamic(block, TextBlock.ForegroundProperty, "ChromeInk");
        return block;
    }

    private static Border CreateMinimalKeycap(string text)
    {
        var label = new TextBlock
        {
            Text = text,
            FontFamily = new FontFamily("JetBrains Mono, Cascadia Mono, Consolas, monospace"),
            FontSize = 10.5,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        ThemeResources.SetDynamic(label, TextBlock.ForegroundProperty, "ChromeInk");
        var keycap = new Border
        {
            MinWidth = 20,
            Height = 20,
            Padding = new Thickness(5, 0),
            CornerRadius = new CornerRadius(5),
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center,
            Child = label
        };
        ThemeResources.SetDynamic(keycap, Border.BackgroundProperty, "ChromeHover");
        ThemeResources.SetDynamic(keycap, Border.BorderBrushProperty, "ChromeBorder");
        return keycap;
    }

    private void ApplyMinimalHintLanguage()
    {
        var localization = _services.Localization;
        _minimalHintLabel.Text = localization.T("L.MinimalMode");
        _minimalHintPress.Text = localization.T("L.MinimalModeHintPress");
        _minimalHintOr.Text = localization.T("L.MinimalModeHintOr");
        _minimalHintExit.Text = localization.T("L.MinimalModeHintExit");
        AutomationProperties.SetName(MinimalHint, localization.T("L.MinimalModeHint"));
    }

    private void ShowMinimalHint()
    {
        _minimalHintTimer.Stop();
        MinimalHint.IsVisible = true;
        _minimalHintTimer.Start();
    }

    private void HideMinimalHint()
    {
        _minimalHintTimer.Stop();
        MinimalHint.IsVisible = false;
    }

    private List<Border> BuildMinimalResizeLayer()
    {
        var handles = new List<Border>();

        AddMinimalResizeHandle(handles, WindowEdge.West, StandardCursorType.LeftSide,
            HorizontalAlignment.Left, VerticalAlignment.Stretch, 8, double.NaN);
        AddMinimalResizeHandle(handles, WindowEdge.East, StandardCursorType.RightSide,
            HorizontalAlignment.Right, VerticalAlignment.Stretch, 8, double.NaN);
        AddMinimalResizeHandle(handles, WindowEdge.North, StandardCursorType.TopSide,
            HorizontalAlignment.Stretch, VerticalAlignment.Top, double.NaN, 8);
        AddMinimalResizeHandle(handles, WindowEdge.South, StandardCursorType.BottomSide,
            HorizontalAlignment.Stretch, VerticalAlignment.Bottom, double.NaN, 8);
        AddMinimalResizeHandle(handles, WindowEdge.NorthWest, StandardCursorType.TopLeftCorner,
            HorizontalAlignment.Left, VerticalAlignment.Top, 10, 10);
        AddMinimalResizeHandle(handles, WindowEdge.NorthEast, StandardCursorType.TopRightCorner,
            HorizontalAlignment.Right, VerticalAlignment.Top, 10, 10);
        AddMinimalResizeHandle(handles, WindowEdge.SouthWest, StandardCursorType.BottomLeftCorner,
            HorizontalAlignment.Left, VerticalAlignment.Bottom, 10, 10);
        AddMinimalResizeHandle(handles, WindowEdge.SouthEast, StandardCursorType.BottomRightCorner,
            HorizontalAlignment.Right, VerticalAlignment.Bottom, 10, 10);
        return handles;
    }

    private void AddMinimalResizeHandle(
        List<Border> handles,
        WindowEdge edge,
        StandardCursorType cursorType,
        HorizontalAlignment horizontal,
        VerticalAlignment vertical,
        double width,
        double height)
    {
        var handle = new Border
        {
            IsVisible = false,
            // Avalonia skips hit testing for a fully transparent border; 1/255
            // alpha is visually identical and keeps the resize strip interactive.
            Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)),
            Cursor = new Cursor(cursorType),
            HorizontalAlignment = horizontal,
            VerticalAlignment = vertical,
            Tag = edge
        };
        handle.SetValue(Panel.ZIndexProperty, 65);
        if (!double.IsNaN(width))
        {
            handle.Width = width;
        }

        if (!double.IsNaN(height))
        {
            handle.Height = height;
        }

        handle.PointerPressed += (_, args) =>
        {
            if (!_minimalMode || !args.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            {
                return;
            }

            BeginResizeDrag(edge, args);
            args.Handled = true;
        };
        handles.Add(handle);
    }

    private void UpdateMinimalResizeLayer()
    {
        var visible = _minimalMode && WindowState == WindowState.Normal;
        foreach (var handle in _minimalResizeHandles)
        {
            handle.IsVisible = visible;
        }
    }

    private bool CanEnterMinimalMode() =>
        !_dualMode &&
        !_cropMode &&
        !_viewModel.IsEditing &&
        !_isFullscreen &&
        !_viewModel.IsFullscreen;

    private bool EnterMinimalMode(bool showHint = true, bool persist = true)
    {
        if (_minimalMode || !CanEnterMinimalMode())
        {
            return false;
        }

        _minimalMode = true;
        _chromeVisible = false;
        _chromeTimer.Stop();
        ConfigureWindowChrome();

        _viewModel.StopSlideshow();
        if (_viewModel.AnalysisVisible)
        {
            _viewModel.CloseAnalysis();
            Viewer.IsPicking = false;
        }

        if (_viewModel.InfoVisible)
        {
            _viewModel.ToggleInfo();
        }

        if (_viewModel.FilmstripVisible)
        {
            _viewModel.ToggleFilmstrip();
        }

        if (persist)
        {
            _services.Settings.MinimalMode = true;
            _services.SaveSettings();
        }

        ApplyViewModelState();
        Viewer.Focus();
        if (showHint)
        {
            ShowMinimalHint();
        }

        return true;
    }

    private void ExitMinimalMode(bool persist = true, bool restoreFocus = true)
    {
        if (!_minimalMode)
        {
            return;
        }

        _minimalMode = false;
        _minimalHintTimer.Stop();
        MinimalHint.IsVisible = false;
        if (persist)
        {
            _services.Settings.MinimalMode = false;
            _services.SaveSettings();
        }

        ConfigureWindowChrome();
        _chromeVisible = true;
        _chromeTimer.Stop();
        ApplyViewModelState();
        _chromeTimer.Start();
        if (restoreFocus)
        {
            Viewer.Focus();
        }
    }

    private bool ToggleMinimalModeFromKeyboard()
    {
        if (_minimalMode)
        {
            ExitMinimalMode();
            return true;
        }

        return EnterMinimalMode();
    }

    private void OnMinimalClick(object? sender, RoutedEventArgs e)
    {
        if (_minimalMode)
        {
            ExitMinimalMode();
        }
        else
        {
            EnterMinimalMode();
        }
    }

    private void OnMinimalMenuClick(object? sender, RoutedEventArgs e)
    {
        if (_minimalMode)
        {
            ExitMinimalMode();
        }
        else
        {
            EnterMinimalMode();
        }
    }

    private void OnWindowSettingsChanged(object? sender, EventArgs e)
    {
        var desired = _services.Settings.MinimalMode;
        if (desired == _minimalMode)
        {
            return;
        }

        if (desired)
        {
            if (!EnterMinimalMode(showHint: false, persist: false))
            {
                // The setting dialog should disable the switch outside the
                // single-image windowed state; keep the persisted value honest.
                _services.Settings.MinimalMode = false;
                _services.SaveSettings();
            }
        }
        else
        {
            ExitMinimalMode(persist: false, restoreFocus: false);
        }
    }
}
