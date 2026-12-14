# Format support

**English** · [简体中文](formats.zh-CN.md)

AirGlance uses two checks before an image reaches the screen:

1. The file extension must be on the supported list (`SupportedFormats`). This decides whether the file appears in a folder listing and whether the command line or drop handler accepts it.
2. Ordinary raster formats decode with SkiaSharp's `SKCodec`; TIFF uses LibTiff, SVG uses Svg.Skia, AVIF uses a bundled libavif + dav1d decoder on Windows x64, macOS and Linux, and PSD uses a managed decoder that reads only the flattened composite. A supported extension with unreadable content is reported as corrupt, not unsupported.

### Camera RAW is a preview, not a development

`RawPreviewScanner` tries three strategies, cheapest first:

1. The TIFF IFD chain and one level of SubIFDs, for a `JPEGInterchangeFormat`/`Length`
   pair (tags 513/514) or a strip that holds a whole JPEG. Canon CR2 stores its full-size
   preview that way with a compression tag of 6 rather than 7, so the bytes decide.
2. The container's own layout: the fixed header fields of a Fujifilm RAF, and the `PRVW`
   and `THMB` boxes of a Canon CR3, supplemented by the bounded scan below because Canon's
   boxes are not uniform between bodies (one sample keeps its 6000 x 4000 preview in a box
   with no `PRVW` tag, and a `uuid` box starts with a 16 byte identifier that has to be
   skipped before its children). Olympus ORF and Panasonic RW2 use the TIFF layout with a
   non-standard magic number (0x4F52 and 0x0055) instead of 42.
3. A bounded scan of the first 8 MB for the largest JPEG that parses as a displayable
   frame of at least 320 pixels on a side, for containers that point at nothing.

Consequences worth knowing:

- The pixels are the camera's rendering (white balance, tone curve, sharpening, lens
  corrections), not a neutral development, and the preview resolution is whatever the
  camera wrote — full size on most bodies, 1616 x 1080 or smaller on some.
- The frame type decides whether a candidate is a preview. CR2 and NEF store the sensor
  image as a *lossless* JPEG (SOF3) that begins and ends like a normal JPEG and reports a
  plausible size; only SOF0/SOF1/SOF2 frames are accepted, and the lossless ones are
  discarded. Without that rule one CR2 sample selected its 19 MB sensor strip and crashed
  the decoder.
- Preview selection prefers the smallest preview that covers the request, so a filmstrip
  decodes the camera's 160 x 120 thumbnail rather than a 24-megapixel JPEG.
- Orientation comes from IFD0, unless the embedded JPEG carries its own EXIF orientation,
  in which case that one wins; applying both would rotate twice.
- The chosen preview is decoded straight from memory: the byte range becomes an
  `SKData`, and `SKCodec.Create(SKData)` drives the same scaling and downsampling the file
  path uses. Decoding those bytes through a managed stream (`SKManagedStream`) killed the
  process on the CR2 sample, and writing them to a temporary file first was the workaround
  until the `SKData` route was tested; nothing is written to disk now. Preview discovery is
  cached per file (length and timestamp) so the three decodes a single image can trigger do
  not re-walk the container.
- The raw frame the preview was reduced from is shown next to the preview size when it
  explains something: a 9600 x 6376 frame for a 1616 x 1080 preview earns a "Raw frame" row,
  a 6080 x 4044 frame for a 6048 x 4032 preview does not. CR2 keeps the frame dimensions in
  the Canon header and CR3/RAF/RW2 do not state them in an IFD, so those report none.
- Camera, lens, exposure time, f-number, ISO, focal length, exposure bias and the capture
  time come from IFD0 plus the Exif sub-IFD (tag 0x8769), read with seeks so a 100 MB file
  is never loaded. Fujifilm RAF has no IFD, but its preview starts with an Exif APP1
  segment, which the same reader the JPEG path uses parses. Canon CR3 keeps the same data in
  `CMT1` (IFD0) and `CMT2` (Exif IFD) boxes whose payloads are self-contained TIFF blobs, so
  those are parsed too; the `CMT1` orientation is what turns a portrait CR3 upright.
  Panasonic RW2 is its own case: the preview is the value of private IFD0 tag 0x002e
  (offset in the value, length in the count) and the ISO is tag 0x0017, so both are read
  from IFD0 rather than from MakerNote.
- A preview larger than the 32 MP raster budget is decoded at the largest JPEG subset
  that fits it, which is one half, instead of allocating 250-450 MB. The bitmap keeps the
  preview's true source size with a scale below 1, and the info panel says the image was
  decoded at half size for memory. The Nikon D810 sample (a 36.1 MP preview) measures
  140 MB and 424 ms; asking for an arbitrary 0.94 scale instead peaked at 453 MB, because
  the decoder bumped the request back to full resolution and then downscaled the raster.

A file with an unsupported extension is refused even if its content happens to be a supported image. Format names shown in the info panel come from the codec when available and fall back to the extension. `SupportedFormats` hides `.avif` when the native AVIF decoder is not present, so a build without it never advertises a format it cannot open.

## Supported formats

| Format | Extensions | Decoded as | Frames | Alpha | EXIF orientation | ICC profile | Test evidence |
| --- | --- | --- | --- | --- | --- | --- | --- |
| JPEG | `.jpg`, `.jpeg`, `.jfif` | 8-bit BGRA output; 8-bit reported | 1 | No; saved JPEG copies are flattened to white | Applied, EXIF 1–8 | Read from APP2 and converted to sRGB; a CMYK file without one uses the bundled press profile | `orientation-1..8.jpg`, `display-p3.jpg`, `adobe-rgb.jpg`, `srgb.jpg`, `exif-full.jpg`, `cmyk.jpg`, `cmyk-tagged.jpg` |
| PNG | `.png` | BGRA output; source bit depth reported from IHDR (8 or 16 in the fixtures) | 1 | Preserved | Read from `eXIf` for the info panel; not applied to pixels | Read from `iCCP` and converted to sRGB | `alpha.png`, `display-p3.png`, `gradient-16bit.png` |
| WebP | `.webp` | 8-bit BGRA output | 1 | Preserved | EXIF read for the info panel; no display-orientation fixture | Read from `ICCP` and converted to sRGB | `alpha.webp` |
| AVIF | `.avif` | 8-bit BGRA output from libavif + dav1d; source depth 8/10/12 reported | 1 (first frame) | Preserved, premultiplied | Applied from `irot`/`imir`, falling back to EXIF orientation | Read from the AVIF ICC item for the info panel; pixels are not colour-managed from ICC yet | `sample.avif`, `alpha.avif`, `irot.avif`, `icc-exif.avif`, `animated.avif`, `white-1x1.avif` |
| BMP | `.bmp` | Decoded by `SKCodec` | 1 | Not test-covered | Not read | Not read | No fixture |
| GIF | `.gif` | 8-bit BGRA output; every frame composited with GIF disposal rules | All frames | Carried through the composited output; no dedicated transparency fixture | Not read | Not read | `animated.gif` |
| ICO | `.ico` | One image selected by the codec | 1 | Carried through the BGRA decode path; not fixture-tested | Not read | Not read | No fixture |
| TIFF | `.tif`, `.tiff` | First page, decoded to RGBA by LibTiff.NET; LZW, Deflate and JPEG-compressed fixtures | 1 (first page) | Preserved | Applied from the TIFF orientation tag | Tag read for the info panel; pixels are not colour-managed from TIFF ICC | `rgb-lzw.tif`, `alpha.tif`, `orientation-6.tif` |
| PSD / PSB (spike) | `.psd`, `.psb` | The flattened composite at the end of the file; the layer/mask section is skipped by its length. PSD is limited to 30,000 px and PSB to 300,000 px; PSB uses 8-byte layer lengths and 4-byte RLE row counts. RGB/grayscale/CMYK/Lab/Duotone/Multichannel, Bitmap (1-bit) and Indexed composites; raw/RLE/ZIP (8/16/32-bit ZIP prediction); RGB ICC conversion; CMYK through the bundled press table; `Mtrn` alpha; 1036 thumbnail fallback and fast path; colour mode, layer count and DPI metadata | 1 | Decoded only when the merged-transparency `Mtrn`/`Mt16`/`Mt32` tag is present; premultiplied output | Not applicable | RGB profiles converted to sRGB; CMYK converted through the file's own A2B table when the profile is a lut16Type one, otherwise through the bundled CGATS001 press table; Lab converted analytically; 32-bit HDR values above 1 clip | Generated by `PsdFixtures.cs` at test time; real `Adidas1.psd` (185 layers), `test.psd` (254 layers), CMYK/Lab, PSB, 32-bit, Bitmap, Indexed, Duotone and Multichannel samples checked visually |
| SVG | `.svg` | Rasterized by Svg.Skia at the requested display size | 1 | Transparent background preserved | Not applicable | Not read | `vector.svg` |
| Camera RAW | `.dng`, `.cr2`, `.cr3`, `.nef`, `.arw`, `.raf`, `.orf`, `.rw2` | The camera's embedded JPEG preview; three strategies (IFD chain, RAF header and CR3 boxes, then a bounded scan), sensor data never decoded | 1 | Whatever the preview carries | Applied once from IFD0 unless the preview carries its own EXIF | Not read (preview ICC is ignored) | `preview-two-of-them.dng`, `preview-in-subifd.nef`, `preview-missing.orf`, plus one real file per brand ([raw-validation.md](raw-validation.md)) |

"Preserved" means the decoded buffer is BGRA with premultiplied alpha and the PNG/WebP encoders keep that alpha. GIF frames are composited into a transparent canvas before they reach the viewer; SVG is rendered to a transparent BGRA surface. A JPEG copy is first drawn onto white, so transparent pixels become white. See [alpha and bit depth](#alpha-and-bit-depth).

### PSD (spike)

`PsdPreviewDecoder` reads only the merged composite Photoshop writes at the end of the file.
It does not composite layers, read layer pixels or write PSD. The 26-byte header, the image
resources (ICC 1039 and `hasRealMergedData` 1057), and the image data section are read; the
layer/mask section is skipped by its declared length, so a 10.6 MB file with 185 layers
previews in about 70 ms (JIT) without touching its layer pixels.

- Supported in the spike: PSD and PSB; RGB, grayscale, CMYK, Lab, Duotone,
  Multichannel, 1-bit Bitmap and 8-bit Indexed; raw, RLE and ZIP (including 8-, 16- and
  32-bit ZIP prediction); `Mtrn`/`Mt16`/`Mt32` alpha; RGB ICC to sRGB; 1036 thumbnail
  fallback and fast path; colour mode, layer count and DPI metadata.
  PSB supports the 300,000-pixel limit, 8-byte layer-section lengths and 4-byte RLE row
  counts.
- Not supported yet: CMYK profiles that are not lut16Type A2B tables (those fall back to
  the bundled press table), 16-bit output precision and 100% tile streaming for images
  above the full-raster budget.
- A CMYK file that states no profile — a PSD or a JPEG — is converted through the assumed
  press space. Built in is CGATS001 (SWOP-like, the bundled CC0 profile); **Settings →
  Color → Assumed CMYK space for files without a profile** can point this at another ICC
  profile, typically the working space Photoshop uses (Japan Color 2001 Coated on many
  Chinese and Japanese installs). The chosen file must be a lut16Type (mft2) CMYK profile
  with a Lab PCS, the form the PSD evaluator handles; anything else is refused with a
  message and the previous choice stays. Untagged PSDs and JPEGs are then converted
  through it and re-rendered at once; files that carry their own profile are unaffected.
- Spot channels are not composited. Channels past the colour plates and the merged
  transparency are counted in the `Extra channels` row as "(not composited)", and when
  the colour plates are blank — a document whose artwork lives only in spot inks, which
  Photoshop draws as additional inks — the viewer says so instead of showing an
  unexplained white page.
- A truncated image data section is previewed best-effort: the rows that arrived are
  decoded and the missing tail is filled black. Header, resource or RLE row-table damage
  still reports `Corrupt`.
- A file saved without "Maximize Compatibility" has no composite: if a 1036 JPEG or raw
  RGB thumbnail exists, the preview shows it and the format is reported as
  `PSD thumbnail` or `PSB thumbnail`; otherwise it reports `NoComposite`. A 1036
  thumbnail is also used for a small filmstrip request and as a fallback for a file too
  large to preview. Truly unsupported variants report `UnsupportedVariant`.
- The fixtures are generated at test time by `tests/AirGlance.Core.Tests/PsdFixtures.cs`;
  they are not committed under `tests/Assets`.

### What "converted to sRGB" means

The decoder gives `SKCodec` an sRGB `SKImageInfo` with `Bgra8888` and `Premul`. Skia converts an embedded ICC profile to sRGB while producing those pixels. The app does not run its own colour transform and does not keep the source profile in the pixel buffer.

The info panel reads the profile separately from the file header:

- JPEG: APP2 `ICC_PROFILE` segments, reassembled in sequence order.
- PNG: `iCCP`, decompressed with zlib.
- WebP: `ICCP` chunk.

`IccProfile` reads a human-readable description from `desc`, `text` or `mluc` tags and maps `A98C`/`A98` to "Adobe RGB (1998)" and `sP3`/`P3` to "Display P3". `ImageMetadata.ColorSpaceDisplay` then reports `sRGB` when there is no profile or the description already mentions sRGB, and `<profile> → sRGB` otherwise.

### AVIF

The Windows x64, macOS and Linux builds bundle libavif 1.4.2 and dav1d 1.5.5 as `airglance_avif.dll`, `libairglance_avif.dylib` or `libairglance_avif.so`. `LibAvifDecoder` parses the container, decodes the first frame, and asks libavif for 8-bit premultiplied BGRA. The pixels then go through the same orientation and bitmap path as the other formats. The Windows arm64 archive ships without the library: its cross-built decoder faults during decode on arm64 hardware (P0-7), so the app hides `.avif` there instead of shipping a package that crashes.

- `irot` and `imir` are applied from libavif's transform properties; if neither is present, the EXIF orientation is used. The mapping is the same eight-way composition libavif documents (irot before imir).
- A `clap` clean aperture is cropped before orientation.
- 10-bit and 12-bit sources are converted to 8-bit by libavif; the source depth is reported in the info panel.
- Alpha is preserved and premultiplied.
- AVIF sequences are still images to the viewer: the first frame is shown and `FrameCount` is reported as 1.
- ICC and EXIF payloads are read for the info panel. Unlike JPEG/PNG/WebP, AVIF pixels are not colour-managed from ICC to sRGB yet; treat the info panel profile as descriptive.
- `avifDecoder.imageSizeLimit` and `imageDimensionLimit` bound the decoded pixel count. The app rejects files above its own limit instead of attempting a huge allocation.
- AVIF output is not supported. Save copy still writes JPEG, PNG or WebP.

The native library is built by `native/avif/build.ps1` (Windows x64), `build-win-arm64.ps1` (Windows arm64, LLVM cross build, not packaged while P0-7 is open) or `build.sh` (macOS/Linux) and is not committed. The MSIX manifest declares the `.avif` file association for the x64 Windows package.

## Not supported

| Format | v0.1 behavior |
| --- | --- |
| HEIC / HEIF | Not listed and not opened |
| Animated AVIF (AVIF sequences) | First frame is shown as a still image; no animation loop |
| Animated WebP | Played frame by frame, like GIF |
| APNG | First frame is shown as a still image; no animation loop |
| Video (MP4, MOV, WebM, MKV and others) | Not listed and not opened |

HEIC and HEIF are deliberately absent, not pending work: HEIC needs a native HEVC decoder that is not bundled, and AVIF uses AV1 instead, which is bundled for Windows x64/arm64, macOS and Linux. Camera RAW is listed and opens through the camera's own JPEG preview; the sensor data is never developed. Animated WebP is played; APNG is a supported container but the viewer only uses its first frame. Renaming an unsupported file to a supported extension does not help: the content check still fails and the file is reported as corrupt.

## Exact behavior

### EXIF orientation

JPEG orientation is applied. `ImageDecoder` reads `SKCodec.EncodedOrigin`, maps orientations 1–8 to a pixel remap, and swaps width and height for 5–8. The test suite decodes all eight fixtures and checks the four corner colours of each result.

PNG `eXIf` metadata is read but its orientation is not applied as a display transform. Decoding only uses `SKCodec.EncodedOrigin`; the PNG codec does not provide an orientation from `eXIf` to this path. One detail follows from the metadata code: `ImageDecoder.ReadMetadata` falls back to the header's EXIF orientation when the codec reports TopLeft, so the info panel can show an orientation number and swapped display dimensions for a PNG whose pixels were not rotated. Treat PNG `eXIf` orientation as informational only in 0.1.

WebP EXIF is also read for the info panel. There is no WebP orientation fixture, so WebP display rotation is not measured. Do not assume that a WebP EXIF orientation rotates the image.

BMP, GIF, ICO and SVG have no EXIF block reader. TIFF orientation is read from the TIFF tag and applied to pixels.

### ICC conversion

JPEG, PNG and WebP profiles are converted to sRGB during decode. Coverage differs:

- JPEG Display P3 is pixel-tested: the decoded P3 red channel is higher and the green channel is lower than the same numeric colour in `srgb.jpg`, which is the expected result of converting the wider space to sRGB.
- Adobe RGB in JPEG is tested by profile description, not by pixel values.
- PNG Display P3 is tested by reading the `iCCP` description, not by comparing pixels.
- WebP ICC conversion is implemented but has no fixture and is not test-verified.

A missing profile is treated as sRGB, with one exception. A CMYK JPEG that states no profile has no source space to convert from, so libjpeg falls back to the ink complement and renders every ink as a fully saturated primary: pure cyan comes out (0, 255, 255) where a press conversion gives (0, 174, 239). For that case the decoder adds the assumed press profile — the bundled CC0 `CGATS001` (modelled on SWOP v2) unless Settings → Color names another — to an in-memory copy of the file as an APP2 segment and lets Skia convert it. On `cmyk.jpg` the four ink quadrants land within two code values of LittleCMS. A CMYK file that carries its own profile is decoded unchanged (`cmyk-tagged.jpg`), and the information panel marks the substituted space as assumed. Exotic transfer curves and very large profiles are not separately tested. ICC payloads over 4 MiB and incomplete JPEG APP2 segment sets are ignored by the metadata reader, so the info panel has no profile description; pixel decoding still follows Skia's handling of the file.

### Alpha and bit depth

PNG and WebP alpha are preserved. The test fixtures have a fully transparent corner and a fully opaque centre; `alpha.png` checks the decoded alpha values, and `alpha.webp` checks the transparent corner after WebP decoding. PNG export keeps transparency. JPEG export flattens onto white, which is checked on a transparent PNG.

ICO uses the same premultiplied BGRA path and `HasAlpha` is set for the ICO container, but there is no ICO fixture. GIF frames are composited with transparency; a dedicated transparency fixture is not included. TIFF RGBA alpha is preserved (`alpha.tif`). BMP alpha is not documented or tested.

A 16-bit PNG is reported as 16-bit from its IHDR. It is decoded into 8-bit BGRA and displayed and exported as 8-bit. The test asserts the reported bit depth, not the precision of the resulting pixels. There is no 16-bit export path.

### Animation

Animated GIFs are decoded frame by frame and played automatically by the viewer. `ImageDecoder.DecodeAnimation` composites every frame using the GIF disposal and blend rules, records each frame's delay, and caps the total frame memory at 24 million pixels by reducing the rasterization size when a long animation would exceed that budget. The viewer loops the frame set with an Avalonia `DispatcherTimer`.

`animated.gif` has three frames with 100 ms delays; `ImageDecoderTests.Animated_gif_decodes_every_frame_and_delay` checks all three frame colours and delays, and the window test checks that the displayed bitmap changes over time. Rotation and save/copy operate on the first frame; animated playback is at the decoded preview size (a large GIF may be softer at 100%).

Animated WebP is decoded by the same code: `SKCodec` exposes its frames, its disposal and blend rules, and its delays, and the frame budget applies identically. `animated.webp` has three frames with 100, 200 and 300 ms delays. APNG remains a still image, and video is not supported.

### Metadata

`ExifReader` reads the fields used by the info panel:

- camera make and model;
- lens model;
- exposure time;
- f-number;
- ISO;
- focal length;
- exposure bias;
- original date/time;
- orientation.

It reads IFD0 and the Exif sub-IFD, with the sub-IFD taking priority. RATIONAL (type 5) and signed RATIONAL (type 10) values are supported, as are Pillow-style pairs written as SHORT (type 3) or SSHORT (type 8). The JPEG APP1 payload is capped at 1 MiB, the PNG `eXIf` payload at 1 MiB, and ICC payloads at 4 MiB. Malformed metadata returns empty details and never prevents the image from opening.

XMP, IPTC, maker notes and PNG text chunks other than `eXIf` are not read.

## Test fixtures

All paths are under `tests/Assets` and are copied next to the test binaries.

| Fixture | Dimensions / size | Used by | What it proves |
| --- | --- | --- | --- |
| `orientation-1.jpg` … `orientation-8.jpg` | 80 × 40 stored; 40 × 80 displayed for 5–8 | `ImageDecoderTests.Exif_orientations_are_applied_to_decoded_pixels` | All eight EXIF orientations are applied to pixels and dimensions |
| `orientation-6.jpg` | 80 × 40 stored | `ImageDecoderTests.Metadata_reports_orientation_adjusted_size` | Metadata reports raw and display dimensions separately |
| `display-p3.jpg` | 64 × 32 | `ImageDecoderTests.Display_p3_is_converted_to_srgb` | Display P3 JPEG is named and converted to different sRGB pixel values |
| `display-p3.png` | 64 × 32 | `ImageDecoderTests.Png_icc_profile_is_read` | PNG `iCCP` profile is read |
| `adobe-rgb.jpg` | 64 × 32 | `ImageDecoderTests.Adobe_rgb_profile_is_named` | The compact `A98C` description becomes "Adobe RGB (1998)" |
| `srgb.jpg` | 64 × 32 | `ImageDecoderTests.Display_p3_is_converted_to_srgb` | sRGB reference image for the P3 conversion comparison |
| `alpha.png` | 48 × 32 | `ImageDecoderTests.Png_alpha_is_preserved_and_premultiplied`, `ImageExporterTests.Jpeg_flattens_transparency_to_white`, `ImageExporterTests.Png_keeps_transparency` | PNG alpha is decoded, preserved on PNG export and flattened on JPEG export |
| `alpha.webp` | 48 × 32 | `ImageDecoderTests.Webp_decodes` | WebP decodes and keeps a transparent corner |
| `rgb-lzw.tif` | 80 × 40 | `ImageDecoderTests.Tiff_decodes_rgb_and_lzw`, `Tiff_scaled_decode_respects_the_requested_box` | LZW RGB TIFF, colour channels and scaled decode |
| `alpha.tif` | 48 × 32 | `ImageDecoderTests.Tiff_alpha_is_preserved` | TIFF alpha is preserved |
| `orientation-6.tif` | 80 × 40 stored; 40 × 80 displayed | `ImageDecoderTests.Tiff_orientation_is_applied`, `Tiff_raw_decode_carries_the_orientation_for_the_tile_writer` | TIFF orientation is applied and passed to the tile path |
| `animated.gif` | 40 × 40, 3 frames | `ImageDecoderTests.Animated_gif_decodes_every_frame_and_delay`, `MainWindowTests.Animated_gif_is_presented_as_an_animation` | GIF frames, delays and playback are exercised |
| `vector.svg` | 64 × 48 | `ImageDecoderTests.Svg_renders_at_its_intrinsic_size`, `Svg_scaled_decode_keeps_the_vector_aspect_ratio` | SVG is rasterized at intrinsic and scaled sizes |
| `gradient-16bit.png` | 64 × 32 | `ImageDecoderTests.Sixteen_bit_png_reports_its_source_bit_depth` | PNG source bit depth 16 is reported |
| `sample.avif` | 1440 × 900 | `ImageDecoderTests.Avif_decodes_a_still_image`, `Avif_preview_respects_the_requested_box` | AVIF still decode, centre colour and preview scaling |
| `clap.avif` | 1440 × 900 coded; 1438 × 898 displayed | `ImageDecoderTests.Avif_clean_aperture_crops_the_decoded_frame` | A clean-aperture property is applied after the full frame is decoded |
| `alpha.avif` | 80 × 80 | `ImageDecoderTests.Avif_alpha_is_preserved` | AVIF alpha is preserved and premultiplied |
| `irot.avif` | 12 × 34 stored; 34 × 12 displayed | `ImageDecoderTests.Avif_irot_is_applied_and_bit_depth_is_reported` | `irot` orientation and 10-bit source reporting |
| `icc-exif.avif` | 403 × 302 | `ImageDecoderTests.Avif_icc_and_exif_are_read` | AVIF ICC description and EXIF camera fields |
| `animated.avif` | 150 × 150, 5 frames | `ImageDecoderTests.Avif_animation_uses_the_first_frame` | Animated AVIF is presented as one still frame |
| `white-1x1.avif` | 1 × 1 | `ImageDecoderTests.Avif_one_pixel_image_decodes` | Smallest AVIF dimensions |
| `corrupt.avif` | 100 bytes (truncated) | `ImageDecoderTests.Avif_corrupt_file_reports_corrupt` | Truncated AVIF reports corrupt |
| `corrupt.jpg` | 18 bytes | `ImageDecoderTests.Corrupt_file_reports_corrupt` | A supported extension with invalid content reports a corrupt image |
| `exif-full.jpg` | 120 × 80 | `ImageDecoderTests.Exif_fields_are_read` | IFD0/sub-IFD fields, rational values and Pillow-style pairs |
| `orientation-6.png` | 40 × 20 stored; 20 × 40 displayed | `ImageDecoderTests.Png_exif_orientation_is_applied_to_pixels` | PNG `eXIf` orientation is applied to pixels |
| `animated.webp` | 40 × 40, 3 frames at 100/200/300 ms | `ImageDecoderTests.Animated_webp_decodes_every_frame_and_delay`, `Animated_webp_metadata_reports_frame_count` | Animated WebP frames, delays and frame count |
| `icc-exif.webp` | 48 × 32 | `ImageDecoderTests.Webp_icc_and_exif_are_read` | WebP `ICCP` profile description and camera EXIF |
| `sample.bmp` | 32 × 16 | `ImageDecoderTests.Bmp_decodes_its_quadrants` | BMP baseline decode |
| `sample.ico` | 32 × 32 | `ImageDecoderTests.Ico_decodes_with_alpha` | ICO decode with a transparent corner |
| `bigtiff-lzw.tif` | 64 × 32 | `ImageDecoderTests.Bigtiff_decodes` | BigTIFF with 64-bit offsets and LZW |
| `profiles/DisplayP3.icc` | 480 bytes | Test asset generation and `display-p3.*` | Display P3 profile fixture |
| `profiles/AdobeCompat.icc` | 374 bytes | Test asset generation and `adobe-rgb.jpg` | Adobe RGB compatible profile fixture |
| `preview-two-of-them.dng` | 32 × 24 CFA + two previews (640 × 427, 160 × 160) | `RawPreviewTests` | IFD chain, preview choice by request, orientation applied once |
| `preview-in-subifd.nef` | 320 × 213, reachable only through a SubIFD | `RawPreviewTests` | SubIFD recursion and a compression-7 strip preview |
| `preview-in-box.cr3` | 200 × 150, CMT1/CMT2 + PRVW | `RawCr3Tests` | ISO-BMFF box walk, CMT metadata, CMT1 orientation |
| `preview-private-tag.rw2` | 240 × 180, magic 0x0055 | `RawPrivateTagTests` | Preview in private tag 0x002e, ISO in 0x0017 |
| `preview-missing.orf` | no preview | `RawPreviewTests` | Reporting `NoCameraPreview` instead of corrupt |

The two ICC files come from saucecontrol/Compact-ICC-Profiles and are CC0. They are test fixtures only and are not shipped with the application. See [THIRD-PARTY-NOTICES](../THIRD-PARTY-NOTICES.md).

`clap.avif` is generated from `sample.avif` by `tools/make-clap-avif.py`. It carries the same AV1 payload with a clean-aperture property added to the item property container, associated as an essential property, so it needs no encoder and regenerates byte for byte.

`orientation-6.png`, `animated.webp`, `icc-exif.webp`, `sample.bmp`, `sample.ico` and `bigtiff-lzw.tif` are generated by `tools/make-extra-fixtures.py` from plain Pillow drawing calls, so they carry no third-party content.

The five RAW fixtures are built byte by byte by `tools/make-raw-fixtures.py`: a TIFF header, an IFD chain, a SubIFD, ISO-BMFF boxes, and the CFA stub the TIFF-family containers (CR2, NEF, ARW, DNG) use, with the preview JPEGs drawn by Pillow. They prove the plumbing, not any camera's layout; the real files are recorded in [raw-validation.md](raw-validation.md).

### TIFF fixtures

One quadrants image per sample layout, shared by `TiffPreviewDecoderTests` and
`TiffRegionReaderTests`. The baseline `rgb-lzw.tif`, `alpha.tif` and
`orientation-6.tif` are in the table above.

| Fixtures | What they prove |
| --- | --- |
| `cmyk-quadrants.tif`, `cmyk-quadrants-jpeg.tif`, `cmyk-large-single-strip.tif` | CMYK conversion, JPEG-compressed CMYK, and a single strip larger than the strip cache |
| `planar-rgb.tif`, `planar-tiled-rgb.tif`, `planar-cmyk.tif`, `planar16-rgb.tif`, `planar16-cmyk.tif`, `planar16-rgba.tif` | Planar configuration, stripped and tiled, at 8 and 16 bits, with and without alpha |
| `palette-quadrants.tif`, `palette16-quadrants.tif` | 8- and 16-bit palette colour maps |
| `ycbcr-quadrants.tif`, `ycbcr-quadrants-jpeg.tif`, `ycbcr-subsampled.tif`, `ycbcr-subsampled-lzw.tif`, `ycbcr-subsampled-deflate.tif` | YCbCr uncompressed, JPEG-compressed, and subsampled with LZW or Deflate |
| `int16-quadrants.tif`, `float16-quadrants.tif`, `float32-quadrants.tif` | Signed 16-bit and half/single precision float samples |
| `rgba-quadrants.tif`, `rgba16-quadrants.tif` | 8- and 16-bit RGBA |
| `bigtiff-lzw.tif` | A BigTIFF container with 64-bit offsets decodes like a classic TIFF |
| `subifd-levels.tif` | A reduced pyramid level is preferred over the full-resolution directory |

## Coverage gaps

The matrix is a description of tested behavior, not a claim that every supported format has a fixture. These points are not measured by the current suite:

- BMP and ICO are fixture-tested for quadrant colours and an ICO transparent corner. BMP alpha and multi-size ICO entries are not covered.
- AVIF `clap` is fixture-tested for a still image. `imir` and combined `irot`/`imir` follow libavif's documented mapping but are not fixture-tested. ICC is read for the info panel but not converted to sRGB for AVIF pixels. HDR/gain maps and AVIF encoding are not supported.
- AVIF tests and fixtures only run where the native decoder is present. Windows CI builds both x64 and arm64 decoders; macOS and Linux CI build the decoder for the matching architecture. The Windows arm64 DLL is cross-built and PE-checked, and the first hardware run (2026-12-07) showed it faulting during decode, which is why it is not packaged; the release smoke test runs on a native `windows-11-arm` runner without AVIF.
- PNG `eXIf` orientation is applied to pixels and fixture-tested. Interlaced PNG is not covered by a fixture.
- Animated WebP is decoded as an animation and fixture-tested; APNG is still shown as a single frame.
- GIF transparency and BMP alpha are not covered by dedicated fixtures.
- TIFF multi-page files and 12-bit JPEG-in-TIFF are not covered by fixtures; BigTIFF is (`bigtiff-lzw.tif`). The stripped, tiled, pyramidal, planar, CMYK, palette, YCbCr, float and signed/unsigned 16-bit paths are; the grouped table above lists the fixtures that prove them.
- Progressive JPEG and very large JPEGs are not separately tested; CMYK JPEG is (`cmyk.jpg`, `cmyk-tagged.jpg`).
- The 16-bit PNG test checks the reported depth, not the precision of the 8-bit result.
- The format tests run on each host in `build.yml` (Windows, Linux and macOS), but there is no separate per-OS fixture or expected-result matrix.
- Camera RAW fixtures are synthetic containers: the IFD chain, a SubIFD, CR3's boxes, RW2's private tags and a container without a preview are all covered, but no real camera file is committed and there is no per-body expected-result matrix. Eight brands and sixteen real files are recorded in [raw-validation.md](raw-validation.md); the reader covers the four metadata sources (TIF family, RAF, CR3, RW2), while previews inside a MakerNote and the raw frame size of CR3/RAF files are still unread.
- PSD/PSB coverage is the spike scope: RGB/grayscale/CMYK/Lab/Duotone/Multichannel, Bitmap and Indexed composites, raw/RLE/ZIP (8/16/32-bit prediction), `Mtrn` alpha, RGB ICC, 1036 fallback/fast path and metadata, with best-effort truncated image data. CMYK/Lab ICC, 16-bit output precision and 100% tile streaming are not covered; the fixtures are generated at test time rather than committed.
- `tools/testdata/photo-100mp.jpg` and `photo-24mp.jpg` are benchmark images, not format fixtures, and are gitignored.

## Running the format tests

```text
dotnet test AirGlance.sln -c Release
```

To run only the decoder tests:

```text
dotnet test tests/AirGlance.Core.Tests/AirGlance.Core.Tests.csproj -c Release --filter FullyQualifiedName~ImageDecoderTests
```

The test projects copy `tests/Assets` into their output directories, so the fixtures do not need a separate install step. The test suite has no .NET SDK bundled with the repository; use the SDK version from `global.json`.

To run only the RAW tests:

```text
dotnet test tests/AirGlance.Core.Tests/AirGlance.Core.Tests.csproj -c Release --filter FullyQualifiedName~Raw
```

## Related documents

- [Architecture](architecture.md)
- [Shipping AirGlance](shipping.md)
- [Changelog](../CHANGELOG.md)
- [README](../README.md)
