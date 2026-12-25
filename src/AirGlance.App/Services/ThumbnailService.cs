using System.IO;
using AirGlance.App.ViewModels;
using AirGlance.Core.Imaging;
using AirGlance.Core.Storage;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace AirGlance.App.Services;

/// <summary>
/// Generates filmstrip thumbnails on a small pool of background workers. A camera RAW
/// thumbnail costs about 28 ms because the only preview a large body embeds is a multi
/// megabyte JPEG, so decoding one at a time made a folder of RAW files feel slow; the work
/// is independent per item, so it runs in parallel and each bitmap is handed to the UI
/// thread as soon as it is ready. Failures are not retried, and disk-cached PNGs from
/// earlier runs are used first.
/// </summary>
public sealed class ThumbnailService : IDisposable
{
    private const int ThumbnailSize = 160;

    /// <summary>
    /// How many thumbnails decode at once. Half the cores keeps a quad-core machine at two
    /// workers, and the ceiling stops a many-core machine from opening dozens of previews
    /// at the same time.
    /// </summary>
    public static int MaxParallelDecodes => Math.Clamp(Environment.ProcessorCount / 2, 2, 4);
    private readonly object _gate = new();
    private readonly ThumbnailCache _cache;
    private RunState? _run;
    private bool _disposed;

    public ThumbnailService(ThumbnailCache cache)
    {
        _cache = cache;
    }

    public void Start(IEnumerable<ImageItemViewModel> items, CancellationToken cancellationToken)
    {
        RunState? previous;
        RunState? run = null;
        CancellationToken token = default;
        lock (_gate)
        {
            previous = _run;
            if (_disposed)
            {
                _run = null;
            }
            else
            {
                run = new RunState(cancellationToken);
                token = run.Token;
                _run = run;
            }
        }

        previous?.Cancel();
        if (run is null)
        {
            return;
        }

        var list = items.ToList();
        // Capture the dispatcher on the caller thread so background workers never
        // lazily touch Dispatcher.UIThread during teardown or between headless tests.
        var dispatcher = Dispatcher.UIThread;
        _ = Task.Run(() => RunAsync(list, run, token, dispatcher), CancellationToken.None);
    }

    public void Stop()
    {
        RunState? previous;
        lock (_gate)
        {
            previous = _run;
            _run = null;
        }

        previous?.Cancel();
    }

    /// <summary>
    /// Loads one thumbnail through the same disk cache and decode path the main
    /// filmstrip uses. The dual canvas calls this on its own task, so its cancellation
    /// and ordering stay separate from the main window's batch.
    /// </summary>
    public Task<Bitmap?> LoadThumbnailAsync(string path, CancellationToken cancellationToken) =>
        Task.Run(() => LoadThumbnail(path, cancellationToken), cancellationToken);

    private async Task RunAsync(
        List<ImageItemViewModel> items,
        RunState run,
        CancellationToken cancellationToken,
        Dispatcher dispatcher)
    {
        try
        {
            await Parallel.ForEachAsync(
                items,
                new ParallelOptions
                {
                    MaxDegreeOfParallelism = MaxParallelDecodes,
                    CancellationToken = cancellationToken
                },
                async (item, token) =>
                {
                    if (token.IsCancellationRequested || item.IsDisposed)
                    {
                        return;
                    }

                    try
                    {
                        // Avalonia's bitmap is an immutable decoded image with no dispatcher
                        // affinity, so it is built on a worker and only handed over on the
                        // UI thread.
                        var bitmap = LoadThumbnail(item.Path, token);
                        if (bitmap is null)
                        {
                            return;
                        }

                        if (token.IsCancellationRequested || item.IsDisposed)
                        {
                            bitmap.Dispose();
                            return;
                        }

                        var handedOff = false;
                        try
                        {
                            await dispatcher.InvokeAsync(() =>
                            {
                                if (token.IsCancellationRequested || item.IsDisposed)
                                {
                                    bitmap.Dispose();
                                    return;
                                }

                                handedOff = true;
                                item.Thumbnail = bitmap;
                            });
                        }
                        catch
                        {
                            if (!handedOff)
                            {
                                bitmap.Dispose();
                            }

                            if (token.IsCancellationRequested || item.IsDisposed)
                            {
                                return;
                            }

                            throw;
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch
                    {
                        if (token.IsCancellationRequested || item.IsDisposed)
                        {
                            return;
                        }

                        try
                        {
                            await dispatcher.InvokeAsync(() =>
                            {
                                if (!token.IsCancellationRequested && !item.IsDisposed)
                                {
                                    item.ThumbnailFailed = true;
                                }
                            });
                        }
                        catch (OperationCanceledException)
                        {
                            // The dispatcher shut down before the failure flag could be posted.
                        }
                        catch (InvalidOperationException)
                        {
                            // The dispatcher shut down before the failure flag could be posted.
                        }
                    }
                });
        }
        catch (OperationCanceledException)
        {
            // A new folder replaced this one.
        }
        finally
        {
            run.Complete();
        }
    }

    private Bitmap? LoadThumbnail(string path, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        DateTime lastWrite;
        long length;

        try
        {
            var info = new FileInfo(path);
            lastWrite = info.LastWriteTimeUtc;
            length = info.Length;
        }
        catch
        {
            return null;
        }

        byte[] png;
        if (_cache.TryRead(path, lastWrite, length, out var cached))
        {
            png = cached;
        }
        else
        {
            var decoded = ImageDecoder.Decode(path, ThumbnailSize, ThumbnailSize, cancellationToken);
            png = ImageExporter.Encode(decoded, ExportFormat.Png);
            _cache.Write(path, lastWrite, length, png);
        }

        using var stream = new MemoryStream(png);
        return new Bitmap(stream);
    }

    public void Dispose()
    {
        RunState? previous;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            previous = _run;
            _run = null;
        }

        previous?.Cancel();
    }

    private sealed class RunState
    {
        private readonly object _gate = new();
        private readonly CancellationTokenSource _cts;
        private bool _completed;

        public RunState(CancellationToken parent)
        {
            _cts = CancellationTokenSource.CreateLinkedTokenSource(parent);
        }

        public CancellationToken Token => _cts.Token;

        public void Cancel()
        {
            lock (_gate)
            {
                if (!_completed)
                {
                    _cts.Cancel();
                }
            }
        }

        public void Complete()
        {
            lock (_gate)
            {
                if (!_completed)
                {
                    _completed = true;
                    _cts.Dispose();
                }
            }
        }
    }
}
