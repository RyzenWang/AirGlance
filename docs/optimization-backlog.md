# Optimization backlog

A maintainer working document, not a user-facing promise list. It records what is
left to improve after 0.7.0, why each item matters, and how to tell when it is
done. It is deliberately single-language: identifiers, comments and every other
technical document in `docs/` are English.

The P0 items are fixed in the same change that added this file. Everything below
them is untriaged work, ordered by expected return rather than by difficulty.

## How this list was produced

A read of the whole tree: `src/`, `tests/`, `packaging/`, `native/`, `tools/`,
`.github/` and the docs. The .NET SDK was missing when this file was first written,
so the opening pass was static; every claim has since been compiled, run or measured
on the reference machine, and each row marked **Fixed** below records the test or
measurement that closed it.

Line numbers are a search hint, not a contract: they were taken at `87d48a8`
plus the P0 fixes in the same change, and they drift with every edit. Search for
the quoted symbol or string when a number no longer matches.

## Priority legend

| Tier | Meaning |
| --- | --- |
| P0 | Wrong output or a silently dead feature. Fix before the next release. |
| P1 | Measured or clearly attributable cost on a path the product is about (startup, navigation, pan/zoom, memory). |
| P2 | Engineering: release risk, CI cost, build reproducibility, packaging, coverage. |
| P3 | Documentation that contradicts the code or itself. |
| P4 | Maintainability, accessibility, dead or duplicated code. |

---

## P0 — correctness

All six are closed: five fixed, and the sixth by removing the feature that could
not work.

| ID | Item | Status |
| --- | --- | --- |
| P0-1 | The window caption showed two garbled bytes (`U+95C2` + `?`) where the em dash belongs | **Fixed.** Two of the five caption sites had been damaged by GBK round trips: `MainWindowViewModel` line 1536 carried a correct `U+2014`, while the others carried `U+95C2` followed by `?`. All five now go through one `FormatWindowTitle()` that formats `L.WindowTitleFormat` — the key already existed and had no caller. The no-path error state no longer produces `AirGlance — AirGlance` either: it clears `TitleFileName` like the empty states do, so the caption is just the app name. A scan of `src/`, `tests/`, `packaging/`, `tools/` and the docs for `U+FFFD`/`U+95C2`/`U+9225` returns nothing. |
| P0-2 | AVIF files with a clean aperture (`clap`) crashed the process, and could not decode even after that | **Fixed, with a fixture.** Two faults, both behind the same path. First, `airglance_avif_info` passed `NULL` as the diagnostics buffer to `avifCropRectFromCleanApertureBox`; that function calls `avifDiagnosticsClearError` unconditionally and the helper writes through the pointer without a NULL check (`src/diag.c` in libavif 1.4.2), so any `clap` file faulted with `0xC0000005` while its metadata was read — it crashed the app rather than reporting a corrupt file. The shim now passes `&decoder->diag`. Second, `LibAvifDecoder.Decode`/`DecodeRaw` allocated `clapWidth × clapHeight × 4` while the shim writes the whole coded frame and requires capacity for it (`airglance_avif.c:218-226`), so the crop could never succeed; the buffer is now sized from `info.Width`/`info.Height` and `CropManaged`/`CropUnmanaged`, previously unreachable, do the trim. `tests/Assets/clap.avif` covers both: coded 1440 × 900, aperture 1438 × 898, associated as an essential property (libavif's strict clap validation rejects a non-essential one), and `Avif_clean_aperture_crops_the_decoded_frame` compares the crop against the uncropped frame one pixel inside. **Still open:** the capacity check in `airglance_avif.c` runs *after* `avifDecoderNextImage`, so a rejected file still pays for the decode; moving it after `ag_decoder_create` needs another native rebuild. |
| P0-3 | TIFF pixels were never colour-managed, but the info panel said they were | **Fixed.** `ImageMetadata.IccAppliedToPixels` defaults to `true`; neither TIFF metadata path set it, so the panel rendered `Adobe RGB (1998) → sRGB` although LibTiff returns stored samples. Both `ImageDecoder.ReadTiffMetadata` and `TiffPreviewDecoder.ReadMetadata` now set it `false`, and `ColorSpaceDisplay` therefore shows the profile name alone. The AVIF path already did this. **Open:** actually converting TIFF profiles would be the better fix, but it needs a colour-managed path through LibTiff's raster. |
| P0-4 | High-contrast mode was silently dead | **Removed.** `HighContrast.axaml` had no `x:Class`, so `HighContrastPalette`'s `AvaloniaXamlLoader.Load(this)` could not resolve the compiled XAML, `ThemeService` swallowed the failure, and `IsHighContrast` had five writers and no readers. Declaring `x:Class` made it load, but the palette was never designed against the app's surfaces and nothing consumed the flag, so the theme, its class and the `ThemeService` bookkeeping were deleted instead of shipping a palette nobody had reviewed. The README no longer claims the system contrast setting is honoured; light, dark and follow-system are unchanged. |
| P0-5 | Dual-view chrome timer never stopped | **Fixed.** `DualCanvasView` started a 2.5 s `DispatcherTimer` in its constructor and stopped it only in `Dispose`, so after using dual view once the timer fired for the rest of the session against a hidden control. `HideChrome()` now stops it; the runner-up path (an overlay is open) still keeps it alive. |
| P0-6 | `DecodedBitmap` buffer guard could overflow | **Fixed.** `pixels.Length < width * height * 4` was int arithmetic; above ~536 MP it wrapped and let an undersized buffer through. Now `(long)width * height * 4`. Not reachable through `ImageDecoder` (which guards first) but it is a public constructor. |

---

## P1 — performance and memory

The published budgets are met (250.5 ms first window, 415.7 ms 24 MP first frame,
88.1 MB peak working set, 21.84 MiB zip). These are the remaining costs inside
those numbers.

The rows below describe each problem and the fix it needs. The whole remaining set
was then done in one pass; what actually landed, and what it deliberately left out,
is in this table. Where a row says "Fix", treat it as the plan the outcome was
measured against.

| Item | Outcome |
| --- | --- |
| P1-1 | **Done.** Every reduced-size TIFF preview samples tiles or strips into the target through `TiffPreviewDecoder`, then applies the orientation tag to the small result. |
| P1-2 | **Done.** The full-raster budget is 32 MP and reports `TooLarge`; the 250 MP threshold is gone. |
| P1-3 | **Done.** A preview is refused past 128 MP, and `OutOfMemoryException` from a codec is translated to `TooLarge` on every path. |
| P1-4 | **Done.** `Downscale` averages the source block each target pixel covers, with the column map precomputed. |
| P1-5 | **Partially done.** Distinct colours are counted with a 2 MB presence map instead of a hash insert per pixel. `ComputeDetail` still walks the image a second time and the palette still runs k-means over 65 536 samples. |
| P1-8 | **Done.** A tile-file miss queues the 1 MB read on a worker and returns `null`; the preview shows underneath until the tile arrives. |
| P1-10 | **Done for the full-resolution path.** The `WriteableBitmap` copy for a full decode is built on the pool and re-checks version, path and region state before presenting. Preview-sized copies stay on the UI thread because they are a few megabytes. |
| P1-12 | **Partially done.** A pane decodes at its own size instead of a fixed 2400 × 1600. Panes still do not share `ImageLoadService`, and the dual filmstrip still bypasses `ThumbnailService`. |
| P1-13 | **Done.** One parse sized from the picture's own rect, drawn straight into the managed buffer, and `SvgGeometry` reads the root with `XmlReader` under a document-size cap. |
| P1-14 | **Done.** The payload and its parsed metadata are kept for the file opened last (up to 32 MB), so metadata-then-decode reads and parses once. |

| ID | Item | Where | Why it costs | Fix | Effort |
| --- | --- | --- | --- | --- | --- |
| P1-1 | Every TIFF preview under 250 MP builds two full-resolution rasters before downscaling | `ImageDecoder.DecodeTiff` (`ImageDecoder.cs:729-769`), threshold at `ImageDecoder.cs:17` | `ReadTiffRgba` returns `int[w*h]` (4 B/px), it is copied into `byte[w*h*4]` (another 4 B/px), then oriented into a third buffer when needed, then point-sampled down. A 100 MP TIFF spends >1 GB to show an 8 MP preview. | Route every reduced-size TIFF preview through `TiffPreviewDecoder.DecodePreview` (`TiffPreviewDecoder.cs:79`), which already samples tiles/strips with bounded memory and prefers a pyramid IFD level; keep the full raster only for `maxWidth <= 0`. Apply orientation to the small result. | M |
| P1-2 | The 250 MP "large TIFF" threshold is ~4× above what the full-raster path can allocate | `ImageDecoder.cs:17`, guard at `:984-992` | The only guard before `new int[w*h]` is `pixelCount > int.MaxValue / 4`, so a 200 MP TIFF asks for 2 GB and then another 1 GB. `DecodeTiff` has a catch-all, so this surfaces as `ImageLoadFailure.Corrupt` — a wrong, unhelpful error. | Derive the threshold from a real budget (e.g. 32 MP) and report `TooLarge`, not `Corrupt`. | S |
| P1-3 | Codecs that ignore the requested scale decode at full resolution with no pixel budget | `ImageDecoder.cs:120`, `:145-155` | PNG/WebP/BMP decode `w*h*4` and only then call `Downscale`. 100 MP PNG = 400 MB for an 8 MP preview. The Skia path's catch list (`:172-206`) has no catch-all, so a large enough PNG throws OOM straight to the UI. | Add a preview pixel ceiling (e.g. 64 MP) that throws `TooLarge` before allocating, and add a catch-all that translates `OutOfMemoryException`. | S |
| P1-4 | `Downscale` is nearest-neighbour with per-pixel double math | `ImageDecoder.cs:1315` | It recomputes `(x + 0.5) * xRatio` for every target pixel even though the row mapping is invariant, and point sampling drops rows/columns — visible moiré on large PNG/AVIF reductions, unlike the JPEG path where Skia box-filters. | Precompute the column map (free 2×), then a box filter over source spans for quality. | M |
| P1-5 | `ImageAnalyzer` hashes every pixel, then scans the image a second time | `ImageAnalyzer.cs:37`, `:136-143`, `ComputeDetail`, palette k-means | `HashSet<int>` insert per pixel is the dominant cost of an otherwise ~5-op loop (24 MP = 24 M hash lookups); `ComputeDetail` is a second full pass; k-means runs 16 iterations over 65 536 samples for a 6-colour palette. | 2^24-bit presence map (2 MB, O(1)) with `BitOperations.PopCount`; fold the luma box filter into the main pass; subsample the palette input to ~4 096 before k-means. | M |
| P1-6 | ~~The first image is decoded twice at most window sizes~~ — not a defect | `StartupImageLoader.cs:32-33`, `MainWindowViewModel.cs:1128`, and the guard at `:2069` | **Withdrawn.** `OnResizeTick` already returns when the current preview covers at least 90 % of the target, so at the default window (1240 × 860) the 1600 × 1000 preload is kept and nothing is decoded twice. Two harmless residues: a viewport larger than 1600 × 1000 shows the first frame from an undersized preview and replaces it about 220 ms later, and the preload is filed under the requested key instead of its own size. | Only worth doing if someone profiles a first frame on a large display: size the preload from the persisted window size, and file it under `(preload.Width, preload.Height)`. | S |
| P1-7 | One 146-line `ApplyViewModelState()` pass ran per VM property change, and twice per zoom-animation frame | `MainWindow.axaml.cs` — **Fixed:** `OnViewModelPropertyChanged` now coalesces only the three properties the viewer raises on a timer or per pointer move (`ZoomPercent`, `ZoomText`, `Crop`) into one pass per dispatcher turn at `DispatcherPriority.Render`; every other property still applies synchronously so mode changes cannot lag a frame. | A zoom animation ticks every 8 ms and raised two of those properties per tick, so a 1 s animation ran ~250 full passes over ~60 UI writes each, and a crop drag did the same per pointer move. The remaining per-pass cost is equality-checked setters plus one tooltip and one string join, which Avalonia short-circuits; splitting the method into slices is only worth doing if a profile says otherwise. | Done, minus the optional slice split. | M |
| P1-8 | Tile reads block inside `Render` | `ImageViewer.DrawTiles`, `TiledImageSource.cs:456`, `:475`, `:522` | A cache miss performs a synchronous 1 MB file read on the UI thread, up to 32 per frame, and allocates a fresh LOH buffer per tile. This is the hitch when panning a 100 MP image. | Return `null` on a miss, read on a worker (the region-tile machinery already exists), pre-read neighbours, and pool the buffers. | M |
| P1-9 | Thumbnails were decoded on the UI thread and never disposed | `ThumbnailService.LoadThumbnail` now builds the `Bitmap` on the thumbnail worker and only assigns it from the dispatcher (disposing it if the queue was cancelled in between); `ImageItemViewModel` is `IDisposable` and `MainWindowViewModel.ReleaseImageItems` retires the old entries on a folder change and on dispose. | Was one PNG decode per thumbnail on the UI thread — five hundred for a five-hundred-image folder, each serialised behind input — plus five hundred native bitmaps released only by finalization. The disk cache still stores encoded PNG, so the encode-on-write and decode-on-read remain, but both now happen off the UI thread. | Done, minus storing raw BGRA instead of PNG. | M |
| P1-10 | The full-resolution `WriteableBitmap` copy runs on the UI thread | `MainWindowViewModel.cs:1582`, `BitmapFactory.FromDecoded` | A 24 MP image allocates and copies 96 MB while the UI thread is blocked, and the source `DecodedBitmap` (another 96 MB) is alive at the same time — the main threat to the 250 MB target. | Create the bitmap in the background decode task and hand it over; keep an `IDisposable` handoff for cancellation. | M |
| P1-11 | A `Cursor` was allocated on every pointer move and none were disposed | `ImageViewer.cs` — **Fixed:** one `static readonly` instance per shape behind a nested `Cursors` class, created on first use so the platform services exist, and deliberately never disposed because one viewer disposing them would break the others. | Was one `Cursor` plus platform impl per move event over the canvas, exactly during pan and hover. Now the assignment is a shared reference, which also lets Avalonia skip the property change entirely. | Done. | S |
| P1-12 | Dual panes decode a fixed 2400 × 1600 with no cache, and bypass the thumbnail pipeline | `DualCanvasView.cs:1187`, `:1562`, `:1619` | Each pane shows ~480 px but decodes 15 MB, re-decoding from disk on every `→`/`←`. The dual filmstrip re-decodes up to 48 thumbnails per navigation and ignores `ThumbnailService` and its disk cache. | Share `ImageLoadService` and size from the pane viewport; back the filmstrip with the same thumbnail service. | M |
| P1-13 | SVG is parsed twice and its rendered pixels copied twice | `ImageDecoder.DecodeSvg` / `SvgGeometry.Read` | `XDocument.Load` builds a DOM just to read three root attributes, then `SKSvg.Load` re-parses the same file, then `bitmap.Bytes` copies `w*h*4` out of the `SKBitmap` (`DecodeSvgRaw` copies again). No document-size cap either. | Derive the size from `picture.CullRect` first and fall back to `SvgGeometry`; read the root with `XmlReader`; render straight into the managed buffer via `InstallPixels`. | S |
| P1-14 | One AVIF open reads the file twice and parses the container five times | `LibAvifDecoder.ReadInfo`/`ReadPayload`, `airglance_avif.c` | `ReadInfo` calls the shim twice (once to learn the ICC/EXIF sizes, once to fetch them) and `Decode` parses a third time; the UI reads metadata and then decodes, and each call re-reads up to 512 MB into a managed array. | Extend the shim to return ICC/EXIF alongside the pixels in one call, or cache `(info, icc, exif)` per `(path, mtime, length)`. Needs a native rebuild. | M |
| P1-15 | The last ~150 ms before the first frame was unmeasured, and the measurement itself was biased | `ImageViewer.Render`, `MainWindow.OnImagePresented` — **Fixed:** a `first-frame` trace mark is emitted in the render pass that draws the pixels, `image-presented` brackets the handoff, and the `FirstFramePresented` callback is queued at `DispatcherPriority.Render` instead of `Background`, so it no longer runs behind the panel construction that `OnOpened` also queues. | The trace stopped at `image-initialized` while the first frame was 415.7 ms, so ~150 ms was a blind spot; and `first_frame_ms` measured when the dispatcher reached a `Background` callback, which included the filmstrip and information panel being built. Both numbers were pessimistic by an unknown amount. Measured on the first AOT build with the fix, 10 runs of the 24 MP image: **first frame 276.7 ms** (was 415.7) and **peak working set 62.4 MB** (was 88.1), because the run now stops at the frame instead of after the panels. This is a new measurement series, not a 139 ms speed-up of the same one. **Done:** the published 0.7.1 binary measured 265.9 ms first frame and 63.6 MB peak for the 24 MP image, `README.md` and `docs/performance.md` carry both columns side by side, and the 100% figures were re-sampled at 478 MB peak / 109 MB steady / 400 MB tile file. | Re-measure through `tools/bench.ps1` at the next version bump and label the series. | S |
| P1-16 | A 100 MP JPEG at 100% needed a 400 MB full-resolution raster before the first tile existed. | **Fixed:** `TiledImageSource.CreateStreamed` writes the tile file from `SKCodec.GetScanlines` one band (one tile row) at a time, so peak memory is the band plus one tile; `MainWindowViewModel` tries it before `DecodeFullRaw`. Measured on the same script and fixture as the 0.7.1 baseline: peak **478 MB → 127 MB**, tile file unchanged at 400 MB. Rotated JPEGs, PNG (no scanline decode in SkiaSharp 4.150.1), TIFF, AVIF and any edit still take the raster path, and `Streamed_tiles_match_the_raster_writer_byte_for_byte` proves both writers agree. A probe pins the format matrix: `StartScanlineDecode` answers Success for JPEG and BMP and Unimplemented for PNG, WebP and ICO, so widening the gate later is a two-line change plus that test. |
| P1-17 | The 100% tile file stores raw BGRA, so a 100 MP image holds 400 MB of temporary disk. | **Measured and deferred.** With no real photograph in the tree, the ratios were bracketed: a 512 x 512 tile of uniform noise compresses 1.3x losslessly (WebP or PNG), fractal 1/f content 5.0x (WebP) / 3.8x (PNG), a flat tile hundreds of times. So a photographic tile file would fall from 400 MB to roughly 80-105 MB, at the cost of one encode per tile on open (roughly 5-10 s of extra preparation for 400 tiles) and one decode per tile read. The synthetic 100 MP fixture compresses hundreds of times and must not be used to justify the change. Revisit with a real photograph fixture, or store tiles as WebP if Skia's quality-100 WebP proves bit-exact. |

---

## P2 — engineering, CI and packaging

| ID | Item | Evidence | Fix | Effort |
| --- | --- | --- | --- | --- |
| P2-1 | The release gate ran a weaker test set than PR CI, so AVIF tests silently passed there | `release.yml` test job — **Fixed:** it now installs the Linux toolchain, builds the decoder before restoring, and runs a `Verify the AVIF decoder exists` step, which `build.yml` gained as well: a missing decoder is a failed step instead of ten tests returning early. The per-test `return` guards stay, because xUnit v2 has no runtime skip and the pipeline check covers the case that mattered. | Done. | M |
| P2-2 | The native AVIF toolchain was rebuilt from source in every job, with only NuGet cached | `native/avif/build.ps1`, `build.sh`, all three workflows — **Fixed:** both scripts record libavif/dav1d versions and hashes, the asm setting and the hash of both shim sources in `native/avif/bin/<rid>/build-info.txt`, and exit immediately when that marker matches; `-Clean`/`--clean` forces a rebuild. All three workflows cache `native/avif/.cache` and `native/avif/bin`. Measured locally: a matching marker turns the build into 0.8 s instead of ~3.5 minutes. Measured in CI, warm cache: every decoder step is 0–1 s and the three jobs take 105 s / 64 s / 63 s, a matrix total of **232 s** against 410 s before the cache, which is −43 %. `build-win-arm64.ps1` got the same marker, keyed on both shim sources plus `ucrt.c`; a matching marker was verified locally to short-circuit it in 0.8 s and in CI to finish the step in 1 s. | Done. | S |
| P2-3 | The version had five sources of truth, and `pack.ps1 -Msix` produced an unsubmittable package | `Directory.Build.props`, `store.yml`, `AppxManifest.xml`, `pack.ps1`, `Build-Msix.ps1` — **Fixed:** `Directory.Build.props` is the only application version (`pack.ps1` reads it when `-Version` is omitted, `store.yml` reads it through `dotnet msbuild -getProperty:Version`), and the manifest is the only Store package version (`store.yml` reads `Identity/@Version`, `pack.ps1 -Msix` reads it when `-MsixVersion` is omitted, `Build-Msix.ps1` reads it when `-Version` is omitted). `pack.ps1 -Msix` now passes the package version instead of the application version, so the documented command no longer emits `0.7.0.0` against a live `1.0.2.0`. | Done. | S |
| P2-4 | No `concurrency`, workflow-wide `contents: write`, actions not pinned by SHA | `release.yml:8-9` applies to all jobs; 16 `uses:` on mutable major tags; `build.yml:3-5` runs the full matrix on every branch push | Scope `contents: write` to the release job, add `persist-credentials: false`, add a `concurrency` group with `cancel-in-progress` on PRs, pin actions by SHA with the version in a comment. | S **Partly fixed 2026-11-26:** `build.yml` cancels superseded runs on a pull request and `release.yml` serialises per tag. Still open: `contents: write` is still workflow-wide, 16 actions still use mutable major tags, and checkouts do not set `persist-credentials: false` — the SHA lookup for those 16 actions is deliberate follow-up work, not a one-line edit. |
| P2-5 | No test artifacts, no coverage, no style gate | `build.yml:89-90` / `release.yml:43-44` are `dotnet test ... --logger console`; no `EnforceCodeStyleInBuild`; no `dotnet format` step | Add `--logger trx` + `--collect:"XPlat Code Coverage"` + `upload-artifact if: always()`; enable `EnforceCodeStyleInBuild` and add a one-OS `dotnet format --verify-no-changes` job. | S **Partly fixed 2026-11-26:** the PR gate now writes `trx` files per test project and uploads them with `if: always()`. Still open: coverage collection, `EnforceCodeStyleInBuild`, and a `dotnet format --verify-no-changes` job. |
| P2-6 | No packaged artifact is ever launched, and the benchmark cannot fail a build | `docs/shipping.md:427`; `tools/bench.ps1:485` gates the target only when `-Runs` is exactly 10 | Add a post-package step that extracts each archive and runs `--bench=startup`, and a `-EnforceTargets` switch that exits non-zero on MISS. Add `-Warmup` (the first run is contaminated by cold page cache — the README says so itself). | M |
| P2-7 | The SDK is not actually pinned and the README says it is | `global.json` uses `rollForward: latestFeature`; `README.md:210` says it "pins the SDK to 10.0.100 with `rollForward: latestFeature`"; the measured binary used 10.0.403 | Pick `latestPatch` or `disable`, let `setup-dotnet` read `global.json`, and correct the README sentence. | S |
| P2-8 | No dependency or security scanning, and a published advisory becomes a repo-wide build failure | no `dependabot.yml`, no CodeQL; `TreatWarningsAsErrors=true` elevates NuGet audit NU1901–NU1904 to errors | Add Dependabot (nuget + actions) and CodeQL; add `WarningsNotAsErrors` for the audit IDs and let a scheduled job fail deliberately. | S **Partly fixed 2026-11-26:** `.github/dependabot.yml` covers NuGet (grouped minor/patch) and GitHub Actions weekly, and `Directory.Build.props` exempts NU1901-NU1904 from `TreatWarningsAsErrors` so a published advisory cannot turn every build red. Still open: CodeQL. |
| P2-9 | macOS `CFBundleVersion` is hardcoded to `1` | `packaging/macos/Info.plist:17-18`; `pack.sh:172-173` stamps only the marketing version | Stamp a monotonic build number (commit count or tag build metadata). | S |
| P2-10 | Platform metadata advertises a fraction of `SupportedFormats`, differently per OS | `packaging/linux/airglance.desktop:9` (6 MIME types, no tiff/avif/svg); `packaging/macos/Info.plist:41-47` (5 UTIs); MSIX declares all 12 | Generate the three lists from one source and add a CI check against `SupportedFormats`. | S |
| P2-11 | 60.5 MB of `docs/design` PNGs were tracked, plus a stale Store screenshot set | `docs/design` — **Fixed:** all 74 PNGs are now WebP at q95 (`tools/convert-design-images.py`), 60.5 MB → 13.2 MB, and the 27 tracked markdown and HTML files that referenced them were rewritten. Quality was chosen against a PSNR check (≈43 dB on the text-heaviest screenshots) rather than by eye. One file, `implemented-large-tiff-region`, is 1 KB larger as WebP because it is photographic. The superseded 1920 × 1080 Store set (5.3 MB, referenced only by `STORE-UPDATE-0.6.0.md`) is deleted and that document keeps its descriptions with a pointer to the current set, so `packaging/msix` fell from 6.9 MB to 1.6 MB. `docs/design/edit-export-v1.html` no longer points into the ignored `artifacts/` directory; it uses `assets/current.webp` as its base layer. | Done. | S |
| P2-12 | Whole surfaces have no direct tests | `EditExportDialog` (0 references in `tests/`), `CommandLineOptions` (one incidental use), `LocalizationService` key parity, `ImageLoadService`, `TiledImageSource` (1 test), `ExifReader`, `ImageHeaderReader` | Start with three: a headless export-dialog test asserting format/quality/resize reach `ImageExporter`; a `[Theory]` over `CommandLineOptions.Parse`; a parity test that both localization halves have identical keys. | S–M **Partly fixed 2026-11-26:** `CommandLineOptionsTests` (10 cases over flags, `--`, precedence, missing and unsupported paths) and `LocalizationCatalogTests` (placeholder parity, every key resolving in both languages, `Format` substituting) are in, and the tile writer gained two streaming tests. Still open: `EditExportDialog`, `ImageLoadService`, `TiledImageSource` beyond the writer, `ExifReader`, `ImageHeaderReader`. |
| P2-13 | Fixture provenance and git attributes are incomplete | 25 committed TIFF fixtures have no generator in `tools/` and no notice entry; `.gitattributes` marks png/ico/icns/jpg/webp/gif binary but not `tif`/`avif` | Extend `tools/make-test-assets.py` to emit the TIFF set, add a notices line, and add `*.tif`, `*.tiff`, `*.avif`, `*.jfif` as binary. | M |
| P2-14 | The native build dropped its object file in the directory it was started from | `build.ps1:351` — **Fixed:** the shim's `cl` line now passes `/Fo` pointing into `native/avif/.cache`, which already holds the other intermediates and is already ignored. Verified by rebuilding locally: the DLL is produced and no `.obj` appears in the repository. | Was one `airglance_avif.obj` in the working directory — normally the repository root — on every native rebuild. | Done. | S |
| P2-15 | One macOS CI run failed a headless test with `System.PlatformNotSupportedException: Operation is not supported on this platform` at `Avalonia.Threading.Dispatcher.PushFrame` from `Avalonia.Headless.HeadlessUnitTestSession.DispatchCore`. A rerun of the same job passed, and the commit changed documentation only. | **Fixed.** Root cause: `LocalizationService.Apply` and `Dispose` mutated `Application.Current.Resources.MergedDictionaries` from whatever thread called them. The localization tests are plain `[Fact]`s, so they ran on an xunit worker thread and threw `InvalidOperationException: Call from invalid thread` inside Avalonia's `VerifyAccess`; the throw happened inside the headless session and left its dispatcher unusable, which is why the next `[AvaloniaFact]` then failed with `PlatformNotSupportedException` at `Dispatcher.PushFrame`. Seen three times, always macOS and always green on a re-run of the same job, so the headless session was in a bad state rather than the test failing. Suspects: the plain `[Fact]` tests added in 0.7.2 (`CommandLineOptionsTests`, `LocalizationCatalogTests`, `SingleInstanceTests`) share the assembly with the `[AvaloniaFact]` ones and shift session/thread ordering; or Avalonia 11.3s headless session is simply racy under a loaded macOS runner. The second sighting points at the dispatcher guard rather than one test, so the session-ordering hypothesis is the stronger one. Fix: the tests now run as `[AvaloniaTheory]`/`[AvaloniaFact]` so `Apply` happens on the UI thread, and `Apply`/`Dispose` post the dictionary update through `Dispatcher.UIThread` when the caller is elsewhere, so a future off-thread caller cannot poison the dispatcher either. `LocalizationCatalogTests` gained two regression tests that apply and dispose from a background thread and assert the marshalled update landed. |

---

## P3 — documentation consistency

| ID | Contradiction | Fix |
| --- | --- | --- |
| P3-1 | `docs/shipping.md:428` says the archives do not include `LICENSE`/`THIRD-PARTY-NOTICES.md`, but `pack.ps1:246-252` and `pack.sh:162-166` both copy them, and the same document lists them at `:107-115`. Only the `README.md` half of that sentence is true. | **Fixed** in both languages: the list now says only `README.md` is absent, and that `LICENSE` and `THIRD-PARTY-NOTICES.md` are copied whenever they exist in the repository root. |
| P3-2 | `README.md:110` and `README.zh-CN.md:110` say Gatekeeper keeps blocking "until the app is notarised, which 0.5 is not"; every other line in both files says 0.7.0. | **Fixed** in both languages. |
| P3-3 | `docs/formats.md:168` said TIFF CMYK conversion and 16-bit colour paths "are not covered by fixtures", but `TiffPreviewDecoderTests.cs:432-658` parameterises `cmyk-*`, `planar*`, `palette*`, `float16/32`, `int16`, `rgba16`, `ycbcr-*` and `subifd-levels`; the fixture table listed 3 of the ~28 TIFF fixtures that `README.md:199` then describes correctly. | **Fixed** in both languages: the gap sentence now names multi-page, BigTIFF and 12-bit JPEG-in-TIFF only, and a grouped TIFF fixture table lists the rest. |
| P3-4 | `docs/performance.md:8-12` calls the measured binary "the published 0.7.0 `win-x64` binary … version `0.7.0+c54dbec`", but `c54dbec` is four commits after tag `v0.7.0` (`dca66ab`) and the release workflow never built it. | **Fixed:** the note calls the measured binary the post-tag Store package, says plainly that it is not the release archive, and keeps the commit reference. |
| P3-5 | `docs/shipping.md:19-20` and `:407` say `store.yml` builds x64 **and** arm64 MSIX, but `store.yml:55-57` builds x64 only. The WACK step cannot fail either: `continue-on-error: true` plus a hard `exit 0` (`:88`, `:146`). | Fix the doc, or add the arm64 leg now that the decoder exists; publish the WACK XML to the job summary and fail on non-signature findings. |
| P3-6 | `docs/blog/` held an untracked local draft. | **Fixed**: the blog draft moved to the sibling `_blog` folder (`../_blog/airglance-0.7.0.md`) outside the repository; `docs/blog/` was removed. |
| P3-7 | Three design documents still specify high-contrast behaviour that can no longer happen: `docs/design/interaction-v2.*:189` requires solid strokes in high-contrast mode, `docs/design/dark-edit-export-crop.md:316,357` lists it as an acceptance step, and `docs/design/avif-revival.md:280` still says `clap` has no end-to-end fixture. | **Fixed:** the high-contrast requirement in `interaction-v2.md` and the two in `dark-edit-export-crop.md` are struck through with a 0.7.1 note, and `avif-revival.md` now records that `clap` has a fixture while `imir` still does not. |
| P3-8 | DecodedBitmap.SourceWidth is documented as the width after orientation, and the Skia path passes the oriented size, but the TIFF path passes the stored raster size, so a rotated TIFF reports 80 x 40 in the status bar while displaying 40 x 80. Tiff_orientation_is_applied pins the raw convention. | **Fixed:** the TIFF full decode passes the oriented source size, matching the Skia path and the `DecodedBitmap` contract, so a rotated TIFF reports 40 x 80 at scale 1; `Tiff_orientation_is_applied` asserts the new values and the TIFF preview applies the oriented pair too. |
| P3-9 | docs/architecture.md still says large images use the file-backed tile cache, but the 32 MP full-raster budget routes larger TIFFs to TiffRegionReader, which is the better path and worse copy. | **Fixed:** the tile-cache paragraph names both feeders, the 32 MP raster budget and `TiffRegionReader` for larger TIFFs, and a stale sentence claiming a nearest-neighbour downscale now describes the box filter. |

---

## P4 — maintainability and accessibility

| ID | Item | Where | Note |
| --- | --- | --- | --- |
| P4-1 | Three god classes | `MainWindow` 2 815 lines / 65 `null!` control fields / 117 `new` in `BuildUi()`; `DualCanvasView` 2 117 (24-parameter `PaneSlot` ctor); `MainWindowViewModel` 2 241 | Extraction seams: `MainWindowChrome`, `CropController`, `ShortcutRouter`, `WindowLifecycle`; `DualPaneView`; `ImagePresentationController`, `EditSession`, `InfoCatalog`. Do this **after** P1-7/P1-8/P1-10 so the threading model is settled. |
| P4-2 | ~700 lines duplicated between the two TIFF paths, and already drifting | `TiffPreviewDecoder` vs `TiffRegionReader` — **Mostly fixed 2026-11-26:** `TiffCodec` now owns the byte readers (both spellings), `ReadExactly`, the tag helpers, `ReadColorMap`, the YCbCr and float conversions, the atomic `WriteBgra`, `RawPixelBytes`, `ReadRawPixel`, the `TiffRawLayout` enum, the `TiffRawFormat` record and the 204-line format-detection ladder. The preview decoder went 2688 → 2160 lines and the region reader 1847 → 1342, with no behaviour change: the two ladders were compared line by line and differed only in how they carried the palette and subsampling, which the record now carries once. **Still open:** `ReadIfdTagValues` (101 lines in the preview decoder, 128 in the region reader) — the two differ in BigTIFF offset handling and need a careful merge; the banding/sampling loops are intentionally different and are not duplication. |
| P4-3 | 23 `async void` handlers, and crash information is discarded | `MainWindow.axaml.cs` has 19 of them; `App.axaml.cs:27-28` writes `UnhandledException` to `Console.Error` on a `WinExe`, which has no console | Route unhandled exceptions to a log file under the cache directory and to `MessageWindow`; wrap the `async void` handlers that do real work (`OnEditExportRequested` has a `finally` but no `catch`). |
| P4-4 | Accessibility gaps | `DualCanvasView.cs:283-285` captures `Tab` to switch panes (a WCAG 2.1.2 keyboard trap); `ImageViewer` is `Focusable = false` with no `AutomationProperties.Name`; `CoralSlider`/`HistogramChart`/`ToneBar`/`MeterBar` have no automation peers; only `Button` has a `:focus-visible` style; `MinWidth 720 / MinHeight 480` does not fit a 1366 × 768 display at 200 % scaling | Move pane switching to `Ctrl+Tab`, name the canvas, add `RangeValuePattern` or use a styled `Slider`, express minimum sizes so they still fit. |
| P4-5 | User-visible strings bypass the catalog | `"AirGlance — Compare"`, `"CROP SIZE"`, `"2400 × 1350"`, `"NON-DESTRUCTIVE"`, `"English"`/`"简体中文"`, `"… · cropped preview"`, the dual-view shortcut hints | They stay English in Chinese mode. Add keys and route through `Localization.T`/`Format`. |
| P4-6 | `ImageTransform.RotateClockwise(DecodedBitmap)` looks like dead code | `ImageTransform.cs:107-136` | It is **not** dead: `ImageTransformTests.cs:47-48` uses it to prove two rotations equal a half turn. It was mis-triaged as removable during this review. Either keep it (and say so in the summary comment) or delete it together with that test. |
| P4-7 | `ImageLoadService` caps entries, not bytes | `ImageLoadService.cs:11` | Four entries of up to 8192 × 8192 are four 256 MB buffers. `docs/architecture.md` already records this; a byte budget is the honest fix. |

---

## Verification harness

Everything above can be checked with what the repository already has:

```powershell
# first window, first frame, peak working set (NativeAOT publish only)
$env:AIRGLANCE_SETTINGS_DIR = "<empty dir>"
powershell -ExecutionPolicy Bypass -File tools/bench.ps1 -Runs 10

# 100 MP fit window and 100 % behaviour
powershell -ExecutionPolicy Bypass -File tools/bench.ps1 -Runs 5 -Image tools/testdata/photo-100mp.jpg

# where the startup time goes
$env:AIRGLANCE_STARTUP_TRACE = "1"
./AirGlance.exe path/to/photo.jpg
```

`dotnet test AirGlance.sln -c Release` covers the rest. P1-1, P1-6 and P1-10 should
move `peak_ws_mb` and `first_frame_ms`; P1-7, P1-8, P1-9 and P1-10 should be
judged by interaction feel plus a `dotnet-counters` Gen0/dependency check.

A change under `native/avif/` needs `native/avif/build.ps1` (Windows) or
`build.sh` (macOS, Linux) and then the same test suite: all three CI jobs build
the decoder before testing, so the AVIF tests run rather than skip, and a native
change is verified there. `native/avif/tools/` is the ignored place for a local
NASM copy if one is not on `PATH`.

Sizes and counts in this document were measured on the tree described above:
tracked bytes 71.0 MB, `.git` 84.1 MB, `docs/design` 60.7 MB / 123 files,
213 `[Fact]`/`[Theory]`/`[AvaloniaFact]` attributes across 18 test files.

## Suggested sequence

1. **P0** — closed. P0-4 was resolved by deleting the feature rather than fixing it, and P0-2 now has `tests/Assets/clap.avif`; the only residue is the native capacity check described there.
2. **First tier, done** — P1-11, P1-15, P2-14, P3-2 and P3-3 landed together; P1-6 was withdrawn as a misread. The `first_frame_ms` baseline moved when P1-15 landed, so the next measurement starts a new series.
3. **P2-2, P2-1, P2-3** — cheapest CI/release risk reduction: cache the native build, make the release gate test what PR CI tests, collapse the version sources.
4. **P2-11** — repo slim-down, zero behavioural risk, largest visible number.
5. **P1-7, P1-9** — one chrome pass instead of dozens, thumbnails off the UI thread.
6. **P1-1, P1-2, P1-3, P1-4** — the decoder memory work; measure with `peak_ws_mb` before and after each.
7. **P1-8, P1-10, P1-12, P1-5** — remaining hot paths.
8. **P4-1/P4-2** — extraction, once the threading model has stopped moving.
9. **P3** — the remaining documentation pass, together with the next version bump.

## Notes on scope

Not in this backlog, by design: HEIC/HEIF, camera RAW, video, animation beyond
GIF, tabs, single-instance forwarding, a tray icon, auto-update, analytics,
code signing and notarization. Those are product decisions recorded in
`README.md` and `docs/shipping.md`, not unfinished optimizations.
