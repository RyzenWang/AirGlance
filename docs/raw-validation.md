# Camera RAW validation

**English** · [简体中文](raw-validation.zh-CN.md)

AirGlance shows a RAW file through the JPEG preview the camera stored in it. The fixtures in
`tests/Assets` are synthetic containers that prove the plumbing (IFD walk, box walk, byte
range, orientation, preview choice); they cannot prove a camera vendor's layout. This page
records the real files the feature was checked against.

The files are not part of the repository. Every row was produced by
`AirGlance.exe --bench=raw <file>`, which prints the container structure, the previews found,
the raw frame, the EXIF it read, the preview chosen for a full view and a thumbnail, and the
decode result. A folder argument prints one summary line per file instead.

## Results

| File | Preview found | Preview size | Decode | Fit-window decode |
| --- | --- | --- | --- | --- |
| `CR2_Canon_EOS_7D.CR2` | IFD strip, compression 6 | 5184 × 3456 | ok | 200 ms |
| `CR3_Canon_IMG_0482.CR3` | `PRVW` box | 6000 × 4000 | ok | 105 ms |
| `CR3_Canon_EOS_R10_portrait.CR3` | `PRVW` box + scan | 6000 × 4000 | ok (4000 × 6000) | 350 ms |
| `NEF_Nikon_D3X.NEF` | SubIFD, tags 513/514 | 6048 × 4032 | ok | 178 ms |
| `ARW_Sony_A7M3.ARW` | IFD, tags 513/514 | 1616 × 1080 | ok | 130 ms |
| `ARW_Sony_A300.ARW` | IFD, tags 513/514 | 1616 × 1080 | ok | 91 ms |
| `ARW_Sony_A7R4_61MP.ARW` | IFD, tags 513/514 | 1616 × 1080 | ok | 110 ms |
| `DNG_Pentax_Q-S1.DNG` | SubIFD strip, compression 7 | 4000 × 3000 | ok | 182 ms |
| `ORF_Olympus_E3.ORF` | scanned JPEG (no pointer) | 1600 × 1200 | ok | 117 ms |
| `RW2_Panasonic_GF1.RW2` | IFD0 private tag 0x002e | 1920 × 1440 | ok | 126 ms |
| `RW2_Panasonic_G1.RW2` | IFD0 private tag 0x002e | 1920 × 1440 | ok | 101 ms |
| `RAF_Fujifilm_X-E1.RAF` | RAF header, bytes 84/88 | 1920 × 1280 | ok | 93 ms |
| `RAF_Fujifilm_GFX100_102MP.RAF` | RAF header, bytes 84/88 | 4000 × 3000 | ok | 152 ms |
| `RAF_Fujifilm_X-H2_portrait.RAF` | RAF header + preview EXIF | 4416 × 2944 | ok (2944 × 4416) | 401 ms |
| `NEF_Nikon_D810.nef` | SubIFD, tags 513/514 | 7360 × 4912 (36.1 MP) | ok (2456 × 3680, capped) | 424 ms |
| `CR3_Canon_R8_MG_0039.CR3` | `PRVW` box | 6000 × 4000 | ok | 105 ms |

Sixteen of sixteen open. The preview sizes are what the cameras embedded, not estimates:
Sony, Fujifilm and Panasonic store reduced previews, while the CR3, NEF and DNG store
full-resolution ones.

The two large-sensor files are the interesting case. A 61 megapixel A7R IV embeds a
**1616 × 1080** preview and a 102 megapixel GFX 100 embeds **4000 × 3000**: on those bodies
the viewer shows the camera's reduced preview, not the sensor resolution, so 100 % looks
softer than the file's sensor suggests. The metadata reports the preview size, so the info
panel says 4000 × 3000 rather than 11648 × 8736. Neither file reaches the 32 MP cap, because
neither embeds a full-resolution preview.

## What the real files changed

Each finding below came from a row of that table and is now covered by a test or a rule in
the reader:

1. **Lossless JPEG is not a preview.** CR2 and NEF keep the sensor image as a lossless JPEG
   (SOF3). It starts and ends like a JPEG and reports a plausible size, so the strip scan
   accepted it; on the CR2 sample the 19 MB sensor strip was chosen for a fit-window decode
   and crashed the process. Only SOF0/SOF1/SOF2 frames are accepted now.
2. **CR2 previews use compression 6.** The full-size preview sits in a strip whose
   compression tag says "old-style JPEG" (6), not 7, so the tag cannot be the test; the bytes
   are read and validated instead.
3. **Vendor magic numbers.** ORF uses 0x4F52 and RW2 uses 0x0055 where TIFF has 42, so both
   were reported as "not a TIFF container" until the scanner accepted them.
4. **Some containers point at nothing.** The ORF sample exposes no preview tag at all, and
   the RW2 samples use a private tag rather than the standard one; a bounded scan of the
   first 8 MB finds their JPEG when nothing else does.
5. **Sony and Panasonic omit the size tags.** Those previews reported 0 × 0, which made the
   selection arbitrary; the JPEG's own frame header now fills the size in.
6. **RAF and CR3 need their own layouts.** RAF keeps the offset and length at bytes 84 and 88
   of its header. CR3 keeps the preview in `PRVW`/`THMB` boxes, and those boxes are not
   uniform: a `uuid` box starts with a 16 byte identifier, Canon's preview container puts its
   children 24 bytes in, the container can end four bytes short of the child it holds, and
   one body stores the 6000 × 4000 preview in a box with no `PRVW` tag at all, which is why a
   bounded scan is merged in for CR3.
7. **JPEG length must be measured, not guessed.** Searching for the end marker from the start
   of the preview cut CR3 and ORF previews short at an embedded EXIF thumbnail's end, which
   SkiaSharp reported as `IncompleteInput`. The scanner walks the marker segments and looks
   for the end marker only in the entropy-coded data.
8. **Memory decoding crashed.** Decoding the selected preview through a scaled `SKCodec` over
   a managed stream killed the process on the CR2 file, while the same bytes decoded fine as
   a file. The byte range is now decoded straight from memory through
   `SKCodec.Create(SKData)`, which is safe; nothing is written to disk.
9. **EXIF lives in three places.** TIFF-family bodies put it in IFD0 plus an Exif sub-IFD;
   Fujifilm puts it in the preview JPEG's APP1 segment; Canon CR3 keeps it in `CMT1` (IFD0)
   and `CMT2` (Exif IFD) boxes whose payloads are self-contained TIFF blobs, and `CMT1` also
   carries the orientation a portrait CR3 needs.
10. **Panasonic hides two things in private tags.** The ISO is IFD0 tag 0x0017 rather than
    the Exif sub-IFD, and the preview is the value of IFD0 tag 0x002e with its length in the
    tag count. Both bodies (GF1 and G1) confirm the convention.

## Raw frame

The information panel compares the preview size with the raw frame the camera states:

| File | Raw frame | Preview | Row shown |
| --- | --- | --- | --- |
| `ARW_Sony_A7R4_61MP.ARW` | 9600 × 6376 | 1616 × 1080 | yes |
| `ARW_Sony_A300.ARW` | 3880 × 2600 | 1616 × 1080 | yes |
| `ORF_Olympus_E3.ORF` | 3720 × 2800 | 1600 × 1200 | yes |
| `NEF_Nikon_D3X.NEF` | 6080 × 4044 | 6048 × 4032 | no (1 % difference is noise) |
| `DNG_Pentax_Q-S1.DNG` | 4064 × 3000 | 4000 × 3000 | no |
| `CR2_Canon_EOS_7D.CR2` | not stated (Canon header) | 5184 × 3456 | no |
| `CR3_*`, `RAF_*`, `RW2_*` | not stated | see table above | no |

That makes the A7R IV case explicit: the viewer shows 1616 × 1080 of a 9600 × 6376 frame, so
100 % is the camera's preview, not the sensor, and the info panel now says so.

## EXIF

| File | Reported |
| --- | --- |
| `CR2_Canon_EOS_7D.CR2` | Canon EOS 7D, 1/320 s, f/2.8, ISO 100, 200 mm, 2009-10-09 14:18:45 |
| `CR3_Canon_IMG_0482.CR3` | Canon EOS M50, EF-M15-45mm f/3.5-6.3 IS STM, 1/640 s, f/8, ISO 100, 15 mm |
| `CR3_Canon_EOS_R10_portrait.CR3` | Canon EOS R10, EF50mm f/1.8 STM, 1/1000 s, f/1.8, ISO 200, 50 mm |
| `NEF_Nikon_D3X.NEF` | NIKON CORPORATION NIKON D3X, 1/50 s, f/5.6, ISO 100, 70 mm, 2008-12-01 14:52:13 |
| `ARW_Sony_A7M3.ARW` | SONY ILCE-7M3, FE 24-105mm F4 G OSS, 1/80 s, f/4, ISO 3200, 24 mm |
| `ARW_Sony_A300.ARW` | SONY DSLR-A300, 1/60 s, f/5.6, ISO 400, 35 mm, 2008-08-10 23:16:11 |
| `ARW_Sony_A7R4_61MP.ARW` | SONY ILCE-7RM4, FE 24-70mm F4 ZA OSS, 4 s, f/22, ISO 50, 25 mm |
| `DNG_Pentax_Q-S1.DNG` | PENTAX Q-S1, 02 STANDARD ZOOM, 1/250 s, f/4, ISO 100, 10.7 mm |
| `ORF_Olympus_E3.ORF` | OLYMPUS IMAGING CORP. E-3, 1/320 s, f/2, ISO 200, 50 mm |
| `RW2_Panasonic_GF1.RW2` | Panasonic DMC-GF1, 1/1000 s, f/2, ISO 100, 20 mm (ISO from private tag 0x0017) |
| `RW2_Panasonic_G1.RW2` | Panasonic DMC-G1, 1/400 s, f/6.3, ISO 100, 14 mm (ISO from private tag 0x0017) |
| `RAF_Fujifilm_X-E1.RAF` | FUJIFILM X-E1, XF18-55mmF2.8-4 R LM OIS, 1/30 s, f/8, ISO 3200, 55 mm |
| `RAF_Fujifilm_GFX100_102MP.RAF` | FUJIFILM GFX 100, GF32-64mmF4 R LM WR, 1/25 s, f/9, ISO 100, 64 mm |
| `RAF_Fujifilm_X-H2_portrait.RAF` | FUJIFILM X-H2, 23mmF1.4XM, 1/250 s, f/1.4, ISO 125, 23 mm; orientation 6 comes from the preview's APP1 |
| `NEF_Nikon_D810.nef` | NIKON CORPORATION NIKON D810, 1/800 s, f/3.5, ISO 100, 50 mm, 2015-05-13 19:49:55 |
| `CR3_Canon_R8_MG_0039.CR3` | Canon EOS R8, RF24-240mm F4-6.3 IS USM, 1/250 s, f/10, ISO 25600, 240 mm |

All sixteen report a block. RAF comes from the preview's Exif APP1 segment, CR3 from
`CMT1`/`CMT2`, Panasonic's ISO from a private tag, the rest from IFD0 and the Exif sub-IFD,
and the reader seeks instead of loading the file.

## Size limits

The Nikon D810 is the first file that exercises the cap: its preview is 7360 × 4912
(36.1 MP), above the 32 MP raster budget. The decoder takes the largest JPEG subset that
fits, which is one half, so the view shows 2456 × 3680 (9 MP) and the peak working set is
**140 MB** for a 424 ms decode. Two earlier attempts on the same file are recorded because
both were wrong in an instructive way:

- An arbitrary 0.94 scale (to land exactly on 32 MP) made the decoder bump the request back
  to full resolution and then software-downscale the 36 MP raster: **453 MB and 2.3 s**,
  worse than not capping at all.
- Computing the limit from the stored size instead of the oriented size swapped the axes on
  the portrait D810 and capped it at 14 MP instead of 32.

The 61 and 102 megapixel bodies embed reduced previews, so they never reach the cap. Below
the budget nothing changes: the R8's 24 MP preview still decodes at full size (6000 × 4000,
170 MB).

## A preview that is monochrome

The Olympus E-3 sample looks black and white in AirGlance while the photograph is in colour.
The file is the reason, not the viewer: both JPEG previews inside it are neutral.

- The 1600 x 1200 preview decodes to 1600 x 1200 RGB, and every pixel has R = G = B. Pillow
  reports a saturation median of 0.000 in all four horizontal bands, and the Windows Imaging
  Component decoder, which shares no code with Pillow or SkiaSharp, finds 0 non-grey pixels in
  the 6,745 it sampled.
- The 160 x 120 thumbnail is neutral as well, so the camera wrote both previews in monochrome.
- The previews are complete: the measured length ends at the first `FFD9`, 403,323 bytes after
  the start of scan.
- The file holds no other image: a signature scan finds no JPEG 2000, PNG, GIF or embedded TIFF,
  and the only two JPEGs are the previews above.
- The colour can only come from the sensor plane, which the same directory describes as
  3720 x 2800, 16 bits, photometric 1 and one sample per pixel: a Bayer mosaic that needs
  demosaicing, white balance and a colour matrix. AirGlance does not develop raw data, so it
  cannot invent the colour.

What writes a monochrome preview for a colour capture is the camera's own picture mode (Olympus
offers Monochrome), or a tool that replaced the preview; the standard EXIF in this file does not
record which, and the image-processing block of the MakerNote provides no unambiguous flag.

## Repeating the check

```text
AirGlance.exe --bench=raw path\to\file.CR2
AirGlance.exe --bench=raw path\to\folder
```

The command exits 0 when the file decodes and 1 when it does not, and prints a report that is
safe to attach to a bug report. Add a real file per brand whenever one becomes available; the
synthetic fixtures stay as the fast, deterministic tests.
