using System.Diagnostics;
using System.Globalization;
using System.Text;
using static AirGlance.Core.Imaging.TiffCodec;

namespace AirGlance.Core.Imaging;

/// <summary>
/// Explains what a RAW container actually contains: every directory, its pixel size, how
/// its data is stored, the previews the scanner can see, the previews it would choose for
/// a full view and a thumbnail, and whether a decode succeeds. It exists so a user can
/// report "this camera's files do not open" with the evidence attached instead of a
/// screenshot.
/// </summary>
public static class RawDiagnostics
{
    private const int MaxDirectories = 32;

    private static readonly string[] FieldNames =
    [
        "width", "height", "bits", "compression", "photometric", "samples", "jpeg", "orientation"
    ];

    /// <summary>A human-readable report. Never throws: unreadable files produce a report too.</summary>
    public static string Report(string path) => TryReport(path, out var report) ? report : report;

    /// <summary>The same report, plus whether the preview actually decoded.</summary>
    public static bool TryReport(string path, out string report)
    {
        var decode = DescribeDecode(path, out var decoded);
        var text = new StringBuilder();
        text.AppendLine(DescribeFile(path));
        text.AppendLine(DescribeDirectories(path));
        text.AppendLine(DescribePreviews(path));
        text.AppendLine(DescribeFrame(path));
        text.AppendLine(DescribeExif(path));
        text.AppendLine(decode);
        report = text.ToString().TrimEnd();
        return decoded;
    }

    private static string DescribeFile(string path)
    {
        try
        {
            var file = new FileInfo(path);
            if (!file.Exists)
            {
                return $"file: {path} (missing)";
            }

            var bytes = file.Length.ToString("N0", CultureInfo.InvariantCulture);
            return $"file: {Path.GetFileName(path)} ({bytes} bytes)";
        }
        catch (Exception exception)
        {
            return $"file: {path} ({exception.GetType().Name})";
        }
    }

    private static string DescribeDirectories(string path)
    {
        var directories = ReadDirectories(path, out var container);
        if (directories.Count == 0)
        {
            return $"container: {container}\n  no TIFF directory could be read";
        }

        var text = new StringBuilder();
        text.AppendLine($"container: {container}, {directories.Count} directories");

        for (var index = 0; index < directories.Count; index++)
        {
            var directory = directories[index];
            var details = new StringBuilder();
            details.Append(CultureInfo.InvariantCulture, $"#{index} ");

            if (directory.Source.Length > 0)
            {
                details.Append(directory.Source).Append(' ');
            }

            details.Append(CultureInfo.InvariantCulture, $"offset={directory.Offset} ");

            for (var field = 0; field < FieldNames.Length; field++)
            {
                if (directory.Values[field] is { } value)
                {
                    details.Append(CultureInfo.InvariantCulture, $"{FieldNames[field]}={value} ");
                }
            }

            text.AppendLine("  " + details.ToString().TrimEnd());
        }

        return text.ToString().TrimEnd();
    }

    private static string DescribePreviews(string path)
    {
        IReadOnlyList<RawPreview> previews;
        try
        {
            previews = RawPreviewScanner.FindPreviews(path);
        }
        catch (Exception exception)
        {
            return $"previews: scanner failed ({exception.GetType().Name}: {exception.Message})";
        }

        if (previews.Count == 0)
        {
            // CR3 and RAF never reach an IFD preview, so say that instead of implying damage.
            var extension = Path.GetExtension(path).ToUpperInvariant();
            return extension is ".CR3" or ".RAF"
                ? $"previews: 0 (this container keeps its preview outside the TIFF structure)"
                : "previews: 0 (no JPEG preview the scanner can see)";
        }

        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"previews: {previews.Count}");
        foreach (var preview in previews)
        {
            text.Append(CultureInfo.InvariantCulture,
                $"\n  {preview.Width}x{preview.Height} {preview.Kind} offset={preview.Offset} length={preview.Length}");
        }

        var full = RawPreviewScanner.Select(previews, 0, 0);
        var thumbnail = RawPreviewScanner.Select(previews, 160, 160);
        text.Append(CultureInfo.InvariantCulture,
            $"\nselect: full={Describe(full)} thumbnail={Describe(thumbnail)}");
        return text.ToString();

        static string Describe(RawPreview? preview) =>
            preview is { } value ? $"{value.Width}x{value.Height} {value.Kind}" : "none";
    }

    /// <summary>One line per file, for a folder: the preview, the frame and the decode.</summary>
    public static string Summary(string path)
    {
        try
        {
            var previews = RawPreviewScanner.FindPreviews(path);
            var preview = previews.Count > 0 ? previews[0] : (RawPreview?)null;
            var (frameWidth, frameHeight) = RawPreviewScanner.FindRawFrame(path);
            var stopwatch = Stopwatch.StartNew();
            var decoded = ImageDecoder.DecodeFull(path);
            stopwatch.Stop();
            var previewText = preview is { } value ? $"{value.Width}x{value.Height}" : "none";
            var frameText = frameWidth > 0 ? $"{frameWidth}x{frameHeight}" : "-";
            return string.Create(
                CultureInfo.InvariantCulture,
                $"{Path.GetFileName(path),-32} preview={previewText,-11} frame={frameText,-11} decoded {decoded.SourceWidth}x{decoded.SourceHeight} in {stopwatch.Elapsed.TotalMilliseconds:0.0} ms");
        }
        catch (ImageLoadException exception)
        {
            return $"{Path.GetFileName(path),-32} failed: {exception.Failure}";
        }
        catch (Exception exception)
        {
            return $"{Path.GetFileName(path),-32} failed: {exception.GetType().Name}";
        }
    }

    private static string DescribeFrame(string path)
    {
        try
        {
            var (width, height) = RawPreviewScanner.FindRawFrame(path);
            if (width <= 0 || height <= 0)
            {
                return "frame: not stated by the container";
            }

            var previews = RawPreviewScanner.FindPreviews(path);
            var preview = previews.Count > 0 ? previews[0] : (RawPreview?)null;
            var comparison = preview is { } value
                ? $" (preview {value.Width}x{value.Height})"
                : string.Empty;
            return string.Create(CultureInfo.InvariantCulture, $"frame: {width} x {height}{comparison}");
        }
        catch (Exception exception)
        {
            return $"frame: failed ({exception.GetType().Name})";
        }
    }

    private static string DescribeExif(string path)
    {
        try
        {
            var exif = RawExifReader.Read(path);
            if (exif.IsEmpty)
            {
                return "exif: none (CR3 keeps it in ISO-BMFF boxes; nothing else found)";
            }

            var parts = new List<string>();
            if (exif.Camera is { } camera)
            {
                parts.Add(camera);
            }

            if (exif.LensModel is { } lens)
            {
                parts.Add(lens);
            }

            if (exif.ExposureSeconds is { } seconds)
            {
                parts.Add(seconds >= 1
                    ? seconds.ToString("0.#", CultureInfo.InvariantCulture) + " s"
                    : "1/" + Math.Round(1 / seconds).ToString("0", CultureInfo.InvariantCulture) + " s");
            }

            if (exif.FNumber is { } fNumber)
            {
                parts.Add("f/" + fNumber.ToString("0.#", CultureInfo.InvariantCulture));
            }

            if (exif.Iso is { } iso)
            {
                parts.Add("ISO " + iso.ToString(CultureInfo.InvariantCulture));
            }

            if (exif.FocalLengthMillimeters is { } focal)
            {
                parts.Add(focal.ToString("0.#", CultureInfo.InvariantCulture) + " mm");
            }

            if (exif.TakenAtRaw is { } taken)
            {
                parts.Add(taken);
            }

            return parts.Count == 0 ? "exif: present but unreadable" : "exif: " + string.Join(" | ", parts);
        }
        catch (Exception exception)
        {
            return $"exif: failed ({exception.GetType().Name})";
        }
    }

    private static string DescribeDecode(string path, out bool decoded)
    {
        decoded = false;
        try
        {
            var stopwatch = Stopwatch.StartNew();
            var bitmap = ImageDecoder.DecodeFull(path);
            stopwatch.Stop();
            decoded = true;
            var peakMegabytes = UsePeakWorkingSet();
            return string.Create(
                CultureInfo.InvariantCulture,
                $"decode: ok {bitmap.SourceWidth}x{bitmap.SourceHeight} in {stopwatch.Elapsed.TotalMilliseconds:0.0} ms (decoded {bitmap.Width}x{bitmap.Height}, peak_ws {peakMegabytes:0.0} MB)");
        }
        catch (ImageLoadException exception)
        {
            return $"decode: failed ({exception.Failure}) {exception.Message}";
        }
        catch (Exception exception)
        {
            var location = exception.StackTrace?.Split('\n').FirstOrDefault()?.Trim();
            return $"decode: crashed ({exception.GetType().Name}: {exception.Message}) {location}";
        }
    }


    private static string SniffContainer(Stream stream)
    {
        Span<byte> prefix = stackalloc byte[16];
        stream.Seek(0, SeekOrigin.Begin);
        if (!TryReadExactly(stream, prefix))
        {
            return "unreadable";
        }

        if (prefix[..8].SequenceEqual("FUJIFILM"u8))
        {
            return "Fujifilm RAF header";
        }

        if (prefix[4] == (byte)'f' && prefix[5] == (byte)'t' && prefix[6] == (byte)'y' && prefix[7] == (byte)'p')
        {
            return "ISO-BMFF boxes (CR3)";
        }

        return "not a TIFF container";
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

    private static double UsePeakWorkingSet()
    {
        try
        {
            using var process = System.Diagnostics.Process.GetCurrentProcess();
            return process.PeakWorkingSet64 / (1024.0 * 1024.0);
        }
        catch
        {
            return 0;
        }
    }

    private readonly record struct Directory(long Offset, string Source, ulong?[] Values);

    private readonly record struct Header(bool BigTiff, bool Little, long FirstDirectory);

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
        if (version is 0x4F52 or 0x0055)
        {
            // Olympus ORF and Panasonic RW2 use the TIFF layout with their own magic.
            header = new Header(false, little, ReadU32(prefix[4..], little));
            return header.FirstDirectory > 0;
        }

        if (version == 42)
        {
            header = new Header(false, little, ReadU32(prefix[4..], little));
            return true;
        }

        if (version != 43 || !TryReadExactly(stream, prefix[8..16]))
        {
            return false;
        }

        header = new Header(true, little, (long)Math.Min(long.MaxValue, ReadU64(prefix[8..], little)));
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

    /// <summary>
    /// A deliberately simple walk for diagnostics only: it reads tag values and nothing
    /// else, so a file that breaks the stricter scanner can still be described here.
    /// </summary>
    private static List<Directory> ReadDirectories(string path, out string container)
    {
        container = "not a TIFF container";
        var directories = new List<Directory>();

        try
        {
            using var stream = new FileStream(
                path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 64 * 1024, FileOptions.SequentialScan);

            if (!TryReadHeader(stream, out var header))
            {
                container = SniffContainer(stream);
                return directories;
            }

            container = (header.Little ? "little-endian" : "big-endian") +
                        (header.BigTiff ? " BigTIFF" : " classic TIFF");

            var pending = new Queue<long>();
            var sources = new Dictionary<long, string>();
            var visited = new HashSet<long>();
            pending.Enqueue(header.FirstDirectory);
            sources[header.FirstDirectory] = string.Empty;

            while (pending.Count > 0 && visited.Count < MaxDirectories)
            {
                var offset = pending.Dequeue();
                if (offset <= 0 || !visited.Add(offset))
                {
                    continue;
                }

                var values = ReadValues(stream, header, offset, out var next, out var subIfds);
                if (values is null)
                {
                    continue;
                }

                directories.Add(new Directory(offset, sources[offset], values));
                if (next > 0)
                {
                    pending.Enqueue(next);
                    sources.TryAdd(next, $"after#{directories.Count - 1}");
                }

                var index = directories.Count - 1;
                foreach (var sub in subIfds)
                {
                    if (sub > 0 && sources.TryAdd(sub, $"sub#{index}"))
                    {
                        pending.Enqueue(sub);
                    }
                }
            }
        }
        catch (Exception exception)
        {
            container += $" (read failed: {exception.GetType().Name})";
        }

        return directories;

        static ulong?[] ReadValues(Stream stream, in Header header, long offset, out long next, out List<long> subIfds)
        {
            next = 0;
            subIfds = [];
            var values = new ulong?[FieldNames.Length];
            var entrySize = header.BigTiff ? 20 : 12;
            var countSize = header.BigTiff ? 8 : 2;
            var valueSize = header.BigTiff ? 8 : 4;

            stream.Seek(offset, SeekOrigin.Begin);
            Span<byte> scalar = stackalloc byte[8];
            if (offset <= 0 || !TryReadExactly(stream, scalar[..countSize]))
            {
                return null!;
            }

            var count = header.BigTiff ? ReadU64(scalar, header.Little) : ReadU16(scalar, header.Little);
            if (count == 0 || count > 4096)
            {
                return null!;
            }

            Span<byte> entry = stackalloc byte[20];
            for (ulong index = 0; index < count; index++)
            {
                if (!TryReadExactly(stream, entry[..entrySize]))
                {
                    return null!;
                }

                var tag = ReadU16(entry, header.Little);
                var type = ReadU16(entry[2..], header.Little);
                var itemCount = header.BigTiff ? ReadU64(entry[4..], header.Little) : ReadU32(entry[4..], header.Little);
                var inline = (long)itemCount * TypeSize(type) <= valueSize;
                var first = header.BigTiff ? ReadU64(entry[12..], header.Little) : ReadU32(entry[8..], header.Little);
                if (type == 3 && header.Little && !header.BigTiff && inline)
                {
                    first = ReadU16(entry[8..], header.Little);
                }

                var field = tag switch
                {
                    256 => 0,
                    257 => 1,
                    258 => 2,
                    259 => 3,
                    262 => 4,
                    277 => 5,
                    274 => 7,
                    513 => 6,
                    _ => -1
                };

                if (field >= 0)
                {
                    values[field] ??= first;
                }
                else if (tag == 330)
                {
                    for (ulong item = 0; item < itemCount && item < 4; item++)
                    {
                        if (itemCount == 1)
                        {
                            subIfds.Add((long)first);
                            break;
                        }

                        var at = (long)(header.BigTiff ? ReadU64(entry[12..], header.Little) : ReadU32(entry[8..], header.Little));
                        stream.Seek(at + ((long)item * 4L), SeekOrigin.Begin);
                        ReadExactly(stream, scalar[..4]);
                        subIfds.Add(ReadU32(scalar, header.Little));
                    }

                    stream.Seek(offset + countSize + ((long)index * entrySize) + entrySize, SeekOrigin.Begin);
                }
            }

            var nextAt = offset + countSize + ((long)count * entrySize);
            stream.Seek(nextAt, SeekOrigin.Begin);
            var nextSize = header.BigTiff ? 8 : 4;
            if (!TryReadExactly(stream, scalar[..nextSize]))
            {
                return values;
            }

            next = header.BigTiff ? (long)ReadU64(scalar, header.Little) : ReadU32(scalar, header.Little);
            return values;
        }
    }
}
