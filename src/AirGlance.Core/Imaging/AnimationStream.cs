using SkiaSharp;

namespace AirGlance.Core.Imaging;

/// <summary>
/// Decodes an animated GIF or WebP one frame at a time, at its native resolution.
///
/// <para>
/// The codec is kept open, so a frame is one incremental step over the frame before
/// it: <c>SKCodecOptions(index, priorFrame)</c> tells Skia that the destination buffer
/// already holds the previously composited frame, and it applies that frame's own
/// disposal, blend and sub-rect delta on top. Measured on a 354-frame 1120 x 760 GIF,
/// stepping through every frame this way takes 119 ms in total (0.34 ms per frame)
/// while decoding each frame as a standalone request takes 21.9 s, because a lone
/// request has to replay every earlier frame.
/// </para>
///
/// <para>
/// Only one composited canvas is alive, so a long animation costs one frame of memory
/// instead of one frame per image. That is what lets the frames stay at full
/// resolution; the previous implementation traded sharpness for memory.
/// </para>
/// </summary>
internal sealed class AnimationStream : IDisposable
{
    private readonly string _path;
    private readonly int[] _delays;
    private readonly SKImageInfo _info;

    private SKCodec? _codec;
    private byte[]? _canvas;
    private int _lastIndex = -1;
    private bool _disposed;

    private AnimationStream(
        string path,
        SKImageInfo info,
        int[] delays,
        int repetitionCount,
        SKCodec codec)
    {
        _path = path;
        _info = info;
        _delays = delays;
        RepetitionCount = repetitionCount;
        _codec = codec;
    }

    public int FrameCount => _delays.Length;

    public int SourceWidth => _info.Width;

    public int SourceHeight => _info.Height;

    public IReadOnlyList<int> DelaysMilliseconds => _delays;

    /// <summary>-1 means loop forever, matching SKCodec's GIF convention.</summary>
    public int RepetitionCount { get; }

    /// <summary>
    /// Opens <paramref name="path"/> as an animation, or returns null when it holds a
    /// single frame. The caller owns the returned object and must dispose it.
    /// </summary>
    public static AnimationStream? TryOpen(string path)
    {
        var codec = CreateCodec(path);
        if (codec is null)
        {
            return null;
        }

        try
        {
            var frameCount = codec.FrameCount;
            if (frameCount <= 1)
            {
                return null;
            }

            var frameInfos = codec.FrameInfo;
            var delays = new int[frameCount];
            for (var index = 0; index < frameCount; index++)
            {
                var duration = index < frameInfos.Length ? frameInfos[index].Duration : 0;
                delays[index] = Math.Clamp(duration <= 0 ? 100 : duration, 20, 10_000);
            }

            var info = new SKImageInfo(
                codec.Info.Width,
                codec.Info.Height,
                SKColorType.Bgra8888,
                SKAlphaType.Premul,
                SKColorSpace.CreateSrgb());

            var result = new AnimationStream(path, info, delays, codec.RepetitionCount, codec);
            codec = null;
            return result;
        }
        finally
        {
            // A null here means the codec was handed to the new stream, which owns it.
            codec?.Dispose();
        }
    }

    /// <summary>Decodes frame <paramref name="index"/> and returns a private copy.</summary>
    public DecodedBitmap GetFrame(int index)
    {
        var canvas = EnsureFrame(index);
        return new DecodedBitmap(
            _info.Width,
            _info.Height,
            (byte[])canvas.Clone(),
            _info.Width,
            _info.Height,
            1.0);
    }

    /// <summary>
    /// Decodes frame <paramref name="index"/> and copies it into <paramref name="destination"/>,
    /// which must hold <c>width * height * 4</c> bytes. Used to fill a bitmap buffer
    /// without allocating a frame-sized array per step.
    /// </summary>
    public void CopyFrame(int index, Span<byte> destination)
    {
        var canvas = EnsureFrame(index);
        if (destination.Length < canvas.Length)
        {
            throw new ArgumentException("The destination is smaller than one animation frame.", nameof(destination));
        }

        canvas.AsSpan().CopyTo(destination);
    }

    /// <summary>
    /// Advances the codec until <paramref name="index"/> is the composited canvas and
    /// returns that canvas. The array is reused by the next call, so callers must copy
    /// anything they keep.
    /// </summary>
    public byte[] EnsureFrame(int index)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if ((uint)index >= (uint)FrameCount)
        {
            throw new ArgumentOutOfRangeException(
                nameof(index),
                index,
                "The frame index is outside the animation.");
        }

        _canvas ??= new byte[checked(_info.Width * _info.Height * 4)];

        // Playback is sequential, so the common path is one step forward from _lastIndex.
        // Anything else (a loop, a backward jump) restarts: the codec cannot rewind, and
        // a restart costs one codec construction plus one frame.
        if (_codec is null || index <= _lastIndex)
        {
            Restart();
        }

        while (_lastIndex < index)
        {
            DecodeNext();
        }

        return _canvas;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _codec?.Dispose();
        _codec = null;
        _canvas = null;
        _lastIndex = -1;
    }

    private void Restart()
    {
        _codec?.Dispose();
        _codec = null;
        _lastIndex = -1;
        _codec = CreateCodec(_path)
            ?? throw new ImageLoadException(
                ImageLoadFailure.Corrupt,
                "The animation could not be read.",
                _path,
                Path.GetExtension(_path));
    }

    /// <summary>
    /// Opens the file and hands it to a codec. SkiaSharp takes ownership of the stream it
    /// is given and closes it when the codec is disposed, so nothing else may use it — a
    /// rewind has to open the file again rather than seek the original.
    /// </summary>
    private static SKCodec? CreateCodec(string path)
    {
        var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete,
            bufferSize: 64 * 1024,
            FileOptions.SequentialScan);

        var codec = SKCodec.Create(stream);
        if (codec is null)
        {
            stream.Dispose();
        }

        return codec;
    }

    private void DecodeNext()
    {
        var codec = _codec
            ?? throw new ObjectDisposedException(nameof(AnimationStream));
        var canvas = _canvas
            ?? throw new ObjectDisposedException(nameof(AnimationStream));

        var next = _lastIndex + 1;
        var options = next == 0
            ? new SKCodecOptions(0)
            : new SKCodecOptions(next, _lastIndex);

        SKCodecResult result;
        unsafe
        {
            fixed (byte* destination = canvas)
            {
                result = codec.GetPixels(_info, (IntPtr)destination, options);
            }
        }

        if (result != SKCodecResult.Success)
        {
            throw new ImageLoadException(
                ImageLoadFailure.Corrupt,
                $"The animation frame could not be decoded ({result}).",
                _path,
                Path.GetExtension(_path));
        }

        _lastIndex = next;
    }
}
