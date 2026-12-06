using Kestrel.Core;

namespace Kestrel.Data;

/// <summary>What a scan found compared with what the database knew.</summary>
public sealed class ScanResult
{
    public int Added, Changed, Renamed, Removed, Total;
    /// <summary>Files that went away: their thumbnails are deleted at once.</summary>
    public List<long> RemovedIds = new();
    /// <summary>Files whose picture changed: their thumbnails are made again.</summary>
    public List<long> ChangedIds = new();
    public List<string> Errors = new();
    public bool Any => Added + Changed + Renamed + Removed > 0;
    public override string ToString() => $"{Total:N0} files · {Added:N0} new, {Changed:N0} changed, {Renamed:N0} renamed or moved, {Removed:N0} gone";
}

/// <summary>
/// Brings the database in line with what's on disk under a root: new files are added, changed ones marked for a new thumbnail,
/// gone ones forgotten. A file that disappears from one place and turns up in another with the same Windows file ID was
/// renamed or moved: it keeps its record (and thumbnail and level); moved to another folder, it loses that folder's tags.
/// </summary>
public static class Scanner
{
    /// <param name="scopes">Only these folders (each with or without everything below it); null for the whole root.</param>
    public static ScanResult Sync(Db db, string root, IFileIdProvider? ids, CancellationToken ct, Action<int>? found = null, IReadOnlyList<string>? skip = null, IReadOnlyList<(string dir, bool deep)>? scopes = null)
    {
        // Kestrel's own folders (the cache) are never looked at, even when they're inside the root
        var skipDirs = (skip ?? Array.Empty<string>()).Select(d => Path.GetFullPath(d).TrimEnd('\\', '/') + Path.DirectorySeparatorChar).ToList();
        var result = new ScanResult();
        root = Path.GetFullPath(root).TrimEnd('\\', '/');
        if (!Directory.Exists(root)) throw new DirectoryNotFoundException($"The folder {root} can't be reached. Is the drive connected?");

        var scopeList = scopes?.Select(x => (dir: Path.GetFullPath(x.dir).TrimEnd('\\', '/'), x.deep))
            .Where(x => string.Equals(x.dir, root, StringComparison.OrdinalIgnoreCase) || x.dir.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            .Distinct().ToList();
        bool InScope(string folder) => scopeList is null || scopeList.Any(x => string.Equals(folder, x.dir, StringComparison.OrdinalIgnoreCase)
            || (x.deep && folder.StartsWith(x.dir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)));
        var known = db.FilesUnder(root).Where(f => InScope(f.Folder)).ToDictionary(f => f.Path, StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var added = new List<FileRec>(); var changed = new List<FileRec>();
        var opts = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.System | FileAttributes.Hidden };
        var shallow = new EnumerationOptions { RecurseSubdirectories = false, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.System | FileAttributes.Hidden };
        IEnumerable<FileInfo> Files()
        {
            if (scopeList is null) { foreach (var f in new DirectoryInfo(root).EnumerateFiles("*", opts)) yield return f; yield break; }
            var done = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            // deep scopes first, so a folder inside one isn't read twice
            foreach (var (dir, deep) in scopeList.OrderByDescending(x => x.deep))
            {
                if (!Directory.Exists(dir)) continue;
                if (!deep && scopeList.Any(x => x.deep && (dir + Path.DirectorySeparatorChar).StartsWith(x.dir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))) continue;
                IEnumerable<FileInfo> list;
                try { list = new DirectoryInfo(dir).EnumerateFiles("*", deep ? opts : shallow).ToList(); } catch { continue; }
                foreach (var f in list) if (done.Add(f.FullName)) yield return f;
            }
        }
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        int n = 0;
        foreach (var info in Files())
        {
            ct.ThrowIfCancellationRequested();
            if (!MediaTypes.TryGetKind(info.Extension, out var kind)) continue;
            string path = info.FullName;
            if (skipDirs.Count > 0 && skipDirs.Any(d => path.StartsWith(d, StringComparison.OrdinalIgnoreCase))) continue;
            seen.Add(path);
            if (++n % 500 == 0) found?.Invoke(n);
            long size, mt, cr;
            try { size = info.Length; mt = new DateTimeOffset(info.LastWriteTimeUtc).ToUnixTimeSeconds(); cr = new DateTimeOffset(info.CreationTimeUtc).ToUnixTimeSeconds(); }
            catch (Exception e) { result.Errors.Add($"{path}: {e.Message}"); continue; }
            if (known.TryGetValue(path, out var rec))
            {
                if (rec.Size != size || rec.Mtime != mt) { rec.Size = size; rec.Mtime = mt; rec.Ctime = cr; changed.Add(rec); }
                continue;
            }
            added.Add(new FileRec
            {
                Path = path, Folder = info.DirectoryName ?? root, Name = info.Name, Ext = info.Extension.TrimStart('.').ToLowerInvariant(), Kind = kind,
                Size = size, Mtime = mt, Ctime = cr, Added = now,
            });
        }
        result.Total = seen.Count;

        var gone = known.Values.Where(f => !seen.Contains(f.Path)).ToList();
        var renamed = new List<(long, string, string, string)>();
        var movedAway = new List<long>();
        var movedFrom = new List<(long id, string from, string to)>();
        if (ids is not null)
        {
            foreach (var f in added) f.Fid = ids.GetFileId(f.Path, false);
            var goneById = new Dictionary<string, FileRec>();
            foreach (var g in gone) if (g.Fid is not null) goneById.TryAdd(g.Fid, g);
            if (goneById.Count > 0)
            {
                foreach (var f in added.ToList())
                {
                    if (f.Fid is null || !goneById.Remove(f.Fid, out var old)) continue;
                    renamed.Add((old.Id, f.Path, f.Folder, f.Name));
                    if (!string.Equals(old.Folder, f.Folder, StringComparison.OrdinalIgnoreCase)) { movedAway.Add(old.Id); movedFrom.Add((old.Id, old.Folder, f.Folder)); }
                    added.Remove(f); gone.Remove(old);
                }
            }
        }

        db.Apply(added, changed, renamed, gone.Select(g => g.Id));
        // A folder renamed or moved (it's gone, and everything in it arrived in one new folder) keeps its tags: they follow it.
        // Files moved one by one into another folder lose the old folder's tags.
        if (movedAway.Count > 0)
        {
            var byMove = movedFrom.GroupBy(m => (m.from, m.to), m => m.id, new PairComparer()).ToList();
            var keep = new HashSet<long>();
            foreach (var g in byMove)
            {
                var (from, to) = g.Key;
                if (Directory.Exists(from)) continue;
                if (!db.MoveScope(from, to)) continue;
                foreach (var id in g) keep.Add(id);
            }
            var drop = movedAway.Where(id => !keep.Contains(id)).ToList();
            if (drop.Count > 0) db.DropTags(drop);
        }
        result.Added = added.Count; result.Changed = changed.Count; result.Renamed = renamed.Count; result.Removed = gone.Count;
        result.RemovedIds = gone.Select(g => g.Id).ToList();
        result.ChangedIds = changed.Select(c => c.Id).ToList();
        return result;
    }
}

internal sealed class PairComparer : IEqualityComparer<(string, string)>
{
    public bool Equals((string, string) a, (string, string) b) => string.Equals(a.Item1, b.Item1, StringComparison.OrdinalIgnoreCase) && string.Equals(a.Item2, b.Item2, StringComparison.OrdinalIgnoreCase);
    public int GetHashCode((string, string) p) => HashCode.Combine(p.Item1.ToUpperInvariant(), p.Item2.ToUpperInvariant());
}
