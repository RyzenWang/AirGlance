# Choosing where an export goes — interaction design

> Status: **implemented** (`ExportPathPlan` plus the Save to row in `EditExportDialog`)
> Prototype: [export-save-path.html](export-save-path.html) (light/dark, English/Chinese, four states)
> Stills: [default state](export-save-path-default.png) · [another folder chosen, dark, Chinese](export-save-path-states.png) · [**actual screenshot**](export-save-path-implemented.png) (the real dialog, rendered headless)

## Goal

After a rotate, flip or crop, the export dialog always writes into the original's folder and
the user cannot change that. The goal is:

- **no change to the default**: the dialog still opens on the original's folder;
- **another folder can be chosen** in one click, without typing a path;
- the **final file** is visible before exporting, including the suffix a name clash produces;
- an unwritable target is explained **before** the export, not by a failure afterwards.

Out of scope: a directory tree, recent-folder list, batch export, opening the folder after
exporting. See "Out of scope" at the end.

## Where we are (code evidence)

| Location | Current behaviour |
| --- | --- |
| `EditExportDialog.cs:55` | `_folder = Path.GetDirectoryName(Path.GetFullPath(sourcePath))` — computed once, with no control to change it |
| `EditExportDialog.cs:242` | the file name defaults to `<name>-edited.jpg` and is the only input related to where the file goes |
| `EditExportDialog.cs:300-320` | the footer has `Cancel` and `Export copy` only |
| `MainWindowViewModel.cs:793-807` | `ExportEditedAsync(destinationPath, …)` combines `_folder` and the name; `ImageExporter.NextAvailablePath` avoids an existing file |
| `SaveCopyDialog.axaml:41-53` | the save-copy dialog already has a path field and a `Browse…` button |

So the two export paths disagree. The v1 design (`edit-export-v1.md`, "file name and path")
also specified "default location: the original's folder" plus a name-clash prompt; only the
file-name half shipped.

## Decisions

1. **Add a "Save to" row, defaulting to the original's folder.** It is a read-only path field
   plus a `Change…` button; clicking anywhere in the field does the same thing. Read-only keeps
   the target a real folder the system accepted, instead of a hand-typed string.
2. **Use the system folder picker** (`StorageProvider.OpenFolderPickerAsync`), not a home-grown
   tree. The panel looks native on macOS and Linux, which is a fair trade for consistency and
   for free access to the system sidebar and network locations.
3. **No "file exists" dialog.** Keep the never-overwrite rule (`NextAvailablePath` adds `-2`)
   but show the result up front: `Will save as DSCF0001-edited-2.jpg`. A silent rename becomes
   a visible one.
4. **Do not persist the last folder.** Every dialog opens on the original's folder, which matches
   the local, predictable positioning of the app; within one session the just-chosen folder is
   kept, so cancelling and reopening does not lose it. Persisting later should be an opt-in
   setting, not a silent `settings.json` write.
5. **Disable export when the target is unwritable; never fall back silently.** Read-only,
   missing or disconnected targets turn the field red, show the next step, and disable
   `Export copy`; the app never quietly writes into the original's folder instead.

## Layout

One row is inserted in the settings column between "File name" and the metadata checkbox. The
dialog grows from 500 to **596 px** tall; everything else stays (790 px wide, 24 px padding,
336 px settings column).

```text
┌─ EDIT / EXPORT ───────────────────────────────────── [×] ┐
│ Export copy                                               │
│ JPEG · 4000 × 3000 · cropped                              │
├───────────────────────────────────────────────────────────┤
│ ┌──────────────┐  FORMAT  [ JPEG ][ PNG ][ WebP ]         │
│ │              │  QUALITY ─────────────────────●────  90  │
│ │  cropped     │  SIZE    [ Original pixels  ▾ ] [ 4000 ] │
│ │  preview     │  FILE NAME [ DSCF0001-edited.jpg       ] │
│ └──────────────┘  SAVE TO   [ 📁 Pictures\2010\04-29 ] [Change…] │
│   4000×3000       Will save as DSCF0001-edited.jpg        │
│                   ☑ Keep EXIF and ICC metadata where supported │
├───────────────────────────────────────────────────────────┤
│                                    [ Cancel ] [ Export copy ] │
└───────────────────────────────────────────────────────────┘
```

| Element | Size / style |
| --- | --- |
| Row label | 10 px SemiBold, `InkTertiary`, +0.1em tracking (same as FORMAT/QUALITY) |
| Path field | 32 px tall, radius 8, `SurfaceRaised` fill, `Border` stroke, 13 px folder glyph on the left |
| `Change…` button | 32 px tall, 72 px wide, radius 8, `SurfaceRaised` fill, `BorderStrong` stroke |
| Note line | 11 px `InkTertiary`; `Danger` in the error states |
| Field to note | 8 px |
| Gap above the row | 14 px |

## States

| State | Trigger | Path field | Note line | Export button |
| --- | --- | --- | --- | --- |
| Default | dialog opens | original's folder, last two segments visible | `Will save as <name> (same folder as the original)` | enabled |
| Another folder | picker returns | new folder, last two segments visible | `Will save as <name>` | enabled |
| Name clash | the target already exists | unchanged | `A file with this name exists; it will be saved as <name>-2.jpg` | enabled |
| Read-only | picker returns a read-only folder, or the probe fails | red stroke | `This folder is read-only. Choose another folder.` | disabled |
| Missing | folder deleted or a network share dropped | red stroke | `That folder no longer exists. Choose another folder.` | disabled |
| Picker cancelled | the user cancels | unchanged | unchanged | unchanged |

The suffix rule stays `ImageExporter.NextAvailablePath` (`-2`, `-3`, …); no new algorithm.

## Interaction details

- **Hit area**: the whole path field opens the picker; `Change…` is a separate focusable button.
  Dropping a folder onto the field is accepted too (desktop convenience, P2, can be deferred).
- **Keyboard**: `Tab` runs FORMAT → QUALITY → SIZE → FILE NAME → SAVE TO → Change → metadata →
  Cancel → Export; `Enter` exports (`IsDefault`), `Esc` cancels; focus returns to `Change…` when
  the picker closes.
- **Screen readers**: the field's automation name is `Save to` and its value is the full path;
  `Change…` announces `Change save location`; the note line uses
  `AutomationProperties.LiveSetting=Polite` so an error is announced when it appears.
- **Path display**: middle truncation keeping the root (`C:\`, `\\server\share`) and the last
  two segments, with the full path in the tooltip. The field is read-only, so the only text
  interaction is selection.
- **Long paths**: over 260 characters follows the Windows long-path rules the app already
  declares; the note line shows the file name only, never the full path, so it cannot break the
  layout.

## Strings

| Key | English | Simplified Chinese |
| --- | --- | --- |
| `L.EditExportFolder` | `Save to` | `保存到` |
| `L.EditExportChangeFolder` | `Change…` | `更改…` |
| `L.EditExportWillSaveAs` | `Will save as {0}` | `将保存为 {0}` |
| `L.EditExportSameFolder` | `same folder as the original` | `与原图相同文件夹` |
| `L.EditExportNameTaken` | `A file with this name exists; it will be saved as {0}` | `同名文件已存在，将自动保存为 {0}` |
| `L.EditExportFolderReadOnly` | `This folder is read-only. Choose another folder.` | `该文件夹是只读的，请换一个文件夹。` |
| `L.EditExportFolderMissing` | `That folder no longer exists. Choose another folder.` | `找不到该文件夹，请重新选择。` |

The longest English string wraps to two lines at 336 px; the Chinese one fits on one.

## Errors and edge cases

| Case | Handling |
| --- | --- |
| No `StorageProvider` on the platform | hide `Change…`, keep the original folder and the note line; do not block exporting |
| The original's folder is read-only media (disc, read-only mount) | detected when the dialog opens, so it starts in the error state |
| Illegal characters or an empty name | existing validation (disabled button plus the current message), independent of location |
| A file with that name already exists | show the suffix; no overwrite, no dialog |
| The folder disappears after being chosen | catch `IOException` on export, map it to `That folder no longer exists…`, and move focus back to `Change…` |
| Network or removable media disconnects | same as the missing case; both `IOException` and `UnauthorizedAccessException` map to actionable text |
| Store (MSIX) build | full-trust desktop bridge, so the folder picker works and the chosen folder is outside the package |
| Dual canvas | v1 editing is single-canvas only, so this change only affects single-canvas exports |

## Compatibility

- No change to `settings.json` (the folder is not persisted).
- No change to the exported bytes: format, quality, size, metadata and the clash-suffix rule are
  untouched; only the target directory becomes variable.
- No change to the default: leaving `Change…` alone produces exactly today's result.

## Test plan

- **Unit**: target path resolution (folder + name + suffix), including an empty name, illegal
  characters and a missing folder;
- **UI (headless)**: inject a fake `IFolderPicker` and assert
  - the default state shows the original's folder and the "same folder" note;
  - choosing a folder updates the note and keeps the button enabled;
  - a read-only folder enters the error state and disables the button;
  - `Esc` writes nothing, `Enter` writes into the chosen folder;
- **Integration**: export into a temporary folder and assert the file appears there and that the
  original's folder gains **no** new file;
- **Manual matrix**: Windows 10/11, macOS (native panel), Linux (GTK panel), the Store package,
  read-only source media, UNC paths, a path longer than 260 characters.

## What shipped

| Piece | Where |
| --- | --- |
| Resolving and probing | `src/AirGlance.Core/Imaging/ExportPathPlan.cs`: `Resolve` picks the name and the `-2` suffix, `Probe` writes a zero-byte temporary file to test writability |
| Picker seam | `src/AirGlance.App/Views/FolderPicker.cs`: `IFolderPicker` and `StorageFolderPicker` (`StorageProvider.OpenFolderPickerAsync`) |
| Dialog | `EditExportDialog`: the row, `SyncTarget`, `ChangeFolderAsync`, `Compact`; height 500 → 596 |
| Strings | `LocalizationService`: eight, one more than planned because the parenthetical differs between the languages and concatenating it would read wrong |
| Tests | `ExportPathPlanTests` (8, naming and probing) and `EditExportDialogTests` (7, a fake picker drives the states) and `EditExportWriteTests` (3: a rotated export lands in the chosen folder, the source folder gains nothing, a second export gets `-2`) |

Differences from the draft:

- The path field is compacted to a **42-character budget** (`C:\…\<last segment>`) instead of
  always keeping two segments, because two segments hid the folder that matters on paths like
  `%TEMP%\<guid>\photos`; the full path stays in the tooltip.
- In the error states the Export button is disabled and clicking the field no longer opens the
  picker.
- A picker that throws `InvalidOperationException`/`NotSupportedException` (a platform without a
  storage provider) keeps the current folder instead of blocking the export.
- The dialog title stays "Ready to save"; the prototype's "Export copy" was not adopted.

## Out of scope

- A recent-export-folders list (a later, opt-in setting);
- a directory tree or favourites;
- exporting to several places, or opening the folder afterwards;
- merging this dialog with the save-copy dialog, which has a different job: it copies the
  original bytes, while this one writes an edited result.
