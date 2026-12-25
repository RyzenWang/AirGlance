using AirGlance.App.Services;
using AirGlance.Core.Imaging;
using Xunit;

namespace AirGlance.App.Tests;

public sealed class ImageLoadServiceTests
{
    [Fact]
    public void Stored_preview_is_returned_for_the_same_size_only()
    {
        var service = new ImageLoadService();
        var bitmap = CreateBitmap(4, 4);

        service.Store("photo.jpg", 100, 50, bitmap);

        Assert.True(service.TryGet("photo.jpg", 100, 50, out var cached));
        Assert.Same(bitmap, cached);
        Assert.False(service.TryGet("photo.jpg", 50, 100, out _));
        Assert.False(service.TryGet("other.jpg", 100, 50, out _));
    }

    [Fact]
    public void The_fifth_entry_evicts_the_oldest()
    {
        var service = new ImageLoadService();
        for (var i = 0; i < 5; i++)
        {
            service.Store("photo" + i + ".jpg", 10, 10, CreateBitmap(1, 1));
        }

        Assert.False(service.TryGet("photo0.jpg", 10, 10, out _));
        Assert.True(service.TryGet("photo4.jpg", 10, 10, out _));
    }

    [Fact]
    public void Clear_drops_every_entry()
    {
        var service = new ImageLoadService();
        service.Store("photo.jpg", 10, 10, CreateBitmap(1, 1));

        service.Clear();

        Assert.False(service.TryGet("photo.jpg", 10, 10, out _));
    }

    [Fact]
    public void Remove_drops_every_size_for_only_that_path()
    {
        var service = new ImageLoadService();
        service.Store("photo.jpg", 100, 50, CreateBitmap(4, 4));
        service.Store("photo.jpg", 200, 100, CreateBitmap(4, 4));
        service.Store("photo.jpg.bak", 100, 50, CreateBitmap(4, 4));

        service.Remove("photo.jpg");

        Assert.False(service.TryGet("photo.jpg", 100, 50, out _));
        Assert.False(service.TryGet("photo.jpg", 200, 100, out _));
        Assert.True(service.TryGet("photo.jpg.bak", 100, 50, out _));
    }

    private static DecodedBitmap CreateBitmap(int width, int height) =>
        new(width, height, new byte[width * height * 4], width, height, 1.0);
}
