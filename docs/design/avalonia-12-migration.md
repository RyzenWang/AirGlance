# Avalonia 12 migration

> Status: **blocked on a migration, not a dependency bump** (2026-12-08).
> Dependabot PR #15 (Avalonia 11.3.23 → 12.2.1) was closed; its branch does not
> compile. `origin/spike/avalonia-12-evaluation` (commit `23a3a26`, "does not
> build") is an earlier partial attempt against a different tree.

## Why this is not a package bump

Avalonia 12 removes or renames APIs the window chrome, input layer and clipboard
code rely on. The compiler stops on the first wave of errors, so the list below is
a floor, not the full migration:

| Area | Current use | Avalonia 12 break |
| --- | --- | --- |
| Input gestures | `Avalonia.Input.Gestures` in `src/AirGlance.App/Controls/ImageViewer.cs:145-146` | `Gestures` is inaccessible (`CS0122`); the public gesture/pinch API changed |
| Window decorations | `Window.SystemDecorations` in `DialogChrome.cs`, `EditExportDialog.cs`, `MainWindow.axaml.Chrome.cs` | Obsolete; use `WindowDecorations` (`CS0618`). The current assignments also hit `CS0176` because the new enum is not an instance member |
| Extended client area | `ExtendClientAreaChromeHints` (`Avalonia.Platform`) and `Window.ExtendClientAreaChromeHints` in the dialog and main-window chrome | Type and property removed (`CS0103`, `CS0234`, `CS1061`); the custom chrome/title-bar path needs the replacement API |
| Clipboard | `IClipboard.SetTextAsync` in `src/AirGlance.App/Views/DualCanvasView.Menu.cs` | Member no longer exists (`CS1061`); copy-path and other clipboard calls need the new async clipboard API |

Observed on all three CI platforms (Windows, Ubuntu 22.04, macOS) with only
`Directory.Packages.props` bumped, so these are source changes, not runner issues.

## Migration checklist

1. Branch from `main` (do not reuse the Dependabot PR) and bump all six Avalonia
   packages (`Avalonia`, `.Desktop`, `.Themes.Fluent`, `.Fonts.Inter`, `.Headless`,
   `.Headless.XUnit`) together; mixed 11/12 assemblies are not supported.
2. Fix the compile errors above, then build again: expect a second wave of API
   changes once the first is resolved.
3. Audit the custom window chrome end to end: `DialogChrome`, main-window title
   bar, fullscreen, transparency levels, extended client area, and the Maximize
   button reservation in the right header.
4. Audit pointer/gesture handling in `ImageViewer` (wheel zoom, drag pan,
   double-click, pinch/touch) and the dual-canvas divider drag.
5. Audit clipboard use: copy image, copy path, and pasting into external apps.
6. Update the headless test host (`Avalonia.Headless.XUnit`) and run the full
   suite; the current count is 457 tests (Core 355, App 102). Do not accept a run
   where discovery drops to zero.
7. Run the app on Windows, macOS and Linux, including dark/light themes, fonts,
   native menus and file pickers. Re-check the Angle/`av_libglesv2.dll` native
   asset if the graphics stack changes.
8. Package validation: a `release.yml` dry run with all six archives, the packaged
   smoke tests (including native `windows-11-arm` and Linux `xvfb`), and a visual
   check of the title bar and dialogs on each OS.
9. Update `docs/architecture.md` and the screenshot set if the rendering or chrome
   changes are visible, and call out the framework upgrade in `CHANGELOG.md`.

## Current dependency facts

- Pinned today: Avalonia 11.3.23, SkiaSharp 4.159.0, Svg.Skia 5.2.5
  ([`Directory.Packages.props`](../../Directory.Packages.props)).
- Target: Avalonia 12.2.1 or the current 12.x patch at the time of the migration.
- The closed PR #15 and the spike branch are reference material only; the
  migration should start from a fresh branch on current `main`.
