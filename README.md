# Kestrel

Manual sorting for pictures and videos. Browse a folder (by default `E:\Pictures\IMGs\Sort`), look at every file, mark them
with your own keys, and delete, copy or move them. Collection Sorter does the automatic sorting; Kestrel is for doing it
yourself. What it's for and what was decided is in [PRODUCT.md](PRODUCT.md).

## Install and update

1. Download `Kestrel-v<version>-windows.zip` from the latest release.
2. Unzip it into `E:\Pictures`. The program is `E:\Pictures\Kestrel\App\Kestrel.exe`. No install, no admin rights.
3. **Updating: press Update.** A few seconds after it starts (and twice a day) Kestrel asks GitHub for a newer version. When
   there is one, **Update to X** shows in the title bar and in Settings → About. It shows the size and what's new, downloads with
   a progress bar, checks the download, then restarts into the new version ("Restart now" or "When I close Kestrel"). Your
   settings, tags and thumbnails live outside `App`, so they're kept; if anything goes wrong the old version is put back.
   **Tether** can do the same from the phone. **By hand:** replace the `App` folder with the new one.
4. The phone app updates itself the same way (Settings → About → Update): it downloads the APK and opens Android's installer.

## The phone app

`Kestrel-v<version>-android.apk` in the same release is Kestrel for the phone. Everything is done by Kestrel on the PC (it has
to be open there; Tether can open it from the phone), so the PC and the phone always agree.

1. Install the APK on the phone, on the same Wi-Fi as the PC.
2. Open it: it finds Kestrel on the PC by itself (or type the PC's address, shown in Kestrel's Settings → Phone).
3. In Kestrel on the PC: Settings → Phone → **Make a pairing code**, and type the 6 digits on the phone.
   If Windows asks about the firewall, allow Kestrel on private networks (or press **Allow through the firewall** there).

On the phone: Folders and All with masonry, rows or a square grid (pinch to resize; it fits the phone folded or open);
long-press to select (keep the finger down and drag to select a run), the tag bar along the bottom (General, NSFW, Very and
the folder's tags), **Move to / Copy to** any folder on the PC, Delete (to the PC's Recycle Bin), Rename, sort and filters,
tags and presets, new folders, the viewer (swipe, pinch, videos with sound, GIFs, details), the file log, and its own Look.

## Move to and Copy to

Ctrl+Shift+M / Ctrl+Shift+C (or the right-click menu, or the phone's selection bar) send the chosen files to any folder on the
PC. Pinned folders and the last ones used come first, the same on the PC and the phone; typing finds any folder under the root
by name or takes a pasted path; Browse… (on the phone: Browse the PC) reaches every drive, and a new folder can be made there.
Pin a folder with its pin.

## Where things live

| What | Where | Change it in |
| --- | --- | --- |
| Settings, the database (files, levels, tags, presets), logs, `file-operations.log` | `%LOCALAPPDATA%\Kestrel` | Settings → Storage |
| Thumbnails (one small file each, deleted as soon as the file is gone) | `E:\Pictures\Kestrel\Cache\thumbs` | Settings → Storage (Move…, Clear) |
| The look and saved themes (`appearance.json`), fonts you added (`fonts`) | `%LOCALAPPDATA%\Kestrel` | Look |
| ffmpeg and ffprobe (video thumbnails and lengths) | `App\tools` | — |
| Paired phones (`phones.json`, only a hash of each phone's token) | `%LOCALAPPDATA%\Kestrel` | Settings → Phone |
| On the phone: the paired PC, the phone's look and choices | the app's own storage | the phone's Settings |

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

- **Phone app:** Flutter (Android) in `phone/`. `flutter test` there draws every screen with sample data into `phone/build/shots`
  (folded and open). Kestrel's server for it is `src/Kestrel.App/Phone` (ASP.NET Core inside the app: HTTP on port 47831,
  "KESTREL?" over UDP on 47830 to be found, a token per paired phone); `MainWindow.Phone.cs` carries out what the phone asks.

- .NET 8, WPF. `src/Kestrel.Core` (layouts from Ginkgo, sorting of names, progress maths), `src/Kestrel.Data` (database,
  scanner, watcher, thumbnails, sort and filters, copy/move/rename, EXIF, logs), `src/Kestrel.App` (the window; the video
  engine, sound mixer and timeline are Ginkgo's, the theme engine follows DESIGN.md).
- `dotnet build Kestrel.sln`, `dotnet run --project tests/Kestrel.Tests` (runs on Linux too).
- Run from source and the data and cache go in `dev-root` inside the repo. `KESTREL_ROOT` and `KESTREL_DATA` point them
  elsewhere; `KESTREL_TOOLS` is where ffmpeg is.
- **Self-test:** `Kestrel.exe --selftest` opens every screen, saves pictures to `KESTREL_SHOTS`, and exits non-zero on a problem.
- **Releases:** every push builds on `windows-latest` (tests → ffmpeg → publish → self-test of the packaged app, which also
  pairs like a phone and uses the server) and the APK on Ubuntu (analyze, tests, screens, build), then a release named
  after `<Version>` in `src/Kestrel.App/Kestrel.App.csproj`, with notes from `notes/v<version>.md`. Raise the version for every
  change worth downloading. The self-tests' pictures (PC and phone) go to the `selftest` pre-release. The APK is signed with the
  key in the secrets `KESTREL_KEYSTORE_B64` and `KESTREL_KEYSTORE_PASSWORD`, so each version installs over the last.

Design and behaviour rules: [DESIGN.md](DESIGN.md) and [STANDARDS.md](STANDARDS.md) (copies of the shared standards; Kestrel's
own choices are in PRODUCT.md).
