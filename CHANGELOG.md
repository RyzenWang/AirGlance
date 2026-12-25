# Changelog

All notable changes to AirGlance are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [0.8.6] - 2026-12-25

### Added

- Move the current image to the system recycle bin / Trash from the context menu or
  with `Delete` (`⌘⌫` on macOS). The confirmation dialog shows the thumbnail, file
  details and pane, keeps the file unchanged on errors and offers retry. After success
  the next image takes its place, or the previous one when it was the last; dual view
  targets only the active pane. AirGlance never falls back to permanent deletion.
- Minimal mode hides the native window frame, top info chips, window buttons, bottom
  dock, navigation arrows and open side panels while keeping the window geometry and
  image zoom unchanged. Enter it from the dock button, context menu, `M`, or Settings →
  Viewing; `M` / `Esc` exits, the choice is remembered, and the first entry shows a
  2.4-second exit hint. Fullscreen, slideshow, dual view, edit, crop and analysis exit
  minimal mode first.

### Changed

- Style the image context menu like the interaction draft: rounded floating surface
  with soft rounded hover pills, an `AccentSoft` / `Danger` hover for Move to Trash,
  and the same treatment for submenus, shortcuts, toggles and disabled rows across
  light, warm and dark themes.

### Fixed

- Minimal mode no longer shows a black focus rectangle around the image after
  switching images with the keyboard. The full-canvas crop overlay could take
  keyboard focus and draw Fluent's default focus adorner; it now opts out of that
  adorner, and minimal mode also hides the subtle photo-frame stroke.

- The Move to Trash dialog no longer shows Fluent's black focus rectangle around
  the focused destructive button. The button now uses the interaction draft's
  translucent `FocusRing` with the same offset, and the ring hides while the move
  is in progress.

- The blank strip above the folder and file chips, and the margins beside them, now
  drag the Windows window too. Double-clicking that area still maximizes or restores it.

## [0.8.5] - 2026-12-14

### Fixed

- A CMYK PSD no longer renders far too vivid. The spike converted the four planes with
  the ink complement, so every ink became a fully saturated primary; on a press
  photograph the result differs from a LittleCMS conversion by 38 code values on
  average and 58 at worst, which is the "PSD looks more saturated than Photoshop"
  report. Skia has no CMYK colour type, so there is no colour space to hand it;
  instead the bundled CC0 press profile is sampled into an 11^4 table by
  `tools/make-cmyk-lut.py` and interpolated in four dimensions at runtime. The same
  image now lands within 0.2 of LittleCMS on average and 2 at worst.

- A CMYK PSD is now converted through the profile it names. That fixed table was the
  only route, so a document tagged Japan Color 2001 Coated — the working space many
  Chinese and Japanese installs default to — was rendered as U.S. Web Coated (SWOP) v2
  and came out visibly lighter: on a press photograph the two spaces differ by 9.5 code
  values on average and 26 at worst. Skia has no CMYK colour type, so there was nothing
  to hand the profile to; the A2B0 (lut16Type) table is now evaluated directly. Against
  LittleCMS the result is within two code values on Adobe's press profiles. Profiles in
  other ICC forms fall back to the bundled CC0 table, and the information panel says
  which of the two ran.

- A PSD whose colour plates are blank because its artwork lives in spot channels now
  explains itself. Channels past the colour plates are counted in the information panel
  as "Extra channels — N (not composited)", and when the merged composite is blank a
  message says where the artwork is: spot inks, which Photoshop draws as additional inks.
  Spot channels are still not composited; this is only the explanation.

### Added

- Settings → Color → "Assumed CMYK space for files without a profile". A CMYK image that
  carries no ICC profile is converted through an assumed press space; the built-in one is
  CGATS001 (SWOP-like). Photoshop uses its working space instead — Japan Color 2001
  Coated on many Chinese and Japanese installs — and against Photoshop's export of an
  untagged press photograph CGATS001 is off by 6.2 ΔE00 on average and 10.7 at worst,
  while the same file tagged with the user's space lands within 0.8. The setting points
  at an ICC file (for example the Photoshop `JapanColor2001Coated.icc`); untagged PSDs
  and JPEGs are converted through it and the open image is re-rendered at once. The
  profile is read from the user's own file — nothing extra is bundled — and a file that
  is not a lut16Type CMYK profile with a Lab PCS is refused with a message that leaves
  the previous choice in place. Files that carry their own profile are unaffected.

## [0.8.4] - 2026-12-12

### Added

- The file chip reports the source colour mode between the pixel size and the zoom
  — RGB, CMYK, Grayscale or Indexed — so a file whose colours need explaining says so
  before the zoom level. The mode is read from the JPEG frame header, the PNG IHDR or
  the container, and the information panel now lists it for every format rather than
  for PSD alone.

- The dual-view pane headers report it too. A pane is half a window, so its header
  drops the pixel size before the colour mode when the pane is narrow, and shows both
  when the pane has the room; the dual information panel gains the same colour-mode row
  and the same "assumed press profile" marker as the single view.

### Fixed

- A CMYK JPEG that carries no ICC profile no longer renders too vivid. Without a stated
  colour space libjpeg falls back to the ink complement, so pure cyan becomes
  (0, 255, 255) where Photoshop shows (0, 174, 239) in its default press space. The
  viewer now injects a bundled CC0 press profile into an in-memory copy of such a file
  and lets Skia convert through it: measured against LittleCMS on the same fixture, the
  four ink quadrants land within two code values. A CMYK file that states its own
  profile is untouched, and the information panel marks the assumed conversion instead
  of presenting it as the file's own.

- A long animated GIF now opens immediately and plays at its own resolution. A
  354-frame 1120 x 760 GIF took 21.9 s to open and then played 316 x 214 frames,
  because every frame was decoded as a standalone request — each one replaying all
  the frames before it, which is quadratic in the frame count — and the whole
  animation was then downscaled to fit a 24 MP budget. Frames are now composited on
  demand: the codec is opened once and every step tells Skia which frame is already
  in the destination buffer, so one frame costs 0.55 ms and only a single canvas is
  alive, whatever the frame count. Measured on that file: open 32 ms, first frame
  4 ms, a full 354-frame pass 195 ms, and the last frame is pixel-identical to
  Pillow's.

### Changed

- `ImageDecoder.DecodeAnimation` opens a frame stream instead of decoding every frame
  up front, returns an `IDisposable`, and no longer takes a display size. The view
  model and the dual panes hand its ownership to `AnimatedImage`, which keeps a
  bounded cache of the frames the player is near.

## [0.8.3] - 2026-12-09

### Changed

- A neutral light theme is now available alongside the original warm and dark
  themes. In the UI the neutral theme is "Light / 浅色", the original paper
  palette is "Warm / 暖色", and the persisted values are `White` (neutral) and
  `Warm` (paper). The follow-system choice is gone: the theme is always explicit.
  Older settings store `Light` or `System`; both migrate to `Warm`, so existing
  installs keep the warm appearance, while new installs start on Light. The
  neutral palette uses white surfaces, a light neutral canvas and white floating
  chrome (top chips, dock, filmstrip, previous/next arrows and the dual-canvas
  headers). Its coral accent is deepened to `#D1442C`
  so white text on it meets AA. In the neutral theme, photos get a 1 px frame
  with a faint halo in window mode; fullscreen keeps the plain dark canvas and
  the warm theme keeps its frameless photos.
- The window theme button now cycles Light -> Dark -> Warm, and the settings
  dropdown lists the three explicit themes. The warm theme is a custom
  `ThemeVariant` that inherits Light, so stock Fluent controls keep following the
  light palette.
- Overlay chrome colors moved from hard-coded values in `Controls.axaml` and the
  code-built views into `Chrome*` resources shared by the light, warm and dark
  palettes. The warm and dark themes keep their original values.

### Fixed

- The transparency checkerboard setting now has an effect: the viewer binds the
  `CheckerboardEnabled` flag and the checker brushes instead of leaving them
  unset, so transparent images show the themed checkerboard behind them.
- The edit drawer no longer renders at a double margin (top 164 / right 44) or
  overlaps the bottom dock: the panel positions itself at top 82 / right 22 and
  the dock is hidden while the drawer is open.

## [0.8.2] - 2026-12-07

### Added

- Filmstrip images can be selected with Ctrl-click or Shift-click and exported
  together from the context menu. The batch uses the same export dialog and remembered
  options as a single save, writes each copy as `<name>-edited.<ext>` with the usual
  collision suffix, and never overwrites a file.
- Folders can be sorted by EXIF capture date, ascending or descending. Files without a
  capture date fall back to their modification time, and the choice persists as
  `capture` in the settings file.
- Launching with no path reopens the most recent folder that still exists.
- The export dialog remembers the last format, quality, resize mode/value and metadata
  choice. "Save a copy" now uses that dialog and its save-to row instead of a path-only
  dialog, so both save actions read and behave the same.

### Changed

- The release workflow now launches every archive its runner can execute before the
  GitHub release is published. `tools/smoke-test.ps1` extracts the artifact, starts the
  packaged binary with `--bench=startup` and fails the job unless `first_window_ms` and
  `first_frame_ms` are reported. Windows arm64 gets its own job on a native
  `windows-11-arm` runner; every other archive runs on the runner that packaged it.
- `release.yml` can be dispatched manually as a dry run: it packages and smoke-tests the
  six archives, then skips the publish job, so the path can be exercised before a tag.
- Every action is pinned to a commit SHA with its release in a comment (`checkout`
  v7.0.1, `setup-dotnet` v6.1.0, `cache` v6.1.0, `upload-artifact` v7.0.2,
  `download-artifact` v8.0.2). The release token is read-only except in the job that
  publishes the release, and every checkout sets `persist-credentials: false`.
- The Linux CI leg and the release test gate run on `ubuntu-22.04`, the image the
  `linux-x64` archive is built on.
- The Linux desktop entry, the macOS bundle and the MSIX manifest now advertise the same
  core image formats (TIFF, AVIF, SVG and ICO were missing on some platforms), and
  `PlatformMetadataTests` fails when the three files drift apart.
- `tools/bench.ps1` gained `-Warmup`, which discards one start so a cold page cache does
  not bias the first sample, and `-EnforceTargets`, which exits 1 when the 24 MP first
  frame or memory target is missed at any run count.
- The analysis drawer no longer reads the pixels twice: the sharpness/noise pass is
  accumulated during the main histogram loop, and the palette samples 4 096 pixels
  instead of 65 536. On the 24 MP fixture `ImageAnalyzer.Analyze` dropped from 886 ms
  to 840 ms (median of five).
- The dual canvas shares the process-wide preview cache, so a pane revisits a decoded
  file instead of decoding it again, and its filmstrip now goes through the same
  `ThumbnailService` and disk cache as the main filmstrip.
- Windows arm64 archives no longer include the AVIF decoder. The first hardware run of
  the cross-built DLL faulted during decode (`0xC0000005`) while its probe and a
  JPEG-only folder worked, so the arm64 build hides `.avif` instead of shipping a
  package that crashes. Tracked as P0-7; the other platforms are unchanged.
- macOS builds stamp `CFBundleVersion` from the git commit count instead of the fixed
  `1`; `pack.sh` refuses to stamp a build without git history unless
  `AIRGLANCE_BUILD_NUMBER` is set, and the release workflow checks out the full history.
- `global.json` pins the SDK to the 10.0.100 feature band (`rollForward: latestPatch`),
  and the workflows install that version through `actions/setup-dotnet` instead of
  asking for `10.0.x`.
- CI now collects XPlat code coverage from both test projects and uploads the cobertura
  files with the test results.
- The solution is formatted with `dotnet format`, and `build.yml` gained a `Formatting`
  job that verifies it. Import order, the UTF-8 BOM in `ExifReader.cs` and trailing
  whitespace were fixed once.
- CodeQL analyzes the C# code on every push to `main`, on a weekly schedule and on
  demand (`codeql.yml`, `codeql-action` pinned to v4.39.5).
- New tests cover the `ImageLoadService` cache (size key, eviction, clear) and
  `ImageHeaderReader` JPEG details plus the EXIF orientation fixture.

### Fixed

- Unhandled exceptions are appended to `crash.log` in the cache directory and, on the
  UI thread, shown in a message window. A WinExe build has no console, so the previous
  `Console.Error` write left no trace for a crash that happened after launch. The log
  rotates at 1 MiB and the headless test host keeps the old behaviour so a failing test
  cannot be swallowed.
- The wheel now zooms anywhere on the canvas, not only over the image. The canvas
  keeps a 56/42/56/58 px safe-area inset so the chrome never covers a photo, and
  the viewer spans only the area inside it, so a wheel in that band reached the
  canvas border and was dropped: a wide dead ring around a fitted image, and the
  whole band once the dock faded out. The canvas and each dual pane now forward
  their own wheel to the viewer, which keeps the pointer-anchored zoom, the Shift
  pan and the anchor clamp, so a wheel in the margin zooms towards the nearest
  image edge. Crop mode keeps its previous behaviour, and the dock, filmstrip and
  panels keep theirs. Two headless tests cover the single canvas and a dual pane.

## [0.8.1] - 2026-12-03

### Added

- PSD files open as the flattened composite Photoshop stores at the end of the file. The
  layer/mask section is skipped by its declared length, so a 10.6 MB, 185-layer file
  previews in about 70 ms (JIT) without decoding a single layer pixel. This release decodes
  PSD and PSB: RGB, grayscale, CMYK, Lab, Duotone, Multichannel, 1-bit Bitmap and
  8-bit Indexed; raw, RLE and ZIP (8-, 16- and 32-bit ZIP prediction); 32-bit float
  converted from linear to sRGB with clipped highlights; `Mtrn`/`Mt16`/`Mt32` merged
  transparency; RGB ICC profiles converted to sRGB; 1036 thumbnail fallback and fast
  path; colour mode, layer count and DPI metadata; and best-effort truncated image
  data. PSB supports the 300,000 px limit, 8-byte layer lengths and 4-byte RLE row
  counts. CMYK/Lab ICC, 16-bit output precision and 100% tile streaming are not
  supported yet. A PSD/PSB saved without "Maximize Compatibility" reports a specific
  "no merged image" error only when it also has no thumbnail.
- The export dialog can save somewhere other than the original's folder. A Save to row shows
  the destination, Change… opens the system folder picker, and the note underneath states the
  resolved file (`Will save as DSCF0001-edited.jpg (same folder as the original)`). A name
  clash is reported before the export instead of being renamed silently, and a read-only or
  disconnected folder turns the field red and disables Export. The default is unchanged.

## [0.8.0] - 2026-11-30

### Added

- The save-copy dialog names a camera-preview source (`Source: camera preview 427 × 640. The
  copy contains the JPEG the camera stored, not a developed RAW.`) instead of leaving the
  provenance to the info panel.
- `--bench=raw <file>` prints what a RAW container holds: every TIFF directory with its
  size, compression and orientation, the previews the scanner can see, the preview chosen
  for a full view and a thumbnail, and whether the decode succeeded. It exits 1 when no
  preview decoded, and it describes non-RAW files instead of failing, so it can be used as
  a paste-able diagnostic.
- Camera RAW files open through the JPEG preview the camera embedded. `RawPreviewScanner`
  finds it in the TIFF IFD chain or SubIFDs (tags 513/514 or a JPEG strip), in the fixed
  header of a Fujifilm RAF or the boxes of a Canon CR3, and falls back to a bounded scan
  for containers that point at nothing. The preview is decoded with the existing JPEG path
  and IFD0's orientation is applied once, so no demosaicing engine and no extra native
  library are involved and the package does not grow. The preview is chosen for the
  request: a filmstrip tile takes the camera's small thumbnail, a full view takes the
  largest preview.
- The information panel names the source (`NEF (camera preview, 2 embedded)`) and reports
  the preview's own size rather than the sensor size. A container without a readable
  preview reports that specifically instead of "unsupported format".
- `.dng`, `.cr2`, `.cr3`, `.nef`, `.arw`, `.raf`, `.orf` and `.rw2` join the supported
  extensions, so RAW folders no longer look empty. The "skipped files" notice now mentions
  only HEIC.
- Every brand below opens through its preview, checked against one real file each: Canon
  CR2 and CR3, Nikon NEF, Sony ARW, Pentax DNG, Olympus ORF, Panasonic RW2 and Fujifilm
  RAF. Fit-window decodes take 93-216 ms; the previews the cameras wrote range from
  1616 x 1080 to 6048 x 4032. The evidence, and the eight defects the real files exposed,
  are recorded in `docs/raw-validation.md`. Two large bodies were added later: a 61 MP
  Sony A7R IV embeds a 1616 x 1080 preview and a 102 MP Fujifilm GFX 100 embeds
  4000 x 3000, so neither reaches the 32 MP cap and both report the preview size rather
  than the sensor size. `--bench=raw` now prints the peak working set of the decode.

### Changed

- Camera previews are decoded from memory through `SKCodec.Create(SKData)` instead of being
  written to a temporary file first, so a RAW file leaves nothing on disk. The earlier
  workaround existed because a scaled codec over a managed stream crashed on a Canon CR2
  preview; `SKData` decodes the same bytes safely. The preview cache directory, its size
  report, its pruning and its "clear cache" wiring are gone with it.
- Filmstrip thumbnails decode on up to four workers instead of one. A camera RAW thumbnail
  costs about 28 ms (the only preview a large body embeds is a multi-megabyte JPEG), so the
  first eight thumbnails of a RAW folder take 77 ms instead of 287 ms, measured with
  `--bench=scan`, which now prints `thumbnail_parallel_ms` next to `thumbnail_ms`.
- A camera preview larger than the 32 MP raster budget (61 and 102 megapixel bodies) is
  decoded at the largest scale that fits it instead of allocating 250-400 MB for a full
  raster. The bitmap keeps the preview's true source size with a scale below 1 and the info
  panel names the cap.

### Added

- The information panel shows the raw frame next to the preview size when the difference
  explains the softness: the A7R IV previews 1616 x 1080 of a 9600 x 6376 frame and the
  E-3 previews 1600 x 1200 of a 3720 x 2800 frame, while a 1 % difference (D3X, Q-S1) stays
  hidden because it means nothing. CR2 keeps the frame size in the Canon header and
  CR3/RAF/RW2 do not state it in an IFD, so those report none.
- `--bench=raw <folder>` prints one line per RAW file (up to 24): preview size, raw frame and
  decode time. The single-file report also gained the `frame:` and `exif:` lines.
- Camera RAW files report their EXIF in the information panel: camera, lens, exposure time,
  f-number, ISO, focal length, exposure bias and capture time. TIFF-family containers are
  read from IFD0 plus the Exif sub-IFD with seeks, so a 100 MB file is never loaded;
  Fujifilm RAF has no IFD but its preview's Exif APP1 segment is parsed by the same reader
  the JPEG path uses. Canon CR3 keeps the same data in CMT1/CMT2 boxes and Panasonic RW2
  keeps its ISO in a private IFD0 tag; both are read. All sixteen real samples report a full
  block, recorded in `docs/raw-validation.md`.

### Fixed

- The macOS CI flake is fixed rather than retried. `LocalizationService.Apply` and `Dispose`
  touched `Application.Current.Resources.MergedDictionaries` from the calling thread, and the
  localization tests are plain `[Fact]`s, so they reached Avalonia from an xunit worker
  thread: `InvalidOperationException: Call from invalid thread` inside the headless session,
  which then failed the next Avalonia test with a `PushFrame` `PlatformNotSupportedException`.
  Seen three times, always on macOS. The tests run on the headless UI thread now and the
  service posts the dictionary update when it is called from elsewhere; two regression tests
  apply and dispose from a background thread.
- A CR2 file crashed the process when opened as a fit-window view. Two causes: the sensor
  image is a *lossless* JPEG (SOF3) that starts and ends like a normal one, so the strip
  scan accepted 19 MB of raw data as the preview; and decoding a selected preview from
  memory through a scaled `SKCodec` over a managed stream killed the process outright.
  Only SOF0/SOF1/SOF2 frames are accepted now, and the preview is written once to a cache
  file and decoded through the ordinary JPEG path.
- CR3 and ORF previews reported `IncompleteInput` because the length was measured by
  searching for the end marker from the preview's start, which stopped at an embedded EXIF
  thumbnail's end. The scanner walks the marker segments and looks for the end marker only
  in the entropy-coded data.
- Olympus ORF and Panasonic RW2 were reported as "not a TIFF container" (their magic number
  is 0x4F52 and 0x0055), and Sony and Panasonic previews reported 0 x 0 because those
  containers omit the size tags. Both are handled, with the size filled from the JPEG frame
  header.

### Performance

- Measured on the 0.8.0 NativeAOT `win-x64` build of the release commit, same machine and
  scripts as the 0.7.3 series. 24 MP JPEG: 234.0 ms first window, 252.1 ms first frame,
  57.7 ms decode, 66.9 MB peak working set (medians of 10 runs). 100 MP fit window: 299.3 ms
  first frame, 76.6 MB peak (5 runs). 100 MP at 100%: 127.1 MB peak and steady, 400 MB tile
  file (3 runs). The RAW work does not touch the startup path or the JPEG decode path, and
  every number is inside the previous series.
- Filmstrip thumbnails decode on up to four workers. A camera RAW thumbnail costs about 28 ms
  because a large body's only embedded preview is a multi-megabyte JPEG, so the first eight
  thumbnails of a RAW folder take 77 ms instead of 287 ms, measured with `--bench=scan`.

## [0.7.3] - 2026-11-30

### Added

- A folder can be ordered by modification date, file size or file type as well as by
  name, each ascending or descending. The order is one settings string, the context menu
  marks the current choice, and two files that tie on the key fall back to the natural
  name order so the filmstrip stays stable.
- The last ten opened folders are offered in the context menu, with the full path as a
  tooltip and an item to clear the list. They are stored as paths in `settings.json`;
  there is still no library or database.
- `Ctrl+F` jumps to a file by typing its name: the view steps to the first match as the
  prefix grows, Backspace widens it, Escape or Enter ends the search.
- Fit height joins the zoom presets on key `3`, and a new "keep zoom when switching
  images" setting preserves an explicit zoom or manual factor across navigation instead
  of refitting every image.

### Performance

- Re-measured on the 0.7.3 NativeAOT build, same machine and scripts as the 0.7.2 series:
  254.8 ms first window, 272.7 ms for a 24 MP first frame, 56.8 ms decode and 68.1 MB peak
  working set (medians of five runs). The new shortcuts and menus do not sit on the startup
  path, and the numbers are inside the 0.7.2 spread.

## [0.7.2] - 2026-11-27

### Changed

- A 100 MP JPEG opened at 100% no longer needs a full-resolution raster. The tile writer
  streams the encoder's scanlines into the tile file one band at a time, so peak memory is
  the band buffer plus one tile instead of 400 MB of RGBA: **478 MB → 128 MB** on the same
  fixture and script. Files that need the transposed source (an EXIF rotation), formats
  without scanline decode (PNG, WebP and ICO, where SkiaSharp answers `Unimplemented`) and
  any edit still take the raster path, and the streamed tiles are byte-for-byte identical
  to the ones the raster writer produces.
- SkiaSharp 4.150.1 → 4.157.0, Avalonia 11.3.22 → 11.3.23, Svg.Skia 5.2.3 → 5.2.4 and
  Microsoft.NET.Test.Sdk 17.14.1 → 17.14.2. The SkiaSharp move replaces the native library
  (12.3 MB → 13.2 MB) and the portable archive grows by about 0.4 MiB; every format was
  decoded again through the packaged binary, and the row-by-row capability matrix is
  unchanged, so the streamed tile writer's format gate still holds.

### Fixed

- A TIFF with an orientation tag reported the stored size instead of the displayed one: an
  80 × 40 file rotated by the tag drew as 40 × 80 but said "80 × 40" in the status bar, with
  a scale of 0.8 instead of 1. The TIFF full decode now passes the oriented source size,
  which is what `DecodedBitmap.SourceWidth` documents and what the Skia path already did,
  and the preview wrapper applies the oriented pair as well.

### Internal

- One implementation for the two TIFF decoders. `TiffCodec` owns the byte readers, the tag
  helpers, the sample-to-BGRA switch, the raw layout enum and the 204-line format-detection
  ladder that `TiffPreviewDecoder` and `TiffRegionReader` had each carried. About 1030
  duplicated lines were already drifting: one copy used a single 32-bit store per pixel and
  the other four byte stores, three enum members were spelled differently, and only one copy
  handled `YCbCrSub8`. The preview decoder went 2688 → 2160 lines, the region reader
  1847 → 1342.
- The three largest classes were split across files with no behaviour change: `MainWindow`
  2886 → 407 lines plus six files, `DualCanvasView` 2146 → 616 plus five, and `ImageDecoder`
  1557 → 579 plus one file per format. The tile-file write side moved to `TileFileWriter` so
  the on-disk format is described in one place instead of next to the LRU cache and the
  async loading.
- 26 new tests: the command-line parser (ten cases over flags, `--`, precedence and missing
  or unsupported paths), the localization catalog (placeholder parity, every key resolving
  in both languages, `Format` substitution) and a probe that records which formats SkiaSharp
  can decode row by row.

### Documentation

- The coverage-gap list in `docs/formats.md` matches the fixtures again, `shipping.md` no
  longer claims the archives omit `LICENSE` and `THIRD-PARTY-NOTICES.md` (in either
  language), `architecture.md` names both feeders of the tile cache and stops claiming a
  nearest-neighbour downscale, `performance.md` labels the 0.7.0 numbers as the post-tag
  Store package rather than the release archive, and the three design documents have their
  dead high-contrast requirements struck through.
- The 100% zoom figures were re-measured instead of inherited: on the 0.7.1 binary the peak
  was 478 MB (previously quoted as 464), steady 109 MB (previously 125) and the tile file
  400 MB.

### Performance

- Re-measured on the 0.7.2 NativeAOT `win-x64` build of the release commit, same machine and
  scripts as the 0.7.1 series. 24 MP JPEG: 256.4 ms first window, 272.9 ms first frame,
  57.7 ms decode, 63.6 MB peak working set (medians of 10 runs). 100 MP fit window: 323.3 ms
  first frame, 77.4 MB peak (5 runs). 100 MP at 100%: 128.3 MB peak and steady, tile file
  400 MB (3 runs). The medians sit within the run-to-run spread of the 0.7.1 series, which
  is what the SkiaSharp bump predicted; README and `docs/performance.md` carry the numbers.
  The published Windows x64 archive is 22.19 MiB, 0.39 MiB larger than 0.7.1, which is
  the SkiaSharp native library and not packaging drift.

## [0.7.1] - 2026-11-25

### Changed

- HEIC and camera RAW files are no longer silently invisible. Supported formats still
  drive the list, but opening a folder now says how many recognised-but-undecodable
  files it skipped, and dropping one names the missing decoder (`HEIC`, `RAW`) instead
  of reporting a generic unsupported format.

- Prepared the Microsoft Store package `1.0.2.0` (app 0.7.0), replacing
  `1.0.1.0` (app 0.6.0). It is x64-only, includes the AVIF decoder and the
  analysis drawer, and has a refreshed Store screenshot set based on the
  README images and `docs/design/assets/sample-photo.jpg`; see
  `packaging/msix/STORE-UPDATE-0.7.0.md`.

### Added

- Single-instance forwarding. A second launch hands its path to the running window
  through a local named pipe and exits instead of opening another process. The mutex
  and the pipe are keyed by a hash of the settings directory, so an isolated test,
  benchmark or portable copy never forwards into a normal session; there is no window
  activation, so the existing window is raised by the user.
- Animated WebP plays and loops. `ImageDecoder.DecodeAnimation` gated on a `.gif`
  extension from a time when GIF was the only animated format, while `SKCodec`
  exposes WebP frames, disposal, blend rules and delays through the same API; the
  gate is gone and the frame count decides. APNG remains a single frame.

### Removed

- The high-contrast theme, which never applied. `HighContrast.axaml` had no
  `x:Class`, so `HighContrastPalette`'s `AvaloniaXamlLoader.Load(this)` could not
  resolve the compiled XAML, `ThemeService` swallowed the failure, and
  `IsHighContrast` had writers but no readers. The palette, its class and the
  `ThemeService` bookkeeping are gone, and the README no longer claims the system
  contrast setting is honoured. Light, dark and follow-system are unchanged.

### Fixed

- A corrupt image no longer takes the previous and next buttons with it. Navigation
  was gated on the current file having loaded and on no overlay being visible, so the
  error card for an unreadable file hid the only mouse route past it; the arrow keys
  happened to keep working, which made the window look half-dead. The arrows now
  follow the folder rather than the file, stay hit-testable above the card, and are
  brought back when the chrome had already faded because the step came from the
  keyboard. A single-image folder shows no arrows, since there is nowhere to go.
- PNG files with an `eXIf` orientation are no longer displayed sideways. Skia reports
  no encoded origin for PNG, and the decode path used only that origin; it now falls
  back to the orientation the managed reader parses. `orientation-6.png` covers it.
- BigTIFF decodes. The format was documented as outside the support contract but
  LibTiff already handled it; `bigtiff-lzw.tif` turns that into a tested claim.
  BMP and ICO gained fixtures as well, and `icc-exif.webp` covers WebP's `ICCP` and
  EXIF metadata, which were parsed but untested. All six come from
  `tools/make-extra-fixtures.py`.
- The window caption no longer shows two garbled characters where the em dash
  belongs. Two of the five caption sites carried text damaged by a GBK round trip
  (`U+95C2` followed by `?`); they all go through `L.WindowTitleFormat` now, a key
  that existed but had no caller. The no-path error state also stops producing
  `AirGlance — AirGlance`: it clears the file name like the empty states do.
- Opening an AVIF with a clean aperture no longer crashes the process. The native
  shim passed `NULL` as the diagnostics buffer to
  `avifCropRectFromCleanApertureBox`, which calls `avifDiagnosticsClearError`
  unconditionally, and that helper writes through the pointer without a `NULL`
  check. Every `clap` file therefore faulted with an access violation while its
  metadata was read.
- AVIF files with a clean aperture decode at all. The decode buffer was sized from
  the `clap` crop while the native decoder writes the whole coded frame and
  requires capacity for it, so even past the crash such a file paid for a full AV1
  decode and then reported itself as corrupt. `CropManaged`/`CropUnmanaged` were
  unreachable behind that failure and now trim the frame as intended. The new
  `tests/Assets/clap.avif` fixture (1440 × 900 coded, 1438 × 898 displayed) covers
  both faults and compares the crop against the uncropped frame.
- The information panel no longer claims a colour conversion for TIFF. LibTiff
  returns the stored samples, but `IccAppliedToPixels` defaulted to true, so an
  Adobe RGB or Display P3 TIFF was labelled `… → sRGB` without any conversion.
  Both TIFF metadata paths now report the profile name alone, as the AVIF path
  already did.
- The dual-view chrome timer stops when the chrome fades instead of firing every
  2.5 s for the rest of the session against a hidden control.
- `DecodedBitmap` validates its pixel buffer with long arithmetic, so an image
  above roughly 536 megapixels can no longer wrap `width * height * 4` past the
  guard.

### Documentation

- Added `docs/optimization-backlog.md`: the result of a full static audit of the
  code, tests, CI, packaging and docs, with priorities, evidence and acceptance
  criteria. It records the fixes above and the work left behind them.

### Performance

- Re-ran the full benchmark on the published 0.7.0 Windows x64 binary with an
  empty settings directory (default fit window). 24 MP JPEG: 250.5 ms first
  window, 415.7 ms first frame and 88.1 MB peak working set (medians of 10
  runs). 100 MP fit window: 341.4 ms first frame. 100 MP at 100%: 464.3 MB peak
  and 125.3 MB steady working set. The window content now costs about 46 ms
  (`window-ctor-ui`, 14 ms at 0.3.0) as the chrome grew. README, the performance
  notes and the architecture note carry the new numbers.

## [0.7.0] - 2026-11-23

### Added

- A read-only analysis drawer opened from the canvas context menu. It shows
  luminance/RGB/hue/saturation histograms with hover readout, clipping shares and
  tone zones, a palette with average colour, an eyedropper with pinned samples and
  viewer markers, sharpness/noise/JPEG/exposure estimates, and image data. It is
  single-image only and offers no copy, export, A/B or folder analysis. Pixel work
  lives in Core `ImageAnalyzer`; JPEG quantization/subsampling parsing was added to
  `ImageHeaderReader`. Twelve Core tests and nine App interaction tests cover it.
- The `Analyze` submenu keeps the default Fluent menu styling and adds no shortcut;
  analysis is disabled while editing or in fullscreen, closes when dual view or the
  information panel opens, and is hidden in fullscreen (restored on exit).

### Changed

- Prepared the Microsoft Store package `1.0.1.0` (app 0.6.0), replacing the
  previous `1.0.0.0` (app 0.4.1) submission. It is x64-only and includes the
  AVIF decoder; see `packaging/msix/STORE-UPDATE-0.6.0.md`.

### Documentation

- The five analysis screenshots (histogram, RGB, colour, dark and the context
  menu) were recaptured. They were the only screenshots of the set made from
  `andromeda.jpg`, a photograph, while every other screenshot uses
  `docs/design/assets/sample-photo.jpg`; that mismatch is also why each file was
  1.4-1.7 MB against 53-185 KB for the rest. They now use the standard sample
  image and match the set at 166-198 KB each, which takes the five from 7.1 MB to
  931 KB and the README image payload from 3.7 MB to 1.3 MB.

## [0.6.0] - 2026-11-20

### Added

- AVIF still-image decoding on Windows x64/arm64, macOS x64/arm64 and Linux
  x64/arm64 through a bundled libavif 1.4.2 + dav1d 1.5.5 native shim. The first
  frame is decoded to 8-bit premultiplied BGRA with alpha, 10/12-bit source
  depths, `irot`/`imir`, clean aperture and ICC/EXIF metadata. The decoder is
  built by `native/avif/build.ps1`, `build-win-arm64.ps1` or `build.sh` and
  shipped as `airglance_avif.dll`, `libairglance_avif.dylib` or
  `libairglance_avif.so`; builds without it hide `.avif` instead of advertising
  an unopenable format.
- AVIF fixtures and tests for still images, alpha, 10-bit/`irot`, ICC/EXIF,
  animation first-frame behavior, one-pixel images and corrupt input.
- Dark-mode interaction pass for the edit drawer, crop mode and export dialog.
  Selected chips use a warm accent-soft surface, primary hover/pressed states
  use explicit accent colors, and the export dialog now follows the dark theme
  instead of its former static light palette.

### Changed

- The Windows packaging script builds the AVIF decoder for both x64 and arm64
  before publishing; `pack.sh` does the same for macOS and Linux. CI builds it
  on every test OS before the test pass and in all release jobs. The Windows
  arm64 decoder is cross-built with LLVM from the x64 host, has no x86 SIMD and
  no hardware run is recorded.
- Code-built edit, crop and slider controls resolve their brushes from the
  current theme; the crop overlay redraws when the theme changes.

### Fixed

- Cancelling the export dialog no longer drops the crop state; the crop canvas,
  region, aspect and toolbar remain until an export completes.
- The Linux AVIF build locates `libdav1d.a` and `libavif.a` in multiarch
  `lib/<arch>` directories instead of assuming `lib/`.
- The Windows libavif build now pins `CMAKE_C_COMPILER=cl`, so release CI uses
  MSVC even when Strawberry GCC is earlier on `PATH`.

### Documentation

- README and format/architecture/shipping notes describe the AVIF decoder on
  Windows x64/arm64, macOS and Linux, including the LLVM cross-build for Windows
  arm64 and the lack of a Windows arm64 hardware run.
- README now links the live Microsoft Store listing at the top and in Install;
  the Windows x64 section recommends the Store build and keeps the portable
  archive for offline and arm64 use. Shipping notes record the live listing.
- README and shipping notes report 0.6.0: current download names, AVIF support,
  dark-mode coverage and the 20.85 MiB local AOT package. Startup performance
  stays labelled as the last full 0.3.0 run because it has not been
  re-benchmarked.
- Added the dark-mode interaction design board and specification under
  `docs/design/`.
- Removed the unused NetVips package pins from `Directory.Packages.props`.

## [0.5.0] - 2026-11-20

### Changed

- Removed the NetVips/libvips native payload. TIFF decoding uses LibTiff only,
  edit exports use SkiaSharp, and the AOT package drops from 27.72 MB to
  20.01 MB. AVIF and the libvips TIFF fallback are no longer available.

### Added

- Managed preview and 100% region reading for large TIFFs, including stripped,
  tiled, pyramidal and planar layouts. The LibTiff.NET path replaces the old
  libvips thumbnail/region implementation.
- TIFF formats: planar RGB (8/16-bit), planar CMYK (8/16-bit), planar RGBA
  (8/16-bit), float16/float32 RGB and gray, signed 16-bit RGB and gray, 16-bit
  palette, tiled planar, and compressed subsampled YCbCr.
- Non-destructive Edit drawer for rotate, flip and crop. The original file is
  never modified; Cancel restores the previous view and Reset clears the session.
- Export copy dialog with JPEG/PNG/WebP, quality, original/long-edge/fit-within
  resizing, filename and folder selection. Exports are written by the managed
  SkiaSharp exporter.
- Interactive crop overlay with eight handles, free and fixed aspect ratios,
  rule-of-thirds guides, and normalized source coordinates so the export matches
  the on-screen frame.
- Edit entry in the dock immediately left of Fullscreen, plus Ctrl+E. Editing is
  disabled for proxy-only images, tiled images and dual view.

### Fixed

- Large TIFF 100% viewing no longer stops on a blurry proxy or leaves the
  region-loading prompt visible. A proxy upgrade or viewport preview that finishes
  after region mode starts no longer replaces and clears the live tile source.
- Zooming back from 100% to fit no longer requests thousands of offscreen region
  tiles or leaves the centered loading prompt on screen. Region tiles are only
  drawn at region scale; the proxy is used below that threshold.

## [0.4.1] - 2026-11-19

### Added

- Frame-synced zoom animations for the wheel, toolbar, keyboard and double-click
  zoom transitions. Zoom interpolates in log space with ease-out timing, preserves
  the pointer anchor, and retargets cleanly during a wheel burst.
- AVIF still-image decoding through the bundled libvips native codec. The first
  frame is shown; HEIC remains unsupported because its HEVC codec is not bundled.

### Changed

- Project and documentation metadata now report 0.4.1.

### Fixed

- The shortcut panel now matches the current mouse and keyboard behavior:
  wheel zoom, Shift+wheel panning, drag panning, animated zoom presets, and the
  dual-view D/Tab/X/Shift+F10/right-click actions.

## [0.4.0] - 2026-11-18

### Added

- Large TIFF preview and 100% region viewing through NetVips. TIFFs above the
  managed decoder threshold get an 8192 px proxy, then 512 px region tiles above
  the proxy's native scale. Files that libvips cannot open still fall back to a
  clear unsupported/too-large message.
- Side-by-side dual-canvas mode in the same window. Press `D` or click the split-view
  button in the dock to enter or leave it. The left canvas keeps the current image,
  the right canvas opens the next image in the same folder, and each canvas keeps
  its own folder, image and navigation state.
- Independent A/B folders. Drop a folder or image on either canvas, or click its
  folder chip, to open a different folder on that side without moving the other one.
- Active-canvas model. Click a canvas or press `Tab`; the dock, arrow keys, wheel,
  information drawer and filmstrip target the active canvas. The active canvas has a
  2 px identity border and a badge ring; the inactive canvas is not dimmed and shows
  the original image. There is no top line or text label. `X` swaps the two canvases,
  and the divider can be dragged between 25% and 75% (double-click resets 50/50).
- A pane-specific right-click menu. Right-clicking a canvas activates that side first,
  then offers Open folder…, Open image…, Show in folder, Copy image/path, Swap A/B and
  Exit dual view; folder/image actions target only the clicked canvas.
- A fixed 50/50 split filmstrip: the left half lists A's folder, the right half lists
  B's folder, with independent scrolling and selection. An empty half shows only its
  A/B badge (no text, button or placeholder); the filmstrip is disabled when both
  sides are empty. The information drawer keeps its A/B tabs.
- Per-canvas previous/next capsules above each image. Each pair targets only its
  canvas; the inactive pair is at 60% opacity but remains clickable. The pair is
  hidden for an empty or single-image canvas.
- The right pane header reserves a fixed 46 px page-counter slot and caps the file
  chip at 340 px. Folder names use 12 characters; file names use 8 characters at the
  default tier (14 wide) with the extension kept. Dimensions and zoom stay visible at
  1240 px, and hovering the folder/file chips shows their complete names.
- The pane menu's primary item no longer keeps a permanent hover-like fill; hover
  is applied only while the pointer is over an item.
- Shared 30 × 30 A/B badges across the pane headers, dock, filmstrip halves and the
  pane menu; the filmstrip header uses a fixed 30 px row with vertically centred
  badge, folder name and count.
- Empty-canvas state with folder and image actions, pane-local loading and error
  states, drag/drop, per-canvas fit/zoom/pan, animated GIF playback and the existing
  decoder formats (including TIFF and SVG).
- `Esc` closes the pane menu, then the information drawer or split filmstrip, then
  exits fullscreen, then leaves dual view. Dual view keeps both canvases in fullscreen.
- Localized pane-menu items, filmstrip empty states and empty-canvas strings in English
  and Chinese.

### Changed

- The dual-canvas design at `docs/design/dual-view-v2.md` is implemented; the v1 and
  v2 interactive HTML prototypes remain available for comparison.
- The window-caption controls are now a root overlay so they remain available in
  dual view while the single-view chrome is hidden.

### Notes

- Dual view is a viewing mode. Per-canvas rotate/flip, save-copy and slideshow are
  deferred; copy (`Ctrl+C`) copies the active preview. Two 100 MP images at 100%
  simultaneously are not supported; each pane loads a bounded preview.
- Pair stepping and physical dual-monitor windows are not part of this release.

## [0.3.0] - 2026-11-18

### Added

- TIFF support through LibTiff.NET. The first page is decoded, the TIFF orientation
  tag is applied, alpha is preserved, and LZW, Deflate and JPEG-compressed TIFFs are
  covered by fixtures. 16-bit sources are reported as 16-bit and displayed at 8-bit.
- TIFF raw decoding feeds the existing tile cache so very large TIFFs can use the same
  512 px tile path as other large images.

### Changed

- `.tif` and `.tiff` are now supported extensions; TIFF is no longer in the
  unsupported matrix. CMYK, multi-page files, BigTIFF and exotic compression variants
  remain outside the first-page support contract.
- The portable package now carries BitMiracle.LibTiff.NET 2.4.660.

### Performance

- NativeAOT `win-x64`: 24 MP first window 222.0 ms median, first frame 424.7 ms;
  peak working set 84.5 MB.
- 100 MP fit-window first frame 327.0 ms; 100 MP at 100% peaks at 457.6 MB and
  settles at 88.2 MB working set.

## [0.2.0] - 2026-11-18

### Added

- Animated GIF playback. Every frame is composited with GIF disposal and blend
  rules, delays are honoured, and playback loops in the viewer. Frame memory is
  capped at 24 million pixels for long animations.
- SVG support through Svg.Skia. Static SVGs are rasterized at the requested display
  size, keep a transparent background, and appear in the folder list, open dialog and
  thumbnails like other images. CSS is rendered; JavaScript is not executed.
- The information panel reports the frame count for animated GIFs.

### Changed

- The supported format list now includes `.svg`; SVG is no longer in the unsupported
  matrix. Animated WebP and APNG remain still images.
- The portable package now carries Svg.Skia and HarfBuzzSharp 14.2.0; the Windows x64
  zip grows from 15.55 MB to 20.24 MB, still under the 30 MB budget.
- The overlay chrome now follows the measurements in the interaction prototype:
  18 px top-bar margins, 38 px chips, a 52 px dock with 38 × 40 buttons and 18 px
  icons, 46 px circular navigation at 72% resting opacity, a 570 px empty card and
  a 138 px filmstrip with its heading row.
- Icons moved to one 24 × 24 design grid and are scaled by a new `IconPath` control,
  so every glyph is centred in its box instead of drifting to the bottom-right and
  clipping when the box is smaller than the artwork.
- The window chip has four buttons again, including a light/dark toggle; the file
  chip is centred on the window; the fullscreen hint and canvas backdrop gradient
  are back; shadows sit under the chips, dock, filmstrip and info panel.
- The filmstrip gained its heading row, inset filename labels and dimmed non-current
  thumbnails. Below 900 px the folder chip hides and the file chip narrows.
- The wheel now zooms around the pointer; paging stays on the arrow keys,
  `PgUp` / `PgDn`, `Space` / `Backspace` and the edge buttons. `Shift + wheel`
  pans sideways.
- Fit window has its own frame-in-frame icon instead of sharing the fullscreen
  corner brackets, and the theme button swaps between a sun and a moon and names
  the theme it switches to.
- Dialogs share the shell's chrome: Settings, Save a copy, Shortcuts and message
  dialogs drop the native title bar for a draggable header and a close button.
- Primary, secondary and link buttons now centre their label vertically; previously
  the content presenter stretched the text and left it sitting high in the button.

### Documentation

- Every Markdown file under `docs/` now has a reciprocal language switch. Added
  Simplified Chinese translations for the architecture, format, performance and
  shipping docs, and an English version of the interaction design.
- Section 8 of the interaction design records the geometry pass and refreshed
  screenshots for the default, filmstrip, info, empty, dark and fullscreen states.

### Performance

- NativeAOT `win-x64`: 24 MP first window 227.1 ms median, first frame 404.9 ms;
  peak working set 82.4 MB.
- 100 MP fit-window first frame 358.6 ms; 100 MP at 100% peaks at 457.4 MB and
  settles at 87.9 MB working set.

## [0.1.3] - 2026-11-17

Interaction overhaul. The image now owns the whole window, and the controls float over
it instead of reserving fixed rows.

### Changed

- The window chrome is an overlay: top folder/file chips, a centered bottom dock with
  zoom, fit, 1:1, rotate, info, filmstrip, slideshow, fullscreen and settings, and
  left/right navigation buttons.
- Controls fade out after 2.5 seconds of idle and return when the pointer moves.
- The filmstrip is a bottom overlay drawer, collapsed by default; it no longer shrinks
  the image. The information panel is a right overlay drawer. The two panels are
  mutually exclusive.
- The empty/error state is a card with Open folder / Open image actions and keyboard
  hints.
- Mouse wheel browses previous/next; `Ctrl/Cmd + wheel` zooms at the pointer. The wheel
  accumulates small trackpad deltas so one gesture does not skip several images.
- `Left`/`Right` always browse; panning is drag or `Shift + wheel`. `Esc` closes an open
  panel or leaves fullscreen instead of closing the window. `F` toggles fullscreen in
  addition to `F11`.
- Fullscreen uses a chrome-less black canvas; moving the pointer reveals the dock.

### Performance

- NativeAOT `win-x64`: 24 MP first window 195.3 ms median, first frame 325.5 ms.
- 100 MP fit-window first frame 300.8 ms; 100 MP at 100% peaks at 454.8 MB and settles
  at 83.4 MB working set.

## [0.1.2] - 2026-11-17

Memory patch for very large images at high zoom. A 100 MP JPEG at 100 percent now keeps
only the visible tiles in memory instead of a full-resolution bitmap.

### Changed

- Images at or above 40 megapixels use a file-backed tile cache when the full-resolution
  view is requested. The decoded pixels are written once to a temporary tile file, the
  unmanaged full decode is freed, and the viewer draws 512 px tiles from the file.
- 100 MP at 100 percent: peak working set is 452.4 MB (was 842.0 MB), steady working set
  is 83.0 MB (was 836.1 MB), private bytes 54.5 MB. The temporary tile file is about
  400 MB while the image is open.
- Rotate and flip at 100 percent rebuild the tile cache from the original file instead
  of materialising a full bitmap. Peak memory stays at the tile-write level.
- PNG and other codecs that ignore a requested preview scale are downsampled in software
  for the fit-window preview, so a large PNG does not keep a full image just to show fit.
- Clipboard copy from a tiled image decodes a full-resolution bitmap on demand; saving a
  copy and encoding already used the original file.

### Fixed

- The status bar multiplication sign is written as U+00D7 instead of a mojibake
  character on systems where the source file was edited with a legacy code page.
- Abandoned tile files older than one day are removed at startup.

## [0.1.1] - 2026-11-17

Performance patch. The first frame is now inside the 0.1 budget on the reference machine.

### Changed

- MainWindow chrome is built in C# instead of XAML. The first XAML window load cost about 370 ms of the ~550 ms startup; the code-built window constructs the same layout in about 30 ms. Panel and context-menu XAML still load after the first frame.
- The window icon is decoded after the first frame instead of during window construction.
- Published 24 MP first frame is 299.4 ms median (was 665.0 ms); first window is 186.0 ms median (was 542.8 ms). See `docs/performance.md`.
- Version is 0.1.1.

### Fixed

- Status-bar separators rendered as the wrong character on some systems.
- Hidden files beginning with a dot are skipped on Unix (`FolderScanner`).

## [0.1.0] - 2026-11-17

First public release. AirGlance opens one folder at a time and shows one image at a time.

### Added

- Open an image from the command line, from drag and drop, or with `Ctrl+O`. Open a folder with `Ctrl+Shift+O`.
- Folder browsing with top-level scanning, natural file-name sorting, a filmstrip, previous/next navigation and wrap-around at both ends.
- Zoom modes: fit window (capped at 100 percent), fit width, actual size (100 percent) and manual zoom. Mouse wheel zoom is anchored at the pointer; Shift+wheel pans horizontally; pinch zoom and double-click toggling are supported.
- JPEG, PNG, WebP, BMP, GIF and ICO decoding. GIF displays its first frame only.
- EXIF orientation 1–8 is applied to JPEG images. Embedded ICC profiles in JPEG, PNG and WebP are converted to sRGB. The info panel reports the source profile and the conversion target.
- Display-only rotate clockwise/counter-clockwise and horizontal/vertical flip. Edits never modify the original file.
- Save a copy as JPEG, PNG or WebP with a size estimate. A new file is always created; existing files are never overwritten. JPEG copies flatten transparency onto white.
- Copy the displayed image or its file path to the clipboard.
- Fullscreen mode, a slideshow with 3, 5 or 10 second intervals, an information panel with EXIF/ICC/file data, and a keyboard shortcut reference.
- English and Simplified Chinese UI with a live language switch. No restart is required.
- Light, dark and system themes. The system high-contrast palette is layered on top, and the system accent is used for marks.
- Settings for language, theme, sort order, slideshow interval, checkerboard, remember-zoom, zoom mode, window size and window state. Settings apply immediately and are saved automatically.
- A 160 px thumbnail cache with a 30-day cleanup and a clear-cache command.
- `--bench=startup`, `--bench=decode` and `--bench=scan` benchmark modes, plus `--help`, `--version` and `--` option termination.
- `tools/bench.ps1` for repeated startup runs, median/p95 summaries and optional JSON output.
- Opt-in startup timing marks through `AIRGLANCE_STARTUP_TRACE=1`.

### Changed

- Images open with a screen-sized preview. The CLI target is preloaded while the window is being built. A full-resolution decode is requested only when the visible zoom exceeds the preview's scale by 15 percent; at 100 percent it is requested unless the preview is already at 99 percent scale or higher.
- Windows uses Avalonia's software compositor by default for faster startup; `AIRGLANCE_GPU_RENDER=1` opts into the GPU path.
- Fit window and fit width never enlarge an image past 100 percent.
- Display edits are non-destructive. Saving a copy re-decodes the full image, applies the current edit and writes a new file.
- No network access, telemetry, analytics or update check. Settings and thumbnails stay on the local machine.

### Known issues

- HEIC, AVIF, RAW, TIFF and video are not supported. Animated GIF is limited to its first frame; there is no animation playback.
- A 100 MP image at 100 percent requires a very large full-resolution decode: about 400 MB for the BGRA pixels and another 400 MB for the Avalonia bitmap, with additional copies during rotate/flip or export. Expect high peak memory and a long decode on slower machines.
- There is no batch processing, gallery/library view, tabbed window, tray icon or single-instance forwarding. Each launch is a separate process.
- There is no cropping and no lossless JPEG rotation. Rotate and flip affect the display and saved copies only; the original file is never rewritten.
- Windows portable 0.1 builds are unsigned. SmartScreen shows an unknown-publisher warning; verify `SHA256SUMS` and use **More info → Run anyway**.
- macOS 0.1 builds are unsigned and not notarized; ad-hoc signing is optional and not part of the release script. Gatekeeper may require right-click **Open** or **System Settings → Privacy & Security → Open Anyway**.
- 16-bit PNG files are reported as 16-bit but displayed and exported at 8-bit.
- PNG `eXIf` orientation is read for the information panel but is not applied to the displayed pixels. JPEG EXIF orientation is applied.
- Windows MSIX packages require a real publisher certificate. The manifest publisher placeholder `CN=AirWorks` must be replaced with the Partner Center publisher before Store submission.

[0.8.6]: https://github.com/RyzenWang/AirGlance/releases/tag/v0.8.6
[0.8.5]: https://github.com/RyzenWang/AirGlance/releases/tag/v0.8.5
[0.8.4]: https://github.com/RyzenWang/AirGlance/releases/tag/v0.8.4
[0.8.3]: https://github.com/RyzenWang/AirGlance/releases/tag/v0.8.3
[0.8.2]: https://github.com/RyzenWang/AirGlance/releases/tag/v0.8.2
[0.8.1]: https://github.com/RyzenWang/AirGlance/releases/tag/v0.8.1
[0.8.0]: https://github.com/RyzenWang/AirGlance/releases/tag/v0.8.0
[0.7.3]: https://github.com/RyzenWang/AirGlance/releases/tag/v0.7.3
[0.7.2]: https://github.com/RyzenWang/AirGlance/releases/tag/v0.7.2
[0.7.1]: https://github.com/RyzenWang/AirGlance/releases/tag/v0.7.1
[0.7.0]: https://github.com/RyzenWang/AirGlance/releases/tag/v0.7.0
[0.6.0]: https://github.com/RyzenWang/AirGlance/releases/tag/v0.6.0
[0.5.0]: https://github.com/RyzenWang/AirGlance/releases/tag/v0.5.0
[0.4.1]: https://github.com/RyzenWang/AirGlance/releases/tag/v0.4.1
[0.4.0]: https://github.com/RyzenWang/AirGlance/releases/tag/v0.4.0
[0.3.0]: https://github.com/RyzenWang/AirGlance/releases/tag/v0.3.0
[0.2.0]: https://github.com/RyzenWang/AirGlance/releases/tag/v0.2.0
[0.1.3]: https://github.com/RyzenWang/AirGlance/releases/tag/v0.1.3
[0.1.2]: https://github.com/RyzenWang/AirGlance/releases/tag/v0.1.2
[0.1.1]: https://github.com/RyzenWang/AirGlance/releases/tag/v0.1.1
[0.1.0]: https://github.com/RyzenWang/AirGlance/releases/tag/v0.1.0
