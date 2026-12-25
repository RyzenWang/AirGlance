using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using AirGlance.App.Controls;
using AirGlance.App.Services;
using AirGlance.App.ViewModels;
using AirGlance.Core.Files;
using AirGlance.Core.Imaging;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

namespace AirGlance.App.Views;

public partial class MainWindow
{
    private async void OnOpened(object? sender, EventArgs e)
    {
        StartupTrace.Mark("window-opened");
        _benchmark?.MarkWindowShown();
        ShowChrome();
        if (_benchmarkTimeout is not null)
        {
            _benchmarkTimeout.Start();
        }

        if (_services.Settings.WindowMaximized &&
            _benchmark?.Mode != BenchmarkMode.Startup)
        {
            WindowState = WindowState.Maximized;
        }
        try
        {
            if (_options.ShowHelp || _options.ShowVersion)
            {
                await ShowCommandLineMessageAsync();
                return;
            }

            var startupTarget = _options.TargetPath;
            if (startupTarget is null && _benchmark is null)
            {
                // Reopen the last folder unless a path was given. A deleted folder falls
                // through to the next recent one, and an empty list leaves the canvas empty.
                startupTarget = _services.Settings.RecentFolders.FirstOrDefault(Directory.Exists);
            }

            await _viewModel.InitializeAsync(startupTarget);
            StartupTrace.Mark("image-initialized");
            if (_minimalMode)
            {
                ShowMinimalHint();
            }

            Dispatcher.UIThread.Post(EnsurePanels, DispatcherPriority.Background);

            if (_benchmark?.Mode == BenchmarkMode.Startup)
            {
                if (!_viewModel.HasImage)
                {
                    _benchmark.Fail(_viewModel.OverlayMessage.Length > 0
                        ? _viewModel.OverlayMessage
                        : "no image");
                }
                else if (_options.TargetPath is null)
                {
                    _benchmark.Fail("no image path");
                }
            }
        }
        catch (Exception exception)
        {
            _benchmark?.Fail(exception.Message);
        }
    }

    private void OnTiledImagePresented(object? sender, TiledImagePresentedEventArgs e) =>
        Viewer.SetTiles(e.Tiles);

    private void OnTiledImageCleared(object? sender, EventArgs e) =>
        Viewer.SetTiles(null);

    private void OnImagePresented(object? sender, ImagePresentedEventArgs e)
    {
        StartupTrace.Mark("image-presented");

        // Captured before the new image is handed over, because presenting a navigation
        // target refits the view; the lock puts the user's zoom back afterwards.
        var lockedMode = Viewer.ZoomMode;
        var lockedFactor = Viewer.ZoomPercent / 100.0;
        if (e.Animation is { } animation)
        {
            Viewer.SetAnimation(animation, e.ResetView);
        }
        else if (e.Bitmap is not null)
        {
            Viewer.SetImage(
                e.Bitmap,
                e.SourceWidth,
                e.SourceHeight,
                e.ImageScale,
                e.ResetView,
                e.Animate);
        }
        else
        {
            Viewer.ClearImage();
            return;
        }

        if (!_initialZoomApplied)
        {
            _initialZoomApplied = true;
            Viewer.ApplySavedZoom(_viewModel.InitialZoomMode, _viewModel.InitialZoomFactor);
        }
        else if (e.IsNavigation && _viewModel.LockZoom)
        {
            Viewer.SetZoomMode(lockedMode, lockedFactor);
        }
        else if (e.IsNavigation && !_viewModel.RememberZoom)
        {
            Viewer.SetZoomMode(ViewerZoomMode.FitWindow);
        }

        _viewModel.OnZoomChanged(Viewer.ZoomPercent);
        ShowChrome();
    }

    private void OnViewerZoomChanged(object? sender, ZoomChangedEventArgs e)
    {
        _viewModel.OnZoomChanged(e.Percent);
        CropControl.InvalidateVisual();
    }

    private void OnViewerViewportChanged(object? sender, ViewportChangedEventArgs e)
    {
        _viewModel.SetViewport(e.PixelWidth, e.PixelHeight);
        CropControl.InvalidateVisual();
    }

    private void OnFirstFramePresented(object? sender, EventArgs e)
    {
        _benchmarkTimeout?.Stop();

        // The window is the product; the filmstrip and information panel arrive one
        // frame later, after the pixels are already on screen.
        Dispatcher.UIThread.Post(EnsurePanels, DispatcherPriority.Background);
        Dispatcher.UIThread.Post(SetWindowIcon, DispatcherPriority.Background);

        if (_benchmark is not null)
        {
            _benchmark.MarkFirstFrame(
                _viewModel.LastDecodeMilliseconds,
                _viewModel.Metadata?.Megapixels ?? 0);
        }
    }

    private void EnsurePanels()
    {
        if (_panelsCreated)
        {
            return;
        }

        _panelsCreated = true;
        _filmstripView = new FilmstripView();
        FilmstripHost.Child = _filmstripView;
        _filmstripView.ScrollTo(_viewModel.CurrentIndex);

        _infoPanel = new InfoPanelView();
        InfoContentHost.Content = _infoPanel;
    }

    private void EnsureAnalysisPanel()
    {
        if (AnalysisContentHost.Content is not null)
        {
            return;
        }

        _analysisPanel = new AnalysisPanelView(_viewModel.Analysis);
        AnalysisContentHost.Content = _analysisPanel;
        _viewModel.Analysis.SamplesChanged += OnAnalysisSamplesChanged;
        _viewModel.Analysis.CloseRequested += OnAnalysisCloseRequested;
    }

    private void OnAnalysisCloseRequested(object? sender, EventArgs e)
    {
        _viewModel.CloseAnalysis();
        Viewer.IsPicking = false;
        ApplyViewModelState();
        ShowChrome();
    }

    private void OnAnalysisSamplesChanged(object? sender, EventArgs e)
    {
        var pins = _viewModel.Analysis.Pins;
        Viewer.Samples = pins.Count == 0
            ? null
            : pins.Select(pin => new ViewerSample(
                pin.X,
                pin.Y,
                pin.Brush is ISolidColorBrush solid ? solid.Color : Colors.White,
                int.TryParse(pin.IndexText, out var index) ? index : 0)).ToArray();
    }

    private void OnViewerPickHover(object? sender, ViewerPickEventArgs e)
    {
        if (!_viewModel.Analysis.IsEyedropperActive ||
            !Viewer.TryGetImagePixel(e.Position, out var x, out var y) ||
            !_viewModel.TryGetDisplayedPixel(x, y, out var color, out var alpha))
        {
            return;
        }

        _viewModel.Analysis.HoverSample(x, y, color, alpha);
    }

    private void OnViewerPickRequested(object? sender, ViewerPickEventArgs e)
    {
        if (!_viewModel.Analysis.IsEyedropperActive ||
            !Viewer.TryGetImagePixel(e.Position, out var x, out var y) ||
            !_viewModel.TryGetDisplayedPixel(x, y, out var color, out var alpha))
        {
            return;
        }

        _viewModel.Analysis.PinSample(x, y, color, alpha);
    }

    private MenuItem? _exportSelectionMenuItem;

    private MenuItem? _deleteMenuItem;

    private ContextMenu BuildContextMenu()
    {
        var localization = _services.Localization;
        var menu = new ContextMenu();

        void Add(string key, EventHandler<RoutedEventArgs> handler)
        {
            var item = new MenuItem { Header = localization.T(key) };
            item.Click += handler;
            menu.Items.Add(item);
        }

        Add("L.OpenFile", OnOpenFileClick);
        Add("L.OpenFolder", OnOpenFolderClick);

        // Both submenus are populated when the menu opens: the sort radio has to follow a
        // keyboard or settings-window change, and the recent list changes with every
        // folder that is opened.
        var sortMenu = new MenuItem { Header = localization.T("L.SortBy") };
        var recentMenu = new MenuItem { Header = localization.T("L.RecentFolders") };
        menu.Items.Add(sortMenu);
        menu.Items.Add(recentMenu);
        menu.Opening += (_, _) =>
        {
            FillSortMenu(sortMenu);
            FillRecentMenu(recentMenu);
            var selection = _viewModel.SelectionCount;
            if (_exportSelectionMenuItem is { } exportItem)
            {
                exportItem.Header = localization.Format("L.ExportSelected", selection);
                exportItem.IsEnabled = selection >= 2;
            }

            if (_deleteMenuItem is { } deleteItem)
            {
                deleteItem.Header = localization.Format("L.MoveToTrash", localization.TrashName);
                deleteItem.IsEnabled = _viewModel.CanDeleteCurrent;
            }

            if (_minimalMenuItem is { } minimalItem)
            {
                minimalItem.Header = localization.T(_minimalMode ? "L.MinimalModeExit" : "L.MinimalMode");
                minimalItem.IsEnabled = _minimalMode || CanEnterMinimalMode();
            }
        };

        menu.Items.Add(new Separator());
        Add("L.CopyImage", OnCopyImageClick);
        Add("L.CopyPath", OnCopyPathClick);
        Add("L.ShowInFolder", OnShowInFolderClick);
        Add("L.OpenWith", OnOpenWithClick);

        _exportSelectionMenuItem = new MenuItem { Header = localization.Format("L.ExportSelected", 0) };
        _exportSelectionMenuItem.Click += OnExportSelectionClick;
        menu.Items.Add(_exportSelectionMenuItem);
        menu.Items.Add(new Separator());

        _deleteMenuItem = new MenuItem
        {
            Header = localization.Format("L.MoveToTrash", localization.TrashName),
            InputGesture = TrashKeyGesture()
        };
        _deleteMenuItem.Classes.Add("danger");
        _deleteMenuItem.Click += OnMoveToTrashClick;
        menu.Items.Add(_deleteMenuItem);
        menu.Items.Add(new Separator());

        _analysisMenu = new MenuItem { Header = localization.T("L.Analyze") };
        AddAnalysisItem(_analysisMenu, "L.AnalysisHistogramMenu", AnalysisTab.Histogram);
        AddAnalysisItem(_analysisMenu, "L.AnalysisColorMenu", AnalysisTab.Color);
        AddAnalysisItem(_analysisMenu, "L.AnalysisQualityMenu", AnalysisTab.Quality);
        AddAnalysisItem(_analysisMenu, "L.AnalysisDataMenu", AnalysisTab.Data);
        _analysisMenu.Items.Add(new Separator());
        _eyedropperMenuItem = new MenuItem
        {
            Header = localization.T("L.AnalysisEyedropper"),
            ToggleType = MenuItemToggleType.CheckBox
        };
        _eyedropperMenuItem.Click += OnEyedropperClick;
        _analysisMenu.Items.Add(_eyedropperMenuItem);
        menu.Items.Add(_analysisMenu);
        menu.Items.Add(new Separator());

        _minimalMenuItem = new MenuItem
        {
            Header = localization.T("L.MinimalMode"),
            InputGesture = new KeyGesture(Key.M)
        };
        _minimalMenuItem.Click += OnMinimalMenuClick;
        menu.Items.Add(_minimalMenuItem);

        Add("L.Settings", OnSettingsClick);
        Add("L.Shortcuts", OnShortcutsClick);

        CanvasBorder.ContextMenu = menu;
        return menu;
    }

    private static readonly FolderSortOrder[] SortChoices =
    [
        new(FolderSortField.Name, false),
        new(FolderSortField.Name, true),
        new(FolderSortField.DateModified, false),
        new(FolderSortField.DateModified, true),
        new(FolderSortField.Size, false),
        new(FolderSortField.Size, true),
        new(FolderSortField.Type, false),
        new(FolderSortField.Type, true),
        new(FolderSortField.CaptureDate, false),
        new(FolderSortField.CaptureDate, true)
    ];

    private static string SortLabelKey(FolderSortOrder order) => order switch
    {
        { Field: FolderSortField.Name, Descending: false } => "L.SortName",
        { Field: FolderSortField.Name, Descending: true } => "L.SortNameDescending",
        { Field: FolderSortField.DateModified, Descending: false } => "L.SortDate",
        { Field: FolderSortField.DateModified, Descending: true } => "L.SortDateDescending",
        { Field: FolderSortField.Size, Descending: false } => "L.SortSize",
        { Field: FolderSortField.Size, Descending: true } => "L.SortSizeDescending",
        { Field: FolderSortField.Type, Descending: false } => "L.SortType",
        { Field: FolderSortField.Type, Descending: true } => "L.SortTypeDescending",
        { Field: FolderSortField.CaptureDate, Descending: false } => "L.SortCapture",
        _ => "L.SortCaptureDescending"
    };

    private void FillSortMenu(MenuItem sortMenu)
    {
        sortMenu.Items.Clear();
        var current = _services.Settings.SortOrder;
        foreach (var order in SortChoices)
        {
            var item = new MenuItem
            {
                Header = _services.Localization.T(SortLabelKey(order)),
                ToggleType = MenuItemToggleType.Radio,
                GroupName = "AirGlanceSort",
                IsChecked = order == current
            };
            var chosen = order;
            item.Click += (_, _) => ApplySortOrder(chosen);
            sortMenu.Items.Add(item);
        }
    }

    private void ApplySortOrder(FolderSortOrder order)
    {
        var value = order.ToSettingValue();
        if (string.Equals(_services.Settings.Sort, value, StringComparison.Ordinal))
        {
            return;
        }

        _services.Settings.Sort = value;

        // Saving raises SettingsChanged and the view model re-sorts while keeping the
        // current image selected, so picking an item is the whole interaction.
        _services.SaveSettings();
        ShowChrome();
    }

    private void FillRecentMenu(MenuItem recentMenu)
    {
        recentMenu.Items.Clear();
        var folders = _services.Settings.RecentFolders;
        if (folders.Count == 0)
        {
            recentMenu.Items.Add(new MenuItem
            {
                Header = _services.Localization.T("L.RecentFoldersEmpty"),
                IsEnabled = false
            });
            return;
        }

        foreach (var folder in folders)
        {
            var name = Path.GetFileName(folder.TrimEnd(
                Path.DirectorySeparatorChar,
                Path.AltDirectorySeparatorChar));
            var item = new MenuItem
            {
                Header = string.IsNullOrEmpty(name) ? folder : name
            };
            ToolTip.SetTip(item, folder);
            var target = folder;
            item.Click += (_, _) => _ = _viewModel.OpenPathAsync(target);
            recentMenu.Items.Add(item);
        }

        recentMenu.Items.Add(new Separator());
        var clear = new MenuItem { Header = _services.Localization.T("L.ClearRecent") };
        clear.Click += (_, _) =>
        {
            _services.Settings.RecentFolders.Clear();
            _services.SaveSettings();
        };
        recentMenu.Items.Add(clear);
    }

    private void AddAnalysisItem(MenuItem parent, string key, AnalysisTab tab)
    {
        var item = new MenuItem { Header = _services.Localization.T(key) };
        item.Click += (_, _) => OpenAnalysisTab(tab);
        parent.Items.Add(item);
    }

    private void OpenAnalysisTab(AnalysisTab tab)
    {
        if (_dualMode || _viewModel.IsEditing || _isFullscreen || _viewModel.IsLoading || !_viewModel.HasImage)
        {
            return;
        }

        if (_minimalMode)
        {
            ExitMinimalMode();
        }

        EnsurePanels();
        EnsureAnalysisPanel();
        _viewModel.OpenAnalysis(tab);
        ApplyViewModelState();
        ShowChrome();
    }

    private void OnEyedropperClick(object? sender, RoutedEventArgs e)
    {
        var active = _eyedropperMenuItem?.IsChecked == true;
        if (active && (_dualMode || _viewModel.IsEditing || _isFullscreen || !_viewModel.HasImage))
        {
            if (_eyedropperMenuItem is not null)
            {
                _eyedropperMenuItem.IsChecked = false;
            }

            return;
        }

        _viewModel.Analysis.SetEyedropper(active);
        Viewer.IsPicking = active;
        if (active)
        {
            OpenAnalysisTab(AnalysisTab.Color);
        }

        ApplyViewModelState();
    }

    private void UpdateAnalysisMenuState()
    {
        if (_analysisMenu is not null)
        {
            _analysisMenu.IsEnabled =
                _viewModel.HasImage &&
                !_viewModel.IsEditing &&
                !_viewModel.IsLoading &&
                !_viewModel.IsFullscreen &&
                !_dualMode;
        }

        if (_eyedropperMenuItem is not null)
        {
            _eyedropperMenuItem.IsChecked = _viewModel.Analysis.IsEyedropperActive;
        }
    }
}
