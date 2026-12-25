using System.Runtime.InteropServices;
using System.Text;

namespace AirGlance.App.Services;

/// <summary>
/// FreeDesktop.org Trash for Linux: the per-user home Trash for files on the home volume
/// and the spec's per-volume top-directory Trash for files on another volume.
/// </summary>
internal static partial class LinuxTrash
{
    private const int AtFdCwd = unchecked((int)-100);
    private const int AtSymlinkNoFollow = 0x100;
    private const uint StatxBasicStats = 0x000007ffU;

    [StructLayout(LayoutKind.Explicit, Size = 256)]
    private struct Statx
    {
        [FieldOffset(0)]
        public uint Mask;

        [FieldOffset(136)]
        public uint DeviceMajor;

        [FieldOffset(140)]
        public uint DeviceMinor;
    }

    [LibraryImport("libc", EntryPoint = "statx", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial int StatxNative(int directoryFd, string path, int flags, uint mask, out Statx buffer);

    [LibraryImport("libc", EntryPoint = "getuid")]
    private static partial uint GetUid();

    public static TrashResult MoveToTrash(string fullPath)
    {
        try
        {
            var uid = unchecked((int)GetUid());
            var homeTrash = HomeTrashDirectory();
            if (IsTrashLocation(fullPath, homeTrash, uid))
            {
                return TrashResult.Failed(TrashFailure.Unsupported);
            }

            var trashDirectory = ResolveTrashDirectory(fullPath, homeTrash, uid);
            var infoDirectory = Path.Join(trashDirectory, "info");
            var filesDirectory = Path.Join(trashDirectory, "files");
            EnsureDirectory(trashDirectory);
            EnsureDirectory(infoDirectory);
            EnsureDirectory(filesDirectory);

            var leaf = Path.GetFileName(fullPath.TrimEnd('/'));
            if (string.IsNullOrEmpty(leaf))
            {
                return TrashResult.Failed(TrashFailure.Unknown);
            }

            FileStream? infoStream = null;
            string reservedName = leaf;
            string infoPath = string.Empty;
            string destination = string.Empty;
            for (var suffix = 2; suffix < 1000; suffix++)
            {
                infoPath = Path.Join(infoDirectory, reservedName + ".trashinfo");
                destination = Path.Join(filesDirectory, reservedName);
                if (File.Exists(destination) || Directory.Exists(destination))
                {
                    reservedName = leaf + "." + suffix.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    continue;
                }

                try
                {
                    infoStream = new FileStream(infoPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                    break;
                }
                catch (IOException) when (File.Exists(infoPath))
                {
                    reservedName = leaf + "." + suffix.ToString(System.Globalization.CultureInfo.InvariantCulture);
                }
            }

            if (infoStream is null)
            {
                return TrashResult.Failed(TrashFailure.Unknown);
            }

            try
            {
                using (var writer = new StreamWriter(infoStream, new UTF8Encoding(false)))
                {
                    writer.Write(TrashInfo.Create(fullPath, DateTime.Now));
                    infoStream = null;
                }
            }
            catch
            {
                infoStream?.Dispose();
                DeleteMetadataOnly(infoPath);
                throw;
            }

            try
            {
                if (Directory.Exists(fullPath))
                {
                    Directory.Move(fullPath, destination);
                }
                else
                {
                    File.Move(fullPath, destination);
                }
            }
            catch
            {
                DeleteMetadataOnly(infoPath);
                throw;
            }

            return TrashResult.Success;
        }
        catch (Exception exception)
        {
            return TrashResult.Failed(SystemTrashService.Classify(exception));
        }
    }

    internal static string HomeTrashDirectory()
    {
        var dataHome = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        if (!string.IsNullOrWhiteSpace(dataHome) && Path.IsPathRooted(dataHome))
        {
            return Path.Join(dataHome, "Trash");
        }

        var home = Environment.GetEnvironmentVariable("HOME");
        if (string.IsNullOrWhiteSpace(home))
        {
            home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        }

        return Path.Join(home, ".local", "share", "Trash");
    }

    internal static bool IsTrashLocation(string fullPath, string homeTrashDirectory, int uid)
    {
        if (PathEqualsOrUnder(fullPath, homeTrashDirectory))
        {
            return true;
        }

        foreach (var segment in fullPath.Split('/'))
        {
            if (segment == ".Trash" || segment == ".Trash-" + uid.ToString(System.Globalization.CultureInfo.InvariantCulture))
            {
                return true;
            }
        }

        return false;
    }

    internal static bool PathEqualsOrUnder(string path, string root)
    {
        var candidate = path.TrimEnd('/');
        var parent = root.TrimEnd('/');
        return string.Equals(candidate, parent, StringComparison.Ordinal) ||
               candidate.StartsWith(parent + "/", StringComparison.Ordinal);
    }

    private static string ResolveTrashDirectory(string fullPath, string homeTrash, int uid)
    {
        var homeDevice = DeviceIdOf(NearestExistingAncestor(homeTrash));
        if (DeviceIdOf(fullPath) == homeDevice)
        {
            return homeTrash;
        }

        var mountPoint = MountPointOf(fullPath) ?? "/";
        var topDirectory = mountPoint == "/" ? string.Empty : mountPoint.TrimEnd('/');
        return topDirectory + "/.Trash-" + uid.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    private static string NearestExistingAncestor(string path)
    {
        var current = path;
        while (!Directory.Exists(current))
        {
            var parent = Path.GetDirectoryName(current.TrimEnd('/'));
            if (string.IsNullOrEmpty(parent) || string.Equals(parent, current, StringComparison.Ordinal))
            {
                return "/";
            }

            current = parent;
        }

        return current;
    }

    private static ulong DeviceIdOf(string path)
    {
        if (StatxNative(AtFdCwd, path, AtSymlinkNoFollow, StatxBasicStats, out var info) != 0)
        {
            var error = Marshal.GetLastPInvokeError();
            throw new IOException("statx failed with errno " + error.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        return ((ulong)info.DeviceMajor << 32) | info.DeviceMinor;
    }

    private static string? MountPointOf(string path)
    {
        try
        {
            var current = Path.GetFullPath(path);
            var device = DeviceIdOf(current);
            while (true)
            {
                var parent = Path.GetDirectoryName(current.TrimEnd('/'));
                if (string.IsNullOrEmpty(parent) || string.Equals(parent, current, StringComparison.Ordinal))
                {
                    return "/";
                }

                if (DeviceIdOf(parent) != device)
                {
                    return current;
                }

                current = parent;
            }
        }
        catch (IOException)
        {
            return null;
        }
    }

    private static void EnsureDirectory(string path)
    {
        if (Directory.Exists(path))
        {
            return;
        }

        Directory.CreateDirectory(path);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    private static void DeleteMetadataOnly(string infoPath)
    {
        try
        {
            File.Delete(infoPath);
        }
        catch
        {
            // A leftover .trashinfo is harmless; the payload was never moved.
        }
    }
}

/// <summary>Writer for the small [Trash Info] sidecar required by the FreeDesktop spec.</summary>
internal static class TrashInfo
{
    private const string Unreserved = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_.!~*'()/";

    public static string Create(string originalPath, DateTime deletionLocal)
    {
        var builder = new StringBuilder("[Trash Info]\n");
        builder.Append("Path=").Append(Encode(originalPath)).Append('\n');
        builder.Append("DeletionDate=")
            .Append(deletionLocal.ToString("yyyy-MM-ddTHH:mm:ss", System.Globalization.CultureInfo.InvariantCulture))
            .Append('\n');
        return builder.ToString();
    }

    internal static string Encode(string path)
    {
        var bytes = Encoding.UTF8.GetBytes(path);
        var builder = new StringBuilder(bytes.Length);
        foreach (var value in bytes)
        {
            if (value < 0x80 && Unreserved.Contains((char)value))
            {
                builder.Append((char)value);
            }
            else
            {
                builder.Append('%').Append(value.ToString("X2", System.Globalization.CultureInfo.InvariantCulture));
            }
        }

        return builder.ToString();
    }
}
