# Kestrel

Manual sorting for pictures and videos. Browse a folder (by default `E:\Pictures\IMGs\Sort`), look at every file, mark them
with your own keys, and delete, copy or move them. Collection Sorter does the automatic sorting; Kestrel is for doing it
yourself. What it's for and what was decided is in [PRODUCT.md](PRODUCT.md).

## Install and update

1. Download `Kestrel-v<version>-win-x64.zip` from the latest release.
2. Unzip it into `E:\Pictures`. The program is `E:\Pictures\Kestrel\App\Kestrel.exe`. No install, no admin rights.
3. **Updating** = replacing the `App` folder with the new one. Your settings, tags and thumbnails are kept.

## Where things live

| What | Where | Change it in |
| --- | --- | --- |
| Settings, the database (files, levels, tags, presets), logs, `file-operations.log` | `%LOCALAPPDATA%\Kestrel` | Settings → Storage |
| Thumbnails (one small file each, deleted as soon as the file is gone) | `E:\Pictures\Kestrel\Cache\thumbs` | Settings → Storage (Move…, Clear) |
| ffmpeg and ffprobe (video thumbnails and lengths) | `App\tools` | — |

## Using it

- **Top bar:** Folders | All, back / forward / up, where you are, Change root…, then Masonry / Rows / Grid, tile size, Keys,
  Log and Settings.
- **Folders:** click a folder to open it. Its own files show after its subfolders.
- **All:** every file under the root.
- **Ticking:** Ctrl+click, Ctrl+Space or Shift for a range; Ctrl+A ticks every file shown. Esc clears the ticks.
- **General / NSFW / Very:** G, N or V on the ticked files (or the chosen one). Again clears it.
- **Status bar:** what's running (bar, %, time taken, time left, Pause), and this folder's tag keys with counts.
- **Changes outside Kestrel** (new, renamed, moved, deleted files) show up by themselves.

## Keys

| Key | Does |
| --- | --- |
| K | Keyboard shortcuts |
| F, F11 | Full screen |
| H | Hide the bars |
| L | Log |
| S | Settings |
| Esc | Close or leave, innermost first; then clear the ticks |
| Mouse back, Alt+←, Backspace | Back |
| Mouse forward, Alt+→ | Forward |
| Alt+↑ | Up one folder |
| ← → ↑ ↓, Home, End, Page Up/Down | Move through the tiles |
| Enter, double-click | Open the folder or file |
| + −, Ctrl + wheel | Tile size |
| Ctrl+click, Ctrl+Space, Shift | Tick |
| Ctrl+A | Tick every file shown |
| Ctrl+Tab | Folders / All |
| G, N, V | General, NSFW, Very |

## For developers

- .NET 8, WPF. `src/Kestrel.Core` (layouts from Ginkgo, sorting of names, progress maths), `src/Kestrel.Data` (database,
  scanner, watcher, thumbnails, logs), `src/Kestrel.App` (the window).
- `dotnet build Kestrel.sln`, `dotnet run --project tests/Kestrel.Tests` (runs on Linux too).
- Run from source and the data and cache go in `dev-root` inside the repo. `KESTREL_ROOT` and `KESTREL_DATA` point them
  elsewhere; `KESTREL_TOOLS` is where ffmpeg is.
- **Self-test:** `Kestrel.exe --selftest` opens every screen, saves pictures to `KESTREL_SHOTS`, and exits non-zero on a problem.
- **Releases:** every push builds on `windows-latest`: tests → ffmpeg → publish → self-test of the packaged app → a release named
  after `<Version>` in `src/Kestrel.App/Kestrel.App.csproj`, with notes from `notes/v<version>.md`. Raise the version for every
  change worth downloading. The self-test's pictures go to the `selftest` pre-release.

Design and behaviour rules: [DESIGN.md](DESIGN.md) and [STANDARDS.md](STANDARDS.md) (copies of the shared standards; Kestrel's
own choices are in PRODUCT.md).
