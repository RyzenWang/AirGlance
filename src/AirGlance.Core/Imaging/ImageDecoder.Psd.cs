namespace AirGlance.Core.Imaging;

public static partial class ImageDecoder
{
    /// <summary>
    /// PSD is read as the flattened composite only. The decoder skips the layer and mask
    /// section by its declared length, so a layered file costs the same as its composite.
    /// </summary>
    private static DecodedImageBuffer DecodePsdRaw(string path, CancellationToken cancellationToken) =>
        PsdPreviewDecoder.DecodeRaw(path, cancellationToken);
}
