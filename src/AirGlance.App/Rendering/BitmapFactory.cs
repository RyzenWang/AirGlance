using System.Buffers;
using AirGlance.Core.Imaging;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace AirGlance.App.Rendering;

/// <summary>
/// Copies decoded BGRA pixels into an Avalonia bitmap. The decoded pixels and the
/// bitmap use the same layout, so this is one bulk copy, not a PNG round trip.
/// </summary>
internal static class BitmapFactory
{
    public static WriteableBitmap FromDecoded(DecodedBitmap image)
    {
        var bitmap = new WriteableBitmap(
            new PixelSize(image.Width, image.Height),
            new Vector(96, 96),
            PixelFormat.Bgra8888,
            AlphaFormat.Premul);

        using var framebuffer = bitmap.Lock();
        unsafe
        {
            var destination = (byte*)framebuffer.Address;
            fixed (byte* source = image.Pixels)
            {
                CopyRows(
                    source,
                    destination,
                    image.Width,
                    image.Height,
                    image.Stride,
                    framebuffer.RowBytes);
            }
        }

        return bitmap;
    }

    /// <summary>
    /// Converts frame <paramref name="index"/> of a streamed animation straight into a new
    /// bitmap. The frame is composited into the decoder's own canvas, so this allocates a
    /// bitmap but no frame-sized intermediate array per step.
    /// </summary>
    public static WriteableBitmap FromAnimation(DecodedAnimation animation, int index)
    {
        ArgumentNullException.ThrowIfNull(animation);
        var width = animation.SourceWidth;
        var height = animation.SourceHeight;
        var bitmap = new WriteableBitmap(
            new PixelSize(width, height),
            new Vector(96, 96),
            PixelFormat.Bgra8888,
            AlphaFormat.Premul);

        using var framebuffer = bitmap.Lock();
        var stride = width * 4;
        unsafe
        {
            var destination = (byte*)framebuffer.Address;
            if (framebuffer.RowBytes == stride)
            {
                var span = new Span<byte>(destination, stride * height);
                animation.CopyFramePixels(index, span);
            }
            else
            {
                // A padded row means the decoder cannot write straight into the bitmap.
                var scratch = ArrayPool<byte>.Shared.Rent(stride * height);
                try
                {
                    animation.CopyFramePixels(index, scratch.AsSpan(0, stride * height));
                    fixed (byte* source = scratch)
                    {
                        CopyRows(source, destination, width, height, stride, framebuffer.RowBytes);
                    }
                }
                finally
                {
                    ArrayPool<byte>.Shared.Return(scratch);
                }
            }
        }

        return bitmap;
    }

    private static unsafe void CopyRows(
        byte* source,
        byte* destination,
        int width,
        int height,
        int sourceStride,
        int destinationStride)
    {
        if (destinationStride == sourceStride)
        {
            Buffer.MemoryCopy(
                source,
                destination,
                (long)destinationStride * height,
                (long)sourceStride * height);
            return;
        }

        var rowBytes = Math.Min(sourceStride, destinationStride);
        for (var y = 0; y < height; y++)
        {
            Buffer.MemoryCopy(
                source + y * sourceStride,
                destination + y * destinationStride,
                destinationStride,
                rowBytes);
        }
    }
}
