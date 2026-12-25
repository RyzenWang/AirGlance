using AirGlance.App.Services;
using AirGlance.App.Views;
using AirGlance.Core.Imaging;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Xunit;

namespace AirGlance.App.Tests;

public sealed class TrashConfirmDialogTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "airglance-trash-dialog-" + Guid.NewGuid().ToString("N"));

    private readonly FakeTrashService _trash = new();
    private readonly AppServices _services;
    private readonly string _path;

    public TrashConfirmDialogTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "settings"));
        Directory.CreateDirectory(Path.Combine(_root, "cache"));
        Directory.CreateDirectory(Path.Combine(_root, "photos"));
        _path = Path.Combine(_root, "photos", "a.jpg");
        File.WriteAllBytes(_path, [1, 2, 3]);
        _services = new AppServices(
            Path.Combine(_root, "settings"),
            Path.Combine(_root, "cache"),
            _trash);
        _services.SetLanguage(LocalizationService.English);
    }

    public void Dispose()
    {
        _services.Dispose();
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // Best effort cleanup; a headless window can retain a file handle briefly.
        }
    }

    [AvaloniaFact]
    public async Task Confirming_calls_the_trash_service_once_and_returns_true()
    {
        var owner = new Window { Width = 640, Height = 480 };
        owner.Show();
        var dialog = NewDialog();
        try
        {
            var result = dialog.ShowDialog<bool>(owner);
            await WaitUntilAsync(() => dialog.IsVisible);

            Assert.True(dialog.ConfirmButton.IsFocused);
            Assert.Null(dialog.ConfirmButton.FocusAdorner);
            Assert.True(dialog.ConfirmFocusRingVisible);
            Assert.Equal(_services.Localization.Format("L.TrashConfirm", _services.Localization.TrashName),
                dialog.ConfirmText);

            dialog.ConfirmButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

            Assert.True(await result.WaitAsync(TimeSpan.FromSeconds(5)));
            Assert.Equal(1, _trash.Calls);
            Assert.Equal(_path, _trash.LastPath);
            Assert.False(dialog.IsVisible);
        }
        finally
        {
            if (dialog.IsVisible)
            {
                dialog.Close();
            }

            owner.Close();
        }
    }

    [AvaloniaFact]
    public async Task Cancelling_does_not_call_the_trash_service()
    {
        var owner = new Window { Width = 640, Height = 480 };
        owner.Show();
        var dialog = NewDialog();
        try
        {
            var result = dialog.ShowDialog<bool>(owner);
            await WaitUntilAsync(() => dialog.IsVisible);

            dialog.CancelButton.Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            Assert.True(dialog.CancelButton.IsFocused);
            Assert.False(dialog.ConfirmFocusRingVisible);
            dialog.CancelButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

            Assert.False(await result.WaitAsync(TimeSpan.FromSeconds(5)));
            Assert.Equal(0, _trash.Calls);
            Assert.False(dialog.IsVisible);
        }
        finally
        {
            if (dialog.IsVisible)
            {
                dialog.Close();
            }

            owner.Close();
        }
    }

    [AvaloniaFact]
    public async Task Escape_cancels_without_touching_the_file()
    {
        var owner = new Window { Width = 640, Height = 480 };
        owner.Show();
        var dialog = NewDialog();
        try
        {
            var result = dialog.ShowDialog<bool>(owner);
            await WaitUntilAsync(() => dialog.IsVisible);

            dialog.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);

            Assert.False(await result.WaitAsync(TimeSpan.FromSeconds(5)));
            Assert.Equal(0, _trash.Calls);
            Assert.True(File.Exists(_path));
        }
        finally
        {
            if (dialog.IsVisible)
            {
                dialog.Close();
            }

            owner.Close();
        }
    }

    [AvaloniaFact]
    public async Task Busy_disables_the_dialog_controls_until_the_move_finishes()
    {
        var pending = new TaskCompletionSource<TrashResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        _trash.Enqueue(() => pending.Task);
        var owner = new Window { Width = 640, Height = 480 };
        owner.Show();
        var dialog = NewDialog();
        try
        {
            var result = dialog.ShowDialog<bool>(owner);
            await WaitUntilAsync(() => dialog.IsVisible);

            dialog.ConfirmButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await WaitUntilAsync(() => dialog.IsBusy);

            Assert.False(dialog.ConfirmButton.IsEnabled);
            Assert.False(dialog.CancelButton.IsEnabled);
            Assert.False(dialog.CloseButton.IsEnabled);
            Assert.False(dialog.ConfirmFocusRingVisible);
            Assert.Equal(
                _services.Localization.Format("L.TrashMoving", _services.Localization.TrashName),
                dialog.ConfirmText);

            dialog.Close();
            Dispatcher.UIThread.RunJobs();
            Assert.True(dialog.IsVisible, "closing must be refused while the shell operation is in flight");

            pending.SetResult(TrashResult.Success);

            Assert.True(await result.WaitAsync(TimeSpan.FromSeconds(5)));
            Assert.Equal(1, _trash.Calls);
        }
        finally
        {
            if (dialog.IsVisible)
            {
                dialog.Close();
            }

            owner.Close();
        }
    }

    [AvaloniaFact]
    public async Task A_retryable_failure_stays_open_then_retries_successfully()
    {
        _trash.Enqueue(() => Task.FromResult(TrashResult.Failed(TrashFailure.InUse)));
        _trash.Enqueue(() => Task.FromResult(TrashResult.Success));
        var owner = new Window { Width = 640, Height = 480 };
        owner.Show();
        var dialog = NewDialog();
        try
        {
            var result = dialog.ShowDialog<bool>(owner);
            await WaitUntilAsync(() => dialog.IsVisible);

            dialog.ConfirmButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await WaitUntilAsync(() => dialog.ErrorShown && !dialog.IsBusy);

            Assert.True(dialog.IsVisible);
            Assert.False(dialog.IsTerminalFailure);
            Assert.True(dialog.CancelButton.IsVisible);
            Assert.Equal(_services.Localization.T("L.TrashRetry"), dialog.ConfirmText);
            Assert.Equal(_services.Localization.T("L.TrashFailedInUse"), dialog.ErrorDetailText);
            Assert.Contains(_services.Localization.TrashName, dialog.ErrorTitleText, StringComparison.Ordinal);
            Assert.True(dialog.ConfirmButton.IsFocused);
            Assert.True(dialog.ConfirmFocusRingVisible);

            dialog.ConfirmButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

            Assert.True(await result.WaitAsync(TimeSpan.FromSeconds(5)));
            Assert.Equal(2, _trash.Calls);
        }
        finally
        {
            if (dialog.IsVisible)
            {
                dialog.Close();
            }

            owner.Close();
        }
    }

    [AvaloniaFact]
    public async Task A_missing_file_is_terminal_and_only_offers_close()
    {
        _trash.Enqueue(() => Task.FromResult(TrashResult.Failed(TrashFailure.NotFound)));
        var owner = new Window { Width = 640, Height = 480 };
        owner.Show();
        var dialog = NewDialog();
        try
        {
            var result = dialog.ShowDialog<bool>(owner);
            await WaitUntilAsync(() => dialog.IsVisible);

            dialog.ConfirmButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await WaitUntilAsync(() => dialog.ErrorShown && !dialog.IsBusy);

            Assert.True(dialog.IsTerminalFailure);
            Assert.False(dialog.CancelButton.IsVisible);
            Assert.Equal(_services.Localization.T("L.Close"), dialog.ConfirmText);
            Assert.Equal(_services.Localization.T("L.TrashFailedNotFound"), dialog.ErrorDetailText);

            dialog.ConfirmButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

            Assert.False(await result.WaitAsync(TimeSpan.FromSeconds(5)));
            Assert.Equal(1, _trash.Calls);
        }
        finally
        {
            if (dialog.IsVisible)
            {
                dialog.Close();
            }

            owner.Close();
        }
    }

    [AvaloniaFact]
    public void The_metadata_line_has_the_design_order()
    {
        Assert.Equal("PNG", TrashConfirmDialog.FormatFileMeta(null, "/photos/a.png"));
        var metadata = new ImageMetadata
        {
            FilePath = "/photos/a.jpg",
            FileName = "a.jpg",
            FileSizeBytes = 123,
            LastWriteTime = DateTimeOffset.UnixEpoch,
            RawWidth = 1600,
            RawHeight = 1067,
            DisplayWidth = 1600,
            DisplayHeight = 1067,
            FormatName = "JPEG",
            ColorModeName = "RGB"
        };
        Assert.Equal("JPEG · 1600 × 1067 · RGB", TrashConfirmDialog.FormatFileMeta(metadata, _path));
    }

    private TrashConfirmDialog NewDialog() => new(_services, _path, metadata: null, preview: null);

    private static async Task WaitUntilAsync(Func<bool> condition, int timeoutMilliseconds = 5_000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMilliseconds);
        while (!condition() && DateTime.UtcNow < deadline)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(15);
        }

        Assert.True(condition(), "Timed out waiting for the delete dialog state.");
    }

    private sealed class FakeTrashService : ITrashService
    {
        private readonly Queue<Func<Task<TrashResult>>> _results = new();

        public int Calls { get; private set; }

        public string? LastPath { get; private set; }

        public void Enqueue(Func<Task<TrashResult>> result) => _results.Enqueue(result);

        public Task<TrashResult> MoveToTrashAsync(string path, CancellationToken cancellationToken = default)
        {
            Calls++;
            LastPath = path;
            return _results.TryDequeue(out var result)
                ? result()
                : Task.FromResult(TrashResult.Success);
        }
    }
}
