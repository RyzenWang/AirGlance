using System.Buffers.Binary;
using AirGlance.Core.Imaging;
using Xunit;

namespace AirGlance.Core.Tests;

/// <summary>
/// The assumed press space is process-wide, so these tests swap it. They live in a
/// collection that never runs in parallel with anything else: an unrelated CMYK test in
/// another class must not decode while the assumption is a custom profile.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class CmykAssumptionCollection
{
    public const string Name = "CmykAssumption";
}

[Collection(CmykAssumptionCollection.Name)]
public sealed class CmykAssumptionTests : IDisposable
{
    public CmykAssumptionTests() => CmykAssumption.UseBuiltIn();

    public void Dispose() => CmykAssumption.UseBuiltIn();

    private sealed class TempDir : IDisposable
    {
        public TempDir()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "AirGlance.CmykAssumptionTests",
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

    private static byte[] CgatsProfile() => File.ReadAllBytes(TestPaths.Resource("cmyk-default.icc"));

    private static (byte B, byte G, byte R) Pixel(DecodedBitmap bitmap, int x, int y)
    {
        var offset = (y * bitmap.Stride) + (x * 4);
        return (bitmap.Pixels[offset], bitmap.Pixels[offset + 1], bitmap.Pixels[offset + 2]);
    }

    [Fact]
    public void The_builtin_assumption_is_CGATS001()
    {
        Assert.True(CmykAssumption.BuiltIn.IsBuiltIn);
        Assert.Equal("CGATS001", CmykAssumption.BuiltIn.Description);
        Assert.Same(CmykAssumption.BuiltIn, CmykAssumption.Current);
        Assert.Null(CmykAssumption.BuiltIn.Transform);
    }

    [Fact]
    public void A_cmyk_lut16_profile_becomes_the_assumed_space()
    {
        var failure = CmykAssumption.TryUse(CgatsProfile(), @"C:\profiles\cgats.icc", out var applied);

        Assert.Equal(CmykAssumptionFailure.None, failure);
        Assert.NotNull(applied);
        Assert.Same(applied, CmykAssumption.Current);
        Assert.False(CmykAssumption.Current.IsBuiltIn);
        Assert.Equal("uCMY", CmykAssumption.Current.Description);
        Assert.Equal(@"C:\profiles\cgats.icc", CmykAssumption.Current.SourcePath);
        Assert.NotNull(CmykAssumption.Current.Transform);
    }

    [Fact]
    public void Non_icc_bytes_are_refused_and_leave_the_current_space_alone()
    {
        CmykAssumption.TryUse(CgatsProfile(), "good.icc", out var applied);

        var failure = CmykAssumption.TryUse("not a profile at all"u8.ToArray(), "bad.icc", out var refused);

        Assert.Equal(CmykAssumptionFailure.NotAnIccProfile, failure);
        Assert.Null(refused);
        Assert.Same(applied, CmykAssumption.Current);
    }

    [Fact]
    public void A_profile_for_another_colour_space_is_refused()
    {
        var bytes = CgatsProfile();
        "RGB "u8.CopyTo(bytes.AsSpan(16));

        var failure = CmykAssumption.TryUse(bytes, "rgb.icc", out var refused);

        Assert.Equal(CmykAssumptionFailure.NotCmyk, failure);
        Assert.Null(refused);
        Assert.True(CmykAssumption.Current.IsBuiltIn);
    }

    [Fact]
    public void A_cmyk_profile_in_an_unsupported_form_is_refused()
    {
        var bytes = CgatsProfile();
        var tagCount = BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(128));
        var offset = -1;
        for (var index = 0; index < tagCount; index++)
        {
            var entry = 132 + index * 12;
            if (bytes.AsSpan(entry, 4).SequenceEqual("A2B0"u8))
            {
                offset = (int)BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(entry + 4));
                break;
            }
        }

        Assert.True(offset > 0);
        Assert.Equal("mft2", System.Text.Encoding.ASCII.GetString(bytes, offset, 4));
        "mAB "u8.CopyTo(bytes.AsSpan(offset));

        var failure = CmykAssumption.TryUse(bytes, "mab.icc", out var refused);

        Assert.Equal(CmykAssumptionFailure.UnsupportedProfileForm, failure);
        Assert.Null(refused);
        Assert.True(CmykAssumption.Current.IsBuiltIn);
    }

    [Fact]
    public void An_unreadable_file_is_refused()
    {
        var missing = Path.Combine(Path.GetTempPath(), "airglance-missing-" + Guid.NewGuid().ToString("N") + ".icc");

        var failure = CmykAssumption.TryUseFile(missing, out var applied);

        Assert.Equal(CmykAssumptionFailure.Unreadable, failure);
        Assert.Null(applied);
        Assert.True(CmykAssumption.Current.IsBuiltIn);
    }

    [Fact]
    public void An_empty_path_selects_the_builtin_space()
    {
        CmykAssumption.TryUse(CgatsProfile(), "some.icc", out _);

        var failure = CmykAssumption.TryUseFile(null, out var applied);

        Assert.Equal(CmykAssumptionFailure.None, failure);
        Assert.Same(CmykAssumption.BuiltIn, applied);
        Assert.Same(CmykAssumption.BuiltIn, CmykAssumption.Current);
    }

    /// <summary>
    /// An untagged PSD has no profile to honour, so it follows the assumed space. Through
    /// the CGATS001 profile's own table the magenta+yellow quadrant lands on (236, 31, 37);
    /// the built-in eleven-point table gives (237, 28, 36). Exact agreement with the
    /// direct evaluation is what shows the assumption ran instead of the bundled table.
    /// </summary>
    [Fact]
    public void An_untagged_psd_follows_the_assumed_profile()
    {
        using var folder = new TempDir();
        var path = PsdFixtures.WriteCmyk(folder.Path);

        var builtIn = ImageDecoder.DecodeFull(path);
        var builtInMetadata = ImageDecoder.ReadMetadata(path);
        Assert.True(builtInMetadata.IccAssumed);
        Assert.Equal("CGATS001", builtInMetadata.ConvertedThroughIccName);
        var fromTable = Pixel(builtIn, 2, 2);
        Assert.Equal(((byte)36, (byte)28, (byte)237), fromTable);

        Assert.Equal(CmykAssumptionFailure.None, CmykAssumption.TryUse(CgatsProfile(), "cgats.icc", out _));

        var assumed = ImageDecoder.DecodeFull(path);
        var assumedMetadata = ImageDecoder.ReadMetadata(path);

        Assert.True(assumedMetadata.IccAssumed);
        Assert.Equal("uCMY", assumedMetadata.ConvertedThroughIccName);
        Assert.StartsWith("uCMY", assumedMetadata.ColorSpaceDisplay);

        var transform = IccCmykTransform.TryCreate(CgatsProfile());
        Assert.NotNull(transform);
        transform!.ToSrgb(0, 255, 255, 0, out var red, out var green, out var blue);

        var fromProfile = Pixel(assumed, 2, 2);
        Assert.Equal(((byte)blue, (byte)green, (byte)red), fromProfile);
        Assert.NotEqual(fromTable, fromProfile);

        CmykAssumption.UseBuiltIn();
        Assert.Equal(fromTable, Pixel(ImageDecoder.DecodeFull(path), 2, 2));
    }

    [Fact]
    public void An_untagged_cmyk_jpeg_names_the_assumed_profile()
    {
        var asset = Path.Combine(AppContext.BaseDirectory, "Assets", "cmyk.jpg");
        Assert.Equal("CGATS001", ImageDecoder.ReadMetadata(asset).IccDescription);

        Assert.Equal(CmykAssumptionFailure.None, CmykAssumption.TryUse(CgatsProfile(), "cgats.icc", out _));

        var metadata = ImageDecoder.ReadMetadata(asset);
        Assert.True(metadata.IccAssumed);
        Assert.Equal("uCMY", metadata.IccDescription);

        // The injected profile still decodes: pure cyan stays a press cyan, not (0, 255, 255).
        var cyan = Pixel(ImageDecoder.Decode(asset, 0, 0), 16, 8);
        Assert.InRange(cyan.R, 0, 6);
        Assert.InRange(cyan.G, 160, 190);
        Assert.InRange(cyan.B, 228, 250);
    }

    [Fact]
    public void A_tagged_psd_keeps_its_own_profile_whatever_is_assumed()
    {
        using var folder = new TempDir();
        var tagged = PsdFixtures.WriteCmykWithProfile(folder.Path, CgatsProfile());
        var untagged = PsdFixtures.WriteCmyk(folder.Path, name: "plain.psd");

        Assert.Equal(CmykAssumptionFailure.None, CmykAssumption.TryUse(CgatsProfile(), "cgats.icc", out _));

        Assert.False(ImageDecoder.ReadMetadata(tagged).IccAssumed);
        Assert.Null(ImageDecoder.ReadMetadata(tagged).ConvertedThroughIccName);
        Assert.True(ImageDecoder.ReadMetadata(untagged).IccAssumed);
    }
}
