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

## Build order

1. **v0.1:** window, Folders and All, the grid, thumbnails, watching for changes, G / N / V. ✔
2. Viewer, folder tags, the bottom bar's tag keys, presets.
3. File operations and the log.
4. Sort, filters and their defaults.
5. GIF and video playback in the grid (Ginkgo's options), then Appearance.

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
- **Reserved keys** (tags can't use them): F H I K L M Q R S, 0 and 1.
- **Storage:** SQLite (`kestrel.db`) for files, levels, tags and presets; JSON for settings.

## Never in it

- Permanent deletes.
- Automatic sorting or AI (that's Collection Sorter).
- Editing pictures.
