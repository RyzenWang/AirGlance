using System.Runtime.Versioning;

namespace AirGlance.App.Services;

public enum TrashFailure
{
    None,
    InUse,
    AccessDenied,
    NotFound,
    Unsupported,
    Unknown
}

public readonly record struct TrashResult(bool Succeeded, TrashFailure Failure)
{
    public static TrashResult Success => new(true, TrashFailure.None);

    public static TrashResult Failed(TrashFailure failure) => new(false, failure);

    public bool CanRetry =>
        Failure is TrashFailure.InUse or TrashFailure.AccessDenied or TrashFailure.Unknown;
}

/// <summary>
/// Moves one existing file to the operating system's recycle bin / Trash. A failure
/// never falls back to permanent deletion.
/// </summary>
public interface ITrashService
{
    Task<TrashResult> MoveToTrashAsync(string path, CancellationToken cancellationToken = default);
}

/// <summary>Dispatches to the platform's own Trash implementation.</summary>
public sealed class SystemTrashService : ITrashService
{
    public Task<TrashResult> MoveToTrashAsync(string path, CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromCanceled<TrashResult>(cancellationToken);
        }

        if (OperatingSystem.IsWindows())
        {
            return MoveOnStaThreadAsync(path);
        }

        return Task.Run(() => MoveToTrash(path), cancellationToken);
    }

    /// <summary>
    /// IFileOperation must be used from a single-threaded apartment. Use a dedicated
    /// short-lived worker instead of the UI thread, so the modal dialog can render its
    /// busy state while the shell is working.
    /// </summary>
    [SupportedOSPlatform("windows")]
    private static Task<TrashResult> MoveOnStaThreadAsync(string path)
    {
        var completion = new TaskCompletionSource<TrashResult>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                completion.TrySetResult(MoveToTrash(path));
            }
            catch (Exception exception)
            {
                completion.TrySetResult(TrashResult.Failed(Classify(exception)));
            }
        })
        {
            IsBackground = true,
            Name = "AirGlance trash"
        };
        thread.SetApartmentState(ApartmentState.STA);
        try
        {
            thread.Start();
        }
        catch (Exception exception)
        {
            return Task.FromResult(TrashResult.Failed(Classify(exception)));
        }

        return completion.Task;
    }

    internal static TrashResult MoveToTrash(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return TrashResult.Failed(TrashFailure.NotFound);
        }

        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(path);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return TrashResult.Failed(TrashFailure.Unknown);
        }

        var probe = Probe(fullPath);
        if (probe != TrashFailure.None)
        {
            return TrashResult.Failed(probe);
        }

        try
        {
            if (OperatingSystem.IsWindows())
            {
                return WindowsTrash.MoveToTrash(fullPath);
            }

            if (OperatingSystem.IsMacOS())
            {
                return MacTrash.MoveToTrash(fullPath);
            }

            if (OperatingSystem.IsLinux())
            {
                return LinuxTrash.MoveToTrash(fullPath);
            }

            return TrashResult.Failed(TrashFailure.Unsupported);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            return TrashResult.Failed(Classify(exception));
        }
    }

    /// <summary>Checks existence and readability before any platform API is called.</summary>
    internal static TrashFailure Probe(string fullPath)
    {
        try
        {
            _ = File.GetAttributes(fullPath);
            return TrashFailure.None;
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return TrashFailure.NotFound;
        }
        catch (UnauthorizedAccessException)
        {
            return TrashFailure.AccessDenied;
        }
        catch (Exception exception) when (exception is IOException or ArgumentException or NotSupportedException or PathTooLongException)
        {
            return Classify(exception);
        }
    }

    internal static TrashFailure Classify(Exception exception)
    {
        if (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return TrashFailure.NotFound;
        }

        if (exception is UnauthorizedAccessException)
        {
            return TrashFailure.AccessDenied;
        }

        if (exception is IOException)
        {
            var code = exception.HResult & 0xFFFF;
            if (code is 32 or 33)
            {
                return TrashFailure.InUse;
            }

            if (code == 5)
            {
                return TrashFailure.AccessDenied;
            }

            if (code is 2 or 3)
            {
                return TrashFailure.NotFound;
            }
        }

        return TrashFailure.Unknown;
    }
}
