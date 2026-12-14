using AirGlance.Core.Files;
using AirGlance.Core.Imaging;
using Xunit;

namespace AirGlance.Core.Tests;

public sealed class PsdPreviewTests
{
    private sealed class TempFolder : IDisposable
    {
        public TempFolder()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "AirGlance.PsdTests",
                Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Path, recursive: true);
            }
            catch
            {
                // A failed cleanup should not fail the test.
            }
        }
    }

    private static (byte B, byte G, byte R, byte A) Pixel(DecodedBitmap bitmap, int x, int y)
    {
        var offset = (y * bitmap.Width + x) * 4;
        return (bitmap.Pixels[offset], bitmap.Pixels[offset + 1], bitmap.Pixels[offset + 2], bitmap.Pixels[offset + 3]);
    }

    private static void AssertPixel(DecodedBitmap bitmap, int x, int y, byte blue, byte green, byte red)
    {
        var pixel = Pixel(bitmap, x, y);
        Assert.Equal(blue, pixel.B);
        Assert.Equal(green, pixel.G);
        Assert.Equal(red, pixel.R);
        Assert.Equal(255, pixel.A);
    }

    /// <summary>
    /// A CMYK composite is converted through the sampled press table, so its colours are
    /// press approximations and a few code values of slack are expected.
    /// </summary>
    private static void AssertPixelNear(
        DecodedBitmap bitmap,
        int x,
        int y,
        int blue,
        int green,
        int red,
        int tolerance = 3)
    {
        var pixel = Pixel(bitmap, x, y);
        Assert.InRange(pixel.B, blue - tolerance, blue + tolerance);
        Assert.InRange(pixel.G, green - tolerance, green + tolerance);
        Assert.InRange(pixel.R, red - tolerance, red + tolerance);
        Assert.Equal(255, pixel.A);
    }

    private static void AssertQuadrants(DecodedBitmap bitmap)
    {
        var left = bitmap.Width / 4;
        var right = bitmap.Width - left;
        var top = bitmap.Height / 4;
        var bottom = bitmap.Height - top;

        AssertPixel(bitmap, left, top, blue: 40, green: 40, red: 220);
        AssertPixel(bitmap, right, top, blue: 80, green: 200, red: 40);
        AssertPixel(bitmap, left, bottom, blue: 220, green: 80, red: 40);
        AssertPixel(bitmap, right, bottom, blue: 60, green: 210, red: 240);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Thirty_two_bit_composite_decodes_as_srgb(int compression)
    {
        using var folder = new TempFolder();
        var path = PsdFixtures.WriteRgb32(folder.Path, compression);

        var bitmap = ImageDecoder.DecodeFull(path);

        AssertPixel(bitmap, 0, 0, blue: 0, green: 0, red: 255);
        AssertPixel(bitmap, 2, 0, blue: 0, green: 255, red: 0);
        AssertPixel(bitmap, 0, 2, blue: 255, green: 0, red: 0);
        AssertPixel(bitmap, 2, 2, blue: 188, green: 188, red: 188);
    }

    [Fact]
    public void Thirty_two_bit_alpha_with_mtrn_is_premultiplied()
    {
        using var folder = new TempFolder();
        var path = PsdFixtures.WriteRgb32(folder.Path, withAlpha: true);

        var bitmap = ImageDecoder.DecodeFull(path);

        Assert.True(bitmap.HasAlpha);
        var opaque = Pixel(bitmap, 0, 0);
        Assert.Equal(255, opaque.A);
        Assert.Equal(255, opaque.R);

        var half = Pixel(bitmap, 2, 0);
        Assert.Equal(128, half.A);
        Assert.InRange(half.R, 0, 2);
        Assert.InRange(half.G, 126, 130);
    }

    [Fact]
    public void Thirty_two_bit_psb_composite_decodes()
    {
        using var folder = new TempFolder();
        var path = PsdFixtures.WriteRgb32(
            folder.Path,
            compression: 3,
            name: "rgb32.psb",
            psb: true);

        var metadata = ImageDecoder.ReadMetadata(path);
        Assert.Equal("PSB", metadata.FormatName);

        var bitmap = ImageDecoder.DecodeFull(path);
        AssertPixel(bitmap, 0, 0, blue: 0, green: 0, red: 255);
    }

    [Fact]
    public void Indexed_palette_and_transparency_index_are_applied()
    {
        using var folder = new TempFolder();
        var path = PsdFixtures.WriteIndexed(folder.Path, withTransparencyIndex: true);

        var metadata = ImageDecoder.ReadMetadata(path);
        Assert.Equal("Indexed", metadata.ColorModeName);
        Assert.True(metadata.HasAlpha);

        var bitmap = ImageDecoder.DecodeFull(path);
        Assert.True(bitmap.HasAlpha);

        var transparent = Pixel(bitmap, 0, 0);
        Assert.Equal(0, transparent.A);

        AssertPixel(bitmap, 2, 0, blue: 0, green: 255, red: 0);
        AssertPixel(bitmap, 0, 2, blue: 255, green: 0, red: 0);
        AssertPixel(bitmap, 2, 2, blue: 255, green: 255, red: 255);
    }

    [Fact]
    public void Bitmap_mode_decodes_a_set_bit_as_black()
    {
        using var folder = new TempFolder();
        var path = PsdFixtures.WriteBitmap(folder.Path);

        var metadata = ImageDecoder.ReadMetadata(path);
        Assert.Equal("Bitmap", metadata.ColorModeName);
        Assert.Equal(1, metadata.BitDepth);

        var bitmap = ImageDecoder.DecodeFull(path);
        AssertPixel(bitmap, 0, 0, blue: 0, green: 0, red: 0);
        AssertPixel(bitmap, 1, 0, blue: 255, green: 255, red: 255);
    }

    [Fact]
    public void Duotone_mode_renders_as_grayscale()
    {
        using var folder = new TempFolder();
        var path = PsdFixtures.WriteDuotone(folder.Path);

        var metadata = ImageDecoder.ReadMetadata(path);
        Assert.Equal("Duotone", metadata.ColorModeName);

        var bitmap = ImageDecoder.DecodeFull(path);
        AssertPixel(bitmap, 0, 0, blue: 0, green: 0, red: 0);
        AssertPixel(bitmap, 1, 0, blue: 16, green: 16, red: 16);
    }

    [Fact]
    public void Multichannel_mode_uses_the_first_channel_as_gray()
    {
        using var folder = new TempFolder();
        var path = PsdFixtures.WriteMultichannel(folder.Path);

        var metadata = ImageDecoder.ReadMetadata(path);
        Assert.Equal("Multichannel", metadata.ColorModeName);

        var bitmap = ImageDecoder.DecodeFull(path);
        AssertPixel(bitmap, 0, 0, blue: 0, green: 0, red: 0);
        AssertPixel(bitmap, 1, 0, blue: 16, green: 16, red: 16);
    }

    [Fact]
    public void Thirty_two_bit_cmyk_is_decoded()
    {
        using var folder = new TempFolder();
        var path = PsdFixtures.WriteCmyk32(folder.Path);

        var bitmap = ImageDecoder.DecodeFull(path);
        AssertPixelNear(bitmap, 0, 0, blue: 255, green: 255, red: 255);
        AssertPixelNear(bitmap, 1, 0, blue: 36, green: 28, red: 237);
    }

    [Fact]
    public void Thirty_two_bit_lab_is_decoded()
    {
        using var folder = new TempFolder();
        var path = PsdFixtures.WriteLab32(folder.Path);

        var bitmap = ImageDecoder.DecodeFull(path);
        AssertPixel(bitmap, 0, 0, blue: 255, green: 255, red: 255);
        AssertPixel(bitmap, 1, 0, blue: 0, green: 0, red: 0);
    }

    [Fact]
    public void Psb_rle_composite_decodes_its_quadrants()
    {
        using var folder = new TempFolder();
        var path = PsdFixtures.WritePsb(folder.Path);

        var metadata = ImageDecoder.ReadMetadata(path);
        Assert.Equal("PSB", metadata.FormatName);

        var bitmap = ImageDecoder.DecodeFull(path);
        AssertQuadrants(bitmap);
    }

    [Fact]
    public void Psb_sixteen_bit_zip_prediction_decodes_its_quadrants()
    {
        using var folder = new TempFolder();
        var path = PsdFixtures.WritePsb16ZipPrediction(folder.Path);

        var bitmap = ImageDecoder.DecodeFull(path);
        AssertQuadrants(bitmap);
    }

    [Fact]
    public void Psb_alpha_with_mtrn_is_premultiplied()
    {
        using var folder = new TempFolder();
        var path = PsdFixtures.WriteRgbAlpha(
            folder.Path,
            withMtrn: true,
            name: "rgb-alpha.psb",
            psb: true);

        var bitmap = ImageDecoder.DecodeFull(path);

        Assert.True(bitmap.HasAlpha);
        var pixel = Pixel(bitmap, 4, 4);
        Assert.Equal(128, pixel.A);
        Assert.InRange(pixel.R, 108, 112);
    }

    [Fact]
    public void Psb_missing_composite_uses_the_thumbnail()
    {
        using var folder = new TempFolder();
        var path = PsdFixtures.WriteThumbnailOnly(
            folder.Path,
            name: "thumbnail-only.psb",
            psb: true);

        var metadata = ImageDecoder.ReadMetadata(path);
        Assert.Equal("PSB thumbnail", metadata.FormatName);

        var bitmap = ImageDecoder.Decode(path, 160, 160);
        Assert.Equal(80, bitmap.Width);
        Assert.Equal(40, bitmap.Height);
        Assert.True(bitmap.IsProxy);
    }

    [Fact]
    public void Psb_extension_is_supported()
    {
        Assert.True(SupportedFormats.IsSupported("image.psb"));
        Assert.True(SupportedFormats.IsPsd("image.psb"));
        Assert.True(SupportedFormats.IsPsb("image.psb"));
        Assert.Equal("PSB", SupportedFormats.Describe("image.psb"));
    }

    [Fact]
    public void Rgb_rle_composite_decodes_its_quadrants()
    {
        using var folder = new TempFolder();
        var path = PsdFixtures.WriteRgb(folder.Path, rle: true);

        var bitmap = ImageDecoder.DecodeFull(path);

        Assert.Equal(80, bitmap.Width);
        Assert.Equal(40, bitmap.Height);
        Assert.Equal(1.0, bitmap.Scale);
        Assert.False(bitmap.HasAlpha);
        AssertQuadrants(bitmap);
    }

    [Fact]
    public void Rgb_raw_composite_decodes_its_quadrants()
    {
        using var folder = new TempFolder();
        var path = PsdFixtures.WriteRgb(folder.Path, rle: false);

        var bitmap = ImageDecoder.DecodeFull(path);

        AssertQuadrants(bitmap);
    }

    [Fact]
    public void Grayscale_rle_composite_decodes()
    {
        using var folder = new TempFolder();
        var path = PsdFixtures.WriteGray(folder.Path);

        var bitmap = ImageDecoder.DecodeFull(path);

        Assert.Equal(80, bitmap.Width);
        Assert.Equal(40, bitmap.Height);
        AssertPixel(bitmap, 4, 4, blue: 220, green: 220, red: 220);
        AssertPixel(bitmap, bitmap.Width - 5, 4, blue: 40, green: 40, red: 40);
        AssertPixel(bitmap, 4, bitmap.Height - 5, blue: 80, green: 80, red: 80);
        AssertPixel(bitmap, bitmap.Width - 5, bitmap.Height - 5, blue: 210, green: 210, red: 210);
    }

    [Fact]
    public void Sixteen_bit_composite_takes_the_high_byte()
    {
        using var folder = new TempFolder();
        var path = PsdFixtures.WriteRgb(folder.Path, depth: 16, rle: false, name: "rgb16.psd");

        var bitmap = ImageDecoder.DecodeFull(path);

        AssertQuadrants(bitmap);
    }

    [Fact]
    public void Preview_is_scaled_to_the_requested_box()
    {
        using var folder = new TempFolder();
        var path = PsdFixtures.WriteRgb(folder.Path);

        var bitmap = ImageDecoder.Decode(path, 40, 20);

        Assert.Equal(40, bitmap.Width);
        Assert.Equal(20, bitmap.Height);
        Assert.Equal(80, bitmap.SourceWidth);
        Assert.Equal(40, bitmap.SourceHeight);
        Assert.Equal(0.5, bitmap.Scale);
        AssertQuadrants(bitmap);
    }

    [Fact]
    public void Metadata_reads_dimensions_depth_and_icc()
    {
        using var folder = new TempFolder();
        var path = PsdFixtures.WriteRgb(folder.Path, withIcc: true);

        var metadata = ImageDecoder.ReadMetadata(path);

        Assert.Equal("PSD", metadata.FormatName);
        Assert.Equal(80, metadata.DisplayWidth);
        Assert.Equal(40, metadata.DisplayHeight);
        Assert.Equal(8, metadata.BitDepth);
        Assert.Equal(1, metadata.FrameCount);
        Assert.True(metadata.IccAppliedToPixels);
        Assert.NotNull(metadata.IccDescription);
        Assert.Contains("P3", metadata.IccDescription, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Rgb_icc_is_converted_to_srgb()
    {
        using var folder = new TempFolder();
        var plainPath = PsdFixtures.WriteRgb(folder.Path, name: "plain.psd");
        var iccPath = PsdFixtures.WriteRgb(folder.Path, withIcc: true, name: "icc.psd");

        var plain = ImageDecoder.DecodeFull(plainPath);
        var converted = ImageDecoder.DecodeFull(iccPath);
        var plainPixel = Pixel(plain, 4, 4);
        var convertedPixel = Pixel(converted, 4, 4);

        Assert.True(
            convertedPixel.R > plainPixel.R + 10,
            $"converted red {convertedPixel.R} should exceed {plainPixel.R}");
        Assert.True(
            convertedPixel.G < plainPixel.G,
            $"converted green {convertedPixel.G} should be below {plainPixel.G}");
    }

    [Fact]
    public void Layer_section_is_skipped_without_decoding_layers()
    {
        using var folder = new TempFolder();
        var path = PsdFixtures.WriteRgb(folder.Path, withLayerSection: true, name: "layers.psd");

        var bitmap = ImageDecoder.DecodeFull(path);

        AssertQuadrants(bitmap);
    }

    [Fact]
    public void Missing_composite_reports_no_composite()
    {
        using var folder = new TempFolder();
        var path = PsdFixtures.WriteRgb(folder.Path, hasMerged: false, name: "no-composite.psd");

        var metadata = ImageDecoder.ReadMetadata(path);
        Assert.Equal(80, metadata.DisplayWidth);

        var exception = Assert.Throws<ImageLoadException>(() =>
        {
            _ = ImageDecoder.DecodeFull(path);
        });
        Assert.Equal(ImageLoadFailure.NoComposite, exception.Failure);
    }

    [Fact]
    public void Missing_composite_with_thumbnail_uses_the_thumbnail()
    {
        using var folder = new TempFolder();
        var path = PsdFixtures.WriteThumbnailOnly(folder.Path);

        var metadata = ImageDecoder.ReadMetadata(path);
        Assert.Equal("PSD thumbnail", metadata.FormatName);

        var bitmap = ImageDecoder.Decode(path, 160, 160);
        Assert.Equal(80, bitmap.Width);
        Assert.Equal(40, bitmap.Height);
        Assert.True(bitmap.IsProxy);

        var exception = Assert.Throws<ImageLoadException>(() =>
        {
            _ = ImageDecoder.DecodeFull(path);
        });
        Assert.Equal(ImageLoadFailure.NoComposite, exception.Failure);
    }

    [Fact]
    public void Truncated_composite_is_previewed_with_missing_rows()
    {
        using var folder = new TempFolder();
        var path = PsdFixtures.WriteRgb(folder.Path, rle: true, name: "truncated.psd");
        var bytes = File.ReadAllBytes(path);
        File.WriteAllBytes(path, bytes[..^8]);

        var bitmap = ImageDecoder.DecodeFull(path);

        Assert.Equal(80, bitmap.Width);
        Assert.Equal(40, bitmap.Height);
    }

    [Fact]
    public void Cmyk8_raw_composite_decodes_its_quadrants()
    {
        using var folder = new TempFolder();
        var path = PsdFixtures.WriteCmyk(folder.Path);

        var bitmap = ImageDecoder.DecodeFull(path);

        Assert.Equal(8, bitmap.Width);
        Assert.Equal(8, bitmap.Height);

        // Press conversions of the same inks rather than the saturated primaries the ink
        // complement produced: magenta + yellow is (237, 28, 36) through the bundled press
        // space, where the complement gave (255, 0, 0).
        AssertPixelNear(bitmap, 2, 2, blue: 36, green: 28, red: 237);
        AssertPixelNear(bitmap, 6, 2, blue: 80, green: 166, red: 0);
        AssertPixelNear(bitmap, 2, 6, blue: 146, green: 48, red: 46);
        AssertPixelNear(bitmap, 6, 6, blue: 0, green: 242, red: 255);
    }

    /// <summary>
    /// Channels past the colour plates are spot inks or extra alpha. They are not
    /// composited, so the metadata has to say they are there: that drives the "extra
    /// channels, not composited" row and the hint shown over a blank composite.
    /// </summary>
    [Fact]
    public void Channels_beyond_the_colour_plates_are_reported_as_extra_channels()
    {
        using var folder = new TempFolder();
        var planes = new byte[7 * 8 * 8];
        Array.Fill(planes, (byte)255);
        var path = PsdFixtures.Write(
            folder.Path,
            "cmyk-spots.psd",
            PsdFixtures.CmykMode,
            8,
            7,
            8,
            8,
            planes,
            rle: false,
            withIcc: false,
            hasMerged: true,
            withLayerSection: false);

        var metadata = ImageDecoder.ReadMetadata(path);

        Assert.Equal("CMYK", metadata.ColorModeName);
        Assert.Equal(3, metadata.ExtraChannelCount);

        // The extra channels must not disturb the colour plates that do get decoded.
        var bitmap = ImageDecoder.DecodeFull(path);
        Assert.Equal(8, bitmap.Width);
        AssertPixelNear(bitmap, 2, 2, blue: 255, green: 255, red: 255);
    }

    [Fact]
    public void A_plain_cmyk_document_reports_no_extra_channels()
    {
        using var folder = new TempFolder();
        var path = PsdFixtures.WriteCmyk(folder.Path);

        Assert.Equal(0, ImageDecoder.ReadMetadata(path).ExtraChannelCount);
    }

    /// <summary>
    /// A CMYK composite that names its own profile is converted through that profile's A2B
    /// table, not through the bundled assumption, and the panel says so.
    /// </summary>
    [Fact]
    public void Cmyk_composite_is_converted_through_its_own_profile()
    {
        using var folder = new TempFolder();
        var profile = File.ReadAllBytes(TestPaths.Resource("cmyk-default.icc"));
        var taggedPath = PsdFixtures.WriteCmykWithProfile(folder.Path, profile);
        var plainPath = PsdFixtures.WriteCmyk(folder.Path, name: "plain-cmyk.psd");

        var tagged = ImageDecoder.ReadMetadata(taggedPath);
        var plain = ImageDecoder.ReadMetadata(plainPath);

        Assert.False(tagged.IccAssumed);
        Assert.Null(tagged.ConvertedThroughIccName);
        Assert.False(string.IsNullOrWhiteSpace(tagged.IccDescription));

        Assert.True(plain.IccAssumed);
        Assert.Equal("CGATS001", plain.ConvertedThroughIccName);

        // Both routes must land on the same ink conversion: the embedded table is exact, the
        // bundled one is an eleven-point resampling of the same profile.
        var taggedPixels = ImageDecoder.DecodeFull(taggedPath);
        var plainPixels = ImageDecoder.DecodeFull(plainPath);
        for (var x = 0; x < 8; x += 4)
        {
            for (var y = 0; y < 8; y += 4)
            {
                var fromProfile = Pixel(taggedPixels, x, y);
                var fromTable = Pixel(plainPixels, x, y);
                Assert.InRange(fromProfile.R, fromTable.R - 4, fromTable.R + 4);
                Assert.InRange(fromProfile.G, fromTable.G - 4, fromTable.G + 4);
                Assert.InRange(fromProfile.B, fromTable.B - 4, fromTable.B + 4);
            }
        }
    }

    [Fact]
    public void Zipped_composite_decodes_its_quadrants()
    {
        using var folder = new TempFolder();
        var path = PsdFixtures.WriteZip(folder.Path);

        var bitmap = ImageDecoder.DecodeFull(path);

        AssertQuadrants(bitmap);
    }

    [Fact]
    public void Predicted_zip_composite_decodes_its_quadrants()
    {
        using var folder = new TempFolder();
        var path = PsdFixtures.WriteZipPredicted(folder.Path);

        var bitmap = ImageDecoder.DecodeFull(path);

        AssertQuadrants(bitmap);
    }

    [Fact]
    public void Sixteen_bit_predicted_zip_composite_decodes_its_quadrants()
    {
        using var folder = new TempFolder();
        var path = PsdFixtures.WriteZipPredicted16(folder.Path);

        var bitmap = ImageDecoder.DecodeFull(path);

        AssertQuadrants(bitmap);
    }

    [Fact]
    public void Sixteen_bit_zip_composite_decodes_its_quadrants()
    {
        using var folder = new TempFolder();
        var path = PsdFixtures.WriteZip16(folder.Path);

        var bitmap = ImageDecoder.DecodeFull(path);

        AssertQuadrants(bitmap);
    }

    [Fact]
    public void Lab8_raw_composite_decodes()
    {
        using var folder = new TempFolder();
        var path = PsdFixtures.WriteLab(folder.Path);

        var bitmap = ImageDecoder.DecodeFull(path);

        Assert.Equal(8, bitmap.Width);
        Assert.Equal(8, bitmap.Height);
        AssertPixel(bitmap, 2, 2, blue: 255, green: 255, red: 255);
        AssertPixel(bitmap, 6, 2, blue: 0, green: 0, red: 0);

        var red = Pixel(bitmap, 2, 6);
        Assert.True(red.R > 150, $"red channel was {red.R}");
        Assert.True(red.G < 140, $"green channel was {red.G}");
        Assert.True(red.B < 140, $"blue channel was {red.B}");
    }

    [Fact]
    public void Rgb_alpha_with_mtrn_is_premultiplied()
    {
        using var folder = new TempFolder();
        var path = PsdFixtures.WriteRgbAlpha(folder.Path, withMtrn: true);

        var bitmap = ImageDecoder.DecodeFull(path);

        Assert.True(bitmap.HasAlpha);
        var pixel = Pixel(bitmap, 4, 4);
        Assert.Equal(128, pixel.A);
        Assert.InRange(pixel.R, 108, 112);
        Assert.InRange(pixel.G, 18, 22);
        Assert.InRange(pixel.B, 18, 22);

        using var buffer = ImageDecoder.DecodeFullRaw(path);
        Assert.True(buffer.HasAlpha);
    }

    [Fact]
    public void Rgb_alpha_without_mtrn_stays_opaque()
    {
        using var folder = new TempFolder();
        var path = PsdFixtures.WriteRgbAlpha(folder.Path, withMtrn: false);

        var bitmap = ImageDecoder.DecodeFull(path);

        Assert.False(bitmap.HasAlpha);
        AssertPixel(bitmap, 4, 4, blue: 40, green: 40, red: 220);
    }

    [Fact]
    public void Full_raw_decode_reports_the_source_size()
    {
        using var folder = new TempFolder();
        var path = PsdFixtures.WriteRgb(folder.Path);

        using var buffer = ImageDecoder.DecodeFullRaw(path);

        Assert.Equal(80, buffer.Width);
        Assert.Equal(40, buffer.Height);
        Assert.Equal(80, buffer.SourceWidth);
        Assert.Equal(40, buffer.SourceHeight);
        Assert.False(buffer.HasAlpha);
    }

    [Fact]
    public void Psd_extension_is_supported()
    {
        Assert.True(SupportedFormats.IsSupported("image.psd"));
        Assert.True(SupportedFormats.IsPsd("image.psd"));
        Assert.True(SupportedFormats.IsPsd("IMAGE.PSD"));
        Assert.Equal("PSD", SupportedFormats.Describe("image.psd"));
    }
}
