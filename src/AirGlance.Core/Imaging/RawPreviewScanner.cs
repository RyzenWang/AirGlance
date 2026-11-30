using static AirGlance.Core.Imaging.TiffCodec;

namespace AirGlance.Core.Imaging;

/// <summary>
/// Finds the camera's own JPEG previews inside a RAW container.
/// <para>
/// Three strategies run in order, cheapest first: the TIFF IFD chain (what DNG, CR2, NEF
/// and ARW use, plus ORF and RW2 once their vendor magic is accepted), the fixed-layout
/// headers (Fujifilm RAF, Canon CR3 boxes), and finally a bounded scan for the largest
/// embedded JPEG when the container points at nothing. No strategy ever decodes sensor
/// data, so CFA photometric modes and 14-bit samples cannot confuse it.
/// </para>
/// </summary>
public static class RawPreviewScanner
{
    /// <summary>Enough for any real container, small enough to bound a hostile file.</summary>
    private const int MaxDirectories = 32;

    /// <summary>A preview larger than this is treated as broken rather than read into memory.</summary>
    private const int MaxPreviewBytes = 96 * 1024 * 1024;

    /// <summary>How much of the file the last-resort scan looks at.</summary>
    private const int ScanWindowBytes = 8 * 1024 * 1024;

    /// <summary>Below this a "preview" is a thumbnail nobody would call a preview.</summary>
    private const int MinimumScannedEdge = 320;

    private const int TagImageWidth = 256;
    private const int TagImageLength = 257;
    private const int TagBitsPerSample = 258;
    private const int TagPhotometric = 262;
    private const int TagSamplesPerPixel = 277;
    private const int TagStripOffsets = 273;
    private const int TagStripByteCounts = 279;
    private const int TagSubIfds = 330;
    private const int TagJpegOffset = 513;
    private const int TagJpegLength = 514;
    private const int TagOrientation = 274;
    private const int TagPrivateJpeg = 0x002E;
    private const int TagPanasonicIso = 0x0017;

    private const ushort OlympusMagic = 0x4F52;
    private const ushort PanasonicMagic = 0x0055;

    private readonly record struct Header(bool BigTiff, bool Little, long FirstDirectory);

    private readonly record struct Entry(ushort Type, uint Count, ulong Scalar, long DataOffset);

    private sealed class Directory
    {
        public long Next;
        public List<long> SubIfds { get; } = [];
        public Entry? Width;
        public Entry? Height;
        public Entry? Bits;
        public Entry? Photometric;
        public Entry? Samples;
        public Entry? StripOffsets;
        public Entry? StripByteCounts;
        public Entry? JpegOffset;
        public Entry? JpegLength;
        public Entry? Orientation;
        public Entry? PrivateJpeg;
        public Entry? PanasonicIso;
    }

    /// <summary>
    /// Returns every JPEG preview in the file, largest first. An empty list means the file
    /// exposes no preview this scanner can see.
    /// </summary>
    public static IReadOnlyList<RawPreview> FindPreviews(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        // The window decodes the same file as a thumbnail, a fit view and a full view, and
        // the CR3 path reads megabytes to find its box, so the result is cached per file
        // and invalidated by length and timestamp rather than by a watcher.
        if (TryGetCached(path, out var cached))
        {
            return cached;
        }

        var previews = new List<RawPreview>();

        using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite,
            bufferSize: 64 * 1024,
            FileOptions.RandomAccess);

        if (TryReadHeader(stream, out var header))
        {
            CollectIfdPreviews(stream, header, previews);
        }
        else
        {
            CollectRafPreview(stream, previews);
            CollectCr3Previews(stream, previews);

            if (previews.Count > 0 && RawCr3Reader.IsCr3(stream))
            {
                // Canon's CR3 layout differs between bodies: one sample keeps its 6000 x 4000
                // JPEG in a box with no PRVW tag sixteen bytes after the PRVW box ends. The
                // box walk finds the smaller previews, so a bounded scan is merged in.
                CollectScannedJpegs(stream, previews, ScanWindowBytes, minimumEdge: 640);
            }
        }

        if (previews.Count == 0)
        {
            CollectScannedJpegs(stream, previews);
        }

        previews = ValidatePreviews(stream, previews);
        SortAndDedupe(previews);
        Remember(path, previews);
        return previews;
    }

    private static readonly Lock CacheGate = new();

    private static readonly Dictionary<string, (long Length, DateTime Written, IReadOnlyList<RawPreview> Previews)> Cache = new(StringComparer.OrdinalIgnoreCase);

    private const int CacheLimit = 16;

    private static bool TryGetCached(string path, out IReadOnlyList<RawPreview> previews)
    {
        previews = [];
        FileInfo file;
        try
        {
            file = new FileInfo(path);
            if (!file.Exists)
            {
                return false;
            }
        }
        catch (IOException)
        {
            return false;
        }

        lock (CacheGate)
        {
            if (Cache.TryGetValue(path, out var entry) &&
                entry.Length == file.Length &&
                entry.Written == file.LastWriteTimeUtc)
            {
                previews = entry.Previews;
                return true;
            }
        }

        return false;
    }

    private static void Remember(string path, IReadOnlyList<RawPreview> previews)
    {
        FileInfo file;
        try
        {
            file = new FileInfo(path);
        }
        catch (IOException)
        {
            return;
        }

        lock (CacheGate)
        {
            if (Cache.Count >= CacheLimit)
            {
                Cache.Clear();
            }

            Cache[path] = (file.Length, file.LastWriteTimeUtc, previews);
        }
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

        var smallestFirst = previews.OrderBy(preview => preview.SizeHint).ToArray();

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
            if (preview.SizeHint >= threshold && preview.SizeHint > 0)
            {
                return preview;
            }
        }

        return smallestFirst[0];
    }

    /// <summary>
    /// The largest raw frame in the file: a CFA image, or a single-sample image deep enough
    /// to be sensor data. Zero when the container does not state it (CR2 keeps it in the
    /// Canon header, and CR3/RAF are not TIFF at all). This is what the information panel
    /// compares with the preview size, so "why does this look soft" has an answer.
    /// </summary>
    public static (int Width, int Height) FindRawFrame(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var best = (Width: 0, Height: 0);
        long bestArea = 0;

        using var stream = new FileStream(
            path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 16 * 1024, FileOptions.RandomAccess);

        if (!TryReadHeader(stream, out var header))
        {
            return best;
        }

        var pending = new Queue<long>();
        var visited = new HashSet<long>();
        pending.Enqueue(header.FirstDirectory);

        while (pending.Count > 0 && visited.Count < MaxDirectories)
        {
            var offset = pending.Dequeue();
            if (offset <= 0 || !visited.Add(offset) || !TryReadDirectory(stream, header, offset, out var directory))
            {
                continue;
            }

            if (directory.Next > 0)
            {
                pending.Enqueue(directory.Next);
            }

            foreach (var sub in directory.SubIfds)
            {
                pending.Enqueue(sub);
            }

            var width = ToDimension(directory.Width);
            var height = ToDimension(directory.Height);
            if (width <= 0 || height <= 0 || !LooksLikeSensorData(directory))
            {
                continue;
            }

            var area = (long)width * height;
            if (area > bestArea)
            {
                bestArea = area;
                best = (width, height);
            }
        }

        return best;
    }

    private static bool LooksLikeSensorData(Directory directory)
    {
        var photometric = directory.Photometric is { } photo ? (int)photo.Scalar : -1;
        if (photometric == 32803)
        {
            return true;
        }

        var samples = directory.Samples is { } spp ? (int)spp.Scalar : 0;
        var bits = directory.Bits is { } depth ? (int)depth.Scalar : 0;
        return samples == 1 && bits >= 10;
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
            FileOptions.RandomAccess);

        if (!TryReadHeader(stream, out var header))
        {
            // CR3 is ISO-BMFF: its orientation lives in the CMT1 box, not an IFD.
            return RawCr3Reader.TryReadFile(path, out _, out var cr3Orientation)
                ? cr3Orientation
                : ImageOrientation.TopLeft;
        }

        if (!TryReadDirectory(stream, header, header.FirstDirectory, out var directory) ||
            directory.Orientation is not { } tag)
        {
            return ImageOrientation.TopLeft;
        }

        var value = (int)Math.Min(int.MaxValue, tag.Scalar);
        return value is >= 1 and <= 8 ? (ImageOrientation)value : ImageOrientation.TopLeft;
    }

    private static void CollectIfdPreviews(Stream stream, in Header header, List<RawPreview> previews)
    {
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
            AddRange((long)offset.Scalar, (long)length.Scalar, width, height, RawPreviewKind.JpegInterchange);
        }

        // Panasonic RW2 stores the preview as a private tag whose value is the byte offset
        // and whose count is the length, so it never reaches the tags 513/514 path.
        if (directory.PrivateJpeg is { } privateJpeg &&
            privateJpeg.Count > 0 &&
            privateJpeg.Scalar > 0 &&
            StartsWithJpeg(stream, (long)privateJpeg.Scalar) &&
            EndsWithJpeg(stream, (long)privateJpeg.Scalar, privateJpeg.Count))
        {
            AddRange(
                (long)privateJpeg.Scalar,
                privateJpeg.Count,
                width,
                height,
                RawPreviewKind.JpegInterchange);
        }

        if (directory.StripOffsets is null || directory.StripByteCounts is null)
        {
            return;
        }

        var offsets = ReadLongs(stream, header, directory.StripOffsets.Value, limit: 8);
        var counts = ReadLongs(stream, header, directory.StripByteCounts.Value, limit: 8);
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

        // Canon CR2 stores the full-size preview as a strip whose compression tag says
        // "old-style JPEG" (6) rather than 7, so the bytes decide instead of the tag. They
        // have to be a whole JPEG though: one CR2 sample stores its sensor data in a strip
        // that begins with a JPEG header and is followed by raw bytes, and accepting that
        // as a preview produced a 19 MB "JPEG" that crashed the decoder.
        if (StartsWithJpeg(stream, offsets[0]) && EndsWithJpeg(stream, offsets[0], total))
        {
            AddRange(offsets[0], total, width, height, RawPreviewKind.JpegStrip);
        }

        void AddRange(long start, long count, int width, int height, RawPreviewKind kind)
        {
            if (start <= 0 || count <= 0 || count > MaxPreviewBytes)
            {
                return;
            }

            previews.Add(new RawPreview(start, (int)count, width, height, kind));
        }
    }

    /// <summary>Fujifilm RAF keeps the preview at a fixed offset in its private header.</summary>
    private static void CollectRafPreview(Stream stream, List<RawPreview> previews)
    {
        Span<byte> header = stackalloc byte[16];
        stream.Seek(0, SeekOrigin.Begin);
        if (!TryReadExactly(stream, header) ||
            !header[..8].SequenceEqual("FUJIFILM"u8))
        {
            return;
        }

        Span<byte> field = stackalloc byte[8];
        stream.Seek(84, SeekOrigin.Begin);
        if (!TryReadExactly(stream, field))
        {
            return;
        }

        var offset = ReadU32(field, little: false);
        var length = ReadU32(field[4..], little: false);
        if (offset == 0 || length == 0 || length > MaxPreviewBytes)
        {
            return;
        }

        if (StartsWithJpeg(stream, offset))
        {
            previews.Add(new RawPreview(offset, (int)length, 0, 0, RawPreviewKind.JpegInterchange));
        }
    }

    /// <summary>Canon CR3 is ISO-BMFF: the preview sits in a <c>PRVW</c> or <c>THMB</c> box.</summary>
    private static void CollectCr3Previews(Stream stream, List<RawPreview> previews)
    {
        Span<byte> box = stackalloc byte[16];
        stream.Seek(0, SeekOrigin.Begin);
        if (!TryReadExactly(stream, box[..12]) || box[4] != (byte)'f' || box[5] != (byte)'t')
        {
            return;
        }

        WalkBoxes(stream, 0, stream.Length, depth: 0, previews);
    }

    private static void WalkBoxes(Stream stream, long start, long end, int depth, List<RawPreview> previews)
    {
        if (depth > 6 || start < 0 || end - start < 8)
        {
            return;
        }

        var position = start;
        Span<byte> header = stackalloc byte[16];

        while (position + 8 <= end)
        {
            stream.Seek(position, SeekOrigin.Begin);
            if (!TryReadExactly(stream, header[..8]))
            {
                return;
            }

            var size = (long)ReadU32(header, little: false);
            var type = System.Text.Encoding.ASCII.GetString(header[4..8]);
            var headerSize = 8L;

            if (size == 1)
            {
                if (!TryReadExactly(stream, header[8..16]))
                {
                    return;
                }

                size = (long)ReadU64(header[8..], little: false);
                headerSize = 16;
            }

            if (size == 0)
            {
                size = end - position;
            }

            if (size < headerSize)
            {
                return;
            }

            if (position + size > end)
            {
                // Canon's preview container ends a few bytes short of the child it holds;
                // a small overrun is padding, not a broken box, so clamp instead of stopping.
                if (position + size - end > 16)
                {
                    return;
                }

                size = end - position;
            }

            var payload = position + headerSize;
            var payloadEnd = position + size;

            if (type is "PRVW" or "THMB")
            {
                AddBoxPreview(stream, payload, payloadEnd, previews);
            }
            else if (type is "moov" or "uuid" or "trak" or "mdia" or "minf" or "stbl")
            {
                // A uuid box starts with a 16 byte identifier, and Canon puts the preview
                // container another 12 bytes in (a version, a count and the child size),
                // while an XMP uuid has no boxes at all. Try the two known child offsets and
                // descend into whichever forms a plausible box header.
                if (type != "uuid")
                {
                    WalkBoxes(stream, payload, payloadEnd, depth + 1, previews);
                }
                else
                {
                    foreach (var candidate in (long[])[payload + 16, payload + 20, payload + 24, payload + 28])
                    {
                        if (LooksLikeBox(stream, candidate, payloadEnd))
                        {
                            WalkBoxes(stream, candidate, payloadEnd, depth + 1, previews);
                            break;
                        }
                    }
                }
            }

            position = payloadEnd;
        }
    }

    private static bool LooksLikeBox(Stream stream, long start, long end)
    {
        if (start < 0 || end - start < 8)
        {
            return false;
        }

        Span<byte> header = stackalloc byte[8];
        stream.Seek(start, SeekOrigin.Begin);
        if (stream.Read(header) < 8)
        {
            return false;
        }

        var size = (long)ReadU32(header, little: false);
        if (size < 8 || start + size > end + 16)
        {
            return false;
        }

        for (var index = 4; index < 8; index++)
        {
            if (header[index] < 0x20 || header[index] > 0x7E)
            {
                return false;
            }
        }

        return true;
    }

    private static void AddBoxPreview(Stream stream, long start, long end, List<RawPreview> previews)
    {
        // The payload starts with a short header before the JPEG, and its end may carry
        // padding, so the JPEG is measured rather than assumed to run to the box edge.
        var length = (int)Math.Min(end - start, 16 * 1024 * 1024);
        if (length < 4)
        {
            return;
        }

        var buffer = new byte[length];
        stream.Seek(start, SeekOrigin.Begin);
        var read = stream.Read(buffer, 0, length);
        if (read < 4)
        {
            return;
        }

        var span = buffer.AsSpan(0, read);
        var soi = span.IndexOf(new byte[] { 0xFF, 0xD8, 0xFF });
        if (soi < 0)
        {
            return;
        }

        var measured = MeasureJpegLength(span[soi..]);
        if (measured <= 0)
        {
            return;
        }

        previews.Add(new RawPreview(
            start + soi,
            (int)measured,
            0,
            0,
            RawPreviewKind.JpegInterchange));
    }

    /// <summary>
    /// Last resort for containers that point at nothing (Olympus ORF and Panasonic RW2 in
    /// the samples here): keep JPEG blobs in the first few megabytes that parse as a real
    /// image at least 320 pixels on a side.
    /// </summary>
    private static void CollectScannedJpegs(
        Stream stream,
        List<RawPreview> previews,
        int windowBytes = ScanWindowBytes,
        int minimumEdge = MinimumScannedEdge)
    {
        var window = new byte[windowBytes];
        stream.Seek(0, SeekOrigin.Begin);
        var read = stream.Read(window, 0, window.Length);
        if (read < 4)
        {
            return;
        }

        var span = window.AsSpan(0, read);
        var position = 0;
        while (position + 3 < span.Length)
        {
            var soi = span[position..].IndexOf(new byte[] { 0xFF, 0xD8, 0xFF });
            if (soi < 0)
            {
                break;
            }

            var offset = position + soi;
            var measured = MeasureJpegLength(span[offset..]);
            if (measured <= 0)
            {
                position = offset + 3;
                continue;
            }

            position = offset + (int)measured;
            // Sensor data can start with a JPEG header and report an absurd frame; anything
            // larger than 200 megapixels is raw bytes, not a preview.
            if (TryReadJpegHeader(span.Slice(offset, (int)measured), out var width, out var height, out var displayable) &&
                displayable &&
                Math.Min(width, height) >= minimumEdge &&
                (long)width * height <= 200_000_000)
            {
                previews.Add(new RawPreview(
                    offset,
                    (int)measured,
                    width,
                    height,
                    RawPreviewKind.JpegInterchange));
            }
        }
    }

    /// <summary>
    /// Measures a JPEG the way a decoder would: walk the marker segments (which skips the
    /// EXIF thumbnail an APP1 block carries) until the scan starts, then look for the end
    /// marker in the entropy data. Searching for the end marker from the start instead cuts
    /// the preview short at an embedded thumbnail's end, which made CR3 and ORF previews
    /// decode as IncompleteInput.
    /// </summary>
    private static long MeasureJpegLength(ReadOnlySpan<byte> jpeg)
    {
        if (jpeg.Length < 4 || jpeg[0] != 0xFF || jpeg[1] != 0xD8)
        {
            return -1;
        }

        var index = 2;
        while (index + 4 <= jpeg.Length)
        {
            if (jpeg[index] != 0xFF)
            {
                index++;
                continue;
            }

            var marker = jpeg[index + 1];

            if (marker == 0xD9)
            {
                return index + 2;
            }

            if (marker == 0xDA)
            {
                // Entropy-coded data follows, where FF is byte-stuffed, so the next end
                // marker is the real end of the image.
                var scan = index + 2;
                while (scan + 1 < jpeg.Length)
                {
                    if (jpeg[scan] == 0xFF)
                    {
                        var next = jpeg[scan + 1];
                        if (next == 0xD9)
                        {
                            return scan + 2;
                        }

                        if (next == 0x00 || next == 0xFF || (next >= 0xD0 && next <= 0xD7))
                        {
                            scan += 2;
                            continue;
                        }

                        break;
                    }

                    scan++;
                }

                return -1;
            }

            if (marker is 0xD8 || (marker >= 0xD0 && marker <= 0xD7))
            {
                index += 2;
                continue;
            }

            var segment = (jpeg[index + 2] << 8) | jpeg[index + 3];
            if (segment < 2)
            {
                return -1;
            }

            index += 2 + segment;
        }

        return -1;
    }

    /// <summary>
    /// Validates each candidate against its JPEG header and fills in the size when the
    /// container omitted it. The marker matters: Canon CR2 and Nikon NEF store the sensor
    /// image as a <em>lossless</em> JPEG, which begins and ends like a JPEG and reports a
    /// plausible size, but is raw data. Only baseline, extended and progressive frames are
    /// displayable previews.
    /// </summary>
    private static List<RawPreview> ValidatePreviews(Stream stream, List<RawPreview> previews)
    {
        var kept = new List<RawPreview>(previews.Count);

        foreach (var preview in previews)
        {
            var probe = new byte[(int)Math.Min(512 * 1024, preview.Length)];
            stream.Seek(preview.Offset, SeekOrigin.Begin);
            var read = stream.Read(probe, 0, probe.Length);
            if (read <= 0)
            {
                continue;
            }

            var span = probe.AsSpan(0, read);
            if (!TryReadJpegHeader(span, out var width, out var height, out var displayable) ||
                !displayable)
            {
                continue;
            }

            kept.Add(preview.Width > 0 && preview.Height > 0
                ? preview
                : preview with { Width = width, Height = height });
        }

        return kept;
    }

    private static bool TryReadJpegHeader(
        ReadOnlySpan<byte> jpeg,
        out int width,
        out int height,
        out bool displayable)
    {
        width = 0;
        height = 0;
        displayable = false;

        if (jpeg.Length < 4 || jpeg[0] != 0xFF || jpeg[1] != 0xD8)
        {
            return false;
        }

        var index = 2;
        while (index + 4 <= jpeg.Length)
        {
            if (jpeg[index] != 0xFF)
            {
                index++;
                continue;
            }

            var marker = jpeg[index + 1];

            if (marker is >= 0xC0 and <= 0xCF &&
                marker is not (0xC4 or 0xC8 or 0xCC))
            {
                if (index + 9 > jpeg.Length)
                {
                    return false;
                }

                height = (jpeg[index + 5] << 8) | jpeg[index + 6];
                width = (jpeg[index + 7] << 8) | jpeg[index + 8];

                // Baseline (C0), extended sequential (C1) and progressive (C2) are the
                // frames a normal JPEG decoder handles; SOF3 and the arithmetic frames are
                // raw data containers in a camera file.
                displayable = marker is 0xC0 or 0xC1 or 0xC2;
                return width > 0 && height > 0;
            }

            if (marker is 0xD8 or 0xD9 || (marker >= 0xD0 && marker <= 0xD7))
            {
                index += 2;
                continue;
            }

            var segment = (jpeg[index + 2] << 8) | jpeg[index + 3];
            if (segment < 2)
            {
                return false;
            }

            index += 2 + segment;
        }

        return false;
    }

    private static void SortAndDedupe(List<RawPreview> previews)
    {
        var seen = new HashSet<(long, int)>();
        previews.RemoveAll(preview => !seen.Add((preview.Offset, preview.Length)));
        previews.Sort((left, right) => right.SizeHint.CompareTo(left.SizeHint));
    }

    /// <summary>
    /// True when the declared byte range finishes with an end marker, allowing for a little
    /// padding. A strip that only starts like a JPEG is not a preview.
    /// </summary>
    private static bool EndsWithJpeg(Stream stream, long offset, long length)
    {
        if (offset <= 0 || length < 4)
        {
            return false;
        }

        const int window = 64;
        var size = (int)Math.Min(window, length);
        Span<byte> tail = stackalloc byte[window];
        try
        {
            stream.Seek(offset + length - size, SeekOrigin.Begin);
            if (stream.Read(tail[..size]) != size)
            {
                return false;
            }
        }
        catch (IOException)
        {
            return false;
        }

        var span = tail[..size];
        if (size >= 2 && span[^2] == 0xFF && span[^1] == 0xD9)
        {
            return true;
        }

        for (var index = size - 2; index >= 0; index--)
        {
            if (span[index] == 0xFF && span[index + 1] == 0xD9)
            {
                return true;
            }
        }

        return false;
    }

    private static bool StartsWithJpeg(Stream stream, long offset)
    {
        if (offset <= 0)
        {
            return false;
        }

        Span<byte> probe = stackalloc byte[3];
        try
        {
            var position = stream.Position;
            stream.Seek(offset, SeekOrigin.Begin);
            var read = stream.Read(probe);
            stream.Seek(position, SeekOrigin.Begin);
            return read == 3 && probe[0] == 0xFF && probe[1] == 0xD8 && probe[2] == 0xFF;
        }
        catch (IOException)
        {
            return false;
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

        Span<byte> buffer = stackalloc byte[8];
        for (var index = 0; index < entry.Count && index < limit; index++)
        {
            stream.Seek(entry.DataOffset + ((long)index * size), SeekOrigin.Begin);
            switch (entry.Type)
            {
                case 3:
                    if (!TryReadExactly(stream, buffer[..2]))
                    {
                        return values;
                    }

                    values.Add(ReadU16(buffer, header.Little));
                    break;
                case 4:
                    if (!TryReadExactly(stream, buffer[..4]))
                    {
                        return values;
                    }

                    values.Add(ReadU32(buffer, header.Little));
                    break;
                case 13:
                case 16:
                    if (!TryReadExactly(stream, buffer[..8]))
                    {
                        return values;
                    }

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
        if (!TryReadExactly(stream, prefix[..8]))
        {
            return false;
        }

        var little = prefix[0] == (byte)'I' && prefix[1] == (byte)'I';
        if (!little && !(prefix[0] == (byte)'M' && prefix[1] == (byte)'M'))
        {
            return false;
        }

        var version = ReadU16(prefix[2..], little);

        // Olympus ORF and Panasonic RW2 keep the TIFF layout but use their own magic
        // number, so a viewer that only accepts 42 sees "not a TIFF container".
        if (version == OlympusMagic || version == PanasonicMagic)
        {
            header = new Header(false, little, ReadU32(prefix[4..], little));
            return header.FirstDirectory > 0;
        }

        if (version == 42)
        {
            header = new Header(false, little, ReadU32(prefix[4..], little));
            return true;
        }

        if (version != 43)
        {
            return false;
        }

        if (!TryReadExactly(stream, prefix[8..16]))
        {
            return false;
        }

        header = new Header(true, little, (long)Math.Min(long.MaxValue, ReadU64(prefix[8..], little)));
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
        if (!TryReadExactly(stream, scalar[..countSize]))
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
            if (!TryReadExactly(stream, entry[..entrySize]))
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

            // An inline SHORT is stored in the first two bytes of the value field in both
            // byte orders, so read those rather than the whole field.
            var scalarValue = type == 3 && !header.BigTiff && inline
                ? ReadU16(entry[8..], header.Little)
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
                case TagBitsPerSample:
                    directory.Bits = parsed;
                    break;
                case TagPhotometric:
                    directory.Photometric = parsed;
                    break;
                case TagSamplesPerPixel:
                    directory.Samples = parsed;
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
                case TagPrivateJpeg:
                    directory.PrivateJpeg = parsed;
                    break;
                case TagPanasonicIso:
                    directory.PanasonicIso = parsed;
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
            if (!TryReadExactly(stream, scalar))
            {
                return true;
            }

            directory.Next = (long)Math.Min(long.MaxValue, ReadU64(scalar, header.Little));
        }
        else
        {
            if (!TryReadExactly(stream, scalar[..4]))
            {
                return true;
            }

            directory.Next = ReadU32(scalar, header.Little);
        }

        return true;
    }

    private static bool TryReadExactly(Stream stream, Span<byte> buffer)
    {
        try
        {
            ReadExactly(stream, buffer);
            return true;
        }
        catch (EndOfStreamException)
        {
            return false;
        }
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
