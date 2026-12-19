using System.IO;
using Kestrel.App.Phone;
using Kestrel.Core;
using Kestrel.Data;

namespace Kestrel.App;

/// <summary>
/// What the phone app can do, carried out by the window so the PC and the phone always agree: the phone's changes show on the
/// PC straight away, and the PC's on the phone (it asks for /api/state every few seconds and reloads when the number there
/// changes). Work that touches the window's picture of the files runs on the window's thread; reading the database and sorting
/// happen in the background.
/// </summary>
public partial class MainWindow
{
    private PhoneServer? _phone;
    private long _gen = 1;
    internal const string FromPhone = "From the phone";

    /// <summary>Something the phone shows changed: it will reload.</summary>
    private void Bump() => Interlocked.Increment(ref _gen);

    internal string PhoneRoot => _root;
    internal PhoneServer? Phone => _phone;

    private void StartPhoneServer()
    {
        _phone ??= new PhoneServer(this);
        if (!_settings.PhoneServer) return;
        int port = int.TryParse(Environment.GetEnvironmentVariable("KESTREL_PORT"), out var p) && p > 0 ? p : _settings.PhonePort;
        _ = _phone.Start(port).ContinueWith(_ => Dispatcher.BeginInvoke(() => { if (SettingsOpen && _settingsWin?.Title == "Settings") RefreshPhoneSection(); }));
    }

    private Task<T> OnUi<T>(Func<T> work) => Dispatcher.InvokeAsync(work).Task;

    internal void PhoneToast(string text) => Dispatcher.BeginInvoke(() => Toast(text));

    private static JobDto? Job(JobProgress? j) => j is null || j.Finished ? null
        : new JobDto(j.Name, j.Current, j.Done, j.Total, j.Fraction, j.Elapsed, double.IsNaN(j.SecondsLeft) ? null : j.SecondsLeft, j.Stalled);

    internal Task<StateDto> PhoneState() => OnUi(() => new StateDto(
        Interlocked.Read(ref _gen), App.Version, Environment.MachineName, _root, _rootOk, Job(_scanJob), Job(_opJob),
        _thumbs.Waiting > 0 ? Job(_thumbs.Job) : null, _settings.LevelColours, _settings.DefaultFolders, _settings.DefaultAll,
        _settings.PinnedFolders.ToList(), _settings.RecentFolders.ToList(), _files.Count, ReservedKeys, _lastOpError));

    internal Task<(bool, string)> PhoneRescan() => OnUi(() => { Rescan(null, force: true); return (true, "Looking at the files again."); });

    internal FileRec? PhoneFile(long id) => Dispatcher.Invoke(() => _files.TryGetValue(id, out var f) ? f : null);

    /// <summary>The thumbnail's file. One that isn't made yet goes to the front of the queue, and the phone waits a few seconds for it.</summary>
    internal async Task<string?> PhoneThumb(long id, CancellationToken ct)
    {
        var f = PhoneFile(id);
        if (f is null) return null;
        string path = _cache.PathFor(id);
        if (File.Exists(path)) return path;
        if (f.Thumb == 2) return null;
        _thumbs.Prioritise(new[] { id });
        for (int i = 0; i < 40 && !ct.IsCancellationRequested; i++)
        {
            await Task.Delay(150, ct).ContinueWith(_ => { });
            if (File.Exists(path)) return path;
            if (f.Thumb == 2) return null;
        }
        return null;
    }

    // ---- a place ----

    internal async Task<ListDto> PhoneList(ListRequest r)
    {
        long gen = Interlocked.Read(ref _gen);
        bool all = r.Section == "All";
        var snap = await OnUi(() =>
        {
            string folder = all ? "" : string.IsNullOrWhiteSpace(r.Folder) ? _root : r.Folder!.TrimEnd('\\', '/');
            if (folder.Length == 2 && folder[1] == ':') folder += "\\";
            bool under = all || IsUnderRoot(folder);
            bool exists = all ? _rootOk : under && Directory.Exists(folder);
            var files = !under ? new List<FileRec>() : all ? _files.Values.ToList() : _byFolder.TryGetValue(folder, out var l) ? l.ToList() : new List<FileRec>();
            var folders = new List<FolderDto>();
            if (!all && exists)
                foreach (var dir in SubfoldersOf(folder))
                {
                    var info = _folderStats.TryGetValue(dir, out var s) ? s : new FolderInfo { Path = dir, Name = Path.GetFileName(dir), Subfolders = _children.TryGetValue(dir, out var k) ? k.Count : 0 };
                    folders.Add(new FolderDto(info.Path, info.Name, info.Files, info.Subfolders, info.Size, info.CoverId));
                }
            var crumbs = new List<CrumbDto>();
            string rootName = Path.GetFileName(_root.TrimEnd('\\')) is { Length: > 0 } rn ? rn : _root;
            if (all) crumbs.Add(new CrumbDto("All", ""));
            else if (under)
            {
                for (string? d = folder; d is not null && d.Length >= _root.Length; d = Path.GetDirectoryName(d))
                {
                    crumbs.Insert(0, new CrumbDto(string.Equals(d, _root, StringComparison.OrdinalIgnoreCase) ? rootName : Path.GetFileName(d), d));
                    if (string.Equals(d, _root, StringComparison.OrdinalIgnoreCase)) break;
                }
            }
            string name = all ? "All" : string.Equals(folder, _root, StringComparison.OrdinalIgnoreCase) ? rootName : Path.GetFileName(folder.TrimEnd('\\'));
            var query = (r.Query ?? (all ? _settings.DefaultAll : _settings.DefaultFolders)).Copy();
            return (folder, exists, files, folders, crumbs, name, query);
        });
        var (folderPath, ok, list, subs, path, title, q) = snap;
        string scope = all ? Db.AllScope : folderPath;
        var tags = scope.Length == 0 ? new List<TagRec>() : _db.Tags(scope);
        var on = scope.Length == 0 ? new Dictionary<long, List<long>>() : _db.TagsOn(scope);
        IReadOnlyCollection<long>? TagsOf(long id) => on.TryGetValue(id, out var x) ? x : null;
        var shown = q.Apply(list, TagsOf);
        var levelCounts = new int[3];
        foreach (var f in list) if (f.Level is int lv and >= 0 and <= 2) levelCounts[lv]++;
        var tagDtos = tags.Select(t => new TagDto(t.Id, t.Scope, t.Name, t.Key, t.Colour, t.Order, list.Count(f => on.TryGetValue(f.Id, out var x) && x.Contains(t.Id)))).ToList();
        var fileDtos = shown.Select(f => Dto(f, TagsOf(f.Id))).ToList();
        return new ListDto(all ? "All" : "Folders", folderPath, title, ok, path, subs, fileDtos, list.Count, tagDtos, levelCounts, gen);
    }

    private static FileDto Dto(FileRec f, IReadOnlyCollection<long>? tags) => new(
        f.Id, f.Name, f.Folder, f.Ext, (int)f.Kind, f.Size, f.W, f.H, f.Duration, f.Mtime, f.Ctime, f.Taken, f.Added, f.Level,
        tags?.ToArray() ?? Array.Empty<long>(), f.Thumb);

    private bool IsUnderRoot(string folder) =>
        string.Equals(folder.TrimEnd('\\'), _root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)
        || folder.StartsWith(_root.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);

    // ---- levels and tags on files ----

    private List<FileRec> Known(IEnumerable<long> ids) => ids.Select(id => _files.TryGetValue(id, out var f) ? f : null).Where(f => f is not null).Cast<FileRec>().ToList();

    internal Task<(bool, string)> PhoneSetLevel(List<long> ids, int? level) => OnUi(() =>
    {
        if (level is < 0 or > 2) level = null;
        var files = Known(ids);
        if (files.Count == 0) return (false, "Those files aren't there any more.");
        _db.SetLevel(files.Select(f => f.Id), level);
        foreach (var f in files) f.Level = level;
        Bump();
        View.InvalidateVisual(); UpdateTagKeys(); ViewerChanged();
        return (true, level is null ? "Level taken off." : $"Set to {ViewQuery.LevelName(level.Value)}.");
    });

    internal Task<(bool, string)> PhoneSetTag(List<long> ids, long tagId, bool on) => OnUi(() =>
    {
        var tag = _db.Tag(tagId);
        if (tag is null) return (false, "That tag was removed on the PC.");
        var files = Known(ids);
        if (files.Count == 0) return (false, "Those files aren't there any more.");
        _db.SetTag(files.Select(f => f.Id), tagId, on);
        if (string.Equals(tag.Scope, _scope, StringComparison.OrdinalIgnoreCase))
            foreach (var f in files)
            {
                if (!_tagsOn.TryGetValue(f.Id, out var l)) _tagsOn[f.Id] = l = new List<long>(2);
                if (on) { if (!l.Contains(tagId)) l.Add(tagId); } else l.Remove(tagId);
            }
        Bump();
        View.InvalidateVisual(); UpdateTagKeys(); ViewerChanged();
        return (true, on ? $"Tagged {tag.Name}." : $"Took {tag.Name} off.");
    });

    // ---- the tags themselves ----

    internal Task<object> PhoneTags(string scope) => Task.Run<object>(() =>
    {
        var tags = scope.Length == 0 ? new List<TagRec>() : _db.Tags(scope);
        var on = scope.Length == 0 ? new Dictionary<long, List<long>>() : _db.TagsOn(scope);
        return new
        {
            tags = tags.Select(t => new TagDto(t.Id, t.Scope, t.Name, t.Key, t.Colour, t.Order, on.Values.Count(l => l.Contains(t.Id)))).ToList(),
            presets = _db.Presets().Select(p => new TagDto(p.Id, "preset", p.Name, p.Key, p.Colour, 0, 0)).ToList(),
            colours = Looks.Category,
        };
    });

    /// <summary>After the phone changed a folder's tags: the PC shows them if it's in that folder.</summary>
    private void TagsChangedFor(string scope)
    {
        if (string.Equals(scope, _scope, StringComparison.OrdinalIgnoreCase))
        {
            _tags = _db.Tags(_scope);
            _tagsOn = _db.TagsOn(_scope);
        }
        AfterTagsChanged();
    }

    internal Task<(bool, string)> PhoneAddTag(TagEdit e) => OnUi(() =>
    {
        string scope = e.Scope ?? "";
        if (scope.Length == 0) return (false, "Which folder is the tag for?");
        var tags = _db.Tags(scope);
        string name = (e.Name ?? "").Trim(), key = (e.Key ?? "").Trim().ToUpperInvariant();
        if (TagProblemIn(tags, name, key, null) is { } problem) return (false, problem);
        string colour = Looks.IsColour(e.Colour ?? "") ? e.Colour! : Looks.Category.FirstOrDefault(c => !tags.Any(t => string.Equals(t.Colour, c, StringComparison.OrdinalIgnoreCase))) ?? Looks.Category[0];
        _db.AddTag(scope, name, key, colour);
        AppLog.Info($"{FromPhone}: added the tag {name} ({key}).");
        TagsChangedFor(scope);
        return (true, $"Added {name}.");
    });

    internal Task<(bool, string)> PhoneEditTag(long id, TagEdit e) => OnUi(() =>
    {
        var t = _db.Tag(id);
        if (t is null) return (false, "That tag was removed on the PC.");
        var tags = _db.Tags(t.Scope);
        string name = e.Name?.Trim() ?? t.Name, key = e.Key?.Trim().ToUpperInvariant() ?? t.Key;
        if ((name != t.Name || key != t.Key) && TagProblemIn(tags, name, key, t) is { } problem) return (false, problem);
        t.Name = name; t.Key = key;
        if (e.Colour is { } c && Looks.IsColour(c)) t.Colour = c;
        if (e.Order is { } o) t.Order = o;
        _db.UpdateTag(t);
        TagsChangedFor(t.Scope);
        return (true, "Saved.");
    });

    internal Task<(bool, string)> PhoneDeleteTag(long id) => OnUi(() =>
    {
        var t = _db.Tag(id);
        if (t is null) return (true, "It's gone already.");
        _db.DeleteTag(id);
        AppLog.Info($"{FromPhone}: removed the tag {t.Name}.");
        TagsChangedFor(t.Scope);
        return (true, $"Removed {t.Name}.");
    });

    internal Task<(bool, string)> PhoneReorderTags(string scope, List<long> ids) => OnUi(() =>
    {
        var tags = _db.Tags(scope);
        for (int i = 0; i < ids.Count; i++)
            if (tags.FirstOrDefault(t => t.Id == ids[i]) is { } t) { t.Order = i; _db.UpdateTag(t); }
        TagsChangedFor(scope);
        return (true, "Saved.");
    });

    internal Task<(bool, string)> PhoneTagsFromPresets(string scope, List<long>? ids) => OnUi(() =>
    {
        if (string.IsNullOrEmpty(scope)) return (false, "Which folder?");
        var tags = _db.Tags(scope);
        int n = 0; string? last = null;
        foreach (var p in _db.Presets().Where(p => ids is not { Count: > 0 } || ids.Contains(p.Id)))
        {
            if (tags.Any(t => string.Equals(t.Name, p.Name, StringComparison.OrdinalIgnoreCase))) { last = $"{p.Name} is here already."; continue; }
            if (TagProblemIn(tags, p.Name, p.Key, null) is { } problem) { last = problem; continue; }
            tags.Add(_db.AddTag(scope, p.Name, p.Key, p.Colour)); n++;
        }
        TagsChangedFor(scope);
        return n > 0 ? (true, n == 1 ? "Added 1 preset." : $"Added {n} presets.") : (false, last ?? "Every preset is here already, or its key is taken.");
    });

    internal Task<(bool, string)> PhoneSavePreset(long id, TagEdit e) => OnUi(() =>
    {
        string name = (e.Name ?? "").Trim(), key = (e.Key ?? "").Trim().ToUpperInvariant();
        string colour = Looks.IsColour(e.Colour ?? "") ? e.Colour! : Looks.Category[0];
        if (name.Length == 0) return (false, "Give the preset a name.");
        if (key.Length != 1 || !char.IsLetterOrDigit(key[0])) return (false, "Give it a key: one letter or number.");
        if (KeyTaken(key)) return (false, $"{key} is one of Kestrel's own keys.");
        var presets = _db.Presets();
        var same = presets.FirstOrDefault(p => p.Id != id && string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
        if (id < 0 && same is not null) { same.Key = key; same.Colour = colour; _db.UpdatePreset(same); return (true, $"Updated the preset {name}."); }
        if (same is not null) return (false, $"There's already a preset called {name}.");
        if (id < 0) { _db.AddPreset(name, key, colour); return (true, $"Saved {name} as a preset."); }
        var pr = presets.FirstOrDefault(p => p.Id == id);
        if (pr is null) return (false, "That preset was removed.");
        pr.Name = name; pr.Key = key; pr.Colour = colour; _db.UpdatePreset(pr);
        return (true, "Saved.");
    });

    internal Task<(bool, string)> PhoneDeletePreset(long id) => OnUi(() => { _db.DeletePreset(id); return (true, "Removed."); });

    // ---- file operations ----

    internal Task<(bool, string)> PhoneDelete(List<long> ids) => OnUi(() =>
    {
        var files = Known(ids);
        if (files.Count == 0) return (false, "Those files aren't there any more.");
        var problem = DeleteFiles(files, FromPhone);
        return problem is null ? (true, files.Count == 1 ? $"Sending {files[0].Name} to the Recycle Bin." : $"Sending {files.Count:N0} files to the Recycle Bin.") : (false, problem);
    });

    internal Task<(bool, string)> PhoneRename(long id, string name) => OnUi(() =>
    {
        if (!_files.TryGetValue(id, out var f)) return (false, "That file isn't there any more.");
        name = name.Trim();
        if (name == f.Name) return (true, "Unchanged.");
        if (Transfer.NameProblem(name) is { } p) return (false, p);
        if (!string.Equals(name, f.Name, StringComparison.OrdinalIgnoreCase) && File.Exists(Path.Combine(f.Folder, name))) return (false, $"There's already a file called {name} in this folder.");
        try
        {
            string to = Transfer.Rename(f.Path, name);
            f.Path = to; f.Name = Path.GetFileName(to); f.Ext = Path.GetExtension(to).TrimStart('.').ToLowerInvariant();
            Bump(); ViewerChanged(); ShowPlace(_place, true);
            Rescan(new() { (f.Folder, false) });
            return (true, $"Renamed to {f.Name}.");
        }
        catch (Exception e) { return (false, $"It couldn't be renamed: {e.Message}"); }
    });

    internal Task<TransferCheck> PhoneTransferCheck(List<long> ids, string dest) => OnUi(() =>
    {
        dest = dest.Trim();
        if (dest.Length == 0) return new TransferCheck(new(), 0, false, "Choose a folder.");
        if (!Directory.Exists(dest)) return new TransferCheck(new(), 0, false, "That folder isn't there any more.");
        var files = Known(ids);
        var clashes = new List<string>(); int same = 0;
        foreach (var f in files)
        {
            if (string.Equals(f.Folder.TrimEnd('\\'), dest.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) { same++; continue; }
            if (File.Exists(Path.Combine(dest, f.Name))) clashes.Add(f.Name);
        }
        return new TransferCheck(clashes, same, true, files.Count == 0 ? "Those files aren't there any more." : null);
    });

    internal Task<(bool, string)> PhoneTransfer(List<long> ids, string dest, bool move, string? clash) => OnUi(() =>
    {
        var files = Known(ids);
        if (files.Count == 0) return (false, "Those files aren't there any more.");
        var c = clash switch { "skip" or "Skip" => Clash.Skip, "replace" or "Replace" => Clash.Replace, _ => Clash.KeepBoth };
        var problem = TransferFiles(files.Select(f => f.Path).ToList(), dest.Trim(), move, null, c, FromPhone);
        if (problem is not null) return (false, problem);
        string where = Path.GetFileName(dest.TrimEnd('\\')) is { Length: > 0 } n ? n : dest;
        return (true, $"{(move ? "Moving" : "Copying")} {Human.Count(files.Count, "file", "files")} to {where}.");
    });

    internal Task<(bool, string)> PhoneOpenOnPc(long id) => OnUi(() =>
    {
        if (!_files.TryGetValue(id, out var f)) return (false, "That file isn't there any more.");
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(f.Path) { UseShellExecute = true }); return (true, $"Opened {f.Name} on the PC."); }
        catch (Exception e) { return (false, "Windows couldn't open it: " + e.Message); }
    });

    // ---- folders ----

    internal Task<(bool, string)> PhoneNewFolder(string parent, string name) => OnUi(() =>
    {
        name = name.Trim();
        if (string.IsNullOrWhiteSpace(parent) || !Directory.Exists(parent)) return (false, "That folder isn't there any more.");
        if (Transfer.NameProblem(name) is { } p) return (false, p);
        string path = Path.Combine(parent, name);
        if (Directory.Exists(path) || File.Exists(path)) return (false, $"There's already something called {name} there.");
        try
        {
            Directory.CreateDirectory(path);
            OpLog.Write("New folder", path);
            if (IsUnderRoot(parent)) Rescan(new() { (parent, true) });
            Bump();
            return (true, path);
        }
        catch (Exception e) { return (false, "It couldn't be made: " + e.Message); }
    });

    internal Task<(bool, string)> PhoneRenameFolder(string path, string name) => OnUi(() =>
    {
        name = name.Trim();
        if (!Directory.Exists(path)) return (false, "That folder isn't there any more.");
        if (string.Equals(path.TrimEnd('\\'), _root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return (false, "Kestrel's own folder can't be renamed from here.");
        if (Transfer.NameProblem(name) is { } p) return (false, p);
        string dest = Path.Combine(Path.GetDirectoryName(path)!, name);
        if (!string.Equals(dest, path, StringComparison.OrdinalIgnoreCase) && Directory.Exists(dest)) return (false, $"There's already a folder called {name} there.");
        try
        {
            string to = Transfer.Rename(path, name);
            Rescan(new() { (path, true), (to, true), (Path.GetDirectoryName(path)!, false) });
            return (true, to);
        }
        catch (Exception e) { return (false, "It couldn't be renamed: " + e.Message); }
    });

    internal Task<(bool, string)> PhoneDeleteFolder(string path) => OnUi(() =>
    {
        if (!Directory.Exists(path)) return (true, "It's gone already.");
        if (!IsUnderRoot(path) || string.Equals(path.TrimEnd('\\'), _root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return (false, "Only folders inside Kestrel's folder can be deleted from the phone.");
        string parent = Path.GetDirectoryName(path)!;
        RunSta(() =>
        {
            if (RecycleBin.Send(path, out var err)) OpLog.Write("Deleted folder (Recycle Bin)", path, null, FromPhone);
            else { _lastOpError = $"{Path.GetFileName(path)} wasn't deleted: {err}"; AppLog.Error($"{path} wasn't deleted: {err}."); OpLog.Write("Folder not deleted", path, null, err); }
        }, () => { Rescan(new() { (path, true), (parent, false) }); ShowPlace(_place, true); });
        return (true, $"Sending {Path.GetFileName(path)} to the Recycle Bin.");
    });

    // ---- destinations and settings ----

    /// <summary>Folders under Kestrel's folder whose name has <paramref name="q"/> in it (for Move to… on the phone).</summary>
    internal Task<List<string>> PhoneFindFolders(string q) => OnUi(() =>
    {
        q = q.Trim();
        if (q.Length == 0) return new List<string>();
        return AllFolders().Where(d => Path.GetFileName(d).Contains(q, StringComparison.OrdinalIgnoreCase)).Take(80).ToList();
    });

    internal Task<(bool, string)> PhonePin(string path, bool pinned) => OnUi(() =>
    {
        PinDestination(path, pinned);
        return (true, pinned ? "Pinned." : "Unpinned.");
    });

    internal Task<(bool, string)> PhoneSettings(SettingsPatch p) => OnUi(() =>
    {
        if (p.LevelColours is { Length: 3 } lc && lc.All(Looks.IsColour)) { _settings.LevelColours = lc; ApplyLevelColours(); }
        if (p.DefaultFolders is { } df) _settings.DefaultFolders = df.AsDefault();
        if (p.DefaultAll is { } da) _settings.DefaultAll = da.AsDefault();
        _settings.Save();
        Bump();
        if (p.Root is { Length: > 0 } root && !string.Equals(root.TrimEnd('\\'), _root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
        {
            if (!Directory.Exists(root)) return (false, "That folder isn't there.");
            _settings.RootFolder = root; _settings.Save();
            AppLog.Info($"{FromPhone}: Kestrel's folder is now {root}.");
            OpenRoot(root);
        }
        return (true, "Saved.");
    });
}
