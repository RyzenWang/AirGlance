namespace AirGlance.Core.Imaging;

/// <summary>Everything the information panel needs, read without decoding the pixels.</summary>
public sealed class ImageMetadata
{
    public required string FilePath { get; init; }

    public required string FileName { get; init; }

    public required long FileSizeBytes { get; init; }

    public required DateTimeOffset LastWriteTime { get; init; }

    /// <summary>Stored width, before EXIF orientation.</summary>
    public required int RawWidth { get; init; }

    public required int RawHeight { get; init; }

    /// <summary>Display width, after EXIF orientation.</summary>
    public required int DisplayWidth { get; init; }

    public required int DisplayHeight { get; init; }

    public ImageOrientation Orientation { get; init; } = ImageOrientation.TopLeft;

    public required string FormatName { get; init; }

    /// <summary>
    /// True when the pixels are the JPEG preview a camera stored in a RAW container rather
    /// than a developed image, so the interface can say where an exported copy came from.
    /// </summary>
    public bool IsCameraPreview { get; init; }

    /// <summary>
    /// The raw frame the preview was reduced from, when the container states it. Zero for
    /// CR2, CR3, RAF and RW2, which keep it somewhere this reader does not look.
    /// </summary>
    public int RawFrameWidth { get; init; }

    public int RawFrameHeight { get; init; }

    /// <summary>
    /// True when the raw frame is wide enough to be worth showing next to the preview size:
    /// a 6080 x 4044 frame for a 6048 x 4032 preview is noise, a 9600 x 6376 frame for a
    /// 1616 x 1080 preview explains why the view looks soft.
    /// </summary>
    public bool HasLargerRawFrame =>
        RawFrameWidth >= 1.2 * Math.Max(1, RawWidth) && RawFrameHeight >= 1.2 * Math.Max(1, RawHeight);

    /// <summary>Number of frames in an animated GIF; 1 for still images.</summary>
    public int FrameCount { get; init; } = 1;

    public bool IsAnimated => FrameCount > 1;

    public int BitDepth { get; init; } = 8;

    /// <summary>The source colour mode, for example RGB, CMYK, Indexed or Grayscale.</summary>
    public string? ColorModeName { get; init; }

    /// <summary>True when the decoded composite carries an alpha channel or a transparent palette index.</summary>
    public bool HasAlpha { get; init; }

    /// <summary>Number of layers when the container reports it; zero when unknown.</summary>
    public int LayerCount { get; init; }

    /// <summary>
    /// Channels beyond the colour plates and the merged transparency: spot inks or extra
    /// alpha channels. Photoshop composites spot channels as additional inks; the viewer
    /// shows only the merged colour plates, so a document whose artwork lives in these
    /// channels looks blank here.
    /// </summary>
    public int ExtraChannelCount { get; init; }

    /// <summary>Horizontal resolution in dots per inch, or zero when the file does not state it.</summary>
    public double HorizontalResolution { get; init; }

    /// <summary>Vertical resolution in dots per inch, or zero when the file does not state it.</summary>
    public double VerticalResolution { get; init; }

    /// <summary>Description of the embedded ICC profile, or null when the file has none.</summary>
    public string? IccDescription { get; init; }

    /// <summary>
    /// False when the decoded pixels stay in the source colour space. The profile is
    /// still shown, but the viewer must not claim a conversion it did not perform.
    /// </summary>
    public bool IccAppliedToPixels { get; init; } = true;

    /// <summary>
    /// True when the file states no colour profile and the viewer supplied its own press
    /// space, which is what a CMYK JPEG without a profile gets. The information panel says
    /// so rather than presenting an assumed conversion as the file's own space.
    /// </summary>
    public bool IccAssumed { get; init; }

    /// <summary>
    /// The space the pixels were actually converted through, when that is not the file's own
    /// profile. A CMYK PSD names its profile in the ICC row but is converted through the
    /// bundled press table, because Skia has no CMYK colour type to hand that profile to.
    /// </summary>
    public string? ConvertedThroughIccName { get; init; }

    public ExifDetails Exif { get; init; } = ExifDetails.Empty;

    public bool HasIccProfile => !string.IsNullOrWhiteSpace(IccDescription);

    /// <summary>What the viewer shows, for example "Display P3 → sRGB".</summary>
    public string ColorSpaceDisplay =>
        ConvertedThroughIccName is { Length: > 0 } converted
            ? $"{converted} → sRGB"
            : !HasIccProfile || IccDescription!.Contains("sRGB", StringComparison.OrdinalIgnoreCase)
                ? "sRGB"
                : IccAppliedToPixels
                    ? $"{IccDescription} → sRGB"
                    : IccDescription!;

    public double Megapixels => DisplayWidth * (double)DisplayHeight / 1_000_000d;

    /// <summary>
    /// A copy that reports a real orientation: display dimensions are swapped for the
    /// quarter turns that do, and the tag is recorded. Used by readers that describe the
    /// stored raster but display an oriented image.
    /// </summary>
    public ImageMetadata WithOrientation(ImageOrientation orientation)
    {
        if (orientation == Orientation)
        {
            return this;
        }

        var (displayWidth, displayHeight) = orientation.OrientedSize(RawWidth, RawHeight);
        return new ImageMetadata
        {
            FilePath = FilePath,
            FileName = FileName,
            FileSizeBytes = FileSizeBytes,
            LastWriteTime = LastWriteTime,
            RawWidth = RawWidth,
            RawHeight = RawHeight,
            DisplayWidth = displayWidth,
            DisplayHeight = displayHeight,
            Orientation = orientation,
            FormatName = FormatName,
            FrameCount = FrameCount,
            BitDepth = BitDepth,
            ColorModeName = ColorModeName,
            HasAlpha = HasAlpha,
            LayerCount = LayerCount,
            ExtraChannelCount = ExtraChannelCount,
            HorizontalResolution = HorizontalResolution,
            VerticalResolution = VerticalResolution,
            IccDescription = IccDescription,
            IccAppliedToPixels = IccAppliedToPixels,
            IccAssumed = IccAssumed,
            ConvertedThroughIccName = ConvertedThroughIccName,
            Exif = Exif
        };
    }
}
