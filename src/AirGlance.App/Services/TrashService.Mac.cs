using System.Runtime.InteropServices;

namespace AirGlance.App.Services;

/// <summary>
/// macOS Trash through <c>-[NSFileManager trashItemAtURL:resultingItemURL:error:]</c>.
/// Calling Foundation directly avoids Finder automation prompts and gives macOS the
/// correct per-volume Trash and collision handling.
/// </summary>
internal static partial class MacTrash
{
    private const string ObjectiveCLibrary = "/usr/lib/libobjc.A.dylib";

    [LibraryImport(ObjectiveCLibrary, EntryPoint = "objc_getClass", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint objc_getClass(string name);

    [LibraryImport(ObjectiveCLibrary, EntryPoint = "sel_registerName", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint sel_registerName(string name);

    [LibraryImport(ObjectiveCLibrary, EntryPoint = "objc_msgSend")]
    private static partial nint Send(nint receiver, nint selector);

    [LibraryImport(ObjectiveCLibrary, EntryPoint = "objc_msgSend", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint Send(nint receiver, nint selector, string value);

    [LibraryImport(ObjectiveCLibrary, EntryPoint = "objc_msgSend")]
    private static partial nint Send(nint receiver, nint selector, nint value);

    [LibraryImport(ObjectiveCLibrary, EntryPoint = "objc_msgSend")]
    [return: MarshalAs(UnmanagedType.U1)]
    private static partial bool SendTrash(
        nint receiver,
        nint selector,
        nint url,
        nint resultingItemUrl,
        ref nint error);

    [LibraryImport(ObjectiveCLibrary, EntryPoint = "objc_autoreleasePoolPush")]
    private static partial nint AutoreleasePoolPush();

    [LibraryImport(ObjectiveCLibrary, EntryPoint = "objc_autoreleasePoolPop")]
    private static partial void AutoreleasePoolPop(nint pool);

    public static TrashResult MoveToTrash(string fullPath)
    {
        if (IsTrashLocation(fullPath))
        {
            return TrashResult.Failed(TrashFailure.Unsupported);
        }

        var managerClass = objc_getClass("NSFileManager");
        var stringClass = objc_getClass("NSString");
        var urlClass = objc_getClass("NSURL");
        var defaultManagerSelector = sel_registerName("defaultManager");
        var stringWithUtf8Selector = sel_registerName("stringWithUTF8String:");
        var fileUrlWithPathSelector = sel_registerName("fileURLWithPath:");
        var trashSelector = sel_registerName("trashItemAtURL:resultingItemURL:error:");

        if (managerClass == 0 || stringClass == 0 || urlClass == 0 ||
            defaultManagerSelector == 0 || stringWithUtf8Selector == 0 ||
            fileUrlWithPathSelector == 0 || trashSelector == 0)
        {
            return TrashResult.Failed(TrashFailure.Unsupported);
        }

        var pool = AutoreleasePoolPush();
        try
        {
            var manager = Send(managerClass, defaultManagerSelector);
            var pathString = Send(stringClass, stringWithUtf8Selector, fullPath);
            var url = Send(urlClass, fileUrlWithPathSelector, pathString);
            if (manager == 0 || pathString == 0 || url == 0)
            {
                return TrashResult.Failed(TrashFailure.Unknown);
            }

            nint error = nint.Zero;
            return SendTrash(manager, trashSelector, url, nint.Zero, ref error)
                ? TrashResult.Success
                : TrashResult.Failed(TrashFailure.Unknown);
        }
        finally
        {
            AutoreleasePoolPop(pool);
        }
    }

    internal static bool IsTrashLocation(string fullPath)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (home.Length > 0 &&
            PathEqualsOrUnder(fullPath, home.TrimEnd('/') + "/.Trash"))
        {
            return true;
        }

        foreach (var segment in fullPath.Split('/'))
        {
            if (segment is ".Trash" or ".Trashes")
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
}
