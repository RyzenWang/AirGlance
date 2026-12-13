using AirGlance.Core.Imaging;
using Xunit;

namespace AirGlance.Core.Tests;

/// <summary>
/// The embedded ICC evaluator against LittleCMS. The expected values were produced by
/// LittleCMS on the committed CC0 profile, so agreement means the parser, its input and
/// output curves, the four-dimensional interpolation and the PCS Lab maths all match a
/// colour-management library — without shipping one or any licensed profile data.
/// </summary>
public sealed class IccCmykTransformTests
{
    private static byte[] LoadProfile() => File.ReadAllBytes(TestPaths.Resource("cmyk-default.icc"));

    [Fact]
    public void The_bundled_profile_parses_as_a_cmyk_transform()
    {
        var transform = IccCmykTransform.TryCreate(LoadProfile());

        Assert.NotNull(transform);
        Assert.False(string.IsNullOrWhiteSpace(transform.Description));
    }

    [Theory]
    [InlineData(0, 0, 0, 0, 255, 255, 255)]
    [InlineData(255, 0, 0, 0, 0, 174, 239)]
    [InlineData(0, 255, 0, 0, 236, 0, 140)]
    [InlineData(0, 255, 255, 0, 237, 28, 36)]
    [InlineData(0, 0, 0, 255, 35, 31, 32)]
    [InlineData(255, 255, 255, 255, 0, 0, 0)]
    [InlineData(128, 128, 128, 128, 82, 74, 71)]
    [InlineData(77, 140, 201, 33, 164, 114, 71)]
    public void The_evaluator_matches_colour_management(
        byte cyan,
        byte magenta,
        byte yellow,
        byte black,
        byte red,
        byte green,
        byte blue)
    {
        var transform = IccCmykTransform.TryCreate(LoadProfile());
        Assert.NotNull(transform);

        transform.ToSrgb(cyan, magenta, yellow, black, out var actualRed, out var actualGreen, out var actualBlue);

        // LittleCMS picks a different interpolation across the table than the plain
        // multilinear pass used here; on this 6-point profile that shows up as up to three
        // code values, and real Adobe press profiles sit within two.
        Assert.InRange(actualRed, red - 3, red + 3);
        Assert.InRange(actualGreen, green - 3, green + 3);
        Assert.InRange(actualBlue, blue - 3, blue + 3);
    }

    [Fact]
    public void The_evaluator_and_the_press_table_agree_across_the_ink_space()
    {
        var transform = IccCmykTransform.TryCreate(LoadProfile());
        Assert.NotNull(transform);

        // The press table is the same profile resampled onto an 11-point grid, so it carries
        // its own interpolation error; this bounds it rather than expecting equality.
        var steps = new byte[] { 0, 32, 102, 160, 217, 255 };
        var worst = 0;
        var total = 0;
        var count = 0;
        foreach (var c in steps)
        {
            foreach (var m in steps)
            {
                foreach (var y in steps)
                {
                    foreach (var k in steps)
                    {
                        transform.ToSrgb(c, m, y, k, out var red, out var green, out var blue);
                        CmykPressConversion.ToSrgb(c, m, y, k, out var tableRed, out var tableGreen, out var tableBlue);

                        var delta = Math.Max(
                            Math.Abs(red - tableRed),
                            Math.Max(Math.Abs(green - tableGreen), Math.Abs(blue - tableBlue)));
                        worst = Math.Max(worst, delta);
                        total += delta;
                        count++;
                    }
                }
            }
        }

        Assert.True(worst <= 32, $"the two paths differ by up to {worst} code values");
        Assert.True(total / (double)count <= 2.0, $"the mean difference is {total / (double)count:F2} code values");
    }

    [Fact]
    public void A_non_cmyk_profile_is_rejected()
    {
        // An sRGB profile is a three-channel matrix/TRC profile with no A2B table.
        var profile = new byte[160];
        "acsp"u8.CopyTo(profile.AsSpan(36));
        "RGB "u8.CopyTo(profile.AsSpan(16));
        "XYZ "u8.CopyTo(profile.AsSpan(20));

        Assert.Null(IccCmykTransform.TryCreate(profile));
    }
}
