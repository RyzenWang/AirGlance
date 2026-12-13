using System.Buffers.Binary;

namespace AirGlance.Core.Imaging;

/// <summary>
/// Evaluates the A2B0 (or A2B1) transform of an embedded CMYK ICC profile, so a PSD is
/// converted through the space the file actually names instead of a fixed assumption.
///
/// <para>
/// Skia has no CMYK colour type and there is no colour-management library in the build, so
/// the profile's lookup table is evaluated directly. Press profiles from Adobe and the CC0
/// compact set all use the <c>mft2</c> (lut16Type) form — verified on U.S. Web Coated
/// (SWOP) v2, Japan Color 2001 Coated, Coated FOGRA39 and the bundled CGATS001 — with four
/// inputs, three outputs and a Lab PCS, so that is the only form implemented. Anything else
/// returns null and the caller falls back to the bundled press table.
/// </para>
///
/// <para>
/// Input is ink coverage (0 is paper, 255 is a full film), matching the ICC convention and
/// the inverse of how PSD stores the planes. Output is sRGB, adapted from the PCS D50 Lab
/// to D65 through the shared <see cref="ColorConversion"/> maths. Against LittleCMS the
/// result is within two code values on Adobe's press profiles and within three on the
/// coarse six-point table of the bundled CC0 profile, where the two interpolate the cells
/// slightly differently.
/// </para>
/// </summary>
internal sealed class IccCmykTransform
{
    private const int MinimumHeaderSize = 132;
    private const int MatrixBytes = 36;
    private const int InputChannels = 4;
    private const int OutputChannels = 3;

    private readonly ushort[] _inputTables;
    private readonly ushort[] _clut;
    private readonly ushort[] _outputTables;
    private readonly int _inputEntries;
    private readonly int _outputEntries;
    private readonly int _grid;

    private IccCmykTransform(
        string? description,
        ushort[] inputTables,
        int inputEntries,
        ushort[] clut,
        int grid,
        ushort[] outputTables,
        int outputEntries)
    {
        Description = description;
        _inputTables = inputTables;
        _inputEntries = inputEntries;
        _clut = clut;
        _grid = grid;
        _outputTables = outputTables;
        _outputEntries = outputEntries;
    }

    public string? Description { get; }

    public static IccCmykTransform? TryCreate(byte[]? profile)
    {
        if (profile is null || profile.Length < MinimumHeaderSize + 4)
        {
            return null;
        }

        var span = profile.AsSpan();
        if (!span.Slice(36, 4).SequenceEqual("acsp"u8) ||
            !span.Slice(16, 4).SequenceEqual("CMYK"u8) ||
            !span.Slice(20, 4).SequenceEqual("Lab "u8))
        {
            return null;
        }

        var tagCount = BinaryPrimitives.ReadUInt32BigEndian(span.Slice(128));
        if (tagCount is 0 or > 1024)
        {
            return null;
        }

        var offset = FindTag(span, tagCount, "A2B0");
        if (offset < 0)
        {
            offset = FindTag(span, tagCount, "A2B1");
        }

        if (offset < 0 || !span.Slice(offset, 4).SequenceEqual("mft2"u8))
        {
            return null;
        }

        // lut16Type: type, reserved, input channels, output channels, grid points, one
        // padding byte, a 3x3 matrix that only applies to an XYZ PCS, then the table entry
        // counts. The padding byte is easy to miss and puts every table one byte early.
        var position = offset + 8;
        if (position + 44 > profile.Length)
        {
            return null;
        }

        var inputChannels = span[position];
        var outputChannels = span[position + 1];
        var grid = span[position + 2];
        position += 4 + MatrixBytes;
        var inputEntries = BinaryPrimitives.ReadUInt16BigEndian(span.Slice(position));
        var outputEntries = BinaryPrimitives.ReadUInt16BigEndian(span.Slice(position + 2));
        position += 4;

        if (inputChannels != InputChannels || outputChannels != OutputChannels || grid is < 2 or > 64)
        {
            return null;
        }

        if (inputEntries == 0)
        {
            inputEntries = 2;
        }

        if (outputEntries == 0)
        {
            outputEntries = 2;
        }

        var clutEntries = (long)grid * grid * grid * grid * OutputChannels;
        var totalBytes = (long)InputChannels * inputEntries * 2
                         + clutEntries * 2
                         + (long)OutputChannels * outputEntries * 2;
        if (position + totalBytes > profile.Length)
        {
            return null;
        }

        var inputTables = ReadTable(span, ref position, InputChannels * inputEntries);
        var clut = ReadTable(span, ref position, (int)clutEntries);
        var outputTables = ReadTable(span, ref position, OutputChannels * outputEntries);

        return new IccCmykTransform(
            IccProfile.ReadDescription(profile),
            inputTables,
            inputEntries,
            clut,
            grid,
            outputTables,
            outputEntries);
    }

    public void ToSrgb(
        byte cyan,
        byte magenta,
        byte yellow,
        byte black,
        out byte red,
        out byte green,
        out byte blue)
    {
        var c = Sample(_inputTables, 0, _inputEntries, cyan);
        var m = Sample(_inputTables, 1, _inputEntries, magenta);
        var y = Sample(_inputTables, 2, _inputEntries, yellow);
        var k = Sample(_inputTables, 3, _inputEntries, black);

        var last = _grid - 1;
        var cPosition = c * last;
        var mPosition = m * last;
        var yPosition = y * last;
        var kPosition = k * last;
        var cIndex = Math.Min((int)cPosition, last - 1);
        var mIndex = Math.Min((int)mPosition, last - 1);
        var yIndex = Math.Min((int)yPosition, last - 1);
        var kIndex = Math.Min((int)kPosition, last - 1);
        var cf = cPosition - cIndex;
        var mf = mPosition - mIndex;
        var yf = yPosition - yIndex;
        var kf = kPosition - kIndex;

        var strideK = OutputChannels;
        var strideY = _grid * strideK;
        var strideM = _grid * strideY;
        var strideC = _grid * strideM;
        var origin = cIndex * strideC + mIndex * strideM + yIndex * strideY + kIndex * strideK;

        // Sixteen corners of the surrounding cell, reduced one axis at a time.
        Span<double> reds = stackalloc double[16];
        Span<double> greens = stackalloc double[16];
        Span<double> blues = stackalloc double[16];
        for (var corner = 0; corner < 16; corner++)
        {
            var ci = corner & 1;
            var mi = (corner >> 1) & 1;
            var yi = (corner >> 2) & 1;
            var ki = (corner >> 3) & 1;
            var index = origin + ci * strideC + mi * strideM + yi * strideY + ki * strideK;

            // The table stores 16-bit values; the output curves below work in 0..1.
            reds[corner] = _clut[index] / 65535.0;
            greens[corner] = _clut[index + 1] / 65535.0;
            blues[corner] = _clut[index + 2] / 65535.0;
        }

        var l = Interpolate(reds, cf, mf, yf, kf);
        var a = Interpolate(greens, cf, mf, yf, kf);
        var b = Interpolate(blues, cf, mf, yf, kf);

        var lightness = Apply(_outputTables, 0, _outputEntries, l) * 100.0;
        var greenRed = Apply(_outputTables, 1, _outputEntries, a) * 255.0 - 128.0;
        var blueYellow = Apply(_outputTables, 2, _outputEntries, b) * 255.0 - 128.0;

        ColorConversion.LabToSrgb(lightness, greenRed, blueYellow, out red, out green, out blue);
    }

    private static double Interpolate(Span<double> corners, double cf, double mf, double yf, double kf)
    {
        // The corners are indexed with cyan as the lowest bit, then magenta, yellow and black,
        // so each pass halves the array and lerps a pair. Results must be compacted into the
        // front, otherwise the next pass reads values the previous one left behind.
        for (var index = 0; index < 8; index++)
        {
            corners[index] = corners[index * 2] + (corners[index * 2 + 1] - corners[index * 2]) * cf;
        }

        for (var index = 0; index < 4; index++)
        {
            corners[index] = corners[index * 2] + (corners[index * 2 + 1] - corners[index * 2]) * mf;
        }

        for (var index = 0; index < 2; index++)
        {
            corners[index] = corners[index * 2] + (corners[index * 2 + 1] - corners[index * 2]) * yf;
        }

        return corners[0] + (corners[1] - corners[0]) * kf;
    }

    private static double Apply(ushort[] table, int channel, int entries, double normalized)
    {
        var position = Math.Clamp(normalized, 0.0, 1.0) * (entries - 1);
        var index = Math.Min((int)position, entries - 2);
        var fraction = position - index;
        var from = table[channel * entries + index];
        var to = table[channel * entries + index + 1];
        return (from + (to - from) * fraction) / 65535.0;
    }

    private static double Sample(ushort[] table, int channel, int entries, byte value)
    {
        var position = value * (entries - 1) / 255.0;
        var index = Math.Min((int)position, entries - 2);
        var fraction = position - index;
        var from = table[channel * entries + index];
        var to = table[channel * entries + index + 1];
        return (from + (to - from) * fraction) / 65535.0;
    }

    private static ushort[] ReadTable(ReadOnlySpan<byte> span, ref int position, int count)
    {
        var table = new ushort[count];
        for (var index = 0; index < table.Length; index++)
        {
            table[index] = BinaryPrimitives.ReadUInt16BigEndian(span.Slice(position));
            position += 2;
        }

        return table;
    }

    private static int FindTag(ReadOnlySpan<byte> span, uint tagCount, string signature)
    {
        for (var index = 0; index < tagCount; index++)
        {
            var entry = MinimumHeaderSize + index * 12;
            if (entry + 12 > span.Length)
            {
                return -1;
            }

            if (span[entry] != (byte)signature[0] ||
                span[entry + 1] != (byte)signature[1] ||
                span[entry + 2] != (byte)signature[2] ||
                span[entry + 3] != (byte)signature[3])
            {
                continue;
            }

            var offset = BinaryPrimitives.ReadUInt32BigEndian(span.Slice(entry + 4));
            var size = BinaryPrimitives.ReadUInt32BigEndian(span.Slice(entry + 8));
            return offset + (long)size <= span.Length ? (int)offset : -1;
        }

        return -1;
    }
}
