using AirGlance.Core.Files;

namespace AirGlance.Core.Imaging;

/// <summary>
/// The CMYK press space assumed for a file that does not state one.
///
/// <para>
/// A CMYK JPEG normally embeds an ICC profile, and Skia converts it correctly — checked
/// against a SWOP reference, where pure cyan lands within one code value of LittleCMS.
/// Without a profile libjpeg falls back to the ink complement, which renders every ink as
/// a fully saturated primary: pure cyan becomes (0, 255, 255) where the same file shows
/// (0, 159, 215) in Photoshop, which assigns its default press space instead. That is the
/// "CMYK looks too vivid" complaint, and the fix is to supply the missing space rather
/// than to soften the naive result.
/// </para>
///
/// <para>
/// The built-in profile is <c>CGATS001Compat-v2-micro.icc</c> from the Compact ICC
/// Profiles project, released under CC0 and modelled on Adobe's U.S. Web Coated (SWOP) v2.
/// It is 8 KB and embedded in the assembly. <see cref="CmykAssumption"/> may replace it
/// with a profile the user chose, e.g. the working space their Photoshop uses; this class
/// only ever supplies a space to a CMYK JPEG that carries no profile of its own.
/// </para>
/// </summary>
internal static class CmykDefaultProfile
{
    private const string ResourceName = "AirGlance.Core.Resources.cmyk-default.icc";

    /// <summary>"ICC_PROFILE\0" plus the sequence and count bytes of an APP2 segment.</summary>
    private const int SegmentPayloadOverhead = 12 + 2;

    private static readonly Lazy<byte[]> LazyBytes = new(Load);

    public static byte[] Bytes => LazyBytes.Value;

    /// <summary>
    /// The name shown in the information panel. Deliberately not the profile's own
    /// description tag, which is the terse colour-space code "uCMY".
    /// </summary>
    public const string Description = "CGATS001";

    /// <summary>True when <paramref name="header"/> describes a CMYK JPEG with no profile.</summary>
    public static bool Applies(ImageHeader header) =>
        string.Equals(header.ColorModeName, "CMYK", StringComparison.Ordinal) &&
        header.IccProfile is null;

    /// <summary>True when <paramref name="path"/> is a CMYK JPEG that states no profile.</summary>
    public static bool NeedsProfile(string path) =>
        SupportedFormats.IsJpeg(path) && Applies(ImageHeaderReader.Read(path));

    /// <summary>
    /// Returns <paramref name="jpeg"/> with the profile added as an APP2 segment right after
    /// the SOI marker, so the codec has a source colour space to convert from. A file that
    /// is not a JPEG, or already carries a profile, is returned unchanged.
    /// </summary>
    public static byte[] WithProfile(byte[] jpeg)
    {
        if (jpeg.Length < 2 || jpeg[0] != 0xFF || jpeg[1] != 0xD8)
        {
            return jpeg;
        }

        var profile = CmykAssumption.Current.Bytes;
        var payload = SegmentPayloadOverhead + profile.Length;

        // The length field covers itself and the payload, but not the marker.
        var segmentLength = payload + 2;
        var patched = GC.AllocateUninitializedArray<byte>(jpeg.Length + 4 + payload);

        var offset = 0;
        patched[offset++] = 0xFF;
        patched[offset++] = 0xD8;
        patched[offset++] = 0xFF;
        patched[offset++] = 0xE2;
        patched[offset++] = (byte)(segmentLength >> 8);
        patched[offset++] = (byte)segmentLength;
        "ICC_PROFILE\0"u8.CopyTo(patched.AsSpan(offset));
        offset += 12;
        patched[offset++] = 1;
        patched[offset++] = 1;
        profile.CopyTo(patched, offset);
        offset += profile.Length;
        jpeg.AsSpan(2).CopyTo(patched.AsSpan(offset));

        return patched;
    }

    private static byte[] Load()
    {
        using var stream = typeof(CmykDefaultProfile).Assembly
            .GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException(
                $"The embedded CMYK profile '{ResourceName}' is missing from the assembly.");

        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }
}
