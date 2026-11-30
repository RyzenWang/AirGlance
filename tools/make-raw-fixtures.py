"""Builds the synthetic RAW fixtures the preview tests run against.

They are real TIFF containers with a CFA-shaped IFD0 and one or more embedded JPEG
previews, which is the structure DNG, CR2, NEF and ARW share. They are deliberately tiny:
they prove the plumbing (IFD walk, byte range, orientation, preview selection), not any
particular camera's quirks.

Run from the repository root with the bundled Python: python tools/make-raw-fixtures.py
"""

from __future__ import annotations

import io
import struct
from pathlib import Path

import numpy as np
from PIL import Image

ROOT = Path(__file__).resolve().parent.parent
ASSETS = ROOT / "tests" / "Assets"

SHORT = 3
LONG = 4

TAG_NEW_SUBFILE_TYPE = 254
TAG_IMAGE_WIDTH = 256
TAG_IMAGE_LENGTH = 257
TAG_BITS_PER_SAMPLE = 258
TAG_COMPRESSION = 259
TAG_PHOTOMETRIC = 262
TAG_STRIP_OFFSETS = 273
TAG_SAMPLES_PER_PIXEL = 277
TAG_ROWS_PER_STRIP = 278
TAG_STRIP_BYTE_COUNTS = 279
TAG_JPEG_OFFSET = 513
TAG_JPEG_LENGTH = 514
TAG_ORIENTATION = 274
TAG_SUB_IFDS = 330

PHOTOMETRIC_CFA = 32803
PHOTOMETRIC_YCBCR = 6
COMPRESSION_JPEG = 7
COMPRESSION_NONE = 1


class BlobOffset:
    """An entry whose value is the offset of a named blob."""

    def __init__(self, name: str):
        self.name = name


class BlobLength:
    """An entry whose value is the byte length of a named blob."""

    def __init__(self, name: str):
        self.name = name


class TextValue:
    # An ASCII value: the blob is written NUL terminated and the count is its length.
    def __init__(self, name: str):
        self.name = name


class BytesValue:
    # UNDEFINED bytes, used for Panasonic's private JPEG tag.
    def __init__(self, name: str):
        self.name = name


class RationalValue:
    # An unsigned rational, the type EXIF uses for exposure time and f-number.
    def __init__(self, name: str):
        self.name = name


class DirectoryOffset:
    """An entry whose value is the offset of another directory (SubIFDs)."""

    def __init__(self, index: int):
        self.index = index


class Entry:
    def __init__(self, tag: int, field_type: int, value):
        self.tag = tag
        self.field_type = field_type
        self.value = value

    @property
    def type_size(self) -> int:
        return 2 if self.field_type == SHORT else 4

    def count(self, blobs: dict[str, bytes]) -> int:
        if isinstance(self.value, (TextValue, BytesValue)):
            return len(blobs[self.value.name])
        return 1

    @property
    def data_size(self) -> int:
        return self.count * self.type_size

    @property
    def inline(self) -> bool:
        return self.data_size <= 4


def jpeg(width: int, height: int, seed: int, exif: bool = False) -> bytes:
    """A small but real baseline JPEG, so the decode path runs end to end."""
    x = np.linspace(0, 255, width, dtype=np.uint8)
    y = np.linspace(0, 255, height, dtype=np.uint8)
    red = np.tile(x, (height, 1))
    green = np.tile(y[:, None], (1, width))
    blue = ((red.astype(np.int32) + green.astype(np.int32) + seed) % 256).astype(np.uint8)
    pixels = np.dstack([red, green, blue])
    image = Image.fromarray(pixels, mode="RGB")
    buffer = io.BytesIO()
    if exif:
        # A preview JPEG that describes its own camera, which is how Fujifilm RAF files
        # expose their metadata.
        tags = Image.Exif()
        tags[0x010F] = "AirGlance"
        tags[0x0110] = "Synthetic RAF CAM"
        tags[0x9003] = "2026:11:30 10:00:00"
        tags[0xA434] = "Test 32-64mm"
        tags[0x8827] = 400
        image.save(buffer, format="JPEG", quality=85, optimize=False, exif=tags.tobytes())
    else:
        image.save(buffer, format="JPEG", quality=85, optimize=False)
    return buffer.getvalue()


def cfa_directory(
    width: int,
    height: int,
    orientation: int,
    sub_ifd: int | None = None,
    exif_ifd: int | None = None,
) -> list[Entry]:
    directory = [
        Entry(TAG_NEW_SUBFILE_TYPE, LONG, 0),
        Entry(TAG_IMAGE_WIDTH, LONG, width),
        Entry(TAG_IMAGE_LENGTH, LONG, height),
        Entry(TAG_BITS_PER_SAMPLE, SHORT, 16),
        Entry(TAG_COMPRESSION, SHORT, COMPRESSION_NONE),
        Entry(TAG_PHOTOMETRIC, SHORT, PHOTOMETRIC_CFA),
        Entry(TAG_STRIP_OFFSETS, LONG, BlobOffset("cfa")),
        Entry(TAG_SAMPLES_PER_PIXEL, SHORT, 1),
        Entry(TAG_ROWS_PER_STRIP, LONG, height),
        Entry(TAG_STRIP_BYTE_COUNTS, LONG, width * height * 2),
        Entry(TAG_ORIENTATION, SHORT, orientation),
    ]
    if sub_ifd is not None:
        directory.append(Entry(TAG_SUB_IFDS, LONG, DirectoryOffset(sub_ifd)))
    if exif_ifd is not None:
        directory.append(Entry(TAG_MAKE, ASCII, TextValue("make")))
        directory.append(Entry(TAG_MODEL, ASCII, TextValue("model")))
        directory.append(Entry(TAG_DATE_TIME, ASCII, TextValue("taken")))
        directory.append(Entry(TAG_EXIF_IFD, LONG, DirectoryOffset(exif_ifd)))
    return sorted(directory, key=lambda entry: entry.tag)


def interchange_directory(width: int, height: int, blob: str) -> list[Entry]:
    return sorted(
        [
            Entry(TAG_NEW_SUBFILE_TYPE, LONG, 0),
            Entry(TAG_IMAGE_WIDTH, LONG, width),
            Entry(TAG_IMAGE_LENGTH, LONG, height),
            Entry(TAG_COMPRESSION, SHORT, COMPRESSION_JPEG),
            Entry(TAG_PHOTOMETRIC, SHORT, PHOTOMETRIC_YCBCR),
            Entry(TAG_JPEG_OFFSET, LONG, BlobOffset(blob)),
            Entry(TAG_JPEG_LENGTH, LONG, BlobLength(blob)),
        ],
        key=lambda entry: entry.tag,
    )


def strip_directory(width: int, height: int, blob: str) -> list[Entry]:
    return sorted(
        [
            Entry(TAG_NEW_SUBFILE_TYPE, LONG, 0),
            Entry(TAG_IMAGE_WIDTH, LONG, width),
            Entry(TAG_IMAGE_LENGTH, LONG, height),
            Entry(TAG_COMPRESSION, SHORT, COMPRESSION_JPEG),
            Entry(TAG_PHOTOMETRIC, SHORT, PHOTOMETRIC_YCBCR),
            Entry(TAG_STRIP_OFFSETS, LONG, BlobOffset(blob)),
            Entry(TAG_ROWS_PER_STRIP, LONG, height),
            Entry(TAG_STRIP_BYTE_COUNTS, LONG, BlobLength(blob)),
        ],
        key=lambda entry: entry.tag,
    )


TAG_PRIVATE_JPEG = 0x002E
TAG_PANASONIC_ISO = 0x0017
TAG_EXIF_IFD = 0x8769
TAG_MAKE = 0x010F
TAG_MODEL = 0x0110
TAG_DATE_TIME = 0x0132
TAG_DATE_TIME_ORIGINAL = 0x9003
TAG_EXPOSURE_TIME = 0x829A
TAG_FNUMBER = 0x829D
TAG_ISO = 0x8827
TAG_FOCAL_LENGTH = 0x920A
TAG_LENS_MODEL = 0xA434

RATIONAL = 5
ASCII = 2


def ascii_value(text: str) -> TextValue:
    # Text is stored once as a blob; the caller registers the bytes under that name.
    return TextValue(text)


def exif_directory(prefix: str) -> list[Entry]:
    return sorted(
        [
            Entry(TAG_EXPOSURE_TIME, RATIONAL, RationalValue(prefix + "-exposure")),
            Entry(TAG_FNUMBER, RATIONAL, RationalValue(prefix + "-fnumber")),
            Entry(TAG_ISO, SHORT, 200),
            Entry(TAG_DATE_TIME_ORIGINAL, ASCII, TextValue(prefix + "-taken")),
            Entry(TAG_LENS_MODEL, ASCII, TextValue(prefix + "-lens")),
            Entry(TAG_FOCAL_LENGTH, RATIONAL, RationalValue(prefix + "-focal")),
        ],
        key=lambda entry: entry.tag,
    )


def render_tiff(
    directories: list[list[Entry]],
    blobs: dict[str, bytes],
    next_index: list[int | None] | None = None,
    magic: int = 42,
) -> bytes:
    """next_index overrides the IFD0 -> IFD1 -> ... chain, so a SubIFD can be reachable
    only through tag 330, which is how real RAW containers lay it out."""
    endian = "<"
    header_size = 8

    offsets: list[int] = []
    cursor = header_size
    for directory in directories:
        offsets.append(cursor)
        cursor += 2 + len(directory) * 12 + 4
    data_start = (cursor + 3) & ~3

    blob_offset: dict[str, int] = {}
    position = data_start
    for name, payload in blobs.items():
        blob_offset[name] = position
        position += (len(payload) + 3) & ~3

    def value_bytes(entry: Entry) -> bytes:
        if isinstance(entry.value, (TextValue, BytesValue, RationalValue)):
            return struct.pack(endian + "I", blob_offset[entry.value.name])
        if isinstance(entry.value, BlobOffset):
            return struct.pack(endian + "I", blob_offset[entry.value.name])
        if isinstance(entry.value, BlobLength):
            return struct.pack(endian + "I", len(blobs[entry.value.name]))
        if isinstance(entry.value, DirectoryOffset):
            return struct.pack(endian + "I", offsets[entry.value.index])
        if entry.field_type == SHORT:
            return struct.pack(endian + "H", entry.value) + b"\x00\x00"
        return struct.pack(endian + "I", entry.value)

    out = bytearray()
    out += b"II" + struct.pack(endian + "H", magic) + struct.pack(endian + "I", offsets[0])

    for index, directory in enumerate(directories):
        assert len(out) == offsets[index], (len(out), offsets[index])
        out += struct.pack(endian + "H", len(directory))
        for entry in directory:
            out += struct.pack(endian + "HH", entry.tag, entry.field_type)
            out += struct.pack(endian + "I", entry.count(blobs))
            out += value_bytes(entry)
        if next_index is None:
            next_offset = offsets[index + 1] if index + 1 < len(offsets) else 0
        else:
            link = next_index[index]
            next_offset = offsets[link] if link is not None else 0
        out += struct.pack(endian + "I", next_offset)

    out += b"\x00" * (data_start - len(out))
    for name, payload in blobs.items():
        assert len(out) == blob_offset[name], (name, len(out), blob_offset[name])
        out += payload
        out += b"\x00" * (((len(payload) + 3) & ~3) - len(payload))

    return bytes(out)


def build(path: Path, directories: list[list[Entry]], blobs: dict[str, bytes],
          next_index: list[int | None] | None = None, magic: int = 42) -> None:
    data = render_tiff(directories, blobs, next_index, magic)
    path.write_bytes(data)
    print(f"wrote {path.relative_to(ROOT)} ({len(data):,} bytes)")


def box(box_type: bytes, payload: bytes) -> bytes:
    return struct.pack(">I", len(payload) + 8) + box_type + payload


def make_cr3(preview: bytes, width: int, height: int) -> bytes:
    # CMT1 is IFD0 (make, model, orientation, capture time); CMT2 is the Exif IFD. Canon
    # stores both as complete little-endian TIFF blobs inside ISO-BMFF boxes.
    cmt1 = render_tiff(
        [
            sorted(
                [
                    Entry(TAG_MAKE, ASCII, TextValue("cr3-make")),
                    Entry(TAG_MODEL, ASCII, TextValue("cr3-model")),
                    Entry(TAG_DATE_TIME, ASCII, TextValue("cr3-taken")),
                    Entry(TAG_ORIENTATION, SHORT, 6),
                ],
                key=lambda entry: entry.tag,
            )
        ],
        {
            "cr3-make": b"Canon\x00",
            "cr3-model": b"Canon EOS Synthetic\x00",
            "cr3-taken": b"2026:11:30 10:00:00\x00",
        },
        next_index=[None],
    )
    cmt2 = render_tiff(
        [exif_directory("cr3")],
        {
            "cr3-exposure": struct.pack("<II", 1, 125),
            "cr3-fnumber": struct.pack("<II", 40, 10),
            "cr3-focal": struct.pack("<II", 85, 1),
            "cr3-lens": b"Test 85mm F1.4\x00",
            "cr3-taken": b"2026:11:30 10:00:00\x00",
        },
        next_index=[None],
    )

    guid = bytes(range(16))
    metadata = box(b"uuid", guid + box(b"CMT1", cmt1) + box(b"CMT2", cmt2))
    # PRVW payload: four bytes the format ignores, then the JPEG.
    preview_box = box(b"PRVW", b"\x00\x00\x00\x00" + preview)
    ftyp = box(b"ftyp", b"crx \x00\x00\x00\x01crx isom")
    return ftyp + box(b"moov", metadata + box(b"uuid", guid + preview_box))


def main() -> None:
    ASSETS.mkdir(parents=True, exist_ok=True)

    cfa = bytes(32 * 24 * 2)

    # 1. CFA image plus two IFD-level previews (the CR2/NEF/ARW/DNG shape), sideways.
    build(
        ASSETS / "preview-two-of-them.dng",
        [
            cfa_directory(32, 24, orientation=6, exif_ifd=3),
            interchange_directory(640, 427, "large"),
            interchange_directory(160, 160, "small"),
            exif_directory("dng"),
        ],
        {
            "cfa": cfa,
            "large": jpeg(640, 427, seed=7),
            "small": jpeg(160, 160, seed=3),
            "make": b"AirGlance\x00",
            "model": b"Synthetic RAW CAM\x00",
            "taken": b"2026:11:30 10:00:00\x00",
            "dng-exposure": struct.pack("<II", 1, 250),
            "dng-fnumber": struct.pack("<II", 28, 10),
            "dng-focal": struct.pack("<II", 50, 1),
            "dng-lens": b"Test 50mm F1.8\x00",
            "dng-taken": b"2026:11:30 10:00:00\x00",
        },
        next_index=[1, 2, None, None],
    )

    # 2. The preview lives in a SubIFD and is stored as a JPEG strip, upright.
    build(
        ASSETS / "preview-in-subifd.nef",
        [
            cfa_directory(32, 24, orientation=1, sub_ifd=1),
            strip_directory(320, 213, "preview"),
        ],
        {
            "cfa": cfa,
            "preview": jpeg(320, 213, seed=11, exif=True),
        },
        # The preview is reachable only through the SubIFD tag, as in a real NEF.
        next_index=[None, None],
    )

    # 3. A CR3: ISO-BMFF boxes instead of a TIFF header, with the metadata in CMT1/CMT2
    # and the preview in a PRVW box.
    cr3 = make_cr3(jpeg(200, 150, seed=17), 200, 150)
    (ASSETS / "preview-in-box.cr3").write_bytes(cr3)
    print(f"wrote {(ASSETS / 'preview-in-box.cr3').relative_to(ROOT)} ({len(cr3):,} bytes)")

    # 4. A Panasonic RW2: magic 0x0055, the preview in a private IFD0 tag (0x002e) and the
    # ISO in another (0x0017), which is how the real GF1 sample stores them.
    rw2_preview = jpeg(240, 180, seed=23)
    build(
        ASSETS / "preview-private-tag.rw2",
        [
            sorted(
                [
                    Entry(TAG_PANASONIC_ISO, SHORT, 100),
                    Entry(TAG_PRIVATE_JPEG, 7, BytesValue("rw2-preview")),
                    Entry(TAG_MAKE, ASCII, TextValue("rw2-make")),
                    Entry(TAG_MODEL, ASCII, TextValue("rw2-model")),
                ],
                key=lambda entry: entry.tag,
            )
        ],
        {
            "rw2-preview": rw2_preview,
            "rw2-make": b"Panasonic\x00",
            "rw2-model": b"DMC-Synthetic\x00",
        },
        next_index=[None],
        magic=0x0055,
    )

    # 5. A RAW with no preview at all: the viewer must say so instead of reporting damage.
    build(
        ASSETS / "preview-missing.orf",
        [cfa_directory(32, 24, orientation=6)],
        {"cfa": cfa},
    )


if __name__ == "__main__":
    main()
