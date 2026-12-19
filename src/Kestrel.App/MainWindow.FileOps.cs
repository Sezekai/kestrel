using System.Collections.Specialized;
using System.IO;
using System.Windows;
using Kestrel.Core;
using Kestrel.Data;

namespace Kestrel.App;

/// <summary>
/// File operations: Delete (to the Recycle Bin only, never permanently, no question asked), Copy and Cut (the Windows clipboard,
/// so Explorer can paste them too), Paste into the folder you're in, Copy to… / Move to…, and Rename. Every one is written to
/// file-operations.log. There's no undo (PRODUCT.md).
/// </summary>
public partial class MainWindow
{
    private JobProgress? _opJob;

    /// <summary>What an action applies to: the file in the viewer, else the ticked files, else the chosen one.</summary>
    private List<FileRec> ActionTargets() => ViewerOpen && ViewerFile is { } vf ? new List<FileRec> { vf } : Targets();

    // ---- delete ----

    private void DeleteTargets()
    {
        var files = ActionTargets();
        if (files.Count == 0) { Toast("Choose or tick the files to delete first."); return; }
        DeleteFiles(files);
    }

    /// <summary>Sends files to the Recycle Bin. Returns why it couldn't start, or null.</summary>
    private string? DeleteFiles(List<FileRec> files, string? who = null)
    {
        if (_opJob is { Finished: false }) { const string busy = "Wait for the file operation that's running to finish."; if (who is null) Toast(busy); return busy; }
        var job = _opJob = new JobProgress(files.Count == 1 ? "Deleting" : $"Deleting {files.Count:N0} files", files.Count);
        job.Current = files.Count == 1 ? files[0].Name : $"{files[0].Name} and {files.Count - 1:N0} more";
        // gone from the grid (and the viewer moves on) at once; anything Windows keeps comes back
        _lastOpError = null;
        ForgetFiles(files);
        if (ViewerOpen) ViewerFilesChanged();
        ShowPlace(_place, true);
        var paths = files.Select(f => f.Path).ToList();
        List<(string path, string error)> left = new();
        RunSta(() => { left = RecycleBin.SendMany(paths, n => job.Step(n)); }, () =>
        {
            job.Finish();
            var kept = left.Select(l => l.path).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var p in paths)
                if (kept.Contains(p)) { var err = left.First(l => string.Equals(l.path, p, StringComparison.OrdinalIgnoreCase)).error; AppLog.Error($"{p} wasn't deleted: {err}."); OpLog.Write("Not deleted", p, null, err); }
                else OpLog.Write("Deleted (Recycle Bin)", p);
            int gone = paths.Count - kept.Count;
            if (gone > 0) Toast((who is null ? "" : who + ": ") + (gone == 1 && files.Count == 1 ? $"Sent {files[0].Name} to the Recycle Bin." : $"Sent {gone:N0} files to the Recycle Bin."));
            if (kept.Count > 0)
            {
                _lastOpError = kept.Count == 1 ? $"Not deleted: {Path.GetFileName(left[0].path)}: {left[0].error}" : $"{kept.Count:N0} files weren't deleted, so they're back. The log says why.";
                Toast(_lastOpError, true);
            }
            Rescan(files.Select(f => (f.Folder, false)).Distinct().ToList(), force: kept.Count > 0);
        });
        return null;
    }

    /// <summary>The last file operation's problem, for the phone (cleared when the next one starts).</summary>
    private string? _lastOpError;

    /// <summary>Takes files out of what's shown at once (the next scan tidies the database and thumbnails).</summary>
    private void ForgetFiles(List<FileRec> files)
    {
        foreach (var f in files)
        {
            _files.Remove(f.Id);
            if (_byFolder.TryGetValue(f.Folder, out var l)) l.Remove(f);
            _ticked.Remove(f.Id);
            _tagsOn.Remove(f.Id);
            _cache.Delete(f.Id); _images.Forget(f.Id); _thumbs.Forget(f.Id);
        }
        Bump();
    }

    private List<(string, bool)>? _opScopes;

    private void AfterFilesChanged()
    {
        if (ViewerOpen) ViewerFilesChanged();
        ShowPlace(_place, true);
        // the folders involved are looked at again straight away (the watcher would see them too, a moment later)
        Rescan(_opScopes ?? new() { (_place.Folder, false) });
        _opScopes = null;
    }

    /// <summary>Runs work on its own thread (Windows' Recycle Bin wants one that can show its own question), then <paramref name="done"/> on the window's.</summary>
    private void RunSta(Action work, Action done)
    {
        var t = new Thread(() =>
        {
            try { work(); }
            catch (Exception e) { AppLog.Error("A file operation stopped: " + e.Message); }
            Dispatcher.BeginInvoke(done);
        }) { IsBackground = true, Name = "Kestrel file operation" };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
    }

    // ---- the clipboard ----

    private void CopyTargets(bool cut)
    {
        var files = ActionTargets();
        if (files.Count == 0) { Toast($"Choose or tick the files to {(cut ? "cut" : "copy")} first."); return; }
        try
        {
            var list = new StringCollection();
            foreach (var f in files) list.Add(f.Path);
            var data = new DataObject();
            data.SetFileDropList(list);
            // Explorer reads this to know whether pasting moves (2) or copies (5)
            data.SetData("Preferred DropEffect", new MemoryStream(BitConverter.GetBytes(cut ? 2 : 5)));
            Clipboard.SetDataObject(data, true);
            _cut = cut ? files.Select(f => f.Path).ToHashSet(StringComparer.OrdinalIgnoreCase) : null;
            View.InvalidateVisual();
            Toast(cut ? $"Cut {Human.Count(files.Count, "file", "files")}: paste (Ctrl+V) in a folder here or in Explorer to move {(files.Count == 1 ? "it" : "them")}."
                      : $"Copied {Human.Count(files.Count, "file", "files")}: paste (Ctrl+V) in a folder here or in Explorer.");
        }
        catch (Exception e) { Toast("The clipboard is busy (another program has it); try again. " + e.Message, true); }
    }

    private HashSet<string>? _cut;

    private void Paste()
    {
        if (_place.Section != "Folders" || ViewerOpen) { Toast("Open a folder (in Folders) to paste into."); return; }
        StringCollection? drop = null; bool move = false;
        try
        {
            if (!Clipboard.ContainsFileDropList()) { Toast("There are no files on the clipboard to paste."); return; }
            drop = Clipboard.GetFileDropList();
            if (Clipboard.GetData("Preferred DropEffect") is MemoryStream ms && ms.Length >= 4)
            {
                var b = new byte[4]; ms.Read(b, 0, 4);
                move = (BitConverter.ToInt32(b, 0) & 2) != 0;
            }
        }
        catch (Exception e) { Toast("The clipboard is busy (another program has it); try again. " + e.Message, true); return; }
        var sources = drop!.Cast<string>().ToList();
        var folders = sources.Where(Directory.Exists).ToList();
        var files = sources.Where(File.Exists).ToList();
        if (folders.Count > 0) Toast($"Folders aren't pasted here ({folders.Count:N0} skipped); use Explorer for whole folders.");
        if (files.Count == 0) return;
        TransferFiles(files, _place.Folder, move, () =>
        {
            if (move) { try { Clipboard.Clear(); } catch { } _cut = null; }
        });
    }

    // ---- copy to / move to ----

    private void CopyOrMoveTo(bool move)
    {
        var files = ActionTargets();
        if (files.Count == 0) { Toast($"Choose or tick the files to {(move ? "move" : "copy")} first."); return; }
        string? dest = PickDestination(move, files.Count);
        if (dest is null) return;
        TransferFiles(files.Select(f => f.Path).ToList(), dest, move, null);
    }

    /// <summary>Copies or moves files into a folder, asking first about any name already in use there (unless
    /// <paramref name="clashForAll"/> already says what to do, as it does from the phone). Returns why it couldn't start, or null.</summary>
    private string? TransferFiles(List<string> sources, string folder, bool move, Action? after, Clash? clashForAll = null, string? who = null)
    {
        if (_opJob is { Finished: false }) { const string busy = "Wait for the file operation that's running to finish."; if (who is null) Toast(busy); return busy; }
        if (!Directory.Exists(folder)) { string gone = $"{folder} isn't there any more."; if (who is null) Toast(gone, true); return gone; }
        // name clashes are settled before anything starts
        var plan = new List<(string src, Clash clash)>();
        Clash? forAll = clashForAll;
        var clashes = sources.Where(s => File.Exists(Path.Combine(folder, Path.GetFileName(s))) && !string.Equals(Path.GetDirectoryName(s), folder.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        int left = clashes.Count;
        foreach (var s in sources)
        {
            if (!clashes.Contains(s)) { plan.Add((s, Clash.KeepBoth)); continue; }
            left--;
            if (forAll is { } c) { plan.Add((s, c)); continue; }
            var (pick, all) = Dialog.Choose(this, $"{Path.GetFileName(s)} is already in {Path.GetFileName(folder.TrimEnd('\\'))}",
                "Keep both adds a number to the new one's name. Replace sends the one that's there to the Recycle Bin first.",
                new[] { "Keep both", "Skip", "Replace" }, left > 0);
            if (pick < 0) { Toast(move ? "Nothing was moved." : "Nothing was copied."); return null; }
            var choice = (Clash)pick;
            if (all) forAll = choice;
            plan.Add((s, choice));
        }
        var job = _opJob = new JobProgress($"{(move ? "Moving" : "Copying")} {Human.Count(plan.Count, "file", "files")}", plan.Count);
        _lastOpError = null;
        RememberDestination(folder);
        int done = 0, skipped = 0;
        var failed = new List<string>();
        RunSta(() =>
        {
            foreach (var (src, clash) in plan)
            {
                job.Current = Path.GetFileName(src);
                try
                {
                    var r = Transfer.One(src, folder, move, clash, p => RecycleBin.Send(p, out _));
                    if (r is null) skipped++; else done++;
                }
                catch (Exception e)
                {
                    failed.Add($"{Path.GetFileName(src)}: {e.Message}");
                    AppLog.Error($"{(move ? "Moving" : "Copying")} {src} to {folder} failed: {e.Message}.");
                    OpLog.Write(move ? "Move failed" : "Copy failed", src, folder, e.Message);
                }
                job.Step();
            }
        }, () =>
        {
            job.Finish();
            string verb = move ? "Moved" : "Copied";
            Toast((who is null ? "" : who + ": ") + $"{verb} {Human.Count(done, "file", "files")} to {Path.GetFileName(folder.TrimEnd('\\'))}" + (skipped > 0 ? $"; skipped {skipped:N0}" : "") + ".");
            if (failed.Count > 0)
            {
                _lastOpError = failed.Count == 1 ? failed[0] : $"{failed.Count:N0} files couldn't be {(move ? "moved" : "copied")}. The log says why.";
                Toast(_lastOpError, true);
            }
            after?.Invoke();
            _opScopes = plan.Select(p => (Path.GetDirectoryName(p.src) ?? folder, false)).Append((folder.TrimEnd('\\'), false)).Distinct().ToList();
            if (move && done > 0)
            {
                // moved files leave this place at once; the scan brings them in wherever they went
                var movedPaths = plan.Select(p => p.src).Where(p => !File.Exists(p)).ToHashSet(StringComparer.OrdinalIgnoreCase);
                ForgetFiles(_files.Values.Where(f => movedPaths.Contains(f.Path)).ToList());
            }
            AfterFilesChanged();
        });
        return null;
    }

    // ---- rename ----

    private void RenameChosen()
    {
        var files = ActionTargets();
        if (files.Count != 1)
        {
            if (files.Count > 1 && !ViewerOpen) Toast("Rename one file at a time: choose it without ticking others.");
            return;
        }
        var f = files[0];
        string? name = Ui.Ask(this, "Rename", $"A new name for {f.Name}. It keeps its level and tags.", f.Name, "Rename", n =>
        {
            if (Transfer.NameProblem(n) is { } p) return p;
            if (!string.Equals(n, f.Name, StringComparison.OrdinalIgnoreCase) && File.Exists(Path.Combine(f.Folder, n))) return $"There's already a file called {n} in this folder.";
            return null;
        });
        if (name is null || name == f.Name) return;
        try
        {
            string to = Transfer.Rename(f.Path, name);
            f.Path = to; f.Name = Path.GetFileName(to); f.Ext = Path.GetExtension(to).TrimStart('.').ToLowerInvariant();
            Bump();
            ViewerChanged();
            ShowPlace(_place, true);
            Rescan(new() { (f.Folder, false) });
        }
        catch (Exception e) { Toast($"{f.Name} couldn't be renamed: {e.Message}", true); }
    }

    private void RenameFolder(FolderInfo fo)
    {
        string? name = Ui.Ask(this, "Rename folder", $"A new name for {fo.Name}. Its tags, and its files' tags, go with it.", fo.Name, "Rename", n =>
        {
            if (Transfer.NameProblem(n) is { } p) return p;
            string dest = Path.Combine(Path.GetDirectoryName(fo.Path)!, n);
            if (!string.Equals(dest, fo.Path, StringComparison.OrdinalIgnoreCase) && Directory.Exists(dest)) return $"There's already a folder called {n} here.";
            return null;
        });
        if (name is null || name == fo.Name) return;
        try
        {
            string to = Transfer.Rename(fo.Path, name);      // the scan sees the whole folder arrive under its new name and moves its tags with it
            Rescan(new() { (fo.Path, true), (to, true), (Path.GetDirectoryName(fo.Path)!, false) });
        }
        catch (Exception e) { Toast($"{fo.Name} couldn't be renamed: {e.Message}", true); }
    }

    private void DeleteFolder(FolderInfo fo)
    {
        if (!Confirm($"Send {fo.Name} to the Recycle Bin?", $"The folder and everything in it ({Human.Count(fo.Files, "picture or video", "pictures and videos")}, {Human.Size(fo.Size)}) go to the Recycle Bin. Its tags are forgotten.", "Send to Recycle Bin")) return;
        RunSta(() =>
        {
            if (RecycleBin.Send(fo.Path, out var err)) OpLog.Write("Deleted folder (Recycle Bin)", fo.Path);
            else { AppLog.Error($"{fo.Path} wasn't deleted: {err}."); OpLog.Write("Folder not deleted", fo.Path, null, err); }
        }, () => { Rescan(new() { (fo.Path, true), (Path.GetDirectoryName(fo.Path)!, false) }); ShowPlace(_place, true); });
    }
}
