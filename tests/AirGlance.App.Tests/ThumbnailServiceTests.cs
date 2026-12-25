using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using AirGlance.App.Services;
using AirGlance.App.ViewModels;
using AirGlance.Core.Storage;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Xunit;

namespace AirGlance.App.Tests;

public sealed class ThumbnailServiceTests
{
    [AvaloniaFact]
    public async Task LoadThumbnailAsync_writes_then_reuses_the_disk_cache()
    {
        var directory = Path.Combine(Path.GetTempPath(), "airglance-thumbs-" + Guid.NewGuid().ToString("N"));
        var asset = Path.Combine(AppContext.BaseDirectory, "Assets", "orientation-1.jpg");
        try
        {
            using var service = new ThumbnailService(new ThumbnailCache(directory));

            var first = await service.LoadThumbnailAsync(asset, CancellationToken.None);
            Assert.NotNull(first);
            first!.Dispose();

            var entry = Assert.Single(Directory.GetFiles(directory, "*.png"));
            var stamp = File.GetLastWriteTimeUtc(entry);

            // A second request must come from the cache: no new entry and no rewrite.
            await Task.Delay(20);
            var second = await service.LoadThumbnailAsync(asset, CancellationToken.None);
            Assert.NotNull(second);
            second!.Dispose();

            Assert.Equal(stamp, File.GetLastWriteTimeUtc(entry));
            Assert.Single(Directory.GetFiles(directory, "*.png"));
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [AvaloniaFact]
    public async Task Start_followed_by_immediate_dispose_skips_dispatcher_work_for_disposed_items()
    {
        var directory = Path.Combine(Path.GetTempPath(), "airglance-thumbs-cancel-" + Guid.NewGuid().ToString("N"));
        var broken = Path.Combine(directory, "broken.jpg");
        Directory.CreateDirectory(directory);
        File.WriteAllText(broken, "not a jpeg");
        try
        {
            var item = new ImageItemViewModel(broken);
            using var service = new ThumbnailService(new ThumbnailCache(directory));
            using var cts = new CancellationTokenSource();

            service.Start([item], cts.Token);
            service.Dispose();
            item.Dispose();

            await Task.Delay(50);
            Dispatcher.UIThread.RunJobs();

            Assert.Null(item.Thumbnail);
            Assert.False(item.ThumbnailFailed);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }
}
