using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace AirGlance.Core.Tests;

/// <summary>
/// Writes tiny PSD files with the structure the decoder reads: a 26-byte header, empty
/// color mode data, optional image resources, a layer/mask section that is skipped, and a
/// rectangular composite at the end. The files are generated in a temporary directory and
/// never committed, so a test only needs the bytes it asserts on.
/// </summary>
internal static class PsdFixtures
{
    public const int RgbMode = 3;
    public const int GrayscaleMode = 1;
    public const int CmykMode = 4;

    private const int RgbChannels = 3;

    public static string WriteRgb(
        string directory,
        int width = 80,
        int height = 40,
        int depth = 8,
        bool rle = true,
        bool withIcc = false,
        bool hasMerged = true,
        bool withLayerSection = false,
        string name = "rgb.psd",
        int compression = -1)
    {
        var planes = BuildRgbQuadrants(width, height, depth);
        return Write(
            directory,
            name,
            RgbMode,
            depth,
            RgbChannels,
            width,
            height,
            planes,
            rle,
            withIcc,
            hasMerged,
            withLayerSection,
            compression);
    }

    public static string WritePsb(
        string directory,
        string name = "rgb8-rle.psb")
    {
        return Write(
            directory,
            name,
            RgbMode,
            8,
            RgbChannels,
            80,
            40,
            BuildRgbQuadrants(80, 40, 8),
            rle: true,
            withIcc: false,
            hasMerged: true,
            withLayerSection: false,
            psb: true);
    }

    public static string WritePsb16ZipPrediction(
        string directory,
        string name = "rgb16-zip-predicted.psb")
    {
        return Write(
            directory,
            name,
            RgbMode,
            16,
            RgbChannels,
            80,
            40,
            BuildRgbQuadrants(80, 40, 16),
            rle: false,
            withIcc: false,
            hasMerged: true,
            withLayerSection: false,
            compression: 3,
            psb: true);
    }

    public static string WriteRgb32(
        string directory,
        int compression = 0,
        bool withAlpha = false,
        string name = "rgb32.psd",
        bool psb = false)
    {
        const int width = 4;
        const int height = 4;
        var channels = withAlpha ? 4 : 3;
        var planeBytes = width * height * 4;
        var planes = new byte[channels * planeBytes];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var (red, green, blue) = (x < 2, y < 2) switch
                {
                    (true, true) => (1f, 0f, 0f),
                    (false, true) => (0f, 1f, 0f),
                    (true, false) => (0f, 0f, 1f),
                    _ => (0.5f, 0.5f, 0.5f)
                };
                var offset = (y * width + x) * 4;
                WriteFloat(planes, offset, red);
                WriteFloat(planes, planeBytes + offset, green);
                WriteFloat(planes, 2 * planeBytes + offset, blue);
                if (withAlpha)
                {
                    WriteFloat(planes, 3 * planeBytes + offset, x < 2 ? 1f : 0.5f);
                }
            }
        }

        return Write(
            directory,
            name,
            RgbMode,
            32,
            channels,
            width,
            height,
            planes,
            rle: compression == 1,
            withIcc: false,
            hasMerged: true,
            withLayerSection: false,
            compression: compression,
            layerMaskSection: withAlpha ? MergedTransparencySection(psb) : null,
            psb: psb);
    }

    public static string WriteIndexed(
        string directory,
        bool withTransparencyIndex = false,
        string name = "indexed.psd")
    {
        const int width = 4;
        const int height = 4;
        var palette = new byte[768];
        palette[0] = 255;
        palette[3] = 0;
        palette[4] = 255;
        palette[5] = 0; // Green
        palette[6] = 0;
        palette[7] = 0;
        palette[8] = 255; // Blue
        palette[9] = 255;
        palette[10] = 255;
        palette[11] = 255; // White

        var indices = new byte[width * height];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                indices[y * width + x] = (byte)((x < 2, y < 2) switch
                {
                    (true, true) => 0,
                    (false, true) => 1,
                    (true, false) => 2,
                    _ => 3
                });
            }
        }

        return Write(
            directory,
            name,
            2,
            8,
            1,
            width,
            height,
            indices,
            rle: true,
            withIcc: false,
            hasMerged: true,
            withLayerSection: false,
            colorModeData: palette,
            transparencyIndex: withTransparencyIndex ? 0 : null);
    }

    public static string WriteBitmap(
        string directory,
        bool rle = false,
        string name = "bitmap.psd")
    {
        const int width = 8;
        const int height = 4;
        var rowBytes = (width + 7) / 8;
        var planes = new byte[rowBytes * height];
        for (var y = 0; y < height; y++)
        {
            planes[y] = y % 2 == 0 ? (byte)0b10101010 : (byte)0b01010101;
        }

        return Write(
            directory,
            name,
            0,
            1,
            1,
            width,
            height,
            planes,
            rle,
            withIcc: false,
            hasMerged: true,
            withLayerSection: false);
    }

    public static string WriteDuotone(string directory, string name = "duotone.psd")
    {
        var planes = new byte[16];
        for (var index = 0; index < planes.Length; index++)
        {
            planes[index] = (byte)(index * 16);
        }

        return Write(
            directory,
            name,
            8,
            8,
            1,
            4,
            4,
            planes,
            rle: false,
            withIcc: false,
            hasMerged: true,
            withLayerSection: false);
    }

    public static string WriteMultichannel(string directory, string name = "multichannel.psd")
    {
        var planes = new byte[16 * 3];
        for (var index = 0; index < 16; index++)
        {
            planes[index] = (byte)(index * 16);
            planes[16 + index] = 200;
            planes[32 + index] = 100;
        }

        return Write(
            directory,
            name,
            7,
            8,
            3,
            4,
            4,
            planes,
            rle: false,
            withIcc: false,
            hasMerged: true,
            withLayerSection: false);
    }

    public static string WriteCmyk32(string directory, string name = "cmyk32.psd")
    {
        const int width = 4;
        const int height = 4;
        const int planeBytes = width * height * 4;
        var planes = new byte[4 * planeBytes];
        for (var index = 0; index < width * height; index++)
        {
            var (c, m, y, k) = index == 0 ? (1f, 1f, 1f, 1f) : (1f, 0f, 0f, 1f);
            WriteFloat(planes, index * 4, c);
            WriteFloat(planes, planeBytes + index * 4, m);
            WriteFloat(planes, 2 * planeBytes + index * 4, y);
            WriteFloat(planes, 3 * planeBytes + index * 4, k);
        }

        return Write(
            directory,
            name,
            4,
            32,
            4,
            width,
            height,
            planes,
            rle: false,
            withIcc: false,
            hasMerged: true,
            withLayerSection: false,
            compression: 2);
    }

    public static string WriteLab32(string directory, string name = "lab32.psd")
    {
        const int width = 4;
        const int height = 4;
        const int planeBytes = width * height * 4;
        var planes = new byte[3 * planeBytes];
        for (var index = 0; index < width * height; index++)
        {
            var (l, a, b) = index == 0 ? (1f, 0.5f, 0.5f) : (0f, 0.5f, 0.5f);
            WriteFloat(planes, index * 4, l);
            WriteFloat(planes, planeBytes + index * 4, a);
            WriteFloat(planes, 2 * planeBytes + index * 4, b);
        }

        return Write(
            directory,
            name,
            9,
            32,
            3,
            width,
            height,
            planes,
            rle: false,
            withIcc: false,
            hasMerged: true,
            withLayerSection: false,
            compression: 2);
    }

    public static string WriteGray(
        string directory,
        int width = 80,
        int height = 40,
        bool rle = true,
        string name = "gray.psd")
    {
        var planes = new byte[width * height];
        var halfWidth = width / 2;
        var halfHeight = height / 2;
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                planes[y * width + x] = (x < halfWidth, y < halfHeight) switch
                {
                    (true, true) => 220,
                    (false, true) => 40,
                    (true, false) => 80,
                    _ => 210
                };
            }
        }

        return Write(
            directory,
            name,
            GrayscaleMode,
            8,
            1,
            width,
            height,
            planes,
            rle,
            withIcc: false,
            hasMerged: true,
            withLayerSection: false);
    }

    public static string WriteCmyk(string directory, int width = 8, int height = 8, string name = "cmyk.psd")
    {
        return WriteCmykCore(directory, width, height, name, iccProfile: null);
    }

    /// <summary>A CMYK composite that embeds <paramref name="iccProfile"/> as resource 1039.</summary>
    public static string WriteCmykWithProfile(string directory, byte[] iccProfile, string name = "cmyk-tagged.psd")
    {
        return WriteCmykCore(directory, 8, 8, name, iccProfile);
    }

    private static string WriteCmykCore(
        string directory,
        int width,
        int height,
        string name,
        byte[]? iccProfile)
    {
        var planes = new byte[width * height * 4];
        var halfWidth = width / 2;
        var halfHeight = height / 2;
        var planeBytes = width * height;
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                // Standard CMYK quadrants; the fixture stores the inverted values PSD uses.
                var (cyan, magenta, yellow, black) = (x < halfWidth, y < halfHeight) switch
                {
                    (true, true) => (0, 255, 255, 0),
                    (false, true) => (255, 0, 255, 0),
                    (true, false) => (255, 255, 0, 0),
                    _ => (0, 0, 255, 0)
                };

                var offset = y * width + x;
                planes[offset] = (byte)(255 - cyan);
                planes[planeBytes + offset] = (byte)(255 - magenta);
                planes[2 * planeBytes + offset] = (byte)(255 - yellow);
                planes[3 * planeBytes + offset] = (byte)(255 - black);
            }
        }

        return Write(
            directory,
            name,
            CmykMode,
            8,
            4,
            width,
            height,
            planes,
            rle: false,
            withIcc: false,
            hasMerged: true,
            withLayerSection: false,
            iccProfile: iccProfile);
    }

    public static string WriteZip(string directory, string name = "zip.psd")
    {
        var planes = BuildRgbQuadrants(80, 40, 8);
        return Write(
            directory,
            name,
            RgbMode,
            8,
            RgbChannels,
            80,
            40,
            planes,
            rle: false,
            withIcc: false,
            hasMerged: true,
            withLayerSection: false,
            compression: 2);
    }

    public static string WriteZipPredicted(string directory, string name = "zip-predicted.psd")
    {
        var planes = BuildRgbQuadrants(80, 40, 8);
        return Write(
            directory,
            name,
            RgbMode,
            8,
            RgbChannels,
            80,
            40,
            planes,
            rle: false,
            withIcc: false,
            hasMerged: true,
            withLayerSection: false,
            compression: 3);
    }

    public static string WriteZipPredicted16(string directory, string name = "rgb16-zip-predicted.psd")
    {
        var planes = BuildRgbQuadrants(80, 40, 16);
        return Write(
            directory,
            name,
            RgbMode,
            16,
            RgbChannels,
            80,
            40,
            planes,
            rle: false,
            withIcc: false,
            hasMerged: true,
            withLayerSection: false,
            compression: 3);
    }

    public static string WriteZip16(string directory, string name = "rgb16-zip.psd")
    {
        var planes = BuildRgbQuadrants(80, 40, 16);
        return Write(
            directory,
            name,
            RgbMode,
            16,
            RgbChannels,
            80,
            40,
            planes,
            rle: false,
            withIcc: false,
            hasMerged: true,
            withLayerSection: false,
            compression: 2);
    }

    public static string WriteRgbAlpha(
        string directory,
        bool withMtrn = true,
        string name = "rgb-alpha.psd",
        bool psb = false)
    {
        const int width = 80;
        const int height = 40;
        const int planeBytes = width * height;
        var planes = new byte[4 * planeBytes];
        var halfWidth = width / 2;
        var halfHeight = height / 2;
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var (red, green, blue) = (x < halfWidth, y < halfHeight) switch
                {
                    (true, true) => (220, 40, 40),
                    (false, true) => (40, 200, 80),
                    (true, false) => (40, 80, 220),
                    _ => (240, 210, 60)
                };

                var offset = y * width + x;
                planes[offset] = (byte)red;
                planes[planeBytes + offset] = (byte)green;
                planes[2 * planeBytes + offset] = (byte)blue;
                planes[3 * planeBytes + offset] = (byte)(x < halfWidth ? 128 : 64);
            }
        }

        return Write(
            directory,
            name,
            RgbMode,
            8,
            4,
            width,
            height,
            planes,
            rle: true,
            withIcc: false,
            hasMerged: true,
            withLayerSection: false,
            layerMaskSection: withMtrn ? MergedTransparencySection(psb) : null,
            psb: psb);
    }

    public static byte[] MergedTransparencySection(bool psb = false)
    {
        using var stream = new MemoryStream();
        WriteSectionLength(stream, 0, psb); // layer info length
        WriteUInt32(stream, 0); // global layer mask length
        stream.Write(Encoding.ASCII.GetBytes("8BIM"));
        stream.Write(Encoding.ASCII.GetBytes("Mtrn"));
        WriteSectionLength(stream, 0, psb);
        return stream.ToArray();
    }

    public static string WriteThumbnailOnly(
        string directory,
        string name = "thumbnail-only.psd",
        byte[]? jpeg = null,
        bool psb = false)
    {
        const int width = 80;
        const int height = 40;
        jpeg ??= File.ReadAllBytes(
            Path.Combine(AppContext.BaseDirectory, "Assets", "orientation-1.jpg"));
        var resource = new byte[28 + jpeg.Length];
        BinaryPrimitives.WriteUInt32BigEndian(resource.AsSpan(0, 4), 1);
        BinaryPrimitives.WriteUInt32BigEndian(resource.AsSpan(4, 4), width);
        BinaryPrimitives.WriteUInt32BigEndian(resource.AsSpan(8, 4), height);
        BinaryPrimitives.WriteUInt32BigEndian(resource.AsSpan(12, 4), 0);
        BinaryPrimitives.WriteUInt32BigEndian(resource.AsSpan(16, 4), (uint)jpeg.Length);
        BinaryPrimitives.WriteUInt32BigEndian(resource.AsSpan(20, 4), (uint)jpeg.Length);
        BinaryPrimitives.WriteUInt16BigEndian(resource.AsSpan(24, 2), 24);
        BinaryPrimitives.WriteUInt16BigEndian(resource.AsSpan(26, 2), 1);
        jpeg.CopyTo(resource.AsSpan(28));

        var planes = new byte[width * height * 3];
        return Write(
            directory,
            name,
            RgbMode,
            8,
            3,
            width,
            height,
            planes,
            rle: false,
            withIcc: false,
            hasMerged: false,
            withLayerSection: false,
            thumbnailResource: resource,
            psb: psb);
    }

    public static string WriteLab(string directory, string name = "lab.psd")
    {
        const int width = 8;
        const int height = 8;
        var planeBytes = width * height;
        var planes = new byte[planeBytes * 3];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                // White, black, a D50 red and a mid gray, in Lab byte encoding.
                var (l, a, b) = (x < 4, y < 4) switch
                {
                    (true, true) => (255, 128, 128),
                    (false, true) => (0, 128, 128),
                    (true, false) => (138, 209, 198),
                    _ => (128, 128, 128)
                };

                var offset = y * width + x;
                planes[offset] = (byte)l;
                planes[planeBytes + offset] = (byte)a;
                planes[2 * planeBytes + offset] = (byte)b;
            }
        }

        return Write(
            directory,
            name,
            9,
            8,
            3,
            width,
            height,
            planes,
            rle: false,
            withIcc: false,
            hasMerged: true,
            withLayerSection: false);
    }

    public static string Write(
        string directory,
        string name,
        int colorMode,
        int depth,
        int channels,
        int width,
        int height,
        byte[] planes,
        bool rle,
        bool withIcc,
        bool hasMerged,
        bool withLayerSection,
        int compression = -1,
        byte[]? layerMaskSection = null,
        byte[]? thumbnailResource = null,
        bool psb = false,
        byte[]? colorModeData = null,
        int? transparencyIndex = null,
        byte[]? iccProfile = null)
    {
        var bytesPerSample = depth == 1 ? 0 : depth / 8;
        var rowBytes = depth == 1 ? (width + 7) / 8 : width * bytesPerSample;
        var expected = (long)channels * rowBytes * height;
        if (planes.Length != expected)
        {
            throw new ArgumentException($"Expected {expected} plane bytes, got {planes.Length}.", nameof(planes));
        }

        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, name);

        using var stream = new MemoryStream();
        WriteHeader(stream, channels, width, height, depth, colorMode, psb);
        WriteUInt32(stream, (uint)(colorModeData?.Length ?? 0));
        if (colorModeData is not null)
        {
            stream.Write(colorModeData);
        }

        var resources = BuildResources(
            withIcc,
            hasMerged,
            thumbnailResource,
            transparencyIndex,
            iccProfile);
        WriteUInt32(stream, (uint)resources.Length);
        stream.Write(resources);

        if (layerMaskSection is not null)
        {
            WriteSectionLength(stream, layerMaskSection.Length, psb);
            stream.Write(layerMaskSection);
        }
        else if (withLayerSection)
        {
            WriteSectionLength(stream, 20, psb);
            stream.Write(new byte[20]);
        }
        else
        {
            WriteSectionLength(stream, 0, psb);
        }

        if (hasMerged)
        {
            var actualCompression = compression >= 0 ? compression : rle ? 1 : 0;
            WriteUInt16(stream, actualCompression);
            if (actualCompression == 1)
            {
                WriteRleImageData(stream, width, height, channels, depth, planes, psb);
            }
            else if (actualCompression == 0)
            {
                stream.Write(planes);
            }
            else if (actualCompression is 2 or 3)
            {
                WriteZipImageData(stream, width, height, channels, depth, planes, actualCompression);
            }
        }

        File.WriteAllBytes(path, stream.ToArray());
        return path;
    }

    private static void WriteZipImageData(
        Stream stream,
        int width,
        int height,
        int channels,
        int depth,
        byte[] planes,
        int compression)
    {
        var payload = (byte[])planes.Clone();
        if (compression == 3)
        {
            if (depth == 8)
            {
                ApplyPrediction(payload, width, height, channels);
            }
            else if (depth == 16)
            {
                ApplyPrediction16(payload, width, height, channels);
            }
            else if (depth == 32)
            {
                ApplyPrediction32(payload, width, height, channels);
            }
            else
            {
                throw new ArgumentException("The prediction fixture only supports 8, 16 and 32-bit planes.", nameof(depth));
            }
        }

        using var zlib = new ZLibStream(stream, CompressionLevel.Optimal, leaveOpen: true);
        zlib.Write(payload);
    }

    private static void ApplyPrediction(byte[] data, int width, int height, int channels)
    {
        for (var channel = 0; channel < channels; channel++)
        {
            for (var y = 0; y < height; y++)
            {
                var offset = (channel * height + y) * width;
                for (var x = width - 1; x >= 1; x--)
                {
                    data[offset + x] = (byte)(data[offset + x] - data[offset + x - 1]);
                }
            }
        }
    }

    private static void ApplyPrediction16(byte[] data, int width, int height, int channels)
    {
        var rowBytes = width * 2;
        for (var channel = 0; channel < channels; channel++)
        {
            for (var y = 0; y < height; y++)
            {
                var rowStart = (channel * height + y) * rowBytes;
                for (var x = width - 1; x >= 1; x--)
                {
                    var offset = rowStart + x * 2;
                    var current = (data[offset] << 8) | data[offset + 1];
                    var previous = (data[offset - 2] << 8) | data[offset - 1];
                    var difference = (current - previous) & 0xFFFF;
                    data[offset] = (byte)(difference >> 8);
                    data[offset + 1] = (byte)difference;
                }
            }
        }
    }

    private static void ApplyPrediction32(byte[] data, int width, int height, int channels)
    {
        var rowBytes = width * 4;
        var encoded = new byte[rowBytes];
        for (var channel = 0; channel < channels; channel++)
        {
            for (var y = 0; y < height; y++)
            {
                var rowStart = (channel * height + y) * rowBytes;
                for (var x = 0; x < width; x++)
                {
                    var source = rowStart + x * 4;
                    encoded[x] = data[source];
                    encoded[width + x] = data[source + 1];
                    encoded[2 * width + x] = data[source + 2];
                    encoded[3 * width + x] = data[source + 3];
                }

                for (var index = rowBytes - 1; index >= 1; index--)
                {
                    encoded[index] = (byte)(encoded[index] - encoded[index - 1]);
                }

                Array.Copy(encoded, 0, data, rowStart, rowBytes);
            }
        }
    }

    private static void WriteFloat(byte[] data, int offset, float value) =>
        BinaryPrimitives.WriteSingleBigEndian(data.AsSpan(offset, 4), value);

    private static byte[] BuildRgbQuadrants(int width, int height, int depth)
    {
        var bytesPerSample = depth / 8;
        var planeBytes = width * height * bytesPerSample;
        var planes = new byte[3 * planeBytes];
        var halfWidth = width / 2;
        var halfHeight = height / 2;

        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var (red, green, blue) = (x < halfWidth, y < halfHeight) switch
                {
                    (true, true) => (220, 40, 40),
                    (false, true) => (40, 200, 80),
                    (true, false) => (40, 80, 220),
                    _ => (240, 210, 60)
                };

                var offset = (y * width + x) * bytesPerSample;
                if (bytesPerSample == 1)
                {
                    planes[offset] = (byte)red;
                    planes[planeBytes + offset] = (byte)green;
                    planes[2 * planeBytes + offset] = (byte)blue;
                }
                else
                {
                    WriteSample(planes, offset, red);
                    WriteSample(planes, planeBytes + offset, green);
                    WriteSample(planes, 2 * planeBytes + offset, blue);
                }
            }
        }

        return planes;
    }

    private static void WriteSample(byte[] destination, int offset, int value)
    {
        var sample = (ushort)(value * 257);
        BinaryPrimitives.WriteUInt16BigEndian(destination.AsSpan(offset, 2), sample);
    }

    private static byte[] BuildResources(
        bool withIcc,
        bool hasMerged,
        byte[]? thumbnailResource,
        int? transparencyIndex,
        byte[]? iccProfile = null)
    {
        using var stream = new MemoryStream();
        if (iccProfile is not null)
        {
            WriteResource(stream, 1039, iccProfile);
        }
        else if (withIcc)
        {
            var profile = File.ReadAllBytes(
                Path.Combine(AppContext.BaseDirectory, "Assets", "profiles", "DisplayP3.icc"));
            WriteResource(stream, 1039, profile);
        }

        if (thumbnailResource is not null)
        {
            WriteResource(stream, 1036, thumbnailResource);
        }

        if (transparencyIndex is not null)
        {
            Span<byte> value = stackalloc byte[2];
            BinaryPrimitives.WriteUInt16BigEndian(value, (ushort)transparencyIndex.Value);
            WriteResource(stream, 1047, value.ToArray());
        }

        if (hasMerged)
        {
            var versionInfo = new byte[21];
            BinaryPrimitives.WriteUInt32BigEndian(versionInfo.AsSpan(0, 4), 1);
            versionInfo[4] = 1;
            // Two empty Unicode strings: 4-byte length plus a two-byte null each.
            BinaryPrimitives.WriteUInt32BigEndian(versionInfo.AsSpan(17, 4), 1);
            WriteResource(stream, 1057, versionInfo);
        }

        return stream.ToArray();
    }

    private static void WriteResource(Stream stream, ushort id, byte[] data)
    {
        stream.Write(Encoding.ASCII.GetBytes("8BIM"));
        WriteUInt16(stream, id);
        stream.WriteByte(0); // empty Pascal name
        stream.WriteByte(0); // pad to an even name field
        WriteUInt32(stream, (uint)data.Length);
        stream.Write(data);
        if ((data.Length & 1) != 0)
        {
            stream.WriteByte(0);
        }
    }

    private static void WriteRleImageData(
        Stream stream,
        int width,
        int height,
        int channels,
        int depth,
        byte[] planes,
        bool psb)
    {
        var bytesPerSample = depth == 1 ? 0 : depth / 8;
        var rowBytes = depth == 1 ? (width + 7) / 8 : width * bytesPerSample;
        var planeBytes = rowBytes * height;
        var rows = new byte[channels * height][];
        var counts = new int[channels * height];

        for (var channel = 0; channel < channels; channel++)
        {
            for (var y = 0; y < height; y++)
            {
                var row = new byte[rowBytes];
                Array.Copy(planes, channel * planeBytes + y * rowBytes, row, 0, rowBytes);
                var encoded = EncodePackBits(row, useRuns: true);
                rows[channel * height + y] = encoded;
                counts[channel * height + y] = encoded.Length;
            }
        }

        foreach (var count in counts)
        {
            if (psb)
            {
                WriteUInt32(stream, (uint)count);
            }
            else
            {
                WriteUInt16(stream, count);
            }
        }
        foreach (var row in rows)
        {
            stream.Write(row);
        }
    }

    private static byte[] EncodePackBits(ReadOnlySpan<byte> row, bool useRuns)
    {
        var output = new List<byte>(row.Length + 8);
        var index = 0;
        while (index < row.Length)
        {
            if (useRuns)
            {
                var run = 1;
                while (index + run < row.Length && run < 128 && row[index + run] == row[index])
                {
                    run++;
                }

                if (run >= 3)
                {
                    output.Add((byte)(1 - run));
                    output.Add(row[index]);
                    index += run;
                    continue;
                }
            }

            var literal = 1;
            while (index + literal < row.Length && literal < 128)
            {
                if (useRuns &&
                    index + literal + 2 < row.Length &&
                    row[index + literal] == row[index + literal + 1] &&
                    row[index + literal] == row[index + literal + 2])
                {
                    break;
                }

                literal++;
            }

            output.Add((byte)(literal - 1));
            for (var offset = 0; offset < literal; offset++)
            {
                output.Add(row[index + offset]);
            }

            index += literal;
        }

        return output.ToArray();
    }

    private static void WriteHeader(
        Stream stream,
        int channels,
        int width,
        int height,
        int depth,
        int colorMode,
        bool psb = false)
    {
        stream.Write(Encoding.ASCII.GetBytes("8BPS"));
        WriteUInt16(stream, psb ? 2 : 1);
        stream.Write(new byte[6]);
        WriteUInt16(stream, (ushort)channels);
        WriteUInt32(stream, (uint)height);
        WriteUInt32(stream, (uint)width);
        WriteUInt16(stream, (ushort)depth);
        WriteUInt16(stream, (ushort)colorMode);
    }

    private static void WriteSectionLength(Stream stream, int length, bool psb)
    {
        if (psb)
        {
            WriteUInt64(stream, (ulong)length);
        }
        else
        {
            WriteUInt32(stream, (uint)length);
        }
    }

    private static void WriteUInt16(Stream stream, int value)
    {
        Span<byte> buffer = stackalloc byte[2];
        BinaryPrimitives.WriteUInt16BigEndian(buffer, (ushort)value);
        stream.Write(buffer);
    }

    private static void WriteUInt32(Stream stream, uint value)
    {
        Span<byte> buffer = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(buffer, value);
        stream.Write(buffer);
    }

    private static void WriteUInt64(Stream stream, ulong value)
    {
        Span<byte> buffer = stackalloc byte[8];
        BinaryPrimitives.WriteUInt64BigEndian(buffer, value);
        stream.Write(buffer);
    }
}
