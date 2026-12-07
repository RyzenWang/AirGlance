using System.Text;
using AirGlance.Core.Storage;

namespace AirGlance.App.Services;

/// <summary>
/// Records unhandled exceptions so a WinExe build, which has no console, still leaves a
/// trace on disk. The log lives in the cache directory and is capped: once it passes
/// <see cref="MaxBytes"/> the previous file is kept as <c>crash.1.log</c> and a new one
/// starts, so a crash loop cannot fill the disk.
/// </summary>
public static class CrashLogger
{
    public const string FileName = "crash.log";
    public const long MaxBytes = 1024 * 1024;

    private static readonly Lock Gate = new();

    public static string LogPath => Path.Combine(AppPaths.CacheDirectory, FileName);

    /// <summary>
    /// Appends one entry and returns it. Never throws: a crash handler that fails while
    /// recording a crash would replace the original error with a second one.
    /// </summary>
    public static string Record(
        Exception exception,
        string source,
        DateTimeOffset? timestamp = null,
        string? directory = null)
    {
        var entry = Format(exception, source, timestamp ?? DateTimeOffset.Now);
        var folder = directory ?? AppPaths.CacheDirectory;

        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(folder);
                var path = Path.Combine(folder, FileName);
                var rotated = Path.Combine(folder, "crash.1.log");
                if (File.Exists(path) && new FileInfo(path).Length > MaxBytes)
                {
                    File.Move(path, rotated, overwrite: true);
                }

                File.AppendAllText(path, entry, Encoding.UTF8);
            }
        }
        catch (IOException)
        {
            // The process is already failing; a full or read-only cache adds nothing.
        }
        catch (UnauthorizedAccessException)
        {
        }

        return entry;
    }

    public static string Format(Exception exception, string source, DateTimeOffset timestamp)
    {
        ArgumentNullException.ThrowIfNull(exception);

        var builder = new StringBuilder();
        builder.Append('[')
            .Append(timestamp.ToString("O", System.Globalization.CultureInfo.InvariantCulture))
            .Append("] source=")
            .Append(source)
            .AppendLine();
        builder.AppendLine(exception.ToString());
        builder.AppendLine();
        return builder.ToString();
    }
}
