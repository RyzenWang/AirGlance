namespace AirGlance.Core.Imaging;

/// <summary>
/// The colour maths shared by the PSD Lab path and the ICC CMYK path: PCS Lab (D50) to
/// sRGB, and the sRGB transfer function.
/// </summary>
internal static class ColorConversion
{
    /// <summary>PSD stores Lab as three bytes: L 0..255, a and b as value - 128.</summary>
    public static void LabBytesToSrgb(
        byte lightness,
        byte greenRed,
        byte blueYellow,
        out byte red,
        out byte green,
        out byte blue)
    {
        LabToSrgb(
            lightness * 100.0 / 255.0,
            greenRed - 128.0,
            blueYellow - 128.0,
            out red,
            out green,
            out blue);
    }

    /// <summary>
    /// ICC Lab is D50, so the Bradford matrix adapts to D65 before the sRGB primaries.
    /// </summary>
    public static void LabToSrgb(
        double lightness,
        double greenRed,
        double blueYellow,
        out byte red,
        out byte green,
        out byte blue)
    {
        var fy = (lightness + 16.0) / 116.0;
        var fx = fy + greenRed / 500.0;
        var fz = fy - blueYellow / 200.0;
        var x = Inverse(fx) * 0.96422;
        var y = Inverse(fy);
        var z = Inverse(fz) * 0.82521;

        var d65X = 0.9555766 * x - 0.0230393 * y + 0.0631636 * z;
        var d65Y = -0.0282895 * x + 1.0099416 * y + 0.0210077 * z;
        var d65Z = 0.0122982 * x - 0.0204830 * y + 1.3299098 * z;

        var linearRed = 3.2404542 * d65X - 1.5371385 * d65Y - 0.4985314 * d65Z;
        var linearGreen = -0.9692660 * d65X + 1.8760108 * d65Y + 0.0415560 * d65Z;
        var linearBlue = 0.0556434 * d65X - 0.2040259 * d65Y + 1.0572252 * d65Z;

        red = ToSrgbByte(linearRed);
        green = ToSrgbByte(linearGreen);
        blue = ToSrgbByte(linearBlue);
    }

    public static byte ToSrgbByte(double linear)
    {
        var clamped = Math.Clamp(linear, 0.0, 1.0);
        var encoded = clamped <= 0.0031308
            ? 12.92 * clamped
            : 1.055 * Math.Pow(clamped, 1.0 / 2.4) - 0.055;
        return (byte)Math.Clamp(Math.Round(encoded * 255.0), 0, 255);
    }

    private static double Inverse(double value)
    {
        var cube = value * value * value;
        return cube > 0.008856 ? cube : (value - 16.0 / 116.0) / 7.787;
    }
}
