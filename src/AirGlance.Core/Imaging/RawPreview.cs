namespace AirGlance.Core.Imaging;

/// <summary>How a preview is stored inside the container.</summary>
public enum RawPreviewKind
{
    /// <summary>
    /// An IFD-level JPEG pointer (tags 513/514). This is what DNG, CR2, NEF and ARW
    /// write for their full-size preview.
    /// </summary>
    JpegInterchange,

    /// <summary>A strip or tile marked as JPEG (compression 7), which is the other common layout.</summary>
    JpegStrip
}

/// <summary>
/// One JPEG preview the camera embedded in a RAW file: a byte range inside that file plus
/// the pixel size the IFD claims for it. Nothing here describes the sensor image.
/// </summary>
public readonly record struct RawPreview(
    long Offset,
    int Length,
    int Width,
    int Height,
    RawPreviewKind Kind)
{
    public long PixelCount => (long)Width * Height;

    /// <summary>
    /// A ranking key: the pixel count when the container states one, otherwise a byte
    /// estimate, because several cameras (Sony, Panasonic) omit the size tags and only the
    /// JPEG header knows how big the preview is.
    /// </summary>
    public long SizeHint => PixelCount > 0 ? PixelCount : (long)Length * 16;
}
