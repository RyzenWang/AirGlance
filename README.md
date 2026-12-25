<p align="center">
  <strong>English</strong> &nbsp;·&nbsp; <a href="README.zh-CN.md">简体中文</a>
</p>

<h1 align="center">AirGlance</h1>

<p align="center">
  <strong>Whole folders, one glance.</strong>
</p>

<p align="center">
  <a href="https://apps.microsoft.com/detail/9p30h2pjg0f6"><strong>Microsoft Store</strong></a>
  &nbsp;·&nbsp;
  <a href="https://github.com/RyzenWang/AirGlance/releases/latest">Latest releases</a>
</p>

<p align="center">
  <a href="https://github.com/RyzenWang/AirGlance/actions/workflows/build.yml">
    <img alt="CI" src="https://github.com/RyzenWang/AirGlance/actions/workflows/build.yml/badge.svg" />
  </a>
  <img alt=".NET 10" src="https://img.shields.io/badge/.NET-10-512BD4?style=flat-square" />
  <img alt="Avalonia 11" src="https://img.shields.io/badge/Avalonia-11.3-8B44AC?style=flat-square" />
  <img alt="MIT license" src="https://img.shields.io/badge/license-MIT-2E6F63?style=flat-square" />
  <img alt="Platforms" src="https://img.shields.io/badge/platforms-Windows%20%7C%20macOS%20%7C%20Linux-E3563B?style=flat-square" />
</p>

AirGlance is a desktop image viewer for Windows, macOS and Linux. It opens a folder, shows one image, and lets you step through the rest without tabs, libraries or a workspace. Version 0.8.6 is the current build. It is deliberately small.

> **Windows:** the [Microsoft Store](https://apps.microsoft.com/detail/9p30h2pjg0f6) build is the recommended install and updates through the Store. The Store listing can trail the GitHub release; portable archives for Windows, macOS and Linux remain on [GitHub Releases](https://github.com/RyzenWang/AirGlance/releases/latest).

- [Download](#install) · [Image formats](#image-formats) · [Keyboard](#keyboard) · [Performance](#performance) · [Known limitations](#known-limitations) · [Build from source](#build-from-source)

## What it does

- Opens from the command line, a drag-and-drop, or the open dialog. The window appears first; the image follows as soon as it is decoded.
- Browses one folder in natural name order (`img2` before `img10`), or by modification date, file size, file type or EXIF capture date, ascending or descending; the 160 px filmstrip and wrap-around previous / next work the same either way.
- Opens a second canvas with `D` or the split-view button in the dock. The two canvases can show adjacent images from one folder or independent A/B folders; click a canvas or press `Tab` to choose the active one. The active canvas is marked by a 2 px identity border and badge ring; the other image is not dimmed. Right-click either canvas for a pane-specific menu, including Open folder… and Swap A/B.
- The right pane header reserves the window-control area and a fixed page-counter slot. Folder names are capped at 12 characters; file names are capped at 8 characters at the default width (14 wide), keep the extension, and show the full name on hover. The file chip is capped at 340 px, reports the source colour mode between the size and the zoom, and nothing draws under the Maximize button.
- Each canvas has its own previous/next capsule above the image. It targets only that canvas; the inactive pair is at 60% opacity but still clickable, and the pair is hidden when that canvas is empty or has one image.
- The dual filmstrip is split 50/50: A's folder list on the left, B's folder list on the right, each scrolling and selecting independently. An empty half shows only its A/B badge, with no text or button; if both sides are empty the filmstrip is disabled. The information drawer has A/B tabs.
- Fit window, fit width, fit height and 100% views with animated zoom transitions; the wheel zooms around the pointer anywhere on the canvas, including the margin beside a fitted image, Shift + wheel pans sideways, dragging pans, double-click toggles 100% and fit. An optional lock keeps the zoom you chose when you step to the next image instead of refitting it.
- Applies the EXIF orientation before the first pixel is shown, and converts embedded ICC profiles (Display P3, Adobe RGB, CMYK) to sRGB for display. A CMYK JPEG that states no profile is converted through a bundled press profile, so it no longer looks far more saturated than it does in Photoshop.
- Rotates, flips and crops non-destructively in the Edit drawer (`Ctrl+E`); Cancel restores the previous view and the original file is never written. Export a copy as JPEG, PNG or WebP with quality and resize options, or copy the image to the clipboard. The dialog remembers the last format, quality, resize and metadata choice, and "Save a copy" uses the same dialog and save-to row.
- Select several filmstrip images with Ctrl-click or Shift-click and export them together from the context menu; each copy is written as `<name>-edited.<ext>` and never overwrites a file. The batch uses the same export dialog and remembered options as a single save.
- Right-click the current image or press `Delete` (`⌘⌫` on macOS) to move it to the system recycle bin / Trash. The confirmation shows its thumbnail and details; after success the next image takes its place (or the previous one at the end), and dual view targets only the active pane. A failure leaves the file unchanged and never falls back to permanent deletion.
- Minimal mode hides the window frame, top info chips, window buttons, bottom dock, navigation arrows and open side panels, leaving only the image on its canvas. Toggle it from the new dock button, the context menu or `M`, or from Settings → Viewing; `M` / `Esc` exits. It is remembered across launches, keeps the window geometry and image zoom unchanged, and leaves fullscreen, slideshow, dual view, edit, crop and analysis by exiting minimal first.
- Fullscreen, a 3 / 5 / 10 second slideshow, and an information panel with file, image, ICC and EXIF fields.
- Right-click → Analyze opens a read-only drawer with luminance/RGB/hue/saturation histograms, clipping and tone zones, a palette and eyedropper samples, sharpness/noise/JPEG estimates and image data. Single images only; nothing is exported.
- Jump to a file by typing its name (`Ctrl+F`) instead of scrolling a long filmstrip, and reopen one of the last ten folders from the context menu. Launching with no path reopens the most recent folder that still exists. The recent list is a short path list in the settings file, not a library.
- English and Chinese switch at runtime. Light, warm and dark themes.
- Settings and thumbnails stay on your machine. There is no account, no telemetry, and no network code.

## Screenshots

_Screenshots use the Light theme; the Warm theme keeps the original paper palette._

| Viewer | Filmstrip |
| --- | --- |
| ![Viewer with floating controls](docs/design/implemented-hover.webp) | ![Filmstrip drawer](docs/design/implemented-browse.webp) |

| Info panel | Empty state |
| --- | --- |
| ![Information drawer](docs/design/implemented-info.webp) | ![Empty state card](docs/design/implemented-empty.webp) |

| Analysis | Analysis — colour |
| --- | --- |
| ![Histogram, clipping and tone zones](docs/design/implemented-analysis-histogram.webp) | ![Palette, average colour and eyedropper samples](docs/design/implemented-analysis-color.webp) |

| Dark theme | Fullscreen |
| --- | --- |
| ![Dark theme](docs/design/implemented-dark.webp) | ![Fullscreen with Esc hint](docs/design/implemented-fullscreen.webp) |

| Dual canvas |
| --- |
| ![Two independent canvases with 30 px A/B badges and an active border](docs/design/implemented-dual.webp) |

## Image formats

A file is recognised by its extension. Ordinary raster formats decode with SkiaSharp; TIFF decodes with LibTiff, SVG is parsed and rasterized with Svg.Skia, AVIF uses a bundled libavif + dav1d decoder on Windows x64, macOS and Linux, and PSD uses a managed decoder for the flattened composite. The supported formats are:

| Format | Extensions | Notes |
| --- | --- | --- |
| JPEG | `.jpg`, `.jpeg`, `.jfif` | EXIF orientation and embedded ICC to sRGB. JPEG copies flatten transparency onto white. |
| PNG | `.png` | Alpha and embedded ICC are preserved. A 16-bit PNG is reported as 16-bit but displayed and saved at 8-bit. |
| WebP | `.webp` | Still images with alpha; embedded ICC to sRGB. Animated WebP plays and loops like GIF. |
| AVIF | `.avif` | Windows x64, macOS x64/arm64 and Linux x64/arm64. First frame, alpha, 10/12-bit sources, `irot`/`imir`, clean aperture, ICC/EXIF metadata. AVIF export is not supported. The Windows arm64 archive ships without the decoder because the cross-built one faults during decode on arm64 hardware; see P0-7 in the [optimization backlog](docs/optimization-backlog.md). |
| BMP | `.bmp` | Decoded through SkiaSharp. |
| GIF | `.gif` | Animated GIFs play and loop automatically; static GIFs show one frame. |
| ICO | `.ico` | One image is selected from the icon by the codec. |
| TIFF | `.tif`, `.tiff` | First page only. Common LZW, Deflate and JPEG-compressed TIFFs; orientation, alpha and 16-bit sources are handled. |
| SVG | `.svg` | Static vector graphics, rasterized at the display size with Svg.Skia. CSS is rendered; JavaScript is not executed. |
| PSD / PSB (spike) | `.psd`, `.psb` | Shows the flattened composite Photoshop saves; no layer compositing. PSD is limited to 30,000 px and PSB to 300,000 px; PSB uses 8-byte layer lengths and 4-byte RLE row counts. RGB/grayscale/CMYK/Lab/Duotone/Multichannel/Bitmap/Indexed, 8/16/32-bit raw, RLE and ZIP (8/16/32-bit ZIP prediction); RGB ICC to sRGB; CMYK through its own A2B table when the profile is a lut16Type one, otherwise the bundled press table; `Mtrn` alpha; a 1036 thumbnail fallback and fast path; and colour mode, layer count and DPI in the information panel. A CMYK profile in another ICC form falls back to the bundled table; 16-bit output and 100% tile streaming are not supported yet. |
| Camera RAW | `.dng`, `.cr2`, `.cr3`, `.nef`, `.arw`, `.raf`, `.orf`, `.rw2` | Shows the JPEG preview the camera embedded, never a developed RAW: the sensor data is not decoded, so white balance, tone curve and lens corrections are the camera's. The preview's own size is reported, which is the full sensor size on some bodies but only 1616 × 1080 (Sony A7R IV) or 4000 × 3000 (Fujifilm GFX 100) on others. Camera, lens, exposure, aperture, ISO, focal length and capture time are read from the container, from the preview's own Exif block on Fujifilm RAF, or from the CMT1/CMT2 boxes on Canon CR3, which also carry the orientation a portrait CR3 needs. Panasonic RW2 keeps its preview and ISO in private IFD0 tags, which are read too. Verified against one real file per brand (Canon CR2, CR3; Nikon NEF; Sony ARW; Pentax DNG; Olympus ORF; Panasonic RW2; Fujifilm RAF): every one opens through its preview, at 93–216 ms for a fit-window decode. |

Not supported:

- HEIC / HEIF
- Video files such as MP4, MOV, WebM and MKV

Why these are absent:

- **HEIC / HEIF** need a native HEVC decoder. AirGlance does not bundle one, so these formats are outside the current package. AVIF uses AV1 instead of HEVC and is supported by the Windows x64, macOS and Linux builds.
- **RAW development** is not implemented. Camera RAW files open through the JPEG preview the camera stored inside them, which needs no demosaicing and no extra native library; a developed image would need a LibRaw-class engine (demosaicing, white balance, camera matrix, tone mapping, lens corrections) and that is out of scope.
- **Video** needs demuxing, a video decoder, audio/video synchronisation and a media stack such as FFmpeg or the OS media APIs. That is outside a still-image viewer, and the codec licensing and package size are significant.

AirGlance uses SkiaSharp for ordinary raster formats, LibTiff for TIFF, Svg.Skia for SVG, and a bundled libavif + dav1d decoder for AVIF on Windows x64, macOS and Linux. There is no libvips native payload and no platform-codec fallback. A build that does not contain the AVIF decoder hides `.avif` from the file picker and folder scan instead of advertising a format it cannot open, which is what the Windows arm64 archive does while P0-7 is open.

## Install

Windows users should install from the [Microsoft Store](https://apps.microsoft.com/detail/9p30h2pjg0f6); portable archives for all platforms are on the [v0.8.6 GitHub release](https://github.com/RyzenWang/AirGlance/releases/tag/v0.8.6). The Store listing can trail the GitHub release.

### Microsoft Store (Windows)

1. Open [AirGlance on the Microsoft Store](https://apps.microsoft.com/detail/9p30h2pjg0f6).
2. Choose **Get** or **Install**. Updates arrive through the Store.

### Windows portable

1. Download `AirGlance-0.8.6-win-x64.zip` (or `win-arm64`).
2. Unzip it anywhere and run `AirGlance.exe`.

The Windows portable build is not code-signed, so SmartScreen warns the first time. Choose **More info → Run anyway**. The executable is a NativeAOT build; it does not need a .NET runtime installed.

### macOS

1. Download `AirGlance-0.8.6-osx-arm64.zip` or `-osx-x64.zip`.
2. Unzip `AirGlance.app`, then right-click the app and choose **Open** the first time. Gatekeeper will keep blocking a normal double-click until the app is notarised, which 0.8.6 is not.

### Linux

```bash
tar -xzf AirGlance-0.8.6-linux-x64.tar.gz
./AirGlance
```

The archive also contains `airglance.desktop` and PNG icons. Copy them into `~/.local/share/applications/` and `~/.local/share/icons/hicolor/` for a menu entry. The portable build registers no default handler.

### Platform status

The release publishes six archives. Runtime verification is narrower than that:

| Platform | Archive | NativeAOT binary actually run |
| --- | --- | --- |
| Windows x64 | `win-x64.zip` | **Verified** — the 0.8.0 local AOT build launched and displayed an image |
| Linux x64 | `linux-x64.tar.gz` | **Verified** by the maintainer against 0.8.0 |
| macOS arm64 | `osx-arm64.zip` | **Verified** — 0.8.1 ran on Apple silicon, opened images normally and started in under 100 ms |
| Windows arm64 | `win-arm64.zip` | **Verified** by the release dry run on 2026-12-07 — the packaged arm64 build launched on a native Windows arm64 runner and presented a first frame. AVIF is not included while P0-7 is open |
| macOS x64 | `osx-x64.zip` | Unverified |
| Linux arm64 | `linux-arm64.tar.gz` | Unverified |

"Verified" means the AOT binary was launched and displayed an image. The Windows x64 entry refers to the 0.8.0 local AOT build; the previously published 0.5.0 archive was smoke-tested with JPEG, TIFF, SVG and GIF files. The Linux x64 entry was verified against 0.8.0 and the macOS arm64 entry against 0.8.1, both by the maintainer on that platform; the macOS arm64 build started in under 100 ms. The Windows arm64 entry is the automated release dry run on a native `windows-11-arm` runner; that archive omits the AVIF decoder because the cross-built one faults during decode (P0-7). The macOS x64 and Linux arm64 archives are produced by CI but have not been run on their platform. Clipboard image copy was verified on Windows x64 with PNG and JPEG files; copy-path and Windows display scaling above 100% are still unverified. See [shipping](docs/shipping.md).

The Windows x64 build is also distributed through the [Microsoft Store](https://apps.microsoft.com/detail/9p30h2pjg0f6); the Store listing can trail the GitHub release, and Store updates are handled by Windows.

## Keyboard

Mouse and trackpad:

| Action | Behavior |
| --- | --- |
| Wheel | Zoom at the pointer |
| Shift + wheel | Pan sideways |
| Drag | Pan when the image is larger than the viewport |
| Double-click | Toggle fit window and 100% |
| Left/right edge buttons | Previous / next image |
| Click a canvas | Make it the active A/B canvas |
| Drag the divider | Change the dual-canvas split (25%–75%); double-click resets 50/50 |

| Key | Action |
| --- | --- |
| `Ctrl+O` / `Ctrl+Shift+O` | Open an image / a folder |
| `←` `→` | Previous / next image |
| `PgUp` `PgDn` | Previous / next image, always |
| `Space` / `Backspace` | Next / previous image |
| `Delete` / `⌘⌫` | Move the current image to the system Trash after confirmation (active pane in dual view) |
| `+` `-` | Zoom in / out around the pointer |
| `0` `1` `2` `3` | Fit window / 100% / fit width / fit height |
| `R` / `Shift+R` | Rotate clockwise / counter-clockwise (single view; deferred in dual view) |
| `H` / `V` | Flip horizontally / vertically (single view; deferred in dual view) |
| `F` / `F11` / `Esc` | Fullscreen; exit fullscreen, minimal mode or close overlays |
| `S` | Start or stop the slideshow; any key stops it (disabled in dual view) |
| `I` / `C` | Information panel / split filmstrip |
| `M` | Toggle minimal mode (single-image window; `Esc` also exits) |
| `D` | Enter or leave dual view |
| `Tab` / `Shift+Tab` | Switch the active A/B canvas |
| `X` | Swap the two dual-view canvases |
| `Shift+F10` / right-click | Open the active pane menu in dual view |
| `Ctrl+C` | Copy the image (active preview in dual view) |
| `Ctrl+Shift+C` | Copy the active image path (single view) |
| `Ctrl+Shift+S` | Save a copy (single view; deferred in dual view) |
| `Ctrl+E` | Open or close the Edit drawer |
| `Ctrl+F` | Jump to a file by typing its name (Esc cancels) |
| `Ctrl+Shift+L` | Switch English / Chinese |
| `F1` | The full shortcut list |

Right-click the image for open, sort by, recent folders, copy, show-in-folder, open-with, move-to-trash and settings. In dual view, right-clicking a canvas opens that pane’s menu first and targets only that pane.

## Performance

Measured on Windows 10 Pro 22H2 (19045), 2 × Intel Xeon E5-2697 v4 (16 cores), 32 GB RAM, .NET 10.0.14, NativeAOT `win-x64`. The runs used an empty settings directory so they opened at the default fit window. Ten fresh processes for the 24 MP rows and five for the 100 MP row; median from `tools/bench.ps1`. Both columns come from the NativeAOT build of the release commit, and the archive row is the published asset. The full method, the raw runs and the history of every earlier release are in [docs/performance.md](docs/performance.md).

| Metric | Target | 0.7.3 | 0.8.0 |
| --- | --- | --- | --- |
| Cold start to first window | ≤ 500 ms | 254.8 ms | 234.0 ms |
| 24 MP JPEG first frame | ≤ 500 ms | 272.7 ms | 252.1 ms |
| 100 MP JPEG first frame (fit window) | ≤ 2.0 s | 336.1 ms | 299.3 ms |
| 24 MP fit-window peak working set | ≤ 250 MB | 68.1 MB | 66.9 MB |
| Windows x64 portable zip | ≤ 30 MB | 22.25 MiB | 22.32 MiB |

0.8.0 meets every target on the reference machine: the window is up in about 234 ms, a 24 MP image is on screen in about 252 ms and a 100 MP one in about 299 ms, with a peak working set of about 67 MB. Camera RAW support does not run during startup or a JPEG decode, so the difference from 0.7.3 is machine variance rather than a change: the same commit measured 256 ms and 273 ms for those two rows on an earlier run. The portable archive grew by 0.07 MiB, and the raw preview reader itself adds 0.01 MiB because it reuses the JPEG decoder already in the package. A cold first run can be slower while the operating system scans the executable, so the median is the number to compare with the budget. The numbers are measured, not projections.

## Known limitations

These are limitations, not a promise list.

- HEIC/HEIF is not supported, and it is named rather than hidden: opening a folder reports how many such files it skipped, and dropping one says which decoder is missing. Camera RAW opens through the camera's preview; a preview above 32 MP is decoded at half size for memory and the info panel says so. AVIF is supported by the Windows x64, macOS x64/arm64 and Linux x64/arm64 builds; Windows arm64 hides `.avif` until the decoder fault tracked as P0-7 is fixed.
- AVIF shows the first frame only; animated AVIF is not played. AVIF cannot be written by Save copy.
- Animated GIFs and animated WebP play; APNG remains a still image. Video is not supported.
- TIFF shows the first page only. BigTIFF is supported and fixture-tested; some exotic compression variants remain outside the support contract; the managed LibTiff path covers stripped, tiled, pyramidal and planar files, including 8/16-bit RGB, CMYK, RGBA, float and palette data.
- PSD/PSB are preview-only: the merged composite is shown, not a layer render; a file saved without "Maximize Compatibility" uses its embedded 1036 thumbnail when present, otherwise it reports "no merged image". The spike decodes RGB/grayscale/CMYK/Lab/Duotone/Multichannel/Bitmap/Indexed, 8/16/32-bit raw, RLE and ZIP (8/16/32-bit prediction); RGB ICC is applied, CMYK is converted through its own A2B table when the profile is a lut16Type one and through the bundled press table otherwise, 32-bit floats are converted from linear to sRGB with clipped highlights, and the information panel reports colour mode, layer count and resolution. A CMYK profile in another ICC form falls back to the bundled table; 16-bit output and 100% tile streaming are not implemented yet. PSB supports its 300,000 px limit, 8-byte layer lengths and 4-byte RLE row counts.
- No gallery, database, tags, ratings, search, batch conversion or rename, filters, layers, text, stitching, cloud sync or accounts.
- No tabs. Dual view is one window with two explicit A/B canvases, not a tab strip. No tray icon. A second launch forwards its path to the running window instead of opening another process, scoped to the same settings directory.
- Dual view loads bounded previews on both sides; per-canvas rotate/flip, save-copy and slideshow are deferred. Two 100 MP images at 100% simultaneously are not supported, and pair stepping (left N / right N+1) is not included.
- Crop, rotate and flip are session edits. There is no lossless JPEG rotation, and the original file is never rewritten. Editing is disabled in dual view and for proxy-only or tiled images.
- 16-bit PNGs are reported as 16-bit but displayed and re-saved as 8-bit.
- 100 MP images use a file-backed tile cache at 100%. The tile writer streams a JPEG's scanlines straight into the tile file, so a 10000 × 10000 JPEG peaks at about **128 MB** — down from the **478 MB** that 0.7.1 needed, measured with the same script on the same machine (three runs, working set sampled every 100 ms). The temporary tile file is still about 400 MB while the image is open. PNG cannot be streamed this way because Skia exposes no scanline decode for it, so a 48 MP PNG can still peak near 300 MB; smaller machines should keep very large PNGs to fit view.
- The Windows portable build is unsigned and the macOS build is not notarised. The Microsoft Store build is available through the Store listing; the portable build remains the offline/arm64 option.

## Build from source

You need the .NET 10 SDK. The solution targets `net10.0`; `global.json` pins the SDK to 10.0.100 with `rollForward: latestPatch`, and CI installs that pinned version through `actions/setup-dotnet`.

AVIF decoding also needs the bundled native decoder. Windows x64 uses Visual Studio C++ tools, CMake/Ninja, Python + Meson and NASM:

```powershell
powershell -ExecutionPolicy Bypass -File native/avif/build.ps1
```

macOS and Linux use CMake, Ninja, Meson and (on x64) NASM:

```bash
bash native/avif/build.sh
```

The packaging scripts build it automatically for their target. Without the native library, `.avif` is hidden from the file picker and folder scan, and the Windows AVIF test fails with a build instruction. The Windows arm64 archive deliberately ships without the decoder while P0-7 is open; `native/avif/build-win-arm64.ps1` still builds it with LLVM for the rebuild, but its output is not packaged:

```powershell
powershell -ExecutionPolicy Bypass -File native/avif/build-win-arm64.ps1 -LlvmDirectory "C:\Program Files\LLVM\bin"
```

See [native/avif/README.md](native/avif/README.md).

```bash
git clone https://github.com/RyzenWang/AirGlance.git
cd AirGlance
dotnet restore AirGlance.sln
dotnet build AirGlance.sln -c Release
dotnet test AirGlance.sln -c Release
```

Run it:

```bash
dotnet run --project src/AirGlance.App -- path/to/photo.jpg
```

NativeAOT publish for this machine:

```bash
dotnet publish src/AirGlance.App/AirGlance.App.csproj \
  -c Release -r win-x64 -p:PublishAot=true -p:StripSymbols=true
```

`packaging/scripts/pack.ps1` and `pack.sh` wrap the per-platform packaging. AOT builds cannot be cross-compiled, so each platform is built on its own machine.

Tests cover EXIF orientations 1–8, ICC conversion, scaled decoding, the natural sort, folder enumeration, settings recovery, thumbnail caching, export and filename safety, and the view model plus real window keyboard flow. See `tests/`.

## Command line

```text
AirGlance [options] [file or folder]

  -h, --help            Show help
      --version         Show the version
      --bench=startup   Measure first window, first frame and memory, then exit
      --bench=decode    Measure a fit-window decode, then exit
      --bench=scan      Measure folder enumeration and first thumbnails, then exit
      --bench=raw       Describe a RAW container (directories, previews, decode), then exit
  --                    Treat every following argument as a path
```

A folder opens its first supported image. The first displayable path wins; other arguments are ignored. `--bench=startup` prints `first_window_ms`, `first_frame_ms`, `decode_ms`, `image_mp` and `peak_ws_mb` to standard output. `--bench=raw` prints a RAW container's directories, the previews found inside it, the raw frame, the EXIF it read, the preview chosen for a full view and for a thumbnail, and whether the decode succeeded; given a folder it prints one summary line per RAW file instead. The exit code is 1 when no preview decoded, so it can be used in a script.

## Privacy

AirGlance makes no network connections: no `HttpClient`, no network sockets, no telemetry, no crash upload and no update check. A second launch hands its path to the running window over a local named pipe scoped to the same settings directory, so it never leaves the machine. The only outbound action is a link you click yourself: the GitHub entry in the status bar opens your browser. Settings live in the per-user settings folder; thumbnails live in the per-user cache and are removed after 30 days.

## License

MIT. See [LICENSE](LICENSE) and [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

More detail: [architecture](docs/architecture.md) · [format matrix](docs/formats.md) · [performance method](docs/performance.md) · [shipping](docs/shipping.md) · [interaction design](docs/design/interaction-v2.en.md) · [dual-canvas design v6](docs/design/dual-view-v6.en.md) · [changelog](CHANGELOG.md).
