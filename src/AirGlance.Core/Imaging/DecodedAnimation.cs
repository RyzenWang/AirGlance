namespace AirGlance.Core.Imaging;

/// <summary>
/// A decoded animated GIF or WebP. Frames are composited on demand from the file
/// rather than held in memory, so a long animation opens immediately and keeps its
/// native resolution instead of being downscaled to fit a memory budget.
///
/// <para>
/// The object owns an open file handle. It is <see cref="IDisposable"/>, and the owner
/// (the view model or a dual pane) must dispose it when the animation is replaced.
/// Frames may be requested in any order; sequential requests are the cheap path.
/// </para>
/// </summary>
public sealed class DecodedAnimation : IDisposable
{
    private readonly AnimationStream _stream;
    private bool _disposed;

    internal DecodedAnimation(AnimationStream stream)
    {
        _stream = stream;
    }

    public int FrameCount => _stream.FrameCount;

    /// <summary>Width of one frame, which is the file's own width.</summary>
    public int SourceWidth => _stream.SourceWidth;

    /// <summary>Height of one frame, which is the file's own height.</summary>
    public int SourceHeight => _stream.SourceHeight;

    public IReadOnlyList<int> DelaysMilliseconds => _stream.DelaysMilliseconds;

    /// <summary>-1 means loop forever, matching SKCodec's GIF convention.</summary>
    public int RepetitionCount => _stream.RepetitionCount;

    /// <summary>
    /// Decodes one composited frame at full resolution. The result is a private copy,
    /// owned by the caller.
    /// </summary>
    public DecodedBitmap GetFrame(int index)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return _stream.GetFrame(index);
    }

    /// <summary>
    /// Decodes one composited frame into <paramref name="destination"/>, which must hold
    /// <c>SourceWidth * SourceHeight * 4</c> bytes. This is the allocation-free path the
    /// player uses to fill a bitmap it already owns.
    /// </summary>
    public void CopyFramePixels(int index, Span<byte> destination)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _stream.CopyFrame(index, destination);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _stream.Dispose();
    }
}
