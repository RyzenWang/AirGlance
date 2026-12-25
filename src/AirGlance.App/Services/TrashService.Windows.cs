using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace AirGlance.App.Services;

/// <summary>
/// Windows Recycle Bin through IFileOperation with FOFX_RECYCLEONDELETE. That flag
/// makes the shell refuse an operation that cannot be recycled instead of turning it
/// into a permanent delete; this class has no permanent-delete code path.
/// </summary>
internal static partial class WindowsTrash
{
    private const uint CoInitApartmentThreaded = 0x0002;
    private const uint CoInitDisableOle1Dde = 0x0004;
    private const uint ClsctxAll = 0x17;
    private const uint FofSilent = 0x0004;
    private const uint FofNoConfirmation = 0x0010;
    private const uint FofAllowUndo = 0x0040;
    private const uint FofNoErrorUi = 0x0400;
    private const uint FofxRecycleOnDelete = 0x00080000;
    private const uint FofxEarlyFailure = 0x00100000;
    private const uint RecycleOnlyFlags =
        FofSilent | FofNoConfirmation | FofAllowUndo | FofNoErrorUi |
        FofxRecycleOnDelete | FofxEarlyFailure;

    private static readonly Guid ClsidFileOperation = new("3ad05575-8857-4850-9277-11b85bdb8e09");
    private static readonly Guid IidFileOperation = new("947aab5f-0a5c-4c13-b4d6-4bf7836fc9f8");
    private static readonly Guid IidShellItem = new("43826d1e-e718-42ee-bc55-a1e261c37bfe");

    [LibraryImport("ole32.dll")]
    private static partial int CoInitializeEx(nint reserved, uint coInit);

    [LibraryImport("ole32.dll")]
    private static partial void CoUninitialize();

    [LibraryImport("ole32.dll")]
    private static partial int CoCreateInstance(
        in Guid rclsid,
        nint pUnkOuter,
        uint dwClsContext,
        in Guid riid,
        out nint ppv);

    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int SHCreateItemFromParsingName(
        string pszPath,
        nint pbc,
        in Guid riid,
        out nint ppv);

    /// <summary>
    /// Must run on a single-threaded apartment thread; <see cref="SystemTrashService"/>
    /// gives the Windows dispatch a short-lived STA worker for that reason.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public static unsafe TrashResult MoveToTrash(string fullPath)
    {
        if (IsUnsupportedLocation(fullPath))
        {
            return TrashResult.Failed(TrashFailure.Unsupported);
        }

        nint operation = nint.Zero;
        nint item = nint.Zero;
        var comInitialized = false;
        try
        {
            var result = CoInitializeEx(
                nint.Zero,
                CoInitApartmentThreaded | CoInitDisableOle1Dde);
            if (result < 0)
            {
                return TrashResult.Failed(MapHresult(result));
            }

            comInitialized = true;
            result = CoCreateInstance(
                ClsidFileOperation,
                nint.Zero,
                ClsctxAll,
                IidFileOperation,
                out operation);
            if (result < 0)
            {
                return TrashResult.Failed(MapHresult(result));
            }

            var operationVtable = *(nint**)operation;

            var setOperationFlags =
                (delegate* unmanaged[Stdcall]<nint, uint, int>)operationVtable[5];
            result = setOperationFlags(operation, RecycleOnlyFlags);
            if (result < 0)
            {
                return TrashResult.Failed(MapHresult(result));
            }

            result = SHCreateItemFromParsingName(fullPath, nint.Zero, IidShellItem, out item);
            if (result < 0)
            {
                return TrashResult.Failed(MapHresult(result));
            }

            var deleteItem = (delegate* unmanaged[Stdcall]<nint, nint, nint, int>)operationVtable[18];
            result = deleteItem(operation, item, nint.Zero);
            if (result < 0)
            {
                return TrashResult.Failed(MapHresult(result));
            }

            var performOperations = (delegate* unmanaged[Stdcall]<nint, int>)operationVtable[21];
            result = performOperations(operation);
            if (result < 0)
            {
                return TrashResult.Failed(MapHresult(result));
            }

            var aborted = 0;
            var getAnyOperationsAborted =
                (delegate* unmanaged[Stdcall]<nint, int*, int>)operationVtable[22];
            result = getAnyOperationsAborted(operation, &aborted);
            if (result < 0)
            {
                return TrashResult.Failed(MapHresult(result));
            }

            return aborted != 0
                ? TrashResult.Failed(TrashFailure.Unknown)
                : TrashResult.Success;
        }
        finally
        {
            ReleaseCom(item);
            ReleaseCom(operation);
            if (comInitialized)
            {
                CoUninitialize();
            }
        }
    }

    internal static unsafe void ReleaseCom(nint unknown)
    {
        if (unknown == nint.Zero)
        {
            return;
        }

        var vtable = *(nint**)unknown;
        var release = (delegate* unmanaged[Stdcall]<nint, uint>)vtable[2];
        _ = release(unknown);
    }

    /// <summary>
    /// The shell's recycling mode is only meaningful on a local volume and never on
    /// the recycle bin itself. Refusing those cases removes the permanent-delete path
    /// before the shell operation is even created.
    /// </summary>
    internal static bool IsUnsupportedLocation(string fullPath)
    {
        var trimmed = fullPath.TrimEnd('\\', '/');
        if (trimmed.Length <= 2 || string.Equals(trimmed, Path.GetPathRoot(fullPath)?.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (fullPath.StartsWith(@"\\", StringComparison.Ordinal))
        {
            return !fullPath.StartsWith(@"\\?\C:\", StringComparison.OrdinalIgnoreCase);
        }

        foreach (var segment in fullPath.Split('\\', '/'))
        {
            if (string.Equals(segment, "$Recycle.Bin", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        try
        {
            var root = Path.GetPathRoot(fullPath);
            return string.IsNullOrEmpty(root) || new DriveInfo(root).DriveType == DriveType.Network;
        }
        catch
        {
            return true;
        }
    }

    internal static TrashFailure MapHresult(int hresult)
    {
        if (hresult >= 0)
        {
            return TrashFailure.None;
        }

        // HRESULT_FROM_WIN32(ERROR_*) values carry the Win32 code in the low word.
        if ((hresult & unchecked((int)0xFFFF0000)) == unchecked((int)0x80070000))
        {
            return MapWin32Code(hresult & 0xFFFF);
        }

        return hresult switch
        {
            unchecked((int)0x80040154) => TrashFailure.Unsupported, // REGDB_E_CLASSNOTREG
            unchecked((int)0x800401F3) => TrashFailure.Unsupported, // CO_E_CLASSSTRING
            unchecked((int)0x80030005) => TrashFailure.AccessDenied, // STG_E_ACCESSDENIED
            unchecked((int)0x80270021) or unchecked((int)0x80270022) or
                unchecked((int)0x8027003F) => TrashFailure.AccessDenied,
            unchecked((int)0x80270023) or unchecked((int)0x80270024) => TrashFailure.NotFound,
            unchecked((int)0x80270027) or unchecked((int)0x80270028) => TrashFailure.InUse,
            // Recycling is disabled, the file is too large for the bin, its path is
            // too long for a recycled entry, or the bin itself is unavailable.
            unchecked((int)0x80270036) or unchecked((int)0x80270037) or
                unchecked((int)0x80270038) or unchecked((int)0x8027003A) => TrashFailure.Unsupported,
            _ => TrashFailure.Unknown
        };
    }

    private static TrashFailure MapWin32Code(int code) => code switch
    {
        2 or 3 or 0x402 => TrashFailure.NotFound,
        5 or 0x78 or 0x79 => TrashFailure.AccessDenied,
        32 or 33 => TrashFailure.InUse,
        _ => TrashFailure.Unknown
    };
}
