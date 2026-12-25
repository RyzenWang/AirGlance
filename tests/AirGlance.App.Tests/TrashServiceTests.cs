using AirGlance.App.Services;
using Xunit;

namespace AirGlance.App.Tests;

public sealed class TrashServiceTests
{
    [Fact]
    public void Probe_reports_a_missing_file_without_guessing_its_existence()
    {
        var path = Path.Combine(Path.GetTempPath(), "airglance-missing-" + Guid.NewGuid().ToString("N"), "a.jpg");

        Assert.Equal(TrashFailure.NotFound, SystemTrashService.Probe(path));
    }

    [Fact]
    public void Probe_accepts_an_existing_file()
    {
        var path = Path.GetTempFileName();
        try
        {
            Assert.Equal(TrashFailure.None, SystemTrashService.Probe(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Exceptions_map_to_the_user_visible_failure_categories()
    {
        Assert.Equal(
            TrashFailure.AccessDenied,
            SystemTrashService.Classify(new UnauthorizedAccessException()));
        Assert.Equal(
            TrashFailure.NotFound,
            SystemTrashService.Classify(new FileNotFoundException()));
        Assert.Equal(
            TrashFailure.InUse,
            SystemTrashService.Classify(new IOException("sharing", unchecked((int)0x80070020))));
        Assert.Equal(
            TrashFailure.InUse,
            SystemTrashService.Classify(new IOException("lock", unchecked((int)0x80070021))));
        Assert.Equal(
            TrashFailure.AccessDenied,
            SystemTrashService.Classify(new IOException("access", unchecked((int)0x80070005))));
        Assert.Equal(
            TrashFailure.Unknown,
            SystemTrashService.Classify(new IOException("other", unchecked((int)0x8007001F))));
    }

    [Fact]
    public void Only_transient_failures_offer_retry()
    {
        Assert.True(TrashResult.Failed(TrashFailure.InUse).CanRetry);
        Assert.True(TrashResult.Failed(TrashFailure.AccessDenied).CanRetry);
        Assert.True(TrashResult.Failed(TrashFailure.Unknown).CanRetry);
        Assert.False(TrashResult.Failed(TrashFailure.NotFound).CanRetry);
        Assert.False(TrashResult.Failed(TrashFailure.Unsupported).CanRetry);
        Assert.False(TrashResult.Failed(TrashFailure.None).CanRetry);
    }

    [Fact]
    public void Windows_refuses_roots_network_shares_and_the_recycle_bin()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        Assert.True(WindowsTrash.IsUnsupportedLocation(@"C:\"));
        Assert.True(WindowsTrash.IsUnsupportedLocation(@"\\server\share\photo.jpg"));
        Assert.True(WindowsTrash.IsUnsupportedLocation(@"C:\$Recycle.Bin\S-1-5-21\a.jpg"));
        Assert.False(WindowsTrash.IsUnsupportedLocation(@"C:\photos\a.jpg"));
    }

    [Fact]
    public void File_operation_hresult_codes_are_classified()
    {
        Assert.Equal(TrashFailure.InUse, WindowsTrash.MapHresult(unchecked((int)0x80070020)));
        Assert.Equal(TrashFailure.InUse, WindowsTrash.MapHresult(unchecked((int)0x80070021)));
        Assert.Equal(TrashFailure.AccessDenied, WindowsTrash.MapHresult(unchecked((int)0x80070005)));
        Assert.Equal(TrashFailure.AccessDenied, WindowsTrash.MapHresult(unchecked((int)0x80070078)));
        Assert.Equal(TrashFailure.AccessDenied, WindowsTrash.MapHresult(unchecked((int)0x80030005)));
        Assert.Equal(TrashFailure.NotFound, WindowsTrash.MapHresult(unchecked((int)0x80070002)));
        Assert.Equal(TrashFailure.NotFound, WindowsTrash.MapHresult(unchecked((int)0x80070003)));
        Assert.Equal(TrashFailure.Unsupported, WindowsTrash.MapHresult(unchecked((int)0x80040154)));
        Assert.Equal(TrashFailure.AccessDenied, WindowsTrash.MapHresult(unchecked((int)0x80270021)));
        Assert.Equal(TrashFailure.InUse, WindowsTrash.MapHresult(unchecked((int)0x80270027)));
        Assert.Equal(TrashFailure.NotFound, WindowsTrash.MapHresult(unchecked((int)0x80270023)));
        Assert.Equal(TrashFailure.Unsupported, WindowsTrash.MapHresult(unchecked((int)0x80270036)));
        Assert.Equal(TrashFailure.Unsupported, WindowsTrash.MapHresult(unchecked((int)0x80270037)));
        Assert.Equal(TrashFailure.Unsupported, WindowsTrash.MapHresult(unchecked((int)0x80270038)));
        Assert.Equal(TrashFailure.Unsupported, WindowsTrash.MapHresult(unchecked((int)0x8027003A)));
        Assert.Equal(TrashFailure.Unknown, WindowsTrash.MapHresult(unchecked((int)0x8007007C)));
        Assert.Equal(TrashFailure.None, WindowsTrash.MapHresult(0));
    }

    [Fact]
    public void FreeDesktop_trash_info_encodes_the_original_path_and_time()
    {
        var date = new DateTime(2026, 12, 25, 13, 14, 15, DateTimeKind.Unspecified);

        var body = TrashInfo.Create("/home/å/My Photo.jpg", date);

        Assert.Contains("Path=/home/%C3%A5/My%20Photo.jpg\n", body, StringComparison.Ordinal);
        Assert.Contains("DeletionDate=2026-12-25T13:14:15\n", body, StringComparison.Ordinal);
        Assert.StartsWith("[Trash Info]\n", body, StringComparison.Ordinal);
    }

    [Fact]
    public void Linux_refuses_to_trash_the_trash_itself()
    {
        var homeTrash = "/home/user/.local/share/Trash";

        Assert.True(LinuxTrash.IsTrashLocation(homeTrash + "/files/a.jpg", homeTrash, 1000));
        Assert.True(LinuxTrash.IsTrashLocation("/media/disk/.Trash-1000/files/a.jpg", homeTrash, 1000));
        Assert.False(LinuxTrash.IsTrashLocation("/home/user/Pictures/a.jpg", homeTrash, 1000));
    }
}
