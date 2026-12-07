# Feature backlog

What the viewer does not do yet, ordered by what a user would notice per unit of work.
[`optimization-backlog.md`](optimization-backlog.md) is about cost, correctness and
maintainability; this page is about capability.

Every "missing" claim below was checked in the source, and two of them were measured rather than
assumed: the APNG probe and the slideshow wrap are noted in the rows.

Capture-date sort, reopening the last folder, remembered export settings and the single export
dialog shipped in the unreleased 0.8.1 line, so their rows are gone from this page.

## Small: a few hours each, low risk

| # | Item | Why it matters | Evidence |
| --- | --- | --- | --- |
| F-2 | Remember the window position | Size and maximised state are saved, position is not, so a moved window returns to the centre | `AppSettings.cs` has `WindowWidth`, `WindowHeight`, `WindowMaximized`; `MainWindow.axaml.Chrome.cs:28` starts at `CenterScreen` |
| F-5 | Slideshow shuffle | The slideshow advances in name order and wraps around the folder forever, which is fine; there is no random order and no per-run seed | `MainWindowViewModel.cs:2197` tick calls `NextAsync`, whose navigator wraps; `SlideshowSeconds` is the only option |
| F-6 | Filmstrip thumbnail size | The strip is one fixed size; 160 px tiles are small on a 4K display and large on a laptop | `ThumbnailCache` stores 160 px entries, no size setting |

## Medium: a day or two, needs care at the edges

| # | Item | Why it matters | Evidence |
| --- | --- | --- | --- |
| F-7 | Multi-page TIFF paging | The first page is shown and the rest are unreachable, while `PageUp`/`PageDown` already mean previous/next image | `docs/formats.md` "First page only"; `MainWindow.axaml.Input.cs:262-265` |
| F-8 | Batch export | Exporting twenty photos the same way means twenty dialogs; the dialog and the writer already exist, the missing part is a selection in the filmstrip and a queue | `ImageExporter`, `EditExportDialog`, single-selection filmstrip |
| F-9 | Delete or move to trash, with confirmation | The viewer can show a file but not get rid of a bad shot; must use the platform recycle bin, never `File.Delete` | no delete action in any menu; `L.ShowInFolder` shows the menu shape already exists |
| F-10 | Favourite folders | Ten recent folders are offered, but a user's three photo libraries are not | `AppSettings.RecentFolders` only |
| F-11 | Straighten, and undo in the edit drawer | Rotation is 90° steps and the only way back is Reset, so a slightly crooked horizon cannot be fixed and a wrong flip loses the crop | `MainWindow.axaml.Edit.cs` (rotate/flip/crop/reset only), `EditTransform` |

## Large: worth planning, not a spare afternoon

| # | Item | Why it matters | Evidence |
| --- | --- | --- | --- |
| F-13 | HEIC/HEIF | iPhones and many cameras write it; it needs libheif (and its HEVC decoder), a new native dependency of the kind AVIF already established | `docs/formats.md` "not supported" |
| F-14 | APNG playback | Measured on 2026-12-01: a three-frame APNG built with Pillow makes `ImageDecoder.DecodeAnimation` return null because SkiaSharp 4.157.0 reports `FrameCount = 1` for it, so it is not the wiring gap it looks like — it needs a decoder that exposes the frames | probe against `animated-apng.png`; `ImageDecoder.cs:287-302` is format-agnostic and returns null when the codec reports one frame |
| F-15 | Animated AVIF | libavif can hand over frames; today only the first frame is shown | `docs/formats.md` AVIF row |
| F-16 | Print and PDF export | A viewer that can export should be able to print; needs page setup and scaling decisions | no `Print` code path |
| F-17 | ICC override and soft proofing | ICC is converted to sRGB, but a user cannot pick a display profile or simulate a printer | `ImageMetadata.IccAppliedToPixels`, `IccProfile` |
| F-18 | Rating and tagging | Would turn a folder into a contact sheet; needs a sidecar (XMP) or a local database, which the "no library" positioning deliberately avoids | no rating/tag code |

## Deliberately out of scope

- **RAW development.** Camera RAW opens through the camera's preview; demosaicing, colour
  matrices and lens correction are a different product. `docs/formats.md` states the trade-off.
- **A general editor.** Exposure, curves, layers and healing are not planned; the drawer does
  rotate, flip and crop only.
- **Video.** Not a viewer feature; it needs a media stack.

## Recommended next three

1. **F-8** (batch export): the largest user-visible win here that needs no new dependency, and
   it builds directly on the export dialog and writer.
2. **F-9** (delete or move to trash): the most requested missing action once a folder is open,
   but it must go through the platform recycle bin and ask for confirmation.
3. **F-2 + F-5** (window position, slideshow shuffle): small, and both are settings-only
   changes that reuse data the app already stores.

## How this page is kept honest

Each row names the file that decides whether the feature exists. When a row is implemented,
move it to `CHANGELOG.md` and delete it here; when a claim stops being true, the reference
points at the code that changed.
