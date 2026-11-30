using System.Buffers.Binary;
using System.Text;

namespace AirGlance.Core.Imaging;

/// <summary>
/// Canon CR3 metadata. A CR3 is ISO-BMFF rather than TIFF, but Canon stores the EXIF inside
/// <c>CMT1</c> and <c>CMT2</c> boxes whose payloads are complete little-endian TIFF blobs:
/// CMT1 is IFD0 (make, model, orientation, capture time) and CMT2 is the Exif IFD (exposure,
/// aperture, ISO, lens). Reading them is what gives CR3 files an orientation and an EXIF
/// block; the preview's own JPEG carries neither on the samples here.
/// </summary>
internal static class RawCr3Reader
{
    private const int MaxBoxDepth = 6;

    /// <summary>A CMT payload is a few kilobytes; refuse anything that claims more.</summary>
    private const int MaxPayloadBytes = 512 * 1024;

    private static readonly byte[] FtypTag = "ftyp"u8.ToArray();

    public static bool IsCr3(Stream stream)
    {
        try
        {
            Span<byte> header = stackalloc byte[8];
            stream.Seek(0, SeekOrigin.Begin);
            if (stream.Read(header) < 8)
            {
                return false;
            }

            return header[4..8].SequenceEqual(FtypTag);
        }
        catch (IOException)
        {
            return false;
        }
    }

    public static bool TryReadFile(string path, out ExifDetails details, out ImageOrientation orientation)
    {
        details = ExifDetails.Empty;
        orientation = ImageOrientation.TopLeft;

        try
        {
            using var stream = new FileStream(
                path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 64 * 1024, FileOptions.RandomAccess);

            if (!IsCr3(stream))
            {
                return false;
            }

            var payloads = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            WalkBoxes(stream, 0, stream.Length, 0, payloads);

            var ifd0 = payloads.TryGetValue("CMT1", out var cmt1) ? ExifReader.Read(cmt1) : ExifDetails.Empty;
            var exif = payloads.TryGetValue("CMT2", out var cmt2) ? ExifReader.Read(cmt2) : ExifDetails.Empty;
            if (ifd0.IsEmpty && exif.IsEmpty)
            {
                return false;
            }

            if (ifd0.Orientation is >= 1 and <= 8)
            {
                orientation = (ImageOrientation)ifd0.Orientation.Value;
            }

            details = new ExifDetails
            {
                CameraMake = ifd0.CameraMake,
                CameraModel = ifd0.CameraModel,
                LensModel = exif.LensModel ?? ifd0.LensModel,
                ExposureSeconds = exif.ExposureSeconds ?? ifd0.ExposureSeconds,
                FNumber = exif.FNumber ?? ifd0.FNumber,
                Iso = exif.Iso ?? ifd0.Iso,
                FocalLengthMillimeters = exif.FocalLengthMillimeters ?? ifd0.FocalLengthMillimeters,
                ExposureBias = exif.ExposureBias ?? ifd0.ExposureBias,
                TakenAtRaw = exif.TakenAtRaw ?? ifd0.TakenAtRaw,
                TakenAt = exif.TakenAt ?? ifd0.TakenAt,
                Orientation = ifd0.Orientation ?? exif.Orientation
            };

            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or EndOfStreamException)
        {
            details = ExifDetails.Empty;
            orientation = ImageOrientation.TopLeft;
            return false;
        }
    }

    private static void WalkBoxes(
        Stream stream,
        long start,
        long end,
        int depth,
        Dictionary<string, byte[]> payloads)
    {
        if (depth > MaxBoxDepth || start < 0 || end - start < 8)
        {
            return;
        }

        var position = start;
        Span<byte> header = stackalloc byte[16];

        while (position + 8 <= end)
        {
            stream.Seek(position, SeekOrigin.Begin);
            if (stream.Read(header[..8]) < 8)
            {
                return;
            }

            var size = (long)BinaryPrimitives.ReadUInt32BigEndian(header);
            var type = Encoding.ASCII.GetString(header[4..8]);
            var headerSize = 8L;

            if (size == 1)
            {
                if (stream.Read(header[8..16]) < 8)
                {
                    return;
                }

                size = (long)BinaryPrimitives.ReadUInt64BigEndian(header[8..16]);
                headerSize = 16;
            }

            if (size == 0)
            {
                size = end - position;
            }

            if (size < headerSize || position + size > end)
            {
                return;
            }

            var payloadStart = position + headerSize;
            var payloadEnd = position + size;

            if (type is "CMT1" or "CMT2" && payloads.Count < 2)
            {
                var length = (int)Math.Min(payloadEnd - payloadStart, MaxPayloadBytes);
                if (length > 8)
                {
                    var payload = new byte[length];
                    stream.Seek(payloadStart, SeekOrigin.Begin);
                    var read = stream.Read(payload, 0, length);
                    if (read == length)
                    {
                        payloads[type] = payload;
                    }
                }
            }
            else if (type is "moov" or "uuid" or "trak" or "mdia" or "minf" or "stbl" or "meta")
            {
                // A uuid box starts with a 16 byte identifier before its children.
                var childStart = type == "uuid" ? payloadStart + 16 : payloadStart;
                WalkBoxes(stream, childStart, payloadEnd, depth + 1, payloads);
            }

            position = payloadEnd;
        }
    }
}
