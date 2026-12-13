namespace AirGlance.Core.Imaging;

/// <summary>
/// Converts CMYK ink coverage into sRGB through the press table generated from the bundled
/// CC0 profile (see <c>tools/make-cmyk-lut.py</c>).
///
/// <para>
/// Skia can colour-manage an RGB image and it can colour-manage a CMYK JPEG, because its
/// JPEG decoder owns that conversion, but it has no CMYK colour type: a PSD's CMYK planes
/// reach us as raw samples. The alternative to a colour-management library is a table: the
/// profile is sampled on an 11 x 11 x 11 x 11 grid offline and interpolated in four
/// dimensions at runtime. Measured against LittleCMS on 4 096 random inks, the table is
/// within 0.5 code values on average, 4 at the 99th percentile and 12 at worst — an order
/// of magnitude better than the ink complement it replaces, which is off by 18 on average
/// and 62 at worst.
/// </para>
///
/// <para>
/// Values are ink coverage: 0 is paper, 255 is a full film. PSD and JPEG store the planes
/// the other way round, so callers invert first.
/// </para>
/// </summary>
internal static class CmykPressConversion
{
    private const string ResourceName = "AirGlance.Core.Resources.cmyk-press.lut";

    /// <summary>Points per axis in the embedded table; also the value stored in its header.</summary>
    private const int Grid = 11;

    private const int HeaderBytes = 8;

    private const int StrideCyan = Grid * Grid * Grid * 3;
    private const int StrideMagenta = Grid * Grid * 3;
    private const int StrideYellow = Grid * 3;
    private const int StrideBlack = 3;

    private static readonly Lazy<byte[]> LazyTable = new(Load);

    public static void ToSrgb(
        byte cyan,
        byte magenta,
        byte yellow,
        byte black,
        out byte red,
        out byte green,
        out byte blue)
    {
        var table = LazyTable.Value;

        var cyanPosition = cyan * (Grid - 1) / 255f;
        var magentaPosition = magenta * (Grid - 1) / 255f;
        var yellowPosition = yellow * (Grid - 1) / 255f;
        var blackPosition = black * (Grid - 1) / 255f;

        var cyanIndex = Math.Min((int)cyanPosition, Grid - 2);
        var magentaIndex = Math.Min((int)magentaPosition, Grid - 2);
        var yellowIndex = Math.Min((int)yellowPosition, Grid - 2);
        var blackIndex = Math.Min((int)blackPosition, Grid - 2);

        var cyanFraction = cyanPosition - cyanIndex;
        var magentaFraction = magentaPosition - magentaIndex;
        var yellowFraction = yellowPosition - yellowIndex;
        var blackFraction = blackPosition - blackIndex;

        var origin = HeaderBytes
            + (cyanIndex * Grid * Grid * Grid
               + magentaIndex * Grid * Grid
               + yellowIndex * Grid
               + blackIndex) * 3;

        // Four nested one-dimensional interpolations: black first, then yellow, magenta and
        // cyan. Fifteen lerps per channel instead of sixteen weighted corners.
        var c0m0y0 = InterpolateBlack(table, origin, blackFraction, out var g0, out var b0);
        var c0m0y1 = InterpolateBlack(table, origin + StrideYellow, blackFraction, out var g1, out var b1);
        var c0m1y0 = InterpolateBlack(table, origin + StrideMagenta, blackFraction, out var g2, out var b2);
        var c0m1y1 = InterpolateBlack(table, origin + StrideMagenta + StrideYellow, blackFraction, out var g3, out var b3);
        var c1m0y0 = InterpolateBlack(table, origin + StrideCyan, blackFraction, out var g4, out var b4);
        var c1m0y1 = InterpolateBlack(table, origin + StrideCyan + StrideYellow, blackFraction, out var g5, out var b5);
        var c1m1y0 = InterpolateBlack(table, origin + StrideCyan + StrideMagenta, blackFraction, out var g6, out var b6);
        var c1m1y1 = InterpolateBlack(table, origin + StrideCyan + StrideMagenta + StrideYellow, blackFraction, out var g7, out var b7);

        var c0m0 = Lerp(Lerp(c0m0y0, c0m0y1, yellowFraction), Lerp(c0m1y0, c0m1y1, yellowFraction), magentaFraction);
        var c0g = Lerp(Lerp(g0, g1, yellowFraction), Lerp(g2, g3, yellowFraction), magentaFraction);
        var c0b = Lerp(Lerp(b0, b1, yellowFraction), Lerp(b2, b3, yellowFraction), magentaFraction);

        var c1m0 = Lerp(Lerp(c1m0y0, c1m0y1, yellowFraction), Lerp(c1m1y0, c1m1y1, yellowFraction), magentaFraction);
        var c1g = Lerp(Lerp(g4, g5, yellowFraction), Lerp(g6, g7, yellowFraction), magentaFraction);
        var c1b = Lerp(Lerp(b4, b5, yellowFraction), Lerp(b6, b7, yellowFraction), magentaFraction);

        red = ToByte(Lerp(c0m0, c1m0, cyanFraction));
        green = ToByte(Lerp(c0g, c1g, cyanFraction));
        blue = ToByte(Lerp(c0b, c1b, cyanFraction));
    }

    private static float InterpolateBlack(
        byte[] table,
        int offset,
        float fraction,
        out float green,
        out float blue)
    {
        var red = Lerp(table[offset], table[offset + StrideBlack], fraction);
        green = Lerp(table[offset + 1], table[offset + StrideBlack + 1], fraction);
        blue = Lerp(table[offset + 2], table[offset + StrideBlack + 2], fraction);
        return red;
    }

    private static float Lerp(float from, float to, float fraction) =>
        from + (to - from) * fraction;

    private static byte ToByte(float value) =>
        (byte)Math.Clamp((int)(value + 0.5f), 0, 255);

    private static byte[] Load()
    {
        using var stream = typeof(CmykPressConversion).Assembly
            .GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException(
                $"The embedded CMYK press table '{ResourceName}' is missing from the assembly.");

        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        var table = buffer.ToArray();

        var expected = HeaderBytes + (Grid * Grid * Grid * Grid * 3);
        if (table.Length != expected ||
            table[0] != (byte)'A' || table[1] != (byte)'C' || table[2] != (byte)'L' || table[3] != (byte)'1')
        {
            throw new InvalidOperationException(
                $"The embedded CMYK press table is not a {Grid}^4 ACL1 table of {expected} bytes.");
        }

        if (table[4] != Grid)
        {
            throw new InvalidOperationException(
                $"The embedded CMYK press table has {table[4]} points per axis, expected {Grid}.");
        }

        return table;
    }
}
