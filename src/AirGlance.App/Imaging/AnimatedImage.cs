using AirGlance.App.Rendering;
using AirGlance.Core.Imaging;
using Avalonia.Media.Imaging;

namespace AirGlance.App.Imaging;

/// <summary>
/// UI-thread bitmaps for an animated GIF. The view model owns this object; the viewer
/// borrows the frames and stops its timer before the object is disposed.
///
/// <para>
/// Only a handful of frames are converted to bitmaps at a time. The source animation
/// decodes on demand, so the player asks for the next frame as it advances rather than
/// the whole animation being materialised up front. That is what keeps a 354-frame GIF
/// opening immediately at full resolution.
/// </para>
/// </summary>
public sealed class AnimatedImage : IDisposable
{
    /// <summary>
    /// Frames kept as bitmaps before the oldest is released. Playback is sequential, so
    /// this only has to survive a loop wrap and the render pass that reads the bitmap it
    /// was just handed.
    /// </summary>
    private const int MinimumCachedFrames = 4;

    private const int MaximumCachedFrames = 16;

    private const long MaximumCachedBytes = 48L * 1024 * 1024;

    private readonly DecodedAnimation _animation;
    private readonly Dictionary<int, WriteableBitmap> _cache = [];
    private readonly Queue<int> _order = new();
    private readonly int _cacheCapacity;
    private readonly long _frameBytes;
    private bool _disposed;

    /// <summary>
    /// <paramref name="firstFrame"/> lets the caller hand over a frame it had to decode
    /// anyway, so opening an animation does not decode frame 0 twice.
    /// </summary>
    public AnimatedImage(DecodedAnimation animation, DecodedBitmap? firstFrame = null)
    {
        ArgumentNullException.ThrowIfNull(animation);
        _animation = animation;
        SourceWidth = animation.SourceWidth;
        SourceHeight = animation.SourceHeight;
        DelaysMilliseconds = animation.DelaysMilliseconds;
        RepetitionCount = animation.RepetitionCount;

        // The frames are decoded at their native size, so a frame is width * height * 4
        // bytes. A large frame gets a small cache rather than being scaled down: the
        // decoder can rebuild any frame in well under a millisecond per step.
        _frameBytes = (long)animation.SourceWidth * animation.SourceHeight * 4;
        _cacheCapacity = (int)Math.Clamp(
            _frameBytes <= 0 ? MaximumCachedFrames : MaximumCachedBytes / _frameBytes,
            MinimumCachedFrames,
            MaximumCachedFrames);

        if (firstFrame is not null)
        {
            _cache[0] = BitmapFactory.FromDecoded(firstFrame);
            _order.Enqueue(0);
        }
    }

    public int FrameCount => _animation.FrameCount;

    public IReadOnlyList<int> DelaysMilliseconds { get; }

    public int SourceWidth { get; }

    public int SourceHeight { get; }

    /// <summary>Frames are decoded at native resolution, so the viewer always draws 1:1.</summary>
    public double Scale => 1.0;

    public int RepetitionCount { get; }

    /// <summary>
    /// The bitmap for <paramref name="index"/>, decoded and converted on first use. The
    /// returned bitmap stays valid until the cache wraps around it.
    /// </summary>
    public WriteableBitmap GetFrame(int index)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if ((uint)index >= (uint)FrameCount)
        {
            throw new ArgumentOutOfRangeException(
                nameof(index),
                index,
                "The frame index is outside the animation.");
        }

        if (_cache.TryGetValue(index, out var cached))
        {
            return cached;
        }

        var bitmap = BitmapFactory.FromAnimation(_animation, index);
        _cache[index] = bitmap;
        _order.Enqueue(index);
        TrimCache(index);
        return bitmap;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        foreach (var frame in _cache.Values)
        {
            frame.Dispose();
        }

        _cache.Clear();
        _order.Clear();
        _animation.Dispose();
    }

    private void TrimCache(int current)
    {
        while (_order.Count > _cacheCapacity)
        {
            var oldest = _order.Dequeue();
            if (oldest == current)
            {
                // Never release the bitmap the viewer is drawing right now.
                _order.Enqueue(oldest);
                break;
            }

            if (_cache.Remove(oldest, out var bitmap))
            {
                bitmap.Dispose();
            }
        }
    }
}
