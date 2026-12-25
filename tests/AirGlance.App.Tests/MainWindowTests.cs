using AirGlance.App.Controls;
using AirGlance.App.Services;
using AirGlance.App.ViewModels;
using AirGlance.App.Views;
using AirGlance.Core.Imaging;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Xunit;

namespace AirGlance.App.Tests;

public sealed class MainWindowTests
{
    [AvaloniaFact]
    public async Task A_camera_preview_source_is_named_for_the_export_dialog()
    {
        using var fixture = new WindowFixture(initialAsset: "preview-two-of-them.dng");
        var window = fixture.Window;
        var viewModel = Assert.IsType<MainWindowViewModel>(window.DataContext);
        window.Show();
        await WaitUntilAsync(() => viewModel.HasImage);

        Assert.True(viewModel.Metadata?.IsCameraPreview);
        var note = viewModel.CameraPreviewNote;
        Assert.NotNull(note);
        // The note reports the preview's displayed size, which orientation 6 has rotated.
        Assert.Contains("427 × 640", note!, StringComparison.Ordinal);
        Assert.Contains("preview", note, StringComparison.OrdinalIgnoreCase);
    }

    [AvaloniaFact]
    public async Task A_developed_image_has_no_camera_preview_note()
    {
        using var fixture = new WindowFixture();
        var window = fixture.Window;
        var viewModel = Assert.IsType<MainWindowViewModel>(window.DataContext);
        window.Show();
        await WaitUntilAsync(() => viewModel.HasImage);

        Assert.False(viewModel.Metadata?.IsCameraPreview);
        Assert.Null(viewModel.CameraPreviewNote);
    }

    [AvaloniaFact]
    public async Task Jumping_by_prefix_selects_the_matching_file()
    {
        using var fixture = new WindowFixture();
        var window = fixture.Window;
        var viewModel = Assert.IsType<MainWindowViewModel>(window.DataContext);
        window.Show();
        await WaitUntilAsync(() => viewModel.HasImage);

        var matched = await viewModel.JumpToPrefixAsync("b");

        Assert.Equal("b.jpg", matched);
        await WaitUntilAsync(() => viewModel.CurrentIndex == 1);

        // The search continues from the current file, so the same prefix wraps back to it.
        Assert.Equal("b.jpg", await viewModel.JumpToPrefixAsync("b"));
        Assert.Null(await viewModel.JumpToPrefixAsync("zzz"));
    }

    [AvaloniaFact]
    public async Task Fit_height_is_reachable_from_the_keyboard()
    {
        using var fixture = new WindowFixture();
        var window = fixture.Window;
        var viewModel = Assert.IsType<MainWindowViewModel>(window.DataContext);
        window.Show();
        await WaitUntilAsync(() => viewModel.HasImage);

        var viewer = window.GetVisualDescendants().OfType<ImageViewer>().First();
        window.KeyPressQwerty(PhysicalKey.Digit3, RawInputModifiers.None);

        await WaitUntilAsync(() => viewer.ZoomMode == ViewerZoomMode.FitHeight);
    }

    [AvaloniaFact]
    public async Task The_wheel_zooms_from_the_canvas_margin_outside_the_image()
    {
        using var fixture = new WindowFixture();
        var window = fixture.Window;
        var viewModel = Assert.IsType<MainWindowViewModel>(window.DataContext);
        window.Show();
        await WaitUntilAsync(() => window.IsVisible && viewModel.HasImage && window.Bounds.Width > 0);

        var viewer = window.GetVisualDescendants().OfType<ImageViewer>().First();
        var canvas = window.GetVisualDescendants()
            .OfType<Border>()
            .Single(border => border.Classes.Contains("canvas"));
        Assert.Equal(ViewerZoomMode.FitWindow, viewer.ZoomMode);

        // The canvas insets the viewer by 56 px on the left, so this point is on the canvas
        // border and not on the image. It is below the previous/next capsule and left of the
        // bottom dock, so nothing else can claim the wheel.
        var margin = canvas.TranslatePoint(new Point(16, canvas.Bounds.Height * 0.75), window);
        Assert.NotNull(margin);
        var viewerOrigin = viewer.TranslatePoint(new Point(0, 0), window);
        Assert.NotNull(viewerOrigin);
        Assert.True(
            margin!.Value.X < viewerOrigin!.Value.X,
            "The probe point is supposed to sit in the canvas margin, outside the viewer.");

        var zoomBefore = viewer.ZoomFactor;
        window.MouseMove(margin.Value);
        window.MouseWheel(margin.Value, new Vector(0, 1));

        Assert.Equal(ViewerZoomMode.Manual, viewer.ZoomMode);
        await WaitUntilAsync(() => viewer.ZoomFactor > zoomBefore);
    }

    [AvaloniaFact]
    public async Task The_wheel_zooms_from_a_dual_pane_margin_outside_the_image()
    {
        using var fixture = new WindowFixture();
        var window = fixture.Window;
        var viewModel = Assert.IsType<MainWindowViewModel>(window.DataContext);
        window.Show();
        await WaitUntilAsync(() => window.IsVisible && viewModel.HasImage);

        window.KeyPressQwerty(PhysicalKey.D, RawInputModifiers.None);
        await WaitUntilAsync(() =>
        {
            var dual = window.GetVisualDescendants().OfType<DualCanvasView>().FirstOrDefault();
            return dual is { IsVisible: true } &&
                   dual.GetVisualDescendants().OfType<ImageViewer>().Count(viewer => viewer.Source is not null) == 2;
        });

        var dualView = window.GetVisualDescendants().OfType<DualCanvasView>().Single();
        var pane = dualView.GetVisualDescendants()
            .OfType<Border>()
            .First(border => border.Classes.Contains("dual-pane"));
        var viewer = pane.GetVisualDescendants().OfType<ImageViewer>().First();

        // The pane insets its viewer by 30 px on the left and 72 px on top, so this point is
        // on the pane host instead of the image. It avoids the header strip and the nav capsule.
        var margin = pane.TranslatePoint(new Point(8, pane.Bounds.Height * 0.8), dualView);
        Assert.NotNull(margin);
        var viewerOrigin = viewer.TranslatePoint(new Point(0, 0), dualView);
        Assert.NotNull(viewerOrigin);
        Assert.True(
            margin!.Value.X < viewerOrigin!.Value.X,
            "The probe point is supposed to sit in the pane margin, outside the viewer.");

        var zoomBefore = viewer.ZoomFactor;
        window.MouseMove(margin.Value);
        window.MouseWheel(margin.Value, new Vector(0, 1));

        Assert.Equal(ViewerZoomMode.Manual, viewer.ZoomMode);
        await WaitUntilAsync(() => viewer.ZoomFactor > zoomBefore);
    }

    [AvaloniaFact]
    public async Task Lock_zoom_keeps_an_explicit_zoom_across_navigation()
    {
        using var fixture = new WindowFixture();
        var window = fixture.Window;
        var viewModel = Assert.IsType<MainWindowViewModel>(window.DataContext);
        window.Show();
        await WaitUntilAsync(() => viewModel.HasImage);

        var viewer = window.GetVisualDescendants().OfType<ImageViewer>().First();
        fixture.Services.Settings.LockZoom = true;
        viewer.SetZoomMode(ViewerZoomMode.Actual);

        await viewModel.NextAsync();

        await WaitUntilAsync(() => viewModel.CurrentIndex == 1);
        Assert.Equal(ViewerZoomMode.Actual, viewer.ZoomMode);
    }

    [AvaloniaFact]
    public async Task A_corrupt_image_keeps_the_previous_and_next_buttons()
    {
        using var fixture = new WindowFixture(includeBrokenImage: true);
        var window = fixture.Window;
        var viewModel = Assert.IsType<MainWindowViewModel>(window.DataContext);

        window.Show();
        await WaitUntilAsync(() => viewModel.HasError);
        Assert.False(viewModel.HasImage);
        Assert.True(viewModel.OverlayVisible);

        // The arrows belong to the folder, not to the file that failed to open.
        var next = window.GetVisualDescendants()
            .OfType<Button>()
            .First(button => (ToolTip.GetTip(button) as string) == "Next image");
        Assert.True(next.IsVisible);

        var host = Assert.IsAssignableFrom<Control>(next.Parent);
        Assert.True(host.IsHitTestVisible, "the arrow host must accept clicks on the error overlay");
        Assert.Equal(1, host.Opacity);

        // And it has to lead somewhere: step off the broken file and land on a real image.
        await viewModel.NextAsync();
        await WaitUntilAsync(() => viewModel.HasImage);
        Assert.False(viewModel.HasError);
    }

    [AvaloniaFact]
    public async Task A_corrupt_image_in_a_single_image_folder_shows_no_arrows()
    {
        using var fixture = new WindowFixture(includeBrokenImage: true, includeGoodImages: false);
        var window = fixture.Window;
        var viewModel = Assert.IsType<MainWindowViewModel>(window.DataContext);

        window.Show();
        await WaitUntilAsync(() => viewModel.HasError);

        // Nothing to navigate to, so the arrows stay hidden.
        var next = window.GetVisualDescendants()
            .OfType<Button>()
            .First(button => (ToolTip.GetTip(button) as string) == "Next image");
        Assert.False(next.IsVisible);
    }

    [AvaloniaFact]
    public async Task Keyboard_drives_navigation_edit_panels_and_fullscreen()
    {
        using var fixture = new WindowFixture();
        var window = fixture.Window;
        var viewModel = Assert.IsType<MainWindowViewModel>(window.DataContext);

        window.Show();
        await WaitUntilAsync(() => viewModel.HasImage);

        window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
        await WaitUntilAsync(() => viewModel.CurrentIndex == 1);

        window.KeyPressQwerty(PhysicalKey.I, RawInputModifiers.None);
        Assert.True(viewModel.InfoVisible);
        window.KeyPressQwerty(PhysicalKey.C, RawInputModifiers.None);
        Assert.True(viewModel.FilmstripVisible);
        Assert.False(viewModel.InfoVisible);

        window.KeyPressQwerty(PhysicalKey.R, RawInputModifiers.None);
        await WaitUntilAsync(() => viewModel.CurrentEdit.QuarterTurns == 1 && viewModel.StatusDimensions == "40 × 80");
        Assert.Equal("40 × 80", viewModel.StatusDimensions);

        window.KeyPressQwerty(PhysicalKey.F11, RawInputModifiers.None);
        await WaitUntilAsync(() => viewModel.IsFullscreen);
        Assert.Equal(WindowState.FullScreen, window.WindowState);

        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        await WaitUntilAsync(() => !viewModel.IsFullscreen);
        Assert.NotEqual(WindowState.FullScreen, window.WindowState);
    }

    [AvaloniaFact]
    public async Task Top_title_strip_is_a_window_drag_surface_below_the_chips()
    {
        using var fixture = new WindowFixture();
        var window = fixture.Window;
        window.Width = 1240;
        window.Height = 860;
        var viewModel = Assert.IsType<MainWindowViewModel>(window.DataContext);
        window.Show();
        await WaitUntilAsync(() => window.IsVisible && viewModel.HasImage &&
                                  window.Bounds.Width == 1240);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        var dragRegion = window.GetVisualDescendants().OfType<Border>()
            .Single(border => border.Name == "TitleDragRegion");
        if (!OperatingSystem.IsWindows())
        {
            Assert.False(dragRegion.IsVisible);
            return;
        }

        Assert.True(dragRegion.IsVisible);
        var origin = dragRegion.TranslatePoint(new Point(0, 0), window);
        Assert.NotNull(origin);
        Assert.Equal(0, origin.Value.X, 3);
        Assert.Equal(0, origin.Value.Y, 3);
        Assert.Equal(window.Bounds.Width, dragRegion.Bounds.Width, 3);
        Assert.Equal(58, dragRegion.Bounds.Height, 3);

        // Both the topmost strip and the left inset used to fall outside TopBar's drag
        // handler. The transparent region must receive those presses instead.
        var topPoint = new Point(window.Bounds.Width / 2, 4);
        Assert.Same(dragRegion, window.InputHitTest(topPoint));
        var leftPoint = new Point(4, 30);
        Assert.Same(dragRegion, window.InputHitTest(leftPoint));

        // Existing chrome stays above the drag surface. Hovering a caption button or the
        // file chip must still hit that control rather than the new region.
        var themeButton = window.GetVisualDescendants().OfType<Button>()
            .Single(button => Equals(button.Tag, "L.ToggleTheme"));
        var themeCenter = themeButton.TranslatePoint(
            new Point(themeButton.Bounds.Width / 2, themeButton.Bounds.Height / 2), window);
        Assert.NotNull(themeCenter);
        var themeHit = window.InputHitTest(themeCenter.Value);
        Assert.NotSame(dragRegion, themeHit);
        Assert.True(
            ReferenceEquals(themeHit, themeButton) ||
            themeHit is Visual visual && visual.GetVisualAncestors().Contains(themeButton));

        var fileLabel = window.GetVisualDescendants().OfType<TextBlock>()
            .Single(text => text.Text == "a.jpg" && text.IsEffectivelyVisible);
        var fileChip = fileLabel.GetVisualAncestors().OfType<Border>()
            .First(border => border.Classes.Contains("overlay-chip"));
        var chipCenter = fileChip.TranslatePoint(
            new Point(fileChip.Bounds.Width / 2, fileChip.Bounds.Height / 2), window);
        Assert.NotNull(chipCenter);
        Assert.NotSame(dragRegion, window.InputHitTest(chipCenter.Value));
    }

    [AvaloniaFact]
    public async Task Double_clicking_the_top_strip_toggles_maximize()
    {
        using var fixture = new WindowFixture();
        var window = fixture.Window;
        var viewModel = Assert.IsType<MainWindowViewModel>(window.DataContext);
        window.Show();
        await WaitUntilAsync(() => window.IsVisible && viewModel.HasImage && window.Bounds.Width > 0);
        Dispatcher.UIThread.RunJobs();

        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        Assert.Equal(WindowState.Normal, window.WindowState);
        var point = new Point(window.Bounds.Width / 2, 4);
        var dragRegion = window.GetVisualDescendants().OfType<Border>()
            .Single(border => border.Name == "TitleDragRegion");
        PointerPressedEventArgs DoubleClick() => new(
            dragRegion,
            new Pointer(1, PointerType.Mouse, true),
            window,
            point,
            0,
            new PointerPointProperties(
                RawInputModifiers.LeftMouseButton,
                PointerUpdateKind.LeftButtonPressed),
            KeyModifiers.None,
            clickCount: 2);

        dragRegion.RaiseEvent(DoubleClick());
        await WaitUntilAsync(() => window.WindowState == WindowState.Maximized);

        dragRegion.RaiseEvent(DoubleClick());
        await WaitUntilAsync(() => window.WindowState == WindowState.Normal);
    }

    [AvaloniaFact]
    public async Task Top_drag_surface_yields_to_fullscreen_and_dual_view()
    {
        using var fixture = new WindowFixture();
        var window = fixture.Window;
        var viewModel = Assert.IsType<MainWindowViewModel>(window.DataContext);
        window.Show();
        await WaitUntilAsync(() => window.IsVisible && viewModel.HasImage);
        Dispatcher.UIThread.RunJobs();

        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var dragRegion = window.GetVisualDescendants().OfType<Border>()
            .Single(border => border.Name == "TitleDragRegion");
        Assert.True(dragRegion.IsVisible);

        window.KeyPressQwerty(PhysicalKey.F11, RawInputModifiers.None);
        await WaitUntilAsync(() => viewModel.IsFullscreen);
        Assert.False(dragRegion.IsVisible);

        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        await WaitUntilAsync(() => !viewModel.IsFullscreen);
        Assert.True(dragRegion.IsVisible);

        window.KeyPressQwerty(PhysicalKey.D, RawInputModifiers.None);
        await WaitUntilAsync(() =>
            window.GetVisualDescendants().OfType<DualCanvasView>().Any(view => view.IsVisible));
        Assert.False(dragRegion.IsVisible);
    }

    [AvaloniaFact]
    public async Task Language_shortcut_switches_without_reopening()
    {
        using var fixture = new WindowFixture();
        fixture.Window.Show();
        var viewModel = Assert.IsType<MainWindowViewModel>(fixture.Window.DataContext);
        await WaitUntilAsync(() => viewModel.HasImage);

        var before = fixture.Services.Localization.Language;
        fixture.Window.KeyPressQwerty(PhysicalKey.L, RawInputModifiers.Control | RawInputModifiers.Shift);
        await WaitUntilAsync(() => fixture.Services.Localization.Language != before);

        var after = fixture.Services.Localization.Language;
        Assert.NotEqual(before, after);
        Assert.True(fixture.Window.IsVisible);
    }

    [AvaloniaFact]
    public async Task Analysis_drawer_loads_and_escape_closes_it()
    {
        using var fixture = new WindowFixture();
        var window = fixture.Window;
        var viewModel = Assert.IsType<MainWindowViewModel>(window.DataContext);
        window.Show();
        await WaitUntilAsync(() => viewModel.HasImage);

        viewModel.OpenAnalysis(AnalysisTab.Histogram);
        Assert.True(viewModel.AnalysisVisible);
        await WaitUntilAsync(() => viewModel.Analysis.HasResult);
        Assert.NotEmpty(viewModel.Analysis.Display.Luma);
        Assert.True(viewModel.Analysis.Display.Luma.Sum() > 0);
        Assert.Equal("Analysis", viewModel.Analysis.Labels.Title);

        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        await WaitUntilAsync(() => !viewModel.AnalysisVisible);
        Assert.False(viewModel.Analysis.IsEyedropperActive);
    }

    [AvaloniaFact]
    public async Task Dual_view_closes_the_analysis_drawer()
    {
        using var fixture = new WindowFixture();
        var window = fixture.Window;
        var viewModel = Assert.IsType<MainWindowViewModel>(window.DataContext);
        window.Show();
        await WaitUntilAsync(() => viewModel.HasImage);

        viewModel.OpenAnalysis(AnalysisTab.Quality);
        await WaitUntilAsync(() => viewModel.Analysis.HasResult);
        Assert.True(viewModel.AnalysisVisible);

        window.KeyPressQwerty(PhysicalKey.D, RawInputModifiers.None);
        await WaitUntilAsync(() => !viewModel.AnalysisVisible);
        Assert.False(viewModel.AnalysisVisible);
    }

    [AvaloniaFact]
    public async Task Analysis_switches_tabs_and_quality_values()
    {
        using var fixture = new WindowFixture();
        var window = fixture.Window;
        var viewModel = Assert.IsType<MainWindowViewModel>(window.DataContext);
        window.Show();
        await WaitUntilAsync(() => viewModel.HasImage);

        viewModel.OpenAnalysis(AnalysisTab.Histogram);
        await WaitUntilAsync(() => viewModel.Analysis.HasResult);

        viewModel.Analysis.SelectTab(AnalysisTab.Color);
        Assert.True(viewModel.Analysis.IsColorTab);
        Assert.False(viewModel.Analysis.IsHistogramTab);

        viewModel.Analysis.SelectTab(AnalysisTab.Data);
        Assert.True(viewModel.Analysis.IsDataTab);
        Assert.NotEmpty(viewModel.Analysis.Display.DataSections);

        Assert.InRange(viewModel.Analysis.Display.SharpnessFraction, 0, 1);
        Assert.False(string.IsNullOrWhiteSpace(viewModel.Analysis.Display.NoiseText));
    }

    [AvaloniaFact]
    public void Analysis_labels_switch_with_the_language()
    {
        using var fixture = new WindowFixture();
        var viewModel = Assert.IsType<MainWindowViewModel>(fixture.Window.DataContext);
        var before = viewModel.Analysis.Labels.Title;

        fixture.Services.SetLanguage(LocalizationService.ChineseSimplified);

        Assert.NotEqual(before, viewModel.Analysis.Labels.Title);
        Assert.False(string.IsNullOrWhiteSpace(viewModel.Analysis.Labels.Title));
    }

    [AvaloniaFact]
    public async Task Fullscreen_hides_and_restores_the_analysis_drawer()
    {
        using var fixture = new WindowFixture();
        var window = fixture.Window;
        var viewModel = Assert.IsType<MainWindowViewModel>(window.DataContext);
        window.Show();
        await WaitUntilAsync(() => viewModel.HasImage);

        viewModel.OpenAnalysis(AnalysisTab.Histogram);
        await WaitUntilAsync(() => viewModel.Analysis.HasResult);

        window.KeyPressQwerty(PhysicalKey.F11, RawInputModifiers.None);
        await WaitUntilAsync(() => viewModel.IsFullscreen);
        Assert.True(viewModel.AnalysisVisible);
        Assert.False(viewModel.AnalysisShown);

        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        await WaitUntilAsync(() => !viewModel.IsFullscreen);
        Assert.True(viewModel.AnalysisShown);
    }

    [AvaloniaFact]
    public async Task Information_panel_replaces_the_analysis_drawer()
    {
        using var fixture = new WindowFixture();
        var window = fixture.Window;
        var viewModel = Assert.IsType<MainWindowViewModel>(window.DataContext);
        window.Show();
        await WaitUntilAsync(() => viewModel.HasImage);

        viewModel.OpenAnalysis(AnalysisTab.Histogram);
        await WaitUntilAsync(() => viewModel.Analysis.HasResult);

        window.KeyPressQwerty(PhysicalKey.I, RawInputModifiers.None);
        await WaitUntilAsync(() => viewModel.InfoVisible);
        Assert.True(viewModel.InfoShown);
        Assert.False(viewModel.AnalysisVisible);
    }

    [AvaloniaFact]
    public async Task Eyedropper_samples_can_be_pinned_and_cleared()
    {
        using var fixture = new WindowFixture();
        var window = fixture.Window;
        var viewModel = Assert.IsType<MainWindowViewModel>(window.DataContext);
        window.Show();
        await WaitUntilAsync(() => viewModel.HasImage);

        viewModel.OpenAnalysis(AnalysisTab.Color);
        await WaitUntilAsync(() => viewModel.Analysis.HasResult);
        viewModel.Analysis.SetEyedropper(true);
        Assert.True(viewModel.Analysis.ShowNoSampleActive);

        Assert.True(viewModel.TryGetDisplayedPixel(20, 20, out var color, out var alpha));
        viewModel.Analysis.HoverSample(20, 20, color, alpha);
        Assert.True(viewModel.Analysis.HasLiveSample);
        viewModel.Analysis.PinSample(20, 20, color, alpha);

        Assert.Single(viewModel.Analysis.Pins);
        Assert.Equal("1", viewModel.Analysis.Pins[0].IndexText);
        Assert.Equal("1 / 4", viewModel.Analysis.PinnedCountText);

        viewModel.Analysis.PinSample(20, 20, color, alpha);
        Assert.Empty(viewModel.Analysis.Pins);
        Assert.Equal("0 / 4", viewModel.Analysis.PinnedCountText);
    }

    [AvaloniaFact]
    public async Task Analysis_menu_contains_the_tab_items_and_eyedropper()
    {
        using var fixture = new WindowFixture();
        var window = fixture.Window;
        var viewModel = Assert.IsType<MainWindowViewModel>(window.DataContext);
        window.Show();
        await WaitUntilAsync(() => window.IsVisible && viewModel.HasImage);
        Dispatcher.UIThread.RunJobs();

        var canvas = window.GetVisualDescendants()
            .OfType<Border>()
            .First(border => border.Classes.Contains("canvas"));
        window.MouseDown(new Point(300, 260), MouseButton.Right);
        window.MouseUp(new Point(300, 260), MouseButton.Right);
        Dispatcher.UIThread.RunJobs();

        var menu = canvas.ContextMenu;
        Assert.NotNull(menu);
        var analyze = menu!.Items
            .OfType<MenuItem>()
            .FirstOrDefault(item => item.Header as string == "Analyze");
        Assert.NotNull(analyze);
        Assert.Equal(5, analyze!.Items.OfType<MenuItem>().Count());
        Assert.Contains(analyze.Items.OfType<MenuItem>(), item => item.ToggleType == MenuItemToggleType.CheckBox);

        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
    }

    [AvaloniaFact]
    public async Task Edit_mode_closes_the_analysis_drawer()
    {
        using var fixture = new WindowFixture();
        var window = fixture.Window;
        var viewModel = Assert.IsType<MainWindowViewModel>(window.DataContext);
        window.Show();
        await WaitUntilAsync(() => viewModel.HasImage);

        viewModel.OpenAnalysis(AnalysisTab.Quality);
        await WaitUntilAsync(() => viewModel.Analysis.HasResult);

        window.KeyPressQwerty(PhysicalKey.E, RawInputModifiers.Control);
        await WaitUntilAsync(() => viewModel.IsEditing);
        Assert.False(viewModel.AnalysisVisible);
        Assert.False(viewModel.Analysis.IsEyedropperActive);
    }

    [AvaloniaFact]
    public async Task Canvas_receives_pointer_hits_through_the_overlay_layers()
    {
        using var fixture = new WindowFixture();
        var window = fixture.Window;
        var viewModel = Assert.IsType<MainWindowViewModel>(window.DataContext);
        window.Show();
        await WaitUntilAsync(() => window.IsVisible && viewModel.HasImage && window.Bounds.Width > 0);
        Dispatcher.UIThread.RunJobs();

        var visuals = window.GetVisualsAt(new Point(300, 260)).ToList();
        Assert.Contains(visuals, visual => visual is Border border && border.Classes.Contains("canvas"));
    }

    [AvaloniaFact]
    public async Task Wheel_zooms_at_the_pointer_and_does_not_page()
    {
        using var fixture = new WindowFixture();
        var window = fixture.Window;
        var viewModel = Assert.IsType<MainWindowViewModel>(window.DataContext);
        window.Show();
        await WaitUntilAsync(() => viewModel.HasImage);
        Dispatcher.UIThread.RunJobs();

        var viewer = window.GetVisualDescendants().OfType<ImageViewer>().First();
        var index = viewModel.CurrentIndex;
        Assert.Equal(ViewerZoomMode.FitWindow, viewer.ZoomMode);

        var wheel = new PointerWheelEventArgs(
            viewer,
            new Pointer(1, PointerType.Mouse, true),
            viewer,
            new Point(620, 430),
            0,
            new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.Other),
            KeyModifiers.None,
            new Vector(0, -1));
        viewer.RaiseEvent(wheel);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(index, viewModel.CurrentIndex);
        Assert.Equal(ViewerZoomMode.Manual, viewer.ZoomMode);
    }

    [AvaloniaFact]
    public async Task Theme_button_cycles_light_dark_and_warm()
    {
        using var fixture = new WindowFixture();
        var window = fixture.Window;
        window.Show();
        await WaitUntilAsync(() => window.IsVisible);
        Dispatcher.UIThread.RunJobs();

        var button = window.GetVisualDescendants()
            .OfType<Button>()
            .First(candidate => candidate.Classes.Contains("window-tool"));
        var icon = Assert.IsType<IconPath>(button.Content);

        Assert.Equal(ThemeService.LightMode, fixture.Services.Theme.Mode);
        Assert.Same(window.FindResource("IconTheme"), icon.Data);
        Assert.Equal("Switch to dark", ToolTip.GetTip(button));

        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(ThemeService.DarkMode, fixture.Services.Theme.Mode);
        Assert.Same(window.FindResource("IconMoon"), icon.Data);
        Assert.Equal("Switch to warm", ToolTip.GetTip(button));

        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(ThemeService.PaperMode, fixture.Services.Theme.Mode);
        Assert.Same(window.FindResource("IconWarm"), icon.Data);
        Assert.Equal("Switch to light", ToolTip.GetTip(button));

        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(ThemeService.LightMode, fixture.Services.Theme.Mode);
        Assert.Same(window.FindResource("IconTheme"), icon.Data);
        Assert.Equal("Switch to dark", ToolTip.GetTip(button));
    }

    [AvaloniaFact]
    public async Task Theme_switch_recolors_overlay_chrome_and_photo_frame()
    {
        using var fixture = new WindowFixture();
        var window = fixture.Window;
        window.Show();
        await WaitUntilAsync(() => window.IsVisible && window.DataContext is MainWindowViewModel
        {
            HasImage: true
        });
        Dispatcher.UIThread.RunJobs();

        var chip = window.GetVisualDescendants().OfType<Border>()
            .First(border => border.Classes.Contains("overlay-chip"));
        var viewer = window.GetVisualDescendants().OfType<ImageViewer>().First();

        fixture.Services.SetTheme(ThemeService.LightMode);
        Dispatcher.UIThread.RunJobs();

        var whiteChrome = Assert.IsAssignableFrom<ISolidColorBrush>(chip.Background).Color;
        var whiteFrame = Assert.IsAssignableFrom<ISolidColorBrush>(viewer.PhotoFrameBrush).Color;
        Assert.Equal(Color.Parse("#EBFFFFFF"), whiteChrome);
        Assert.NotEqual(0, whiteFrame.A);

        fixture.Services.SetTheme(ThemeService.PaperMode);
        Dispatcher.UIThread.RunJobs();

        var paperChrome = Assert.IsAssignableFrom<ISolidColorBrush>(chip.Background).Color;
        var paperFrame = Assert.IsAssignableFrom<ISolidColorBrush>(viewer.PhotoFrameBrush).Color;
        Assert.Equal(Color.Parse("#A80D1218"), paperChrome);
        Assert.Equal(0, paperFrame.A);

        fixture.Services.SetTheme(ThemeService.DarkMode);
        Dispatcher.UIThread.RunJobs();

        var darkChrome = Assert.IsAssignableFrom<ISolidColorBrush>(chip.Background).Color;
        var darkFrame = Assert.IsAssignableFrom<ISolidColorBrush>(viewer.PhotoFrameBrush).Color;
        Assert.Equal(Color.Parse("#A80D1218"), darkChrome);
        Assert.Equal(0, darkFrame.A);
    }

    [AvaloniaFact]
    public async Task Animated_gif_is_presented_as_an_animation()
    {
        using var fixture = new WindowFixture("animated.gif");
        var window = fixture.Window;
        var viewModel = Assert.IsType<MainWindowViewModel>(window.DataContext);
        window.Show();
        await WaitUntilAsync(() => viewModel.HasImage);

        var viewer = window.GetVisualDescendants().OfType<ImageViewer>().First();
        Assert.NotNull(viewer.Source);
        var first = viewer.Source;
        await WaitUntilAsync(() => !ReferenceEquals(first, viewer.Source), 3_000);
    }

    [AvaloniaFact]
    public async Task Animated_webp_is_presented_as_an_animation()
    {
        using var fixture = new WindowFixture("animated.webp");
        var window = fixture.Window;
        var viewModel = Assert.IsType<MainWindowViewModel>(window.DataContext);
        window.Show();
        await WaitUntilAsync(() => viewModel.HasImage);

        var viewer = window.GetVisualDescendants().OfType<ImageViewer>().First();
        Assert.NotNull(viewer.Source);
        var first = viewer.Source;
        await WaitUntilAsync(() => !ReferenceEquals(first, viewer.Source), 3_000);
    }

    /// <summary>
    /// The file chip reports the source colour mode between the size and the zoom, so a
    /// CMYK file explains why its colours may differ from another viewer's.
    /// </summary>
    [AvaloniaFact]
    public async Task The_file_chip_reports_the_colour_mode()
    {
        using var fixture = new WindowFixture("cmyk.jpg");
        var window = fixture.Window;
        var viewModel = Assert.IsType<MainWindowViewModel>(window.DataContext);
        window.Show();
        await WaitUntilAsync(() => viewModel.HasImage);
        Dispatcher.UIThread.RunJobs();

        // Several chrome chips share the class; the file one is the one with the size.
        var chip = window.GetVisualDescendants()
            .OfType<TextBlock>()
            .Where(text => text.Classes.Contains("chrome-meta"))
            .Select(text => text.Text)
            .FirstOrDefault(text => text?.Contains('\u00D7') == true);
        Assert.NotNull(chip);
        Assert.Contains("CMYK", chip);
    }

    [AvaloniaFact]
    public async Task Svg_is_presented_as_an_image()
    {
        using var fixture = new WindowFixture("vector.svg");
        var window = fixture.Window;
        var viewModel = Assert.IsType<MainWindowViewModel>(window.DataContext);
        window.Show();
        await WaitUntilAsync(() => viewModel.HasImage);

        var viewer = window.GetVisualDescendants().OfType<ImageViewer>().First();
        Assert.NotNull(viewer.Source);
        Assert.Equal(64, viewer.SourcePixelWidth);
        Assert.Equal(48, viewer.SourcePixelHeight);
    }

    [AvaloniaFact]
    public async Task Tiff_is_presented_as_an_image()
    {
        using var fixture = new WindowFixture("rgb-lzw.tif");
        var window = fixture.Window;
        var viewModel = Assert.IsType<MainWindowViewModel>(window.DataContext);
        window.Show();
        await WaitUntilAsync(() => viewModel.HasImage);

        var viewer = window.GetVisualDescendants().OfType<ImageViewer>().First();
        Assert.NotNull(viewer.Source);
        Assert.Equal(80, viewer.SourcePixelWidth);
        Assert.Equal(40, viewer.SourcePixelHeight);
    }

    [AvaloniaFact]
    public async Task Dual_view_presents_two_panes_and_switches_active_pane()
    {
        using var fixture = new WindowFixture();
        var window = fixture.Window;
        var viewModel = Assert.IsType<MainWindowViewModel>(window.DataContext);
        window.Show();
        await WaitUntilAsync(() => window.IsVisible && viewModel.HasImage);

        window.KeyPressQwerty(PhysicalKey.D, RawInputModifiers.None);
        await WaitUntilAsync(() =>
        {
            var dual = window.GetVisualDescendants().OfType<DualCanvasView>().FirstOrDefault();
            return dual is { IsVisible: true } &&
                   dual.GetVisualDescendants().OfType<ImageViewer>().Count(viewer => viewer.Source is not null) == 2;
        });

        var dualView = window.GetVisualDescendants().OfType<DualCanvasView>().Single();
        Assert.Equal(0, dualView.ActiveIndex);
        Assert.True(dualView.HasAnyImage);
        Assert.Equal(2, dualView.GetVisualDescendants().OfType<ImageViewer>().Count());
        Assert.Single(
            dualView.GetVisualDescendants().OfType<Border>(),
            border => border.Classes.Contains("dual-active-frame") && border.IsVisible);
        Assert.Equal("a.jpg", Path.GetFileName(dualView.PanePath(0)));
        Assert.Equal("b.jpg", Path.GetFileName(dualView.PanePath(1)));

        window.KeyPressQwerty(PhysicalKey.X, RawInputModifiers.None);
        await WaitUntilAsync(() =>
            Path.GetFileName(dualView.PanePath(0)) == "b.jpg" &&
            Path.GetFileName(dualView.PanePath(1)) == "a.jpg" &&
            dualView.ActiveIndex == 0);
        window.KeyPressQwerty(PhysicalKey.X, RawInputModifiers.None);
        await WaitUntilAsync(() =>
            Path.GetFileName(dualView.PanePath(0)) == "a.jpg" &&
            Path.GetFileName(dualView.PanePath(1)) == "b.jpg");

        window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
        await WaitUntilAsync(() => dualView.ActiveIndex == 1);

        var leftPath = dualView.PanePath(0);
        var otherFolder = Path.Combine(Path.GetDirectoryName(leftPath!)!, "other");
        Directory.CreateDirectory(otherFolder);
        File.Copy(
            Path.Combine(AppContext.BaseDirectory, "Assets", "orientation-2.jpg"),
            Path.Combine(otherFolder, "other.jpg"));
        await dualView.OpenPathAsync(1, otherFolder);
        Assert.Equal(leftPath, dualView.PanePath(0));
        Assert.Equal("other.jpg", Path.GetFileName(dualView.PanePath(1)));

        window.KeyPressQwerty(PhysicalKey.D, RawInputModifiers.None);
        await WaitUntilAsync(() =>
            window.GetVisualDescendants().OfType<DualCanvasView>().All(view => !view.IsVisible) &&
            window.GetVisualDescendants().OfType<ImageViewer>().First().Source is not null);
    }

    /// <summary>
    /// A pane header is half a window wide, so it drops the pixel size before the colour
    /// mode; at the widest it shows both.
    /// </summary>
    [Theory]
    [InlineData(true, true, "64 × 32 · CMYK")]
    [InlineData(false, true, "CMYK")]
    [InlineData(true, false, "64 × 32")]
    [InlineData(false, false, "")]
    public void Dual_pane_meta_drops_the_size_before_the_colour_mode(
        bool showDimensions,
        bool showColorMode,
        string expected)
    {
        var metadata = ImageDecoder.ReadMetadata(
            Path.Combine(AppContext.BaseDirectory, "Assets", "cmyk.jpg"));

        var text = DualCanvasView.FormatPaneFileMeta(metadata, showDimensions, showColorMode);

        Assert.Equal(expected, text);
    }

    [AvaloniaFact]
    public async Task Dual_view_pane_header_reports_the_colour_mode()
    {
        using var fixture = new WindowFixture("cmyk.jpg");
        var window = fixture.Window;
        var viewModel = Assert.IsType<MainWindowViewModel>(window.DataContext);
        window.Show();
        await WaitUntilAsync(() => window.IsVisible && viewModel.HasImage);

        window.KeyPressQwerty(PhysicalKey.D, RawInputModifiers.None);

        // The pane has to be laid out before its header exists, and the load continues on a
        // background task, so wait for the text itself: querying the tree as soon as the
        // path appears is a race that a fast runner wins and a slower one loses.
        DualCanvasView? dualView = null;
        await WaitUntilAsync(() =>
        {
            dualView = window.GetVisualDescendants().OfType<DualCanvasView>()
                .FirstOrDefault(view => view.IsVisible && view.PanePath(0)?.EndsWith("cmyk.jpg") == true);
            return dualView is not null && PaneHeaderSays(dualView, "CMYK");
        });

        Assert.NotNull(dualView);
        Assert.True(PaneHeaderSays(dualView, "CMYK"), "the pane header should report CMYK");
    }

    private static bool PaneHeaderSays(DualCanvasView dualView, string expected) =>
        dualView.GetVisualDescendants()
            .OfType<TextBlock>()
            .Where(text => text.Classes.Contains("chrome-meta") && text.Text is not null)
            .Any(text => text.Text!.Contains(expected, StringComparison.Ordinal));

    [AvaloniaFact]
    public async Task Dual_view_plays_an_animated_gif_in_its_pane()
    {
        using var fixture = new WindowFixture("animated.gif");
        var window = fixture.Window;
        var viewModel = Assert.IsType<MainWindowViewModel>(window.DataContext);
        window.Show();
        await WaitUntilAsync(() => window.IsVisible && viewModel.HasImage);

        window.KeyPressQwerty(PhysicalKey.D, RawInputModifiers.None);
        await WaitUntilAsync(() =>
            window.GetVisualDescendants().OfType<DualCanvasView>()
                .Any(dual => dual.IsVisible && dual.PanePath(0)?.EndsWith("animated.gif") == true &&
                             dual.GetVisualDescendants().OfType<ImageViewer>().Any(viewer => viewer.Source is not null)));

        var dualView = window.GetVisualDescendants().OfType<DualCanvasView>().Single(view => view.IsVisible);
        var firstViewer = dualView.GetVisualDescendants().OfType<ImageViewer>().First();
        var first = firstViewer.Source;
        Assert.NotNull(first);
        await WaitUntilAsync(() => !ReferenceEquals(first, firstViewer.Source), 3_000);
    }

    [AvaloniaFact]
    public async Task Dual_view_button_is_available_in_single_view()
    {
        using var fixture = new WindowFixture();
        var window = fixture.Window;
        var viewModel = Assert.IsType<MainWindowViewModel>(window.DataContext);
        window.Show();
        await WaitUntilAsync(() => window.IsVisible && viewModel.HasImage);

        var button = window.GetVisualDescendants().OfType<Button>()
            .Single(candidate => Equals(ToolTip.GetTip(candidate), "Dual view (D)"));
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await WaitUntilAsync(() =>
            window.GetVisualDescendants().OfType<DualCanvasView>().Any(view => view.IsVisible));
    }

    [AvaloniaFact]
    public async Task Dual_view_shows_an_empty_right_canvas_when_the_folder_has_one_image()
    {
        using var fixture = new WindowFixture(includeSecondImage: false);
        var window = fixture.Window;
        var viewModel = Assert.IsType<MainWindowViewModel>(window.DataContext);
        window.Show();
        await WaitUntilAsync(() => window.IsVisible && viewModel.HasImage);

        window.KeyPressQwerty(PhysicalKey.D, RawInputModifiers.None);
        await WaitUntilAsync(() =>
            window.GetVisualDescendants().OfType<DualCanvasView>().Any(view => view.IsVisible));

        var dualView = window.GetVisualDescendants().OfType<DualCanvasView>().Single(view => view.IsVisible);
        // The right canvas starts empty and its card appears once the initial
        // dual-view load finishes, which is not the same moment the view shows.
        await WaitUntilAsync(() => dualView.GetVisualDescendants().OfType<Border>()
            .Any(border => border.Classes.Contains("dual-empty-card") && border.IsVisible));
        Assert.Null(dualView.PanePath(1));
        Assert.Contains(
            dualView.GetVisualDescendants().OfType<Border>(),
            border => border.Classes.Contains("dual-empty-card") && border.IsVisible);

        window.KeyPressQwerty(PhysicalKey.C, RawInputModifiers.None);
        await WaitUntilAsync(() => dualView.GetVisualDescendants().OfType<Border>()
            .Any(border => border.Classes.Contains("dual-filmstrip") && border.IsVisible));

        Assert.DoesNotContain(
            dualView.GetVisualDescendants().OfType<Border>(),
            border => border.Classes.Contains("dual-film-empty") && border.IsVisible);
        var bHalf = dualView.GetVisualDescendants().OfType<Border>()
            .Single(border => border.Classes.Contains("dual-film-half") && border.Classes.Contains("b"));
        Assert.Contains(
            bHalf.GetVisualDescendants().OfType<Border>(),
            border => border.Classes.Contains("dual-film-badge") && border.Classes.Contains("b"));
        Assert.DoesNotContain(
            bHalf.GetVisualDescendants().OfType<Button>(),
            button => button.Classes.Contains("dual-film-empty-button") && button.IsEffectivelyVisible);
    }

    [AvaloniaFact]
    public async Task Dual_panels_follow_the_active_canvas()
    {
        using var fixture = new WindowFixture();
        var window = fixture.Window;
        var viewModel = Assert.IsType<MainWindowViewModel>(window.DataContext);
        window.Show();
        await WaitUntilAsync(() => window.IsVisible && viewModel.HasImage);

        window.KeyPressQwerty(PhysicalKey.D, RawInputModifiers.None);
        await WaitUntilAsync(() =>
            window.GetVisualDescendants().OfType<DualCanvasView>().Any(view => view.IsVisible));
        var dualView = window.GetVisualDescendants().OfType<DualCanvasView>().Single(view => view.IsVisible);
        // DualCanvasView is visible before InitializeAsync finishes; wait for both
        // panes and the initial active state before exercising focus and Tab.
        await WaitUntilAsync(() =>
            Path.GetFileName(dualView.PanePath(0)) == "a.jpg" &&
            Path.GetFileName(dualView.PanePath(1)) == "b.jpg" &&
            dualView.ActiveIndex == 0);

        window.KeyPressQwerty(PhysicalKey.C, RawInputModifiers.None);
        await WaitUntilAsync(() => dualView.GetVisualDescendants().OfType<Border>()
            .Any(border => border.Classes.Contains("dual-filmstrip") && border.IsVisible));
        var halves = dualView.GetVisualDescendants().OfType<Border>()
            .Where(border => border.Classes.Contains("dual-film-half"))
            .ToList();
        Assert.Equal(2, halves.Count);
        Assert.Single(halves, half => half.Classes.Contains("active"));

        dualView.Focus();
        window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
        await WaitUntilAsync(() => dualView.ActiveIndex == 1);
        window.KeyPressQwerty(PhysicalKey.I, RawInputModifiers.None);
        await WaitUntilAsync(() => dualView.GetVisualDescendants().OfType<Border>()
            .Any(border => border.Classes.Contains("info-overlay") && border.IsVisible));

        Assert.DoesNotContain(
            dualView.GetVisualDescendants().OfType<Border>(),
            border => border.Classes.Contains("dual-filmstrip") && border.IsVisible);
        Assert.Contains(
            dualView.GetVisualDescendants().OfType<Button>(),
            button => button.Classes.Contains("dual-tab") &&
                      button.Classes.Contains("b") &&
                      button.Classes.Contains("active"));
    }

    [AvaloniaFact]
    public async Task Filmstrip_is_disabled_when_both_canvases_are_empty()
    {
        using var fixture = new WindowFixture(openInitialImage: false);
        var window = fixture.Window;
        window.Show();
        await WaitUntilAsync(() => window.IsVisible);

        window.KeyPressQwerty(PhysicalKey.D, RawInputModifiers.None);
        await WaitUntilAsync(() =>
            window.GetVisualDescendants().OfType<DualCanvasView>().Any(view => view.IsVisible));
        var dualView = window.GetVisualDescendants().OfType<DualCanvasView>().Single(view => view.IsVisible);
        Assert.Null(dualView.PanePath(0));
        Assert.Null(dualView.PanePath(1));

        var filmstripButton = dualView.GetVisualDescendants().OfType<Button>()
            .First(button => Equals(ToolTip.GetTip(button), "Filmstrip"));
        Assert.False(filmstripButton.IsEnabled);

        window.KeyPressQwerty(PhysicalKey.C, RawInputModifiers.None);
        await Task.Delay(100);
        Assert.DoesNotContain(
            dualView.GetVisualDescendants().OfType<Border>(),
            border => border.Classes.Contains("dual-filmstrip") && border.IsVisible);
    }

    [AvaloniaFact]
    public async Task Per_pane_navigation_buttons_target_their_canvas()
    {
        using var fixture = new WindowFixture();
        var window = fixture.Window;
        var viewModel = Assert.IsType<MainWindowViewModel>(window.DataContext);
        window.Show();
        await WaitUntilAsync(() => window.IsVisible && viewModel.HasImage);

        window.KeyPressQwerty(PhysicalKey.D, RawInputModifiers.None);
        await WaitUntilAsync(() =>
            window.GetVisualDescendants().OfType<DualCanvasView>().Any(view => view.IsVisible));
        var dualView = window.GetVisualDescendants().OfType<DualCanvasView>().Single(view => view.IsVisible);
        // IsVisible is set before DualCanvasView.InitializeAsync finishes; wait for the
        // first pane's initial image so the next-pane button has something to page.
        await WaitUntilAsync(() => Path.GetFileName(dualView.PanePath(0)) == "a.jpg");

        var buttons = dualView.GetVisualDescendants().OfType<Button>()
            .Where(button => button.Classes.Contains("dual-pane-nav-button"))
            .ToList();
        Assert.Equal(4, buttons.Count);
        var aNext = buttons.Single(button =>
            button.Classes.Contains("a") && button.Classes.Contains("next"));
        aNext.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await WaitUntilAsync(() => Path.GetFileName(dualView.PanePath(0)) == "b.jpg");
        Assert.Equal(0, dualView.ActiveIndex);
    }

    [AvaloniaFact]
    public async Task Right_canvas_header_stays_clear_of_the_window_controls_at_the_default_width()
    {
        using var fixture = new WindowFixture();
        var window = fixture.Window;
        window.Width = 1240;
        window.Height = 860;
        var viewModel = Assert.IsType<MainWindowViewModel>(window.DataContext);
        window.Show();
        await WaitUntilAsync(() => window.IsVisible && viewModel.HasImage);

        window.KeyPressQwerty(PhysicalKey.D, RawInputModifiers.None);
        await WaitUntilAsync(() =>
            window.GetVisualDescendants().OfType<DualCanvasView>().Any(view => view.IsVisible));
        var dualView = window.GetVisualDescendants().OfType<DualCanvasView>().Single(view => view.IsVisible);
        var header = dualView.GetVisualDescendants().OfType<StackPanel>()
            .Single(panel => panel.Classes.Contains("dual-pane-header") && panel.Classes.Contains("b"));
        // Wait for the page counter to be populated so the header is measured at
        // its final width instead of the empty placeholder width.
        await WaitUntilAsync(() => dualView.GetVisualDescendants().OfType<TextBlock>()
            .Any(text => text.Text == "02 / 02"));
        dualView.UpdateLayout();

        var headerRight = header.TranslatePoint(new Point(header.Bounds.Width, 0), window);
        Assert.NotNull(headerRight);
        var maximize = window.GetVisualDescendants().OfType<Button>()
            .Single(button => Equals(button.Tag, "L.Maximize"));
        if (OperatingSystem.IsWindows())
        {
            var maximizeLeft = maximize.TranslatePoint(new Point(0, 0), window);
            Assert.NotNull(maximizeLeft);
            Assert.True(headerRight.Value.X <= maximizeLeft.Value.X,
                $"B header ends at {headerRight.Value.X}, Maximize starts at {maximizeLeft.Value.X}");
        }
        else
        {
            // Only Windows draws the caption row inside the client area; other
            // platforms use native decorations, so the header cannot reach them.
            Assert.False(maximize.IsEffectivelyVisible);
            Assert.True(headerRight.Value.X <= window.Bounds.Width,
                $"B header ends at {headerRight.Value.X}, window ends at {window.Bounds.Width}");
        }

        Assert.Contains(
            dualView.GetVisualDescendants().OfType<TextBlock>(),
            text => text.Text == "02 / 02" && text.IsEffectivelyVisible);
    }

    [AvaloniaFact]
    public async Task File_chip_is_capped_and_header_tooltips_show_full_names()
    {
        using var fixture = new WindowFixture();
        var window = fixture.Window;
        window.Width = 1920;
        window.Height = 1080;
        var viewModel = Assert.IsType<MainWindowViewModel>(window.DataContext);
        window.Show();
        await WaitUntilAsync(() => window.IsVisible && viewModel.HasImage);

        window.KeyPressQwerty(PhysicalKey.D, RawInputModifiers.None);
        await WaitUntilAsync(() =>
            window.GetVisualDescendants().OfType<DualCanvasView>().Any(view => view.IsVisible));
        var dualView = window.GetVisualDescendants().OfType<DualCanvasView>().Single(view => view.IsVisible);
        var fileChip = dualView.GetVisualDescendants().OfType<Border>()
            .Single(border => border.Classes.Contains("dual-file-chip") && border.Classes.Contains("b"));
        var folderChip = dualView.GetVisualDescendants().OfType<Border>()
            .Single(border => border.Classes.Contains("dual-folder-chip") && border.Classes.Contains("b"));
        // The tooltips are assigned when the header applies its responsive layout,
        // which can run after the dual view first becomes visible.
        await WaitUntilAsync(() => ToolTip.GetTip(fileChip) is not null);
        fileChip.UpdateLayout();

        Assert.True(fileChip.Bounds.Width <= 341,
            $"File chip should cap at 340 px, got {fileChip.Bounds.Width}");
        Assert.Equal("b.jpg", ToolTip.GetTip(fileChip));
        Assert.False(string.IsNullOrWhiteSpace(ToolTip.GetTip(folderChip) as string));
    }

    [AvaloniaFact]
    public async Task Pane_menu_primary_item_is_not_hovered_by_default_and_hovers_on_pointer()
    {
        using var fixture = new WindowFixture();
        var window = fixture.Window;
        var viewModel = Assert.IsType<MainWindowViewModel>(window.DataContext);
        window.Show();
        await WaitUntilAsync(() => window.IsVisible && viewModel.HasImage);

        window.KeyPressQwerty(PhysicalKey.D, RawInputModifiers.None);
        await WaitUntilAsync(() =>
            window.GetVisualDescendants().OfType<DualCanvasView>().Any(view => view.IsVisible));
        var dualView = window.GetVisualDescendants().OfType<DualCanvasView>().Single(view => view.IsVisible);

        window.KeyPressQwerty(PhysicalKey.F10, RawInputModifiers.Shift);
        await WaitUntilAsync(() => dualView.GetVisualDescendants().OfType<Border>()
            .Any(border => border.Classes.Contains("dual-menu") && border.IsVisible));
        var primary = dualView.GetVisualDescendants().OfType<Button>()
            .Single(button => button.Classes.Contains("dual-menu-item") && button.Classes.Contains("primary"));
        Assert.DoesNotContain("hover", primary.Classes);

        var point = primary.TranslatePoint(
            new Point(primary.Bounds.Width / 2, primary.Bounds.Height / 2), window);
        Assert.NotNull(point);
        window.MouseMove(point.Value);
        await WaitUntilAsync(() => primary.Classes.Contains("hover"));
        Assert.True(primary.IsPointerOver);
        var application = Assert.IsAssignableFrom<Application>(Application.Current);
        Assert.True(application.TryGetResource("TealTint", application.ActualThemeVariant, out var themed));
        var expected = Assert.IsAssignableFrom<ISolidColorBrush>(themed);
        Assert.Equal(expected.Color,
            Assert.IsAssignableFrom<ISolidColorBrush>(primary.Background).Color);
    }

    [AvaloniaFact]
    public async Task ShiftF10_opens_and_escape_closes_the_active_pane_menu()
    {
        using var fixture = new WindowFixture();
        var window = fixture.Window;
        var viewModel = Assert.IsType<MainWindowViewModel>(window.DataContext);
        window.Show();
        await WaitUntilAsync(() => window.IsVisible && viewModel.HasImage);

        window.KeyPressQwerty(PhysicalKey.D, RawInputModifiers.None);
        await WaitUntilAsync(() =>
            window.GetVisualDescendants().OfType<DualCanvasView>().Any(view => view.IsVisible));
        var dualView = window.GetVisualDescendants().OfType<DualCanvasView>().Single(view => view.IsVisible);

        window.KeyPressQwerty(PhysicalKey.F10, RawInputModifiers.Shift);
        await WaitUntilAsync(() => dualView.GetVisualDescendants().OfType<Border>()
            .Any(border => border.Classes.Contains("dual-menu") && border.IsVisible));

        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        await WaitUntilAsync(() => !dualView.GetVisualDescendants().OfType<Border>()
            .Any(border => border.Classes.Contains("dual-menu") && border.IsVisible));
    }

    [AvaloniaFact]
    public async Task Escape_exits_fullscreen_before_leaving_dual_view()
    {
        using var fixture = new WindowFixture();
        var window = fixture.Window;
        var viewModel = Assert.IsType<MainWindowViewModel>(window.DataContext);
        window.Show();
        await WaitUntilAsync(() => window.IsVisible && viewModel.HasImage);

        window.KeyPressQwerty(PhysicalKey.D, RawInputModifiers.None);
        await WaitUntilAsync(() =>
            window.GetVisualDescendants().OfType<DualCanvasView>().Any(view => view.IsVisible));

        window.KeyPressQwerty(PhysicalKey.F11, RawInputModifiers.None);
        await WaitUntilAsync(() => viewModel.IsFullscreen);
        var dualView = window.GetVisualDescendants().OfType<DualCanvasView>().Single(view => view.IsVisible);

        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        await WaitUntilAsync(() => !viewModel.IsFullscreen);
        Assert.True(dualView.IsVisible);

        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        await WaitUntilAsync(() => !dualView.IsVisible);
    }

    [AvaloniaFact]
    public async Task Delete_key_confirms_then_advances_to_the_next_image()
    {
        using var fixture = new WindowFixture();
        var window = fixture.Window;
        var viewModel = Assert.IsType<MainWindowViewModel>(window.DataContext);
        string? promptedPath = null;
        string? promptedPane = null;
        window.TrashConfirmationOverride = (path, _, _, paneLabel) =>
        {
            promptedPath = path;
            promptedPane = paneLabel;
            File.Delete(path);
            return Task.FromResult(true);
        };
        window.Show();
        await WaitUntilAsync(() => window.IsVisible && viewModel.HasImage);
        var first = viewModel.CurrentFilePath;
        Assert.NotNull(first);

        window.KeyPressQwerty(PhysicalKey.Delete, RawInputModifiers.None);

        await WaitUntilAsync(() =>
            viewModel.Images.Count == 1 &&
            viewModel.TitleFileName == "b.jpg" &&
            viewModel.TransientMessageSuccess);
        Assert.Equal(first, promptedPath);
        Assert.Null(promptedPane);
        Assert.False(File.Exists(first));
        Assert.EndsWith("b.jpg", viewModel.CurrentFilePath, StringComparison.Ordinal);
        Assert.True(viewModel.TransientMessageSuccess);
    }

    [AvaloniaFact]
    public async Task The_context_menu_offers_move_to_trash_with_the_delete_key()
    {
        using var fixture = new WindowFixture();
        var window = fixture.Window;
        var viewModel = Assert.IsType<MainWindowViewModel>(window.DataContext);
        window.TrashConfirmationOverride = (path, _, _, _) =>
        {
            File.Delete(path);
            return Task.FromResult(true);
        };
        window.Show();
        await WaitUntilAsync(() => window.IsVisible && viewModel.HasImage);
        Dispatcher.UIThread.RunJobs();

        var canvas = window.GetVisualDescendants().OfType<Border>()
            .Single(border => border.Classes.Contains("canvas"));
        window.MouseDown(new Point(300, 260), MouseButton.Right);
        window.MouseUp(new Point(300, 260), MouseButton.Right);
        Dispatcher.UIThread.RunJobs();

        var menu = Assert.IsType<ContextMenu>(canvas.ContextMenu);
        var localization = fixture.Services.Localization;
        var item = menu.Items.OfType<MenuItem>()
            .Single(candidate =>
                candidate.Header as string ==
                localization.Format("L.MoveToTrash", localization.TrashName));
        Assert.True(item.IsEnabled);
        var gesture = Assert.IsType<KeyGesture>(item.InputGesture);
        Assert.Equal(OperatingSystem.IsMacOS() ? Key.Back : Key.Delete, gesture.Key);

        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));

        await WaitUntilAsync(() =>
            viewModel.Images.Count == 1 &&
            viewModel.TitleFileName == "b.jpg" &&
            viewModel.TransientMessageSuccess);
        Assert.True(viewModel.TransientMessageSuccess);
    }

    [AvaloniaFact]
    public async Task The_context_menu_uses_the_rounded_surface_and_colored_hover_states()
    {
        foreach (var (mode, menuSurface, hover, dangerSoft, dangerInk) in new[]
                 {
                     (ThemeService.LightMode, "#FFFFFF", "#EFF1F4", "#FFF1ED", "#B23A2B"),
                     (ThemeService.PaperMode, "#FBFAF7", "#F3EEE5", "#FFF3EF", "#B23A2B"),
                     (ThemeService.DarkMode, "#1B222B", "#26313C", "#3A2620", "#FF8E79")
                 })
        {
            using var fixture = new WindowFixture();
            var window = fixture.Window;
            var viewModel = Assert.IsType<MainWindowViewModel>(window.DataContext);
            fixture.Services.SetTheme(mode);
            window.Show();
            await WaitUntilAsync(() => window.IsVisible && viewModel.HasImage);
            Dispatcher.UIThread.RunJobs();

            var canvas = window.GetVisualDescendants().OfType<Border>()
                .Single(border => border.Classes.Contains("canvas"));
            window.MouseDown(new Point(300, 260), MouseButton.Right);
            window.MouseUp(new Point(300, 260), MouseButton.Right);
            Dispatcher.UIThread.RunJobs();

            var menu = Assert.IsType<ContextMenu>(canvas.ContextMenu);
            Assert.Equal(new CornerRadius(12), menu.CornerRadius);
            Assert.Equal(new Thickness(6), menu.Padding);
            Assert.Equal(292, menu.MinWidth);
            Assert.Equal(Color.Parse(menuSurface),
                Assert.IsAssignableFrom<ISolidColorBrush>(menu.Background).Color);

            var normal = menu.Items.OfType<MenuItem>()
                .Single(item => item.Header as string == "Show in folder");
            var danger = menu.Items.OfType<MenuItem>()
                .Single(item => item.Classes.Contains("danger"));
            Assert.Equal(new CornerRadius(6), normal.CornerRadius);
            Assert.Equal(
                fixture.Services.Localization.Format("L.MoveToTrash", fixture.Services.Localization.TrashName),
                danger.Header);

            normal.IsSelected = true;
            Dispatcher.UIThread.RunJobs();
            var normalRoot = normal.GetVisualDescendants().OfType<Border>()
                .Single(border => border.Name == "PART_LayoutRoot");
            Assert.Equal(Color.Parse(hover),
                Assert.IsAssignableFrom<ISolidColorBrush>(normalRoot.Background).Color);

            normal.IsSelected = false;
            danger.IsSelected = true;
            Dispatcher.UIThread.RunJobs();
            var dangerRoot = danger.GetVisualDescendants().OfType<Border>()
                .Single(border => border.Name == "PART_LayoutRoot");
            Assert.Equal(Color.Parse(dangerSoft),
                Assert.IsAssignableFrom<ISolidColorBrush>(dangerRoot.Background).Color);
            var dangerHeader = danger.GetVisualDescendants().OfType<ContentPresenter>()
                .Single(presenter => presenter.Name == "PART_HeaderPresenter");
            Assert.Equal(Color.Parse(dangerInk),
                Assert.IsAssignableFrom<ISolidColorBrush>(dangerHeader.Foreground).Color);
            var shortcut = danger.GetVisualDescendants().OfType<TextBlock>()
                .Single(text => text.Name == "PART_InputGestureText");
            Assert.Equal(Color.Parse(dangerInk),
                Assert.IsAssignableFrom<ISolidColorBrush>(shortcut.Foreground).Color);
            // The menu template formats Key.Back as "Backspace" on macOS, while
            // KeyGesture.ToString() alone uses the shorter "Back".
            Assert.Equal(OperatingSystem.IsMacOS() ? "Cmd+Backspace" : "Delete", shortcut.Text);

            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task Cancelling_the_delete_prompt_keeps_the_current_image()
    {
        using var fixture = new WindowFixture();
        var window = fixture.Window;
        var viewModel = Assert.IsType<MainWindowViewModel>(window.DataContext);
        var calls = 0;
        string? first = null;
        window.TrashConfirmationOverride = (path, _, _, _) =>
        {
            calls++;
            return Task.FromResult(false);
        };
        window.Show();
        await WaitUntilAsync(() => window.IsVisible && viewModel.HasImage);
        first = viewModel.CurrentFilePath;

        window.KeyPressQwerty(PhysicalKey.Delete, RawInputModifiers.None);

        await WaitUntilAsync(() => calls == 1);
        Assert.Equal(2, viewModel.Images.Count);
        Assert.Equal(first, viewModel.CurrentFilePath);
        Assert.True(File.Exists(first));
        Assert.False(viewModel.TransientMessageSuccess);
    }

    [AvaloniaFact]
    public async Task Delete_key_in_dual_view_targets_the_active_pane_and_syncs_a_shared_folder()
    {
        using var fixture = new WindowFixture();
        var window = fixture.Window;
        var viewModel = Assert.IsType<MainWindowViewModel>(window.DataContext);
        window.Show();
        await WaitUntilAsync(() => window.IsVisible && viewModel.HasImage);
        window.KeyPressQwerty(PhysicalKey.D, RawInputModifiers.None);
        await WaitUntilAsync(() =>
            window.GetVisualDescendants().OfType<DualCanvasView>().Any(view => view.IsVisible));
        var dualView = window.GetVisualDescendants().OfType<DualCanvasView>()
            .Single(view => view.IsVisible);
        await WaitUntilAsync(() =>
            dualView.PanePath(0)?.EndsWith("a.jpg", StringComparison.Ordinal) == true &&
            dualView.PanePath(1)?.EndsWith("b.jpg", StringComparison.Ordinal) == true);

        string? promptedPane = null;
        window.TrashConfirmationOverride = (path, _, _, paneLabel) =>
        {
            promptedPane = paneLabel;
            File.Delete(path);
            return Task.FromResult(true);
        };

        window.KeyPressQwerty(PhysicalKey.Delete, RawInputModifiers.None);

        await WaitUntilAsync(() =>
            dualView.PanePath(0)?.EndsWith("b.jpg", StringComparison.Ordinal) == true &&
            viewModel.TransientMessageSuccess);
        Assert.Equal("A", promptedPane);
        Assert.EndsWith("b.jpg", dualView.PanePath(1), StringComparison.Ordinal);
        Assert.True(viewModel.TransientMessageSuccess);
    }

    [AvaloniaFact]
    public async Task Dual_pane_menu_offers_move_to_trash_and_runs_the_same_flow()
    {
        using var fixture = new WindowFixture();
        var window = fixture.Window;
        var viewModel = Assert.IsType<MainWindowViewModel>(window.DataContext);
        window.TrashConfirmationOverride = (path, _, _, _) =>
        {
            File.Delete(path);
            return Task.FromResult(true);
        };
        window.Show();
        await WaitUntilAsync(() => window.IsVisible && viewModel.HasImage);
        window.KeyPressQwerty(PhysicalKey.D, RawInputModifiers.None);
        await WaitUntilAsync(() =>
            window.GetVisualDescendants().OfType<DualCanvasView>().Any(view => view.IsVisible));
        var dualView = window.GetVisualDescendants().OfType<DualCanvasView>()
            .Single(view => view.IsVisible);
        await WaitUntilAsync(() =>
            dualView.PanePath(0)?.EndsWith("a.jpg", StringComparison.Ordinal) == true);
        await WaitUntilAsync(() => dualView.CanDeleteActivePane);

        window.KeyPressQwerty(PhysicalKey.F10, RawInputModifiers.Shift);
        await WaitUntilAsync(() => dualView.GetVisualDescendants().OfType<Border>()
            .Any(border => border.Classes.Contains("dual-menu") && border.IsVisible));
        var menu = dualView.GetVisualDescendants().OfType<Border>()
            .Single(border => border.Classes.Contains("dual-menu") && border.IsVisible);
        var localization = fixture.Services.Localization;
        var label = localization.Format("L.MoveToTrash", localization.TrashName);
        var moveButton = menu.GetVisualDescendants().OfType<Button>()
            .FirstOrDefault(button => button.GetVisualDescendants().OfType<TextBlock>()
                .Any(text => text.Text == label));

        Assert.NotNull(moveButton);
        Assert.True(moveButton!.IsEnabled);
        Assert.Contains("danger", moveButton.Classes);
        moveButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        await WaitUntilAsync(() =>
            dualView.PanePath(0)?.EndsWith("b.jpg", StringComparison.Ordinal) == true &&
            viewModel.TransientMessageSuccess);
        Assert.Equal("b.jpg", Path.GetFileName(dualView.PanePath(1)));
        Assert.True(viewModel.TransientMessageSuccess);
    }

    [AvaloniaFact]
    public async Task Minimal_mode_hides_chrome_and_M_or_Escape_restores_it()
    {
        using var fixture = new WindowFixture();
        var window = fixture.Window;
        var viewModel = Assert.IsType<MainWindowViewModel>(window.DataContext);
        window.Show();
        await WaitUntilAsync(() => window.IsVisible && viewModel.HasImage);
        Dispatcher.UIThread.RunJobs();

        var normalDecorations = OperatingSystem.IsWindows()
            ? SystemDecorations.BorderOnly
            : SystemDecorations.Full;
        Assert.Equal(normalDecorations, window.SystemDecorations);
        var minimalButton = FindMinimalButton(window);
        var dock = FindDock(window);
        var hint = FindMinimalHint(window);
        var canvas = window.GetVisualDescendants().OfType<Border>()
            .Single(border => border.Classes.Contains("canvas"));
        var paddingBefore = canvas.Padding;
        Assert.True(minimalButton.IsEffectivelyVisible);
        Assert.True(dock.IsEffectivelyVisible);
        Assert.False(hint.IsEffectivelyVisible);

        minimalButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        await WaitUntilAsync(() => window.IsMinimalMode);
        Dispatcher.UIThread.RunJobs();
        Assert.True(fixture.Services.Settings.MinimalMode);
        Assert.Equal(SystemDecorations.None, window.SystemDecorations);
        Assert.False(dock.IsEffectivelyVisible);
        Assert.DoesNotContain(
            window.GetVisualDescendants().OfType<Border>()
                .Where(border => border.Classes.Contains("overlay-chip")),
            border => border.IsEffectivelyVisible);
        Assert.DoesNotContain(
            window.GetVisualDescendants().OfType<Button>()
                .Where(button => button.Classes.Contains("window-tool")),
            button => button.IsEffectivelyVisible);
        var navHost = Assert.IsType<Grid>(window.GetVisualDescendants().OfType<Button>()
            .Single(button => ToolTip.GetTip(button) as string == "Previous image").Parent);
        Assert.Equal(0, navHost.Opacity);
        Assert.False(navHost.IsHitTestVisible);
        Assert.Equal(paddingBefore, canvas.Padding);
        Assert.True(hint.IsEffectivelyVisible);
        var dragRegion = window.GetVisualDescendants().OfType<Border>()
            .Single(border => border.Name == "TitleDragRegion");
        Assert.True(dragRegion.IsVisible);
        var resizeHandles = window.GetVisualDescendants().OfType<Border>()
            .Where(border => border.Tag is WindowEdge)
            .ToList();
        Assert.Equal(8, resizeHandles.Count);
        await WaitUntilAsync(() =>
            resizeHandles.All(handle =>
                handle.IsVisible && handle.Bounds.Width > 0 && handle.Bounds.Height > 0));
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        var width = window.Bounds.Width;
        var height = window.Bounds.Height;
        await WaitUntilAsync(() =>
            window.InputHitTest(new Point(3, height / 2)) is Border { Tag: WindowEdge.West });
        Assert.Equal(WindowEdge.West,
            Assert.IsType<Border>(window.InputHitTest(new Point(3, height / 2))).Tag);
        Assert.Equal(WindowEdge.East,
            Assert.IsType<Border>(window.InputHitTest(new Point(width - 3, height / 2))).Tag);
        Assert.Equal(WindowEdge.North,
            Assert.IsType<Border>(window.InputHitTest(new Point(width / 2, 3))).Tag);
        Assert.Equal(WindowEdge.South,
            Assert.IsType<Border>(window.InputHitTest(new Point(width / 2, height - 3))).Tag);
        Assert.Equal(WindowEdge.NorthWest,
            Assert.IsType<Border>(window.InputHitTest(new Point(3, 3))).Tag);
        Assert.Equal(WindowEdge.NorthEast,
            Assert.IsType<Border>(window.InputHitTest(new Point(width - 3, 3))).Tag);
        Assert.Equal(WindowEdge.SouthWest,
            Assert.IsType<Border>(window.InputHitTest(new Point(3, height - 3))).Tag);
        Assert.Equal(WindowEdge.SouthEast,
            Assert.IsType<Border>(window.InputHitTest(new Point(width - 3, height - 3))).Tag);
        Assert.NotSame(
            window.InputHitTest(new Point(width - 3, height / 2)),
            window.InputHitTest(new Point(width / 2, height / 2)));
        Assert.Same(dragRegion,
            window.InputHitTest(new Point(width / 2, 24)));
        window.MouseMove(new Point(width / 2, height / 2));
        await Task.Delay(60);
        Dispatcher.UIThread.RunJobs();
        Assert.False(dock.IsEffectivelyVisible);
        Assert.DoesNotContain(
            window.GetVisualDescendants().OfType<Border>()
                .Where(border => border.Classes.Contains("overlay-chip")),
            border => border.IsEffectivelyVisible);
        Assert.True(viewModel.HasImage);
        Assert.Equal(0, viewModel.CurrentIndex);

        window.KeyPressQwerty(PhysicalKey.M, RawInputModifiers.None);

        await WaitUntilAsync(() => !window.IsMinimalMode);
        Dispatcher.UIThread.RunJobs();
        Assert.False(fixture.Services.Settings.MinimalMode);
        Assert.Equal(normalDecorations, window.SystemDecorations);
        Assert.Equal(paddingBefore, canvas.Padding);
        Assert.True(FindDock(window).IsEffectivelyVisible);
        Assert.True(FindMinimalButton(window).IsEffectivelyVisible);
        Assert.Contains(
            window.GetVisualDescendants().OfType<Border>()
                .Where(border => border.Classes.Contains("overlay-chip")),
            border => border.IsEffectivelyVisible);
        if (OperatingSystem.IsWindows())
        {
            Assert.Contains(
                window.GetVisualDescendants().OfType<Button>()
                    .Where(button => button.Classes.Contains("window-tool")),
                button => button.IsEffectivelyVisible);
        }
        Assert.False(hint.IsEffectivelyVisible);

        window.KeyPressQwerty(PhysicalKey.M, RawInputModifiers.None);
        await WaitUntilAsync(() => window.IsMinimalMode);
        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        await WaitUntilAsync(() => !window.IsMinimalMode);
        Assert.False(fixture.Services.Settings.MinimalMode);
    }

    [AvaloniaFact]
    public async Task Minimal_mode_starts_persisted_shows_the_exit_hint_and_then_fades_it()
    {
        using var fixture = new WindowFixture(minimalMode: true);
        var window = fixture.Window;
        var viewModel = Assert.IsType<MainWindowViewModel>(window.DataContext);
        window.Show();

        await WaitUntilAsync(() => window.IsVisible && window.IsMinimalMode && viewModel.HasImage);
        Dispatcher.UIThread.RunJobs();
        var hint = FindMinimalHint(window);
        await WaitUntilAsync(() => hint.IsEffectivelyVisible);
        Assert.False(FindDock(window).IsEffectivelyVisible);
        Assert.Equal(SystemDecorations.None, window.SystemDecorations);
        Assert.True(fixture.Services.Settings.MinimalMode);

        await WaitUntilAsync(() => !hint.IsEffectivelyVisible, 5_000);
        Assert.True(window.IsMinimalMode);
        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        await WaitUntilAsync(() => !window.IsMinimalMode);
        Assert.False(fixture.Services.Settings.MinimalMode);
    }

    [AvaloniaFact]
    public async Task Minimal_mode_switch_in_settings_is_live_and_persisted()
    {
        using var fixture = new WindowFixture();
        var window = fixture.Window;
        var viewModel = Assert.IsType<MainWindowViewModel>(window.DataContext);
        window.Show();
        await WaitUntilAsync(() => window.IsVisible && viewModel.HasImage);
        Dispatcher.UIThread.RunJobs();

        var settingsWindow = new SettingsWindow(fixture.Services, minimalModeAvailable: true);
        settingsWindow.Show();
        Dispatcher.UIThread.RunJobs();
        var settings = Assert.IsType<SettingsViewModel>(settingsWindow.DataContext);
        try
        {
            Assert.True(settings.IsMinimalModeAvailable);
            Assert.False(settings.MinimalMode);

            settings.MinimalMode = true;
            Dispatcher.UIThread.RunJobs();
            await WaitUntilAsync(() => window.IsMinimalMode);
            Assert.True(fixture.Services.Settings.MinimalMode);
            Assert.False(FindDock(window).IsEffectivelyVisible);
            Assert.False(FindMinimalHint(window).IsEffectivelyVisible);

            settings.MinimalMode = false;
            Dispatcher.UIThread.RunJobs();
            await WaitUntilAsync(() => !window.IsMinimalMode);
            Assert.False(fixture.Services.Settings.MinimalMode);
            Assert.True(FindDock(window).IsEffectivelyVisible);
        }
        finally
        {
            settingsWindow.Close();
        }

        var unavailable = new SettingsWindow(fixture.Services, minimalModeAvailable: false);
        var unavailableViewModel = Assert.IsType<SettingsViewModel>(unavailable.DataContext);
        Assert.False(unavailableViewModel.IsMinimalModeAvailable);
    }

    [AvaloniaFact]
    public async Task Minimal_mode_context_menu_switches_the_mode_and_info_panel_exits_it()
    {
        using var fixture = new WindowFixture();
        var window = fixture.Window;
        var viewModel = Assert.IsType<MainWindowViewModel>(window.DataContext);
        window.Show();
        await WaitUntilAsync(() => window.IsVisible && viewModel.HasImage);
        Dispatcher.UIThread.RunJobs();
        var canvas = window.GetVisualDescendants().OfType<Border>()
            .Single(border => border.Classes.Contains("canvas"));

        window.MouseDown(new Point(300, 260), MouseButton.Right);
        window.MouseUp(new Point(300, 260), MouseButton.Right);
        Dispatcher.UIThread.RunJobs();
        var menu = Assert.IsType<ContextMenu>(canvas.ContextMenu);
        var minimalItem = menu.Items.OfType<MenuItem>()
            .Single(item => item.InputGesture is KeyGesture gesture && gesture.Key == Key.M);
        Assert.Equal("Minimal mode", minimalItem.Header);
        Assert.True(minimalItem.IsEnabled);
        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        minimalItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        await WaitUntilAsync(() => window.IsMinimalMode);

        window.MouseDown(new Point(300, 260), MouseButton.Right);
        window.MouseUp(new Point(300, 260), MouseButton.Right);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Exit minimal mode", minimalItem.Header);
        Assert.True(minimalItem.IsEnabled);
        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        minimalItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        await WaitUntilAsync(() => !window.IsMinimalMode);
        Assert.False(fixture.Services.Settings.MinimalMode);

        window.KeyPressQwerty(PhysicalKey.M, RawInputModifiers.None);
        await WaitUntilAsync(() => window.IsMinimalMode);
        window.KeyPressQwerty(PhysicalKey.I, RawInputModifiers.None);
        await WaitUntilAsync(() => !window.IsMinimalMode && viewModel.InfoShown);
        Assert.True(FindDock(window).IsEffectivelyVisible);
    }

    private static Button FindMinimalButton(MainWindow window) =>
        window.GetVisualDescendants().OfType<Button>()
            .Single(button => ToolTip.GetTip(button) as string == "Minimal mode (M)");

    [AvaloniaFact]
    public async Task Minimal_mode_next_image_has_no_focus_frame_or_photo_frame()
    {
        using var fixture = new WindowFixture();
        var window = fixture.Window;
        var viewModel = Assert.IsType<MainWindowViewModel>(window.DataContext);
        window.Show();
        await WaitUntilAsync(() => window.IsVisible && viewModel.HasImage);
        Dispatcher.UIThread.RunJobs();
        var viewer = window.GetVisualDescendants().OfType<ImageViewer>().Single();
        var crop = window.GetVisualDescendants().OfType<CropOverlay>().Single();
        Assert.Null(crop.FocusAdorner);
        Assert.True(viewer.ShowPhotoFrame);

        FindMinimalButton(window).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await WaitUntilAsync(() => window.IsMinimalMode);
        Dispatcher.UIThread.RunJobs();
        Assert.False(viewer.ShowPhotoFrame);
        window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
        await WaitUntilAsync(() => viewModel.CurrentIndex == 1);
        await Task.Delay(100);
        Dispatcher.UIThread.RunJobs();
        Assert.True(window.IsMinimalMode);
        Assert.Equal(1, viewModel.CurrentIndex);
        Assert.Null(crop.FocusAdorner);
        Assert.False(viewer.ShowPhotoFrame);
        Assert.False(FindDock(window).IsEffectivelyVisible);

        window.KeyPressQwerty(PhysicalKey.M, RawInputModifiers.None);
        await WaitUntilAsync(() => !window.IsMinimalMode);
        Assert.True(viewer.ShowPhotoFrame);
    }

    private static Border FindDock(MainWindow window) =>
        window.GetVisualDescendants().OfType<Border>()
            .Single(border => border.Classes.Contains("dock"));

    private static Border FindMinimalHint(MainWindow window) =>
        window.GetVisualDescendants().OfType<Border>()
            .Single(border => border.Classes.Contains("minimal-hint"));

    private static async Task WaitUntilAsync(Func<bool> condition, int timeoutMilliseconds = 10_000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMilliseconds);
        while (!condition() && DateTime.UtcNow < deadline)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(20);
        }

        Assert.True(condition(), "Timed out waiting for the window state.");
    }

    private sealed class WindowFixture : IDisposable
    {
        private readonly string _root;

        public WindowFixture(string? initialAsset = null, bool includeSecondImage = true,
            bool openInitialImage = true, bool includeBrokenImage = false,
            bool includeGoodImages = true, bool minimalMode = false)
        {
            _root = Path.Combine(Path.GetTempPath(), "airglance-window-" + Guid.NewGuid().ToString("N"));
            var images = Path.Combine(_root, "images");
            Directory.CreateDirectory(images);
            Directory.CreateDirectory(Path.Combine(_root, "settings"));
            Directory.CreateDirectory(Path.Combine(_root, "cache"));

            var names = !includeGoodImages
                ? []
                : includeSecondImage
                    ? new[] { "a.jpg", "b.jpg" }
                    : new[] { "a.jpg" };
            foreach (var name in names)
            {
                File.Copy(
                    Path.Combine(AppContext.BaseDirectory, "Assets", "orientation-1.jpg"),
                    Path.Combine(images, name));
            }

            if (initialAsset is not null)
            {
                File.Copy(
                    Path.Combine(AppContext.BaseDirectory, "Assets", initialAsset),
                    Path.Combine(images, initialAsset));
            }

            if (includeBrokenImage)
            {
                // Short enough to fail the content check, long enough to be found by the scan.
                File.WriteAllBytes(Path.Combine(images, "broken.jpg"), [1, 2, 3, 4, 5, 6, 7, 8]);
            }

            Services = new AppServices(Path.Combine(_root, "settings"), Path.Combine(_root, "cache"));
            Services.SetLanguage(LocalizationService.English);
            Services.Settings.MinimalMode = minimalMode;
            var target = includeBrokenImage
                ? Path.Combine(images, "broken.jpg")
                : Path.Combine(images, initialAsset ?? "a.jpg");
            var options = CommandLineOptions.Parse(openInitialImage ? [target] : []);
            Window = new MainWindow(Services, options);
        }

        public AppServices Services { get; }

        public MainWindow Window { get; }

        public void Dispose()
        {
            Window.Close();

            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (Window.IsVisible && DateTime.UtcNow < deadline)
            {
                Dispatcher.UIThread.RunJobs();
                Thread.Sleep(10);
            }

            Services.Dispose();

            try
            {
                Directory.Delete(_root, recursive: true);
            }
            catch
            {
                // Best effort cleanup.
            }
        }
    }
}
