# Kestrel: product

## Who and what it's for

One owner, on their own Windows laptop (see STANDARDS.md, section 1), sorting images and videos **by hand**. Collection Sorter
does the automatic sorting; Kestrel is for checking each file yourself: browse a working folder (by default
`E:\Pictures\IMGs\Sort`), look at the pictures and videos, mark them with tags by pressing keys, and delete, copy or move them.

## What it does

- **Root folder:** one folder at a time, changeable any time (top bar → Change root…, or Settings). Remembered between runs.
- **Folders:** browse the root's folders like Ginkgo's Browse: folder tiles with a cover, counts and size, then the folder's own
  files. Back, forward and up, with the mouse's back and forward buttons too.
- **All:** every file under the root in one view, with its own tags and tagged files.
- **Views:** Masonry, Rows and Grid (Ginkgo's layouts), tile size by slider, + / − or Ctrl + wheel.
- **Viewer** (Ginkgo's), with a right-hand panel of every detail of the file and the tag buttons.
- **Tags, per folder:** each folder (and All) has its own set: a name, a key (a letter or number Kestrel doesn't use) and a
  colour. Presets keep tags to reuse in other folders. A tagged file gets a ring in each of its tags' colours in the grid.
- **General, NSFW and Very:** built into every folder with keys G, N and V. One level per file, the same in its folder and in
  All; pressing another replaces it, pressing the same one clears it. Shown as a small pill (green, amber, red) on the tile.
- **File operations:** delete (Recycle Bin only), copy, cut and paste (Windows clipboard, so Explorer works too), Copy to…,
  Move to…, rename, Show in Explorer. Every one is written to `file-operations.log`.
- **Sort and filter:** combinable, each with reverse / its own ×, Clear buttons, and defaults set in Settings.
- **Watching:** files added, changed, renamed, moved or deleted outside Kestrel are noticed straight away.
- **Move to / Copy to any folder on the PC** (v0.3): pinned and recent folders first (shared with the phone), find a folder by
  name, paste a path, browse every drive, make a new folder. This replaces copy-and-paste into Explorer, which the phone can't do.
- **The phone app** (v0.3, Android): everything above from the phone, with a phone-first design and its own look.

## Build order

1. **v0.1:** window, Folders and All, the grid, thumbnails, watching for changes, G / N / V. ✔
2. **v0.2:** viewer, folder tags, the bottom bar's tag keys, presets. ✔
3. **v0.2:** file operations and the log. ✔
4. **v0.2:** sort, filters and their defaults. ✔
5. **v0.2:** GIF and video playback in the grid (Ginkgo's options), and Look (Appearance). ✔
6. **v0.3:** the phone app, and Move to / Copy to with pinned and recent folders. ✔
7. **v0.4:** updates from inside the app (PC and phone) and from Tether, with the shared update kit (app-standards/updates,
   kit 1.2): `Kestrel.Data/Updates/AppUpdater.cs`, `phone/lib/core/app_updater.dart`, `tools/updates/` copied in unchanged;
   `Kestrel.exe --quit`; the CI update test runs before anything is published. ✔

## Decided for this app (differs from STANDARDS.md / DESIGN.md)

| Standard | Kestrel | Why |
| --- | --- | --- |
| Every move can be undone; Ctrl+Z undoes the last move | **No undo.** Every file operation is written to a plain text log (`file-operations.log`, Settings → Storage / the log drawer). | The owner asked for a log to check, not undo. |
| A dialog naming the file before anything is removed | **Delete sends straight to the Recycle Bin**, with a toast saying what went. Still never a permanent delete; an error if the Recycle Bin can't take it. | Sorting means deleting a lot, one key press at a time. |
| NSFW and Very filters start off when the app opens | **Everything shows when Kestrel opens.** | Sorting needs to see every file. |
| A rail on the left | **A top bar** (section switch, path, view), as DESIGN.md allows for viewer-first apps like Ginkgo. | The work is mostly the pictures. |
| Folders are added to a list | **One root folder**, changeable any time. | The owner works in one sorting folder at a time. |
| Thumbnails in Ginkgo's packed files | **One small WebP file per thumbnail** in `Cache\thumbs`. | A file's thumbnail is deleted the moment the file is gone. |
| Repos are private | **Public**, like the owner's other apps. | GitHub Actions builds are free for public repos. |

Choices the standards leave to each app:

- **Watching folders** (not rescanning when asked): Kestrel stays open on the folder being sorted.
- **Tags belong to a folder.** A new subfolder starts with only General, NSFW and Very. A file moved to another folder (by Kestrel
  or in Explorer) arrives there without tags, but keeps its level and its All tags. A file renamed in the same folder keeps
  everything (recognised by its Windows file ID).
- **No automatic levels:** files in folders called NSFW or Very start with no level, like any other.
- **No "move everything with a tag" action for now:** filter by a tag, tick all, then cut and paste.
- **Reserved keys** (tags can't use them): F H I K L M Q R S X, 0 and 1, plus G N V.
- **A renamed or moved folder keeps its tags** (and its files theirs), whether renamed in Kestrel or in Explorer, as long as the
  whole folder went together and the new name had no tags of its own.
- **All's tags stay with a file** wherever it moves under the root; a folder's tags stay with the folder.
- **Pasting** works into a folder in Folders (not in All). Folders on the clipboard aren't pasted; files are.
- **Videos in the grid:** one at a time, where the mouse rests (default), on the chosen tile (for the keys), or off. Long GIFs
  play their first 5 s in the grid (changeable), all of it in the viewer.
- **The viewer** covers the top bar and grid but leaves the bottom bar, so the tag keys stay in sight; H hides that too.
- **Date taken** is read from JPEG EXIF; files without one go last when sorting by it and are left out when filtering by it.
- **Kestrel's own colours:** its icon and default accent are amber → vermilion (#ffc24b → #ff5a36), a pair none of
  the owner's other apps uses.
- **Fonts** are the suite's 21, converted to TrueType for WPF (the suite ships .woff2 for Electron).
- **Storage:** SQLite (`kestrel.db`) for files, levels, tags and presets; JSON for settings.

## The phone app

- **Connects like Shiori and Tether:** Kestrel on the PC runs a small server on the home Wi-Fi while it's open (Settings → Phone
  can switch it off). The phone finds it with a UDP "KESTREL?" (port 47830) and talks HTTP on port 47831. Pairing is a 6-digit
  code from Settings → Phone, good for 5 minutes and stopped after 5 wrong tries; each phone then has its own token (only its
  hash is kept, in `phones.json`). Phones can be forgotten on either side. It works on the home network only.
- **The PC does the work:** every list, sort, filter, tag, level and file operation goes through Kestrel on the PC, so the PC and
  the phone always agree and every operation is in the same `file-operations.log` (marked "From the phone" where it helps). The
  phone asks what changed every 3 seconds while it's open and reloads only when something did.
- **Built for the phone, not a shrunken PC window:** Folders, All and Settings along the bottom; long-press to select and drag to
  select a run; a tag bar along the bottom (General / NSFW / Very and the folder's tags, with counts, showing which of the
  selected files have each); Move to, Copy to, Rename and Delete in the selection bar; pinch to change the tile size; the number
  of columns follows the screen, folded or open; a full-screen viewer (swipe, pinch and double-tap zoom, swipe down to close).
- **Its own look** (Settings → Look on the phone), kept on the phone: 12 backgrounds (Dusk by default, OLED black for the phone),
  18 accents (Kestrel's amber by default), 7 fonts, corners, tile spacing, text size. The level colours are shared with the PC.
- **Pictures over Wi-Fi:** the grid uses Kestrel's thumbnails (one not made yet is made first); the viewer gets a picture sized to
  the phone and loads the original when you zoom in (or always, in Settings). Videos stream from the PC; types Android can't play
  (AVI, WMV, FLV) can be opened on the PC from the phone.
- **Delete on the phone** never asks either (as on the PC), unless "Ask before deleting" is switched on in the phone's Settings.
- **Kestrel must be open on the PC.** Tether opens it from the phone.

## Never in it

- Permanent deletes.
- Automatic sorting or AI (that's Collection Sorter).
- Editing pictures.
