using static AirGlance.Core.Imaging.TiffCodec;

namespace AirGlance.Core.Imaging;

/// <summary>
/// Finds the camera's own JPEG previews inside a TIFF-based RAW container.
/// <para>
/// This scanner is deliberately separate from <see cref="TiffCodec"/> and the two TIFF
/// decoders: it never decodes a pixel, so it cannot be confused by CFA photometric modes,
/// 14-bit samples or vendor compression. It only walks the IFD chain (plus one level of
/// SubIFDs) and reads the tags that point at a JPEG range.
/// </para>
/// <para>
/// Formats whose preview sits outside a TIFF IFD — CR3 (ISO-BMFF boxes) and RAF (a private
/// header) — are not covered here and report no previews.
/// </para>
/// </summary>
public static class RawPreviewScanner
{
    /// <summary>Enough for any real container, small enough to bound a hostile file.</summary>
    private const int MaxDirectories = 32;

    /// <summary>A preview larger than this is treated as broken rather than read into memory.</summary>
    private const int MaxPreviewBytes = 96 * 1024 * 1024;

    private const int TagImageWidth = 256;
    private const int TagImageLength = 257;
    private const int TagCompression = 259;
    private const int TagStripOffsets = 273;
    private const int TagStripByteCounts = 279;
    private const int TagSubIfds = 330;
    private const int TagJpegOffset = 513;
    private const int TagJpegLength = 514;
    private const int TagOrientation = 274;

    private readonly record struct Header(bool BigTiff, bool Little, long FirstDirectory);

    private readonly record struct Entry(ushort Type, uint Count, ulong Scalar, long DataOffset);

    private sealed class Directory
    {
        public long Next;
        public List<long> SubIfds { get; } = [];
        public Entry? Width;
        public Entry? Height;
        public Entry? Compression;
        public Entry? StripOffsets;
        public Entry? StripByteCounts;
        public Entry? JpegOffset;
        public Entry? JpegLength;
        public Entry? Orientation;
    }

    /// <summary>
    /// Returns every JPEG preview in the file, largest first. An empty list means the file
    /// has no preview this scanner can see, which is a normal outcome for CR3 and RAF.
    /// </summary>
    public static IReadOnlyList<RawPreview> FindPreviews(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var previews = new List<RawPreview>();

        using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite,
            bufferSize: 64 * 1024,
            FileOptions.SequentialScan);

        if (!TryReadHeader(stream, out var header))
        {
            return previews;
        }

        var pending = new Queue<long>();
        var visited = new HashSet<long>();
        pending.Enqueue(header.FirstDirectory);

        while (pending.Count > 0 && visited.Count < MaxDirectories)
        {
            var offset = pending.Dequeue();
            if (offset <= 0 || !visited.Add(offset))
            {
                continue;
            }

            if (!TryReadDirectory(stream, header, offset, out var directory))
            {
                continue;
            }

            AddPreview(stream, header, directory, previews);

            if (directory.Next > 0)
            {
                pending.Enqueue(directory.Next);
            }

            foreach (var sub in directory.SubIfds)
            {
                pending.Enqueue(sub);
            }
        }

        previews.Sort((left, right) => right.PixelCount.CompareTo(left.PixelCount));
        return previews;
    }

    /// <summary>
    /// Picks the preview that fits a request. A thumbnail-sized request takes the smallest
    /// preview that is close enough to it, a full-size request takes the largest, and a
    /// request no preview can satisfy falls back to the smallest that exists rather than
    /// decoding a 24-megapixel preview for a 160-pixel tile.
    /// </summary>
    public static RawPreview? Select(IReadOnlyList<RawPreview> previews, int maxWidth, int maxHeight)
    {
        ArgumentNullException.ThrowIfNull(previews);

        if (previews.Count == 0)
        {
            return null;
        }

        var smallestFirst = previews.OrderBy(preview => preview.PixelCount).ToArray();

        if (maxWidth <= 0 || maxHeight <= 0)
        {
            return smallestFirst[^1];
        }

        var requestArea = (long)maxWidth * maxHeight;

        // 0.75 leaves room for a preview that is slightly smaller than the cell it fills
        // (a 160 x 120 camera thumbnail in a 160 x 160 tile) without ever choosing a
        // full-resolution preview for a tile.
        var threshold = requestArea * 3 / 4;
        foreach (var preview in smallestFirst)
        {
            if (preview.PixelCount >= threshold && preview.PixelCount > 0)
            {
                return preview;
            }
        }

        return smallestFirst[0];
    }

    /// <summary>The IFD0 orientation, which applies to the preview as well as the sensor image.</summary>
    public static ImageOrientation ReadOrientation(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite,
            bufferSize: 16 * 1024,
            FileOptions.SequentialScan);

        if (!TryReadHeader(stream, out var header) ||
            !TryReadDirectory(stream, header, header.FirstDirectory, out var directory) ||
            directory.Orientation is not { } tag)
        {
            return ImageOrientation.TopLeft;
        }

        var value = (int)Math.Min(int.MaxValue, tag.Scalar);
        return value is >= 1 and <= 8 ? (ImageOrientation)value : ImageOrientation.TopLeft;
    }

    private static void AddPreview(
        Stream stream,
        in Header header,
        Directory directory,
        List<RawPreview> previews)
    {
        var width = ToDimension(directory.Width);
        var height = ToDimension(directory.Height);

        if (directory.JpegOffset is { } offset && directory.JpegLength is { } length)
        {
            var start = (long)Math.Min(long.MaxValue, offset.Scalar);
            var count = (long)Math.Min(long.MaxValue, length.Scalar);
            if (start > 0 && count > 0 && count <= MaxPreviewBytes)
            {
                previews.Add(new RawPreview(
                    start,
                    (int)count,
                    width,
                    height,
                    RawPreviewKind.JpegInterchange));
            }
        }

        if (directory.Compression is not { } compression || compression.Scalar != 7)
        {
            return;
        }

        if (directory.StripOffsets is not { } stripOffsets ||
            directory.StripByteCounts is not { } stripCounts)
        {
            return;
        }

        var offsets = ReadLongs(stream, header, stripOffsets, limit: 8);
        var counts = ReadLongs(stream, header, stripCounts, limit: 8);
        if (offsets.Count == 0 || offsets.Count != counts.Count)
        {
            return;
        }

        // A JPEG preview is normally one strip. Multiple strips are only usable when they
        // are stored back to back, because the decoder needs one contiguous byte range.
        long total = 0;
        for (var index = 0; index < offsets.Count; index++)
        {
            if (offsets[index] <= 0 || counts[index] <= 0)
            {
                return;
            }

            if (index > 0 && offsets[index] != offsets[index - 1] + counts[index - 1])
            {
                return;
            }

            total += counts[index];
        }

        if (total is > 0 and <= MaxPreviewBytes)
        {
            previews.Add(new RawPreview(
                offsets[0],
                (int)total,
                width,
                height,
                RawPreviewKind.JpegStrip));
        }
    }

    private static int ToDimension(Entry? entry)
    {
        if (entry is not { } value || value.Scalar == 0)
        {
            return 0;
        }

        return (int)Math.Min(int.MaxValue, value.Scalar);
    }

    private static List<long> ReadLongs(Stream stream, in Header header, Entry entry, int limit)
    {
        var values = new List<long>(Math.Min(limit, (int)Math.Min(int.MaxValue, entry.Count)));

        if (entry.Count == 1)
        {
            values.Add((long)Math.Min(long.MaxValue, entry.Scalar));
            return values;
        }

        var size = TypeSize(entry.Type);
        if (size <= 0 || entry.DataOffset <= 0)
        {
            return values;
        }

        stream.Seek(entry.DataOffset, SeekOrigin.Begin);
        Span<byte> buffer = stackalloc byte[8];
        for (var index = 0; index < entry.Count && index < limit; index++)
        {
            stream.Seek(entry.DataOffset + ((long)index * size), SeekOrigin.Begin);
            switch (entry.Type)
            {
                case 3:
                    ReadExactly(stream, buffer[..2]);
                    values.Add(ReadU16(buffer, header.Little));
                    break;
                case 4:
                    ReadExactly(stream, buffer[..4]);
                    values.Add(ReadU32(buffer, header.Little));
                    break;
                case 13:
                case 16:
                    ReadExactly(stream, buffer[..8]);
                    values.Add((long)Math.Min(long.MaxValue, ReadU64(buffer, header.Little)));
                    break;
                default:
                    values.Add((long)Math.Min(long.MaxValue, entry.Scalar));
                    break;
            }
        }

        return values;
    }

    private static bool TryReadHeader(Stream stream, out Header header)
    {
        header = default;
        stream.Seek(0, SeekOrigin.Begin);
        Span<byte> prefix = stackalloc byte[16];
        if (stream.Read(prefix[..8]) < 8)
        {
            return false;
        }

        var little = prefix[0] == (byte)'I' && prefix[1] == (byte)'I';
        if (!little && !(prefix[0] == (byte)'M' && prefix[1] == (byte)'M'))
        {
            return false;
        }

        var version = ReadU16(prefix[2..], little);
        if (version == 42)
        {
            header = new Header(false, little, ReadU32(prefix[4..], little));
            return true;
        }

        if (version != 43)
        {
            return false;
        }

        if (stream.Read(prefix[8..16]) < 8)
        {
            return false;
        }

        var first = ReadU64(prefix[8..], little);
        header = new Header(true, little, (long)Math.Min(long.MaxValue, first));
        return true;
    }

    private static bool TryReadDirectory(Stream stream, in Header header, long offset, out Directory directory)
    {
        directory = new Directory();

        var entrySize = header.BigTiff ? 20 : 12;
        var countSize = header.BigTiff ? 8 : 2;
        var valueSize = header.BigTiff ? 8 : 4;

        if (offset <= 0)
        {
            return false;
        }

        stream.Seek(offset, SeekOrigin.Begin);
        Span<byte> scalar = stackalloc byte[8];
        if (stream.Read(scalar[..countSize]) < countSize)
        {
            return false;
        }

        var count = header.BigTiff
            ? ReadU64(scalar, header.Little)
            : ReadU16(scalar, header.Little);
        if (count == 0 || count > 4096)
        {
            return false;
        }

        Span<byte> entry = stackalloc byte[20];
        for (ulong index = 0; index < count; index++)
        {
            if (stream.Read(entry[..entrySize]) < entrySize)
            {
                return false;
            }

            var tag = ReadU16(entry, header.Little);
            var type = ReadU16(entry[2..], header.Little);
            var itemCount = header.BigTiff
                ? ReadU64(entry[4..], header.Little)
                : ReadU32(entry[4..], header.Little);

            var size = TypeSize(type);
            var inline = (long)itemCount * size <= valueSize;
            var dataOffset = inline ? 0 : (long)Math.Min(
                long.MaxValue,
                header.BigTiff
                    ? ReadU64(entry[12..], header.Little)
                    : ReadU32(entry[8..], header.Little));

            var value = header.BigTiff
                ? ReadU64(entry[12..], header.Little)
                : ReadU32(entry[8..], header.Little);

            // Little-endian classic files store an inline SHORT in the low half of the
            // value field, so the scalar read above is correct for every inline case.
            var scalarValue = type is 3 && header.Little && !header.BigTiff && inline
                ? (ulong)ReadU16(entry[8..], header.Little)
                : value;

            var parsed = new Entry(type, (uint)Math.Min(uint.MaxValue, itemCount), scalarValue, dataOffset);

            switch (tag)
            {
                case TagImageWidth:
                    directory.Width = parsed;
                    break;
                case TagImageLength:
                    directory.Height = parsed;
                    break;
                case TagCompression:
                    directory.Compression = parsed;
                    break;
                case TagStripOffsets:
                    directory.StripOffsets = parsed;
                    break;
                case TagStripByteCounts:
                    directory.StripByteCounts = parsed;
                    break;
                case TagJpegOffset:
                    directory.JpegOffset = parsed;
                    break;
                case TagJpegLength:
                    directory.JpegLength = parsed;
                    break;
                case TagOrientation:
                    directory.Orientation = parsed;
                    break;
                case TagSubIfds:
                    foreach (var sub in ReadLongs(stream, header, parsed, limit: 4))
                    {
                        directory.SubIfds.Add(sub);
                    }

                    break;
            }
        }

        // The next-directory pointer follows the entries.
        var nextOffset = offset + countSize + ((long)count * entrySize);
        stream.Seek(nextOffset, SeekOrigin.Begin);
        if (header.BigTiff)
        {
            if (stream.Read(scalar) < 8)
            {
                return true;
            }

            directory.Next = (long)Math.Min(long.MaxValue, ReadU64(scalar, header.Little));
        }
        else
        {
            if (stream.Read(scalar[..4]) < 4)
            {
                return true;
            }

            directory.Next = ReadU32(scalar, header.Little);
        }

        return true;
    }

    private static int TypeSize(ushort type) => type switch
    {
        1 or 2 or 6 or 7 => 1,
        3 or 8 => 2,
        4 or 9 or 11 or 13 => 4,
        5 or 10 or 12 or 16 or 17 or 18 => 8,
        _ => 0
    };
}
