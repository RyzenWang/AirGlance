using System.Diagnostics;
using AirGlance.App.Imaging;
using AirGlance.App.Services;
using AirGlance.App.Views;
using AirGlance.Core.Files;
using AirGlance.Core.Imaging;
using AirGlance.Core.Storage;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;

namespace AirGlance.App;

public partial class App : Application
{
    public override void Initialize()
    {
        StartupTrace.Mark("app-init");
        AvaloniaXamlLoader.Load(this);
        StartupTrace.Mark("xaml-loaded");
    }

    public override void OnFrameworkInitializationCompleted()
    {
        StartupTrace.Mark("framework-init");

        // A WinExe has no console, so Console.Error goes nowhere in a packaged build.
        // Every unhandled exception is appended to the cache directory instead. The
        // headless test host keeps the old behaviour: swallowing UI exceptions there
        // would turn a failing test into a passing one.
        var headless = Environment.GetEnvironmentVariable("AIRGLANCE_HEADLESS") == "1";
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception exception)
            {
                CrashLogger.Record(exception, "appdomain");
            }
        };
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            CrashLogger.Record(args.Exception, "task");
            args.SetObserved();
        };
        if (!headless)
        {
            Dispatcher.UIThread.UnhandledException += (_, args) => HandleUnhandled(args);
        }

        if (ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop)
        {
            base.OnFrameworkInitializationCompleted();
            return;
        }

        if (headless)
        {
            // The headless test host builds windows itself; do not open the real one.
            base.OnFrameworkInitializationCompleted();
            return;
        }

        var options = CommandLineOptions.Parse(desktop.Args);

        // A second launch hands its paths to the running window instead of opening a
        // second process. This is decided before any service or window work, so a
        // forwarding launch stays cheap and never touches the settings the running
        // instance owns. Benchmarks, --help and --version stay single-shot so their
        // output and exit codes are never mixed with a running session.
        SingleInstance? instance = null;
        var pending = new List<string>();
        if (options.Benchmark == BenchmarkMode.None && !options.ShowHelp && !options.ShowVersion)
        {
            // Same directory AppServices will use; the constructor only computes paths.
            var scope = new SettingsService().SettingsDirectory;
            instance = SingleInstance.Acquire(scope, paths => Dispatcher.UIThread.Post(() =>
            {
                if (desktop.MainWindow is MainWindow target)
                {
                    target.OpenForwardedPaths(paths);
                }
                else
                {
                    // A forward can arrive while the window is still being built.
                    pending.AddRange(paths);
                }
            }));

            if (instance is null)
            {
                if (options.TargetPath is { } forwarded)
                {
                    SingleInstance.Forward(scope, [forwarded]);
                }

                // Nothing has been created yet, and shutting the lifetime down here
                // throws because the dispatcher is not running.
                Environment.Exit(0);
                return;
            }

            desktop.Exit += (_, _) => instance.Dispose();
        }

        var services = new AppServices();
        TiledImageSource.CleanupStale(TimeSpan.FromDays(1));
        if (options.Benchmark != BenchmarkMode.None)
        {
            services.SaveSettingsOnDispose = false;
        }

        StartupTrace.Mark("services-ready");

        if (options.Benchmark is BenchmarkMode.Decode or BenchmarkMode.Scan or BenchmarkMode.Raw)
        {
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var recorder = new BenchmarkRecorder(options.Benchmark, desktop.Shutdown);
            _ = Task.Run(() =>
            {
                if (options.Benchmark == BenchmarkMode.Scan)
                {
                    RunScanBenchmark(options, recorder);
                }
                else if (options.Benchmark == BenchmarkMode.Raw)
                {
                    RunRawBenchmark(options, recorder);
                }
                else
                {
                    RunDecodeBenchmark(options, recorder);
                }
            });
            base.OnFrameworkInitializationCompleted();
            return;
        }

        BenchmarkRecorder? benchmark = options.Benchmark == BenchmarkMode.Startup
            ? new BenchmarkRecorder(BenchmarkMode.Startup, desktop.Shutdown)
            : null;

        Task<PreloadedImage?>? preload = null;
        if (options.TargetPath is not null && (options.ShowHelp || options.ShowVersion) == false)
        {
            var target = options.TargetPath;
            preload = Task.Run(() => StartupImageLoader.TryLoad(target));
        }

        var window = new MainWindow(services, options, benchmark, preload);
        StartupTrace.Mark("window-created");
        desktop.MainWindow = window;
        desktop.Exit += (_, _) => services.Dispose();

        // A path forwarded while the window was still being built waits in "pending".
        if (pending.Count > 0)
        {
            window.OpenForwardedPaths([.. pending]);
            pending.Clear();
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void HandleUnhandled(DispatcherUnhandledExceptionEventArgs args)
    {
        var path = CrashLogger.Record(args.Exception, "dispatcher");
        Console.Error.WriteLine("AirGlance unhandled: " + args.Exception);

        // Keep the process alive long enough to show the message. The log is the
        // durable record; the dialog only tells the user where it is.
        args.Handled = true;

        try
        {
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime { MainWindow: { } owner })
            {
                var window = new MessageWindow(
                    "AirGlance",
                    $"An unexpected error occurred. The details were written to:\n{path}\n\n{args.Exception.Message}");
                _ = window.ShowDialog(owner);
            }
        }
        catch (Exception)
        {
            // Reporting the error must never replace it with a second failure.
        }
    }

    private static void RunScanBenchmark(CommandLineOptions options, BenchmarkRecorder recorder)
    {
        try
        {
            var path = options.TargetPath;
            if (path is null)
            {
                recorder.Fail("no folder path");
                return;
            }

            var folder = Directory.Exists(path) ? path : Path.GetDirectoryName(path);
            if (folder is null || !Directory.Exists(folder))
            {
                recorder.Fail("no folder path");
                return;
            }

            var scan = Stopwatch.StartNew();
            var files = FolderScanner.EnumerateImages(folder);
            scan.Stop();

            var thumbnail = Stopwatch.StartNew();
            foreach (var file in files.Take(8))
            {
                _ = ImageDecoder.Decode(file, 160, 160);
            }

            thumbnail.Stop();

            var parallel = Stopwatch.StartNew();
            Parallel.ForEach(
                files.Take(8),
                new ParallelOptions { MaxDegreeOfParallelism = ThumbnailService.MaxParallelDecodes },
                file => _ = ImageDecoder.Decode(file, 160, 160));
            parallel.Stop();

            recorder.MarkScan(
                scan.Elapsed.TotalMilliseconds,
                thumbnail.Elapsed.TotalMilliseconds,
                files.Count,
                parallel.Elapsed.TotalMilliseconds);
        }
        catch (Exception exception)
        {
            recorder.Fail(exception.Message);
        }
    }

    private static void RunRawBenchmark(CommandLineOptions options, BenchmarkRecorder recorder)
    {
        try
        {
            var path = options.TargetPath;
            if (path is null)
            {
                recorder.Fail("no RAW path");
                return;
            }

            if (Directory.Exists(path))
            {
                var raws = FolderScanner.EnumerateImages(path)
                    .Where(file => SupportedFormats.IsRaw(file))
                    .Take(24)
                    .ToArray();
                if (raws.Length == 0)
                {
                    recorder.Fail("no RAW file in folder");
                    return;
                }

                var lines = raws.Select(RawDiagnostics.Summary).ToList();
                var allDecoded = lines.All(line => !line.Contains("failed:", StringComparison.Ordinal));
                recorder.MarkRaw(string.Join(Environment.NewLine, lines), allDecoded);
                return;
            }

            var decoded = RawDiagnostics.TryReport(path, out var report);
            recorder.MarkRaw(report, decoded);
        }
        catch (Exception exception)
        {
            recorder.Fail(exception.Message);
        }
    }

    private static void RunDecodeBenchmark(CommandLineOptions options, BenchmarkRecorder recorder)
    {
        try
        {
            var path = options.TargetPath;
            if (path is null)
            {
                recorder.Fail("no image path");
                return;
            }

            if (Directory.Exists(path))
            {
                var files = FolderScanner.EnumerateImages(path);
                if (files.Count == 0)
                {
                    recorder.Fail("no image in folder");
                    return;
                }

                path = files[0];
            }

            var stopwatch = Stopwatch.StartNew();
            var bitmap = ImageDecoder.Decode(path, 1600, 1000);
            stopwatch.Stop();

            recorder.MarkDecode(
                stopwatch.Elapsed.TotalMilliseconds,
                bitmap.SourceWidth * (double)bitmap.SourceHeight / 1_000_000d);
        }
        catch (Exception exception)
        {
            recorder.Fail(exception.Message);
        }
    }
}


