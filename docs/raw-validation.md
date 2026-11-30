# Camera RAW validation

**English** · [简体中文](raw-validation.zh-CN.md)

AirGlance shows a RAW file through the JPEG preview the camera stored in it. The fixtures in
`tests/Assets` are synthetic TIFF containers that prove the plumbing (IFD walk, byte range,
orientation, preview choice); they cannot prove a camera vendor's layout. This page records
the real files the feature was checked against, one per brand.

The files are not part of the repository. They were read from a local folder, and every row
was produced by `AirGlance.exe --bench=raw <file>`, which prints the container structure, the
previews found, the preview chosen for a full view and a thumbnail, and the decode result.

## Results

| File | Preview found | Preview size | Decoded | Fit-window decode |
| --- | --- | --- | --- | --- |
| `CR2_Canon_EOS_7D.CR2` | IFD strip, compression 6 | 5184 × 3456 | ok | 216 ms |
| `CR3_Canon_IMG_0482.CR3` | `PRVW` box | 6000 × 4000 | ok | 105 ms |
| `NEF_Nikon_D3X.NEF` | SubIFD, tags 513/514 | 6048 × 4032 | ok | 178 ms |
| `ARW_Sony_A7M3.ARW` | IFD, tags 513/514 | 1616 × 1080 | ok | 130 ms |
| `DNG_Pentax_Q-S1.DNG` | SubIFD strip, compression 7 | 4000 × 3000 | ok | 182 ms |
| `ORF_Olympus_E3.ORF` | scanned JPEG (no pointer) | 1600 × 1200 | ok | 117 ms |
| `RW2_Panasonic_GF1.RW2` | scanned JPEG (no pointer) | 1920 × 1440 | ok | 126 ms |
| `RAF_Fujifilm_X-E1.RAF` | RAF header, fields at 84/88 | 1920 × 1280 | ok | 93 ms |
| `ARW_Sony_A7R4_61MP.ARW` | IFD, tags 513/514 | 1616 × 1080 | ok | 110 ms |
| `RAF_Fujifilm_GFX100_102MP.RAF` | RAF header, fields at 84/88 | 4000 × 3000 | ok | 152 ms |

Ten of ten open. The preview sizes are what the cameras embedded, not estimates: the
A7M3, X-E1, A7R IV and GFX 100 store reduced previews, while the CR3, NEF and DNG store
full-resolution ones.

The two large-sensor files are the interesting case. A 61 megapixel A7R IV embeds a
**1616 × 1080** preview and a 102 megapixel GFX 100 embeds **4000 × 3000**: on those
bodies the viewer shows the camera's reduced preview, not the sensor resolution, so 100%
looks softer than the file's sensor suggests. The metadata reports the preview size, so
the info panel says 4000 × 3000 rather than 11648 × 8736. Neither file reaches the 32 MP
cap, because neither embeds a full-resolution preview.

## What the real files changed

Each finding below came from a row of that table and is now covered by a test or a rule in
`RawPreviewScanner`:

1. **Lossless JPEG is not a preview.** CR2 and NEF keep the sensor image as a lossless JPEG
   (SOF3). It starts and ends like a JPEG and reports a plausible size, so the strip scan
   accepted it; on the CR2 sample the 19 MB sensor strip was chosen for a fit-window decode
   and crashed the process. Only SOF0/SOF1/SOF2 frames are accepted now.
2. **CR2 previews use compression 6.** The full-size preview sits in a strip whose
   compression tag says "old-style JPEG" (6), not 7, so the tag cannot be the test; the
   bytes are read and validated instead.
3. **Vendor magic numbers.** ORF uses 0x4F52 and RW2 uses 0x0055 where TIFF has 42, so both
   were reported as "not a TIFF container" until the scanner accepted them.
4. **Some containers point at nothing.** The ORF and RW2 samples expose no preview tag at
   all; a bounded scan of the first 8 MB finds their JPEG.
5. **Sony and Panasonic omit the size tags.** Those previews reported 0 × 0, which made the
   selection arbitrary; the JPEG's own frame header now fills the size in.
6. **RAF and CR3 need their own layouts.** RAF keeps the offset and length at bytes 84 and
   88 of its header; CR3 keeps the preview in a `PRVW` box inside the ISO-BMFF structure.
7. **JPEG length must be measured, not guessed.** Searching for the end marker from the
   start of the preview cut CR3 and ORF previews short at an embedded EXIF thumbnail's end,
   which SkiaSharp reported as `IncompleteInput`. The scanner now walks the marker segments
   and looks for the end marker only in the entropy-coded data.
9. **EXIF lives in two different places.** TIFF-family bodies put it in IFD0 plus an
   Exif sub-IFD; Fujifilm puts it in the preview JPEG's APP1 segment, so the reader has two
   sources and prefers the container. Canon CR3 uses ISO-BMFF boxes for both and is the one
   brand that still reports nothing.

8. **Memory decoding crashed.** Decoding the selected preview through a scaled `SKCodec`
   over a managed stream killed the process on the CR2 file, while the same bytes decoded
   fine as a file. The byte range is now decoded straight from memory through
   `SKCodec.Create(SKData)`, which is safe; nothing is written to disk.

## Raw frame

The information panel compares the preview size with the raw frame the camera states:

| File | Raw frame | Preview | Row shown |
| --- | --- | --- | --- |
| `ARW_Sony_A7R4_61MP.ARW` | 9600 × 6376 | 1616 × 1080 | yes |
| `ORF_Olympus_E3.ORF` | 3720 × 2800 | 1600 × 1200 | yes |
| `NEF_Nikon_D3X.NEF` | 6080 × 4044 | 6048 × 4032 | no (1 % difference is noise) |
| `DNG_Pentax_Q-S1.DNG` | 4064 × 3000 | 4000 × 3000 | no |
| `CR2_Canon_EOS_7D.CR2` | not stated (Canon header) | 5184 × 3456 | no |
| `CR3_Canon_IMG_0482.CR3`, `RAF_*.RAF`, `RW2_Panasonic_GF1.RW2` | not stated | see table above | no |

That makes the A7R IV case explicit: the viewer shows 1616 × 1080 of a 9600 × 6376 frame, so
100 % is the camera's preview, not the sensor, and the info panel now says so.

## EXIF

The information panel gets the camera data from the container, and every TIFF-family file
below reports it:

| File | Reported |
| --- | --- |
| `CR2_Canon_EOS_7D.CR2` | Canon EOS 7D, 1/320 s, f/2.8, ISO 100, 200 mm, 2009-10-09 14:18:45 |
| `NEF_Nikon_D3X.NEF` | NIKON CORPORATION NIKON D3X, 1/50 s, f/5.6, ISO 100, 70 mm, 2008-12-01 14:52:13 |
| `ARW_Sony_A7M3.ARW` | SONY ILCE-7M3, FE 24-105mm F4 G OSS, 1/80 s, f/4, ISO 3200, 24 mm |
| `ARW_Sony_A7R4_61MP.ARW` | SONY ILCE-7RM4, FE 24-70mm F4 ZA OSS, 4 s, f/22, ISO 50, 25 mm |
| `DNG_Pentax_Q-S1.DNG` | PENTAX Q-S1, 02 STANDARD ZOOM, 1/250 s, f/4, ISO 100, 10.7 mm |
| `ORF_Olympus_E3.ORF` | OLYMPUS IMAGING CORP. E-3, 1/320 s, f/2, ISO 200, 50 mm |
| `RW2_Panasonic_GF1.RW2` | Panasonic DMC-GF1, 1/1000 s, f/2, 20 mm (ISO is in the MakerNote, not read) |
| `RAF_Fujifilm_X-E1.RAF` | FUJIFILM X-E1, XF18-55mmF2.8-4 R LM OIS, 1/30 s, f/8, ISO 3200, 55 mm |
| `RAF_Fujifilm_GFX100_102MP.RAF` | FUJIFILM GFX 100, GF32-64mmF4 R LM WR, 1/25 s, f/9, ISO 100, 64 mm |
| `CR3_Canon_IMG_0482.CR3` | **none**: Canon keeps CR3 metadata in ISO-BMFF boxes, not an Exif IFD or APP1 |

Nine of ten report a full block. RAF comes from the preview's Exif APP1 segment, the rest
from IFD0 and the Exif sub-IFD, and the reader seeks instead of loading the file.

## Size limits

No file here exercises the 32 MP cap: the 61 and 102 megapixel bodies embed reduced previews
(1616 × 1080 and 4000 × 3000), so the largest raster measured is 48 MB of BGRA and the peak
working set stays at 115 MB. The cap is covered by `RawPreviewCacheTests` instead, which
feeds it the GFX 100's sensor geometry (11648 × 8736) and checks that the result stays inside
32 MP with the aspect ratio intact. Above the budget the preview is decoded at the largest
scale that fits, the bitmap keeps the true source size with a scale below 1, and the info
panel says the detail was capped, so a 11648 × 8736 preview would allocate about 128 MB
instead of 435 MB. A body that embeds a full-resolution preview above 32 MP has not been
tested yet.

## Repeating the check

```text
AirGlance.exe --bench=raw path\to\file.CR2
AirGlance.exe --bench=raw path\to\folder
```

The second form prints one line per RAW file in the folder (up to 24): preview size, raw
frame and decode time, which is how the tables above were produced.

The command exits 0 when the file decodes and 1 when it does not, and prints a report that
is safe to attach to a bug report. Add a real file per brand to the list above whenever one
becomes available; the synthetic fixtures stay as the fast, deterministic tests.
