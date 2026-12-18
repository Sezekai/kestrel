# Kestrel

Manual sorting for pictures and videos. Browse a folder (by default `E:\Pictures\IMGs\Sort`), look at every file, mark them
with your own keys, and delete, copy or move them. Collection Sorter does the automatic sorting; Kestrel is for doing it
yourself. What it's for and what was decided is in [PRODUCT.md](PRODUCT.md).

## Install and update

1. Download `Kestrel-v<version>-win-x64.zip` from the latest release.
2. Unzip it into `E:\Pictures`. The program is `E:\Pictures\Kestrel\App\Kestrel.exe`. No install, no admin rights.
3. **Updating** = replacing the `App` folder with the new one. Your settings, tags and thumbnails are kept. Kestrel checks
   for a new version each time it starts; when there is one, **Update to vX** in the title bar opens its download page.

## Where things live

| What | Where | Change it in |
| --- | --- | --- |
| Settings, the database (files, levels, tags, presets), logs, `file-operations.log` | `%LOCALAPPDATA%\Kestrel` | Settings → Storage |
| Thumbnails (one small file each, deleted as soon as the file is gone) | `E:\Pictures\Kestrel\Cache\thumbs` | Settings → Storage (Move…, Clear) |
| The look and saved themes (`appearance.json`), fonts you added (`fonts`) | `%LOCALAPPDATA%\Kestrel` | Look |
| ffmpeg and ffprobe (video thumbnails and lengths) | `App\tools` | — |

## Using it

- **Top bar:** Folders | All, back / forward / up, where you are, then Change root…, Tags, Playback, Keys, Log, Look and Settings.
- **Summary line:** filter by name (/), Sort (with reverse), Filters (types, levels, tags, formats, sizes, shape, length,
  dates), a chip for each filter in use with its own ×, Clear sort, Clear filters, then Masonry / Rows / Grid and tile size.
- **Folders:** click a folder to open it; its own files show after its subfolders. **All:** every file under the root.
- **Tags:** Tags (Ctrl+T) shows this folder's tags: add one with a name, a key and a colour, change any of them, save one as a
  preset (☆), or add presets. Press a tag's key to put it on the ticked files (or the chosen one); press it again to take it
  off. Each tag is a coloured ring on the tile; General, NSFW and Very (G, N, V) are pills in the top left.
- **Bottom bar:** what's running (bar, %, time taken, time left, Pause) and this place's keys with counts; click one to use it.
- **Viewer:** Enter or double-click. The picture, GIF or video with a panel of its details, level and tag buttons, and actions.
- **Files:** Delete (straight to the Recycle Bin), Ctrl+C / Ctrl+X / Ctrl+V (Explorer too), Copy to… / Move to…, F2 rename.
  Every one is in `file-operations.log` (Log → File operations log).
- **Playback (Q):** animate GIFs (first 5 s, at most 20 at once), videos in the grid (where the mouse rests, the chosen tile, or
  off, with or without sound), and the viewer's autoplay, loop and sound.
- **Look:** themes, background, accent, font, text size, corners, density, buttons, outline and highlight; themes export to
  `.theme.json` for the other apps.
- **Settings:** the root folder, the grid, default sort and filters for Folders and for All, tag presets, storage, reset.
- **Changes outside Kestrel** (new, renamed, moved, deleted files) show up by themselves.

## Keys

| Key | Does |
| --- | --- |
| K | Keyboard shortcuts |
| F, F11 | Full screen |
| H | Hide the bars (in the viewer, its panel) |
| L | Log |
| S | Settings |
| Q | GIF and video playback |
| / | Filter by name |
| Esc | Close or leave, innermost first; then clear the ticks |
| Mouse back, Alt+←, Backspace | Back (closes the viewer) |
| Mouse forward, Alt+→ | Forward |
| Alt+↑ | Up one folder |
| ← → ↑ ↓, Home, End, Page Up/Down | Move through the tiles (in the viewer: previous / next) |
| Enter, double-click | Open the folder, or the file in the viewer |
| + −, Ctrl + wheel | Tile size (in the viewer: zoom) |
| X, Ctrl+click, Ctrl+Space, Shift | Tick |
| Ctrl+A | Tick every file shown |
| Ctrl + arrows | Move while holding Ctrl (for Ctrl+Space), ticking nothing |
| Ctrl+Tab | Folders / All |
| R | Shuffle |
| G, N, V | General, NSFW, Very |
| A tag's key | Put the tag on / take it off |
| Ctrl+T | Tags |
| Delete | Send to the Recycle Bin |
| Ctrl+C, Ctrl+X, Ctrl+V | Copy, cut, paste |
| Ctrl+Shift+C, Ctrl+Shift+M | Copy to…, Move to… |
| F2 | Rename |
| Viewer: ↑ ↓ | Zoom (volume for videos) |
| Viewer: 0, 1, double-click | Fit, actual size |
| Viewer: Space, M, Shift+← → | Play/pause, sound, 5 s back/on |
| Viewer: X | Tick |

## For developers

- .NET 8, WPF. `src/Kestrel.Core` (layouts from Ginkgo, sorting of names, progress maths), `src/Kestrel.Data` (database,
  scanner, watcher, thumbnails, sort and filters, copy/move/rename, EXIF, logs), `src/Kestrel.App` (the window; the video
  engine, sound mixer and timeline are Ginkgo's, the theme engine follows DESIGN.md).
- `dotnet build Kestrel.sln`, `dotnet run --project tests/Kestrel.Tests` (runs on Linux too).
- Run from source and the data and cache go in `dev-root` inside the repo. `KESTREL_ROOT` and `KESTREL_DATA` point them
  elsewhere; `KESTREL_TOOLS` is where ffmpeg is.
- **Self-test:** `Kestrel.exe --selftest` opens every screen, saves pictures to `KESTREL_SHOTS`, and exits non-zero on a problem.
- **Releases:** every push builds on `windows-latest`: tests → ffmpeg → publish → self-test of the packaged app → a release named
  after `<Version>` in `src/Kestrel.App/Kestrel.App.csproj`, with notes from `notes/v<version>.md`. Raise the version for every
  change worth downloading. The self-test's pictures go to the `selftest` pre-release.

Design and behaviour rules: [DESIGN.md](DESIGN.md) and [STANDARDS.md](STANDARDS.md) (copies of the shared standards; Kestrel's
own choices are in PRODUCT.md).
