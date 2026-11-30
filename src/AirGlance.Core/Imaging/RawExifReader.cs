namespace AirGlance.Core.Imaging;

/// <summary>
/// EXIF for camera RAW, from the two places the brands put it.
/// <para>
/// Every TIFF-family container (DNG, CR2, NEF, ARW, ORF, RW2) carries the camera data in
/// IFD0 and an Exif sub-IFD, so it is read with seeks instead of loading the file. Fujifilm
/// RAF has no IFD, but its preview JPEG starts with an Exif APP1 segment, which
/// <see cref="ExifReader"/> already parses. Canon CR3 keeps its metadata in ISO-BMFF boxes
/// rather than an Exif IFD or an APP1 segment, so it reports no EXIF yet.
/// </para>
/// </summary>
public static class RawExifReader
{
    private const ushort TagMake = 0x010F;
    private const ushort TagModel = 0x0110;
    private const ushort TagDateTime = 0x0132;
    private const ushort TagExifIfd = 0x8769;
    private const ushort TagExposureTime = 0x829A;
    private const ushort TagFNumber = 0x829D;
    private const ushort TagIso = 0x8827;
    private const ushort TagDateTimeOriginal = 0x9003;
    private const ushort TagExposureBias = 0x9204;
    private const ushort TagFocalLength = 0x920A;
    private const ushort TagLensModel = 0xA434;

    private const ushort TagPanasonicIso = 0x0017;

    private const ushort OlympusMagic = 0x4F52;
    private const ushort PanasonicMagic = 0x0055;

    /// <summary>How much of the preview is searched for the Exif APP1 segment.</summary>
    private const int PreviewProbeBytes = 256 * 1024;

    /// <summary>Reads whichever source has data, the container first.</summary>
    public static ExifDetails Read(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return ExifDetails.Empty;
        }

        var container = ReadContainer(path);
        if (!container.IsEmpty)
        {
            return container;
        }

        if (RawCr3Reader.TryReadFile(path, out var cr3, out _))
        {
            return cr3;
        }

        return ReadPreview(path);
    }

    /// <summary>The container's IFD0 and Exif sub-IFD. Empty for RAF and CR3.</summary>
    public static ExifDetails ReadContainer(string path)
    {
        try
        {
            using var stream = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite,
                bufferSize: 16 * 1024,
                FileOptions.RandomAccess);

            if (!TryReadHeader(stream, out var little, out var firstIfd, out var magic))
            {
                return ExifDetails.Empty;
            }

            var ifd0 = ReadDirectory(stream, little, firstIfd);
            if (ifd0.Count == 0)
            {
                return ExifDetails.Empty;
            }

            var exif = ifd0.TryGetValue(TagExifIfd, out var pointer) && ReadScalar(stream, little, pointer) is { } offset
                ? ReadDirectory(stream, little, (long)offset)
                : [];

            var make = ReadAscii(stream, little, ifd0, TagMake);
            var model = ReadAscii(stream, little, ifd0, TagModel);
            var takenAtRaw = ReadAscii(stream, little, exif, TagDateTimeOriginal)
                             ?? ReadAscii(stream, little, ifd0, TagDateTime);

            var details = new ExifDetails
            {
                CameraMake = make,
                CameraModel = model,
                LensModel = ReadAscii(stream, little, exif, TagLensModel),
                ExposureSeconds = ReadRational(stream, little, exif, TagExposureTime, signed: false),
                FNumber = ReadRational(stream, little, exif, TagFNumber, signed: false),
                Iso = ReadIso(stream, little, exif, ifd0, magic),
                FocalLengthMillimeters = ReadRational(stream, little, exif, TagFocalLength, signed: false),
                ExposureBias = ReadRational(stream, little, exif, TagExposureBias, signed: true),
                TakenAtRaw = takenAtRaw,
                TakenAt = ParseTimestamp(takenAtRaw)
            };

            return details;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or EndOfStreamException)
        {
            return ExifDetails.Empty;
        }
    }

    /// <summary>The Exif APP1 segment of the largest embedded preview, for RAF.</summary>
    public static ExifDetails ReadPreview(string path)
    {
        try
        {
            var previews = RawPreviewScanner.FindPreviews(path);
            if (previews.Count == 0)
            {
                return ExifDetails.Empty;
            }

            var preview = previews[0];
            var length = (int)Math.Min(preview.Length, PreviewProbeBytes);
            var probe = new byte[length];

            using (var stream = new FileStream(
                       path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 64 * 1024, FileOptions.SequentialScan))
            {
                stream.Seek(preview.Offset, SeekOrigin.Begin);
                var read = stream.Read(probe, 0, length);
                if (read < 8)
                {
                    return ExifDetails.Empty;
                }

                probe = probe[..read];
            }

            var marker = probe.AsSpan().IndexOf("Exif\0\0"u8);
            return marker < 0 ? ExifDetails.Empty : ExifReader.Read(probe.AsSpan(marker));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ImageLoadException)
        {
            return ExifDetails.Empty;
        }
    }

    private readonly record struct Entry(ushort Type, uint Count, ulong Inline, long Offset);

    private static Dictionary<ushort, Entry> ReadDirectory(Stream stream, bool little, long offset)
    {
        var entries = new Dictionary<ushort, Entry>();
        if (offset <= 0 || offset > stream.Length - 2)
        {
            return entries;
        }

        stream.Seek(offset, SeekOrigin.Begin);
        Span<byte> buffer = stackalloc byte[12];
        if (stream.Read(buffer[..2]) < 2)
        {
            return entries;
        }

        var count = ReadU16(buffer, little);
        if (count == 0 || count > 2048 || offset + 2 + (count * 12L) > stream.Length)
        {
            return entries;
        }

        for (var index = 0; index < count; index++)
        {
            if (stream.Read(buffer) < 12)
            {
                return entries;
            }

            var tag = ReadU16(buffer, little);
            var type = ReadU16(buffer[2..], little);
            var items = ReadU32(buffer[4..], little);
            var inline = ReadU32(buffer[8..], little);
            var size = (long)items * TypeSize(type);
            var dataOffset = size <= 4 ? 0 : inline;

            entries[tag] = new Entry(type, items, inline, dataOffset);
        }

        return entries;
    }

    private static string? ReadAscii(Stream stream, bool little, Dictionary<ushort, Entry> directory, ushort tag)
    {
        if (!directory.TryGetValue(tag, out var entry) || entry.Type != 2 || entry.Count == 0)
        {
            return null;
        }

        var count = (int)Math.Min(entry.Count, 4096);
        Span<byte> text = stackalloc byte[count];
        if (!ReadValue(stream, little, entry, text))
        {
            return null;
        }

        var end = text.IndexOf((byte)0);
        var slice = end >= 0 ? text[..end] : text;
        var value = System.Text.Encoding.ASCII.GetString(slice).Trim();
        return value.Length == 0 ? null : value;
    }

    private static double? ReadRational(
        Stream stream,
        bool little,
        Dictionary<ushort, Entry> directory,
        ushort tag,
        bool signed)
    {
        if (!directory.TryGetValue(tag, out var entry))
        {
            return null;
        }

        var type = signed ? (ushort)10 : (ushort)5;
        if (entry.Type != type || entry.Count == 0)
        {
            return null;
        }

        Span<byte> raw = stackalloc byte[8];
        if (!ReadValue(stream, little, entry, raw))
        {
            return null;
        }

        if (signed)
        {
            var numerator = BitConverter.ToInt32(raw[..4]);
            var denominator = BitConverter.ToInt32(raw[4..]);
            return denominator == 0 ? null : numerator / (double)denominator;
        }

        var top = ReadU32(raw, little);
        var bottom = ReadU32(raw[4..], little);
        return bottom == 0 ? null : top / (double)bottom;
    }

    private static ulong? ReadScalar(Stream stream, bool little, Dictionary<ushort, Entry> directory, ushort tag) =>
        directory.TryGetValue(tag, out var entry) ? ReadScalar(stream, little, entry) : null;

    private static ulong? ReadScalar(Stream stream, bool little, Entry entry)
    {
        Span<byte> raw = stackalloc byte[8];
        return entry.Type switch
        {
            3 or 8 => ReadValue(stream, little, entry, raw[..2])
                ? ReadU16(raw, little)
                : null,
            4 or 9 => ReadValue(stream, little, entry, raw[..4])
                ? ReadU32(raw, little)
                : null,
            13 => ReadValue(stream, little, entry, raw)
                ? (ulong)Math.Min(long.MaxValue, ReadU64(raw, little))
                : null,
            _ => null
        };
    }

    /// <summary>Copies the entry's value, from the inline field or from its data offset.</summary>
    private static bool ReadValue(Stream stream, bool little, Entry entry, Span<byte> destination)
    {
        if (destination.Length == 0)
        {
            return false;
        }

        if (entry.Offset == 0)
        {
            Span<byte> inline = stackalloc byte[8];
            inline.Clear();
            if (little)
            {
                inline[0] = (byte)entry.Inline;
                inline[1] = (byte)(entry.Inline >> 8);
                inline[2] = (byte)(entry.Inline >> 16);
                inline[3] = (byte)(entry.Inline >> 24);
            }
            else
            {
                inline[3] = (byte)entry.Inline;
                inline[2] = (byte)(entry.Inline >> 8);
                inline[1] = (byte)(entry.Inline >> 16);
                inline[0] = (byte)(entry.Inline >> 24);
            }

            inline[..Math.Min(destination.Length, 4)].CopyTo(destination);
            return true;
        }

        if (entry.Offset < 0 || entry.Offset > stream.Length)
        {
            return false;
        }

        stream.Seek(entry.Offset, SeekOrigin.Begin);
        return stream.Read(destination) == destination.Length;
    }

    private static DateTime? ParseTimestamp(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        string[] formats = ["yyyy:MM:dd HH:mm:ss", "yyyy-MM-dd HH:mm:ss", "yyyy:MM:dd HH:mm:ss.fff"];
        return DateTime.TryParseExact(
            value.Trim(),
            formats,
            System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.None,
            out var parsed)
            ? parsed
            : null;
    }

    private static ushort ReadU16(ReadOnlySpan<byte> source, bool little) =>
        little
            ? (ushort)(source[0] | (source[1] << 8))
            : (ushort)((source[0] << 8) | source[1]);

    private static uint ReadU32(ReadOnlySpan<byte> source, bool little) =>
        little
            ? (uint)(source[0] | (source[1] << 8) | (source[2] << 16) | (source[3] << 24))
            : (uint)((source[0] << 24) | (source[1] << 16) | (source[2] << 8) | source[3]);

    private static ulong ReadU64(ReadOnlySpan<byte> source, bool little) =>
        little
            ? ReadU32(source, true) | ((ulong)ReadU32(source[4..], true) << 32)
            : ((ulong)ReadU32(source, false) << 32) | ReadU32(source[4..], false);

    private static int TypeSize(ushort type) => type switch
    {
        1 or 2 or 6 or 7 => 1,
        3 or 8 => 2,
        4 or 9 or 11 or 13 => 4,
        5 or 10 or 12 => 8,
        _ => 1
    };

    private static int? ReadIso(
        Stream stream,
        bool little,
        Dictionary<ushort, Entry> exif,
        Dictionary<ushort, Entry> ifd0,
        ushort magic)
    {
        var iso = ReadScalar(stream, little, exif, TagIso) ?? ReadScalar(stream, little, ifd0, TagIso);
        if (iso is not (> 0 and < 4_000_000))
        {
            // Panasonic writes the ISO into its own private IFD0 tag, not the Exif IFD.
            iso = magic == PanasonicMagic ? ReadScalar(stream, little, ifd0, TagPanasonicIso) : null;
        }

        return iso is > 0 and < 4_000_000 ? (int)iso.Value : null;
    }

    private static bool TryReadHeader(Stream stream, out bool little, out long firstIfd, out ushort magic)
    {
        little = false;
        firstIfd = 0;
        magic = 0;

        Span<byte> prefix = stackalloc byte[8];
        stream.Seek(0, SeekOrigin.Begin);
        if (stream.Read(prefix) < 8)
        {
            return false;
        }

        little = prefix[0] == (byte)'I' && prefix[1] == (byte)'I';
        if (!little && !(prefix[0] == (byte)'M' && prefix[1] == (byte)'M'))
        {
            return false;
        }

        magic = ReadU16(prefix[2..], little);
        if (magic is not (42 or 43 or OlympusMagic or PanasonicMagic))
        {
            return false;
        }

        firstIfd = magic == 43 ? 0 : ReadU32(prefix[4..], little);
        return firstIfd > 0;
    }
}
