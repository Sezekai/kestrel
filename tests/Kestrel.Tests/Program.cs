using Kestrel.Core;
using Kestrel.Core.Layout;
using Kestrel.Data;
using SkiaSharp;

// Plain checks, run by the build before anything is published. No test framework: a failure prints and the exit code is 1.
int pass = 0, fail = 0;
void Check(bool ok, string name) { if (ok) pass++; else { fail++; Console.WriteLine("FAIL: " + name); } }

// ---- names in Explorer's order ----
{
    var names = new List<string> { "pic 10.png", "pic 2.png", "Pic 1.png", "a.png", "pic 02b.png" };
    names.Sort(NaturalComparer.Instance);
    Check(string.Join("|", names) == "a.png|Pic 1.png|pic 2.png|pic 02b.png|pic 10.png", "natural order: " + string.Join("|", names));
}

// ---- back and forward ----
{
    var h = new History<string>();
    h.Go("a"); h.Go("b"); h.Go("c");
    Check(h.Back() == "b" && h.Back() == "a" && h.Back() is null, "back walks back");
    Check(h.Forward() == "b", "forward");
    h.Go("d");
    Check(!h.CanForward && h.Current == "d", "going somewhere new clears forward");
    h.Go("d");
    Check(h.Back() == "b", "the same place twice is one step");
}

// ---- progress ----
{
    var p = new JobProgress("x", 10);
    for (int i = 0; i < 10; i++) p.Step();
    Check(p.Fraction <= 0.99, "held at 99% until finished");
    p.Finish();
    Check(p.Fraction == 1, "100% when finished");
    Check(double.IsNaN(new JobProgress("y", 0).SecondsLeft), "time left unknown without a rate");
    Check(Human.Size(1536) == "1.5 KB" && Human.Size(10) == "10 bytes", "human sizes");
    Check(Human.Clock(75) == "1:15" && Human.Clock(3725) == "1:02:05", "clock");
}

// ---- layouts (from Ginkgo) ----
{
    var items = Enumerable.Range(0, 20).Select(i => new ItemSpec(i % 3 == 0 ? 0.5f : 1.5f)).ToArray();
    var m = MasonryLayout.Compute(items, 1000, 4, 6);
    Check(m.Count == 20 && m.TotalHeight > 0, "masonry places everything");
    var c = CoverGridLayout.Compose(5, 1000, 170, 0.8f, 42, 14, m, 22);
    Check(c.Count == 25 && c.Y[5] > c.Y[0], "folders first, files after");
    var vis = new List<int>(); c.GetVisible(0, 300, vis);
    Check(vis.Contains(0), "first folder is visible at the top");
}

// ---- media types ----
Check(MediaTypes.IsMedia("a.JPG") && MediaTypes.IsMedia("b.webm") && !MediaTypes.IsMedia("c.txt"), "media types");

// ---- scanning, thumbnails, renames and moves ----
string tmp = Path.Combine(Path.GetTempPath(), "kestrel-test-" + Guid.NewGuid().ToString("N")[..8]);
try
{
    string root = Path.Combine(tmp, "Sort"), sub = Path.Combine(root, "Twitter"), other = Path.Combine(root, "Other");
    Directory.CreateDirectory(sub); Directory.CreateDirectory(other);
    void Png(string path, int w, int h)
    {
        using var bmp = new SKBitmap(w, h);
        using (var cv = new SKCanvas(bmp)) cv.Clear(new SKColor((byte)(w % 255), 90, 200));
        using var img = SKImage.FromBitmap(bmp); using var data = img.Encode(SKEncodedImageFormat.Png, 90);
        File.WriteAllBytes(path, data.ToArray());
    }
    Png(Path.Combine(sub, "one.png"), 800, 1200);
    Png(Path.Combine(sub, "two.png"), 1600, 900);
    Png(Path.Combine(root, "tall.png"), 300, 3000);
    File.WriteAllText(Path.Combine(sub, "notes.txt"), "not a picture");

    var db = new Db(Path.Combine(tmp, "data", "kestrel.db"));
    var ids = new FakeIds();
    var r1 = Scanner.Sync(db, root, ids, CancellationToken.None);
    Check(r1.Added == 3 && r1.Total == 3, "scan finds the three pictures, not the text file: " + r1);
    var files = db.FilesUnder(root);
    Check(files.All(f => f.Fid is not null), "file IDs recorded");

    var cache = new ThumbCache(Path.Combine(tmp, "cache"));
    foreach (var f in files)
    {
        var (w, h, _) = cache.Make(f);
        db.SetThumb(f.Id, 1, w, h, 0);
    }
    var one = db.FilesUnder(root).Single(f => f.Name == "one.png");
    Check(one.W == 800 && one.H == 1200, "real size recorded");
    Check(cache.Has(one.Id), "thumbnail saved");
    var loaded = cache.Load(one.Id, 320);
    Check(loaded is { w: 320 }, "thumbnail loads at a smaller size");
    var tall = db.FilesUnder(root).Single(f => f.Name == "tall.png");
    var tl = cache.Load(tall.Id, 0);
    Check(tl is { } t && t.h <= t.w / ThumbCache.MinAspect + 2, "very tall pictures are cropped to the limit");

    // a level, a folder tag and an All tag on "one"
    db.SetLevel(new[] { one.Id }, 1);
    long tagId, allTagId;
    using (var c = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=" + Path.Combine(tmp, "data", "kestrel.db")))
    {
        c.Open();
        var cmd = c.CreateCommand();
        cmd.CommandText = $"INSERT INTO tags(scope,name,key,colour) VALUES('{sub}','Keep','k','#9b86ff') RETURNING id"; tagId = (long)cmd.ExecuteScalar()!;
        cmd.CommandText = "INSERT INTO tags(scope,name,key,colour) VALUES('*','Best','b','#2fe0c0') RETURNING id"; allTagId = (long)cmd.ExecuteScalar()!;
        cmd.CommandText = $"INSERT INTO file_tags VALUES({one.Id},{tagId}),({one.Id},{allTagId})"; cmd.ExecuteNonQuery();
    }

    // renamed in the same folder: same record, tags kept
    File.Move(Path.Combine(sub, "one.png"), Path.Combine(sub, "one renamed.png"));
    ids.Rename(Path.Combine(sub, "one.png"), Path.Combine(sub, "one renamed.png"));
    var r2 = Scanner.Sync(db, root, ids, CancellationToken.None);
    Check(r2.Renamed == 1 && r2.Added == 0 && r2.Removed == 0, "a rename is seen as a rename: " + r2);
    var renamed = db.File(one.Id)!;
    Check(renamed.Name == "one renamed.png" && renamed.Level == 1, "renamed file keeps its record and level");
    Check(db.TagsOn(sub).ContainsKey(one.Id), "renamed file keeps its folder's tags");

    // moved to another folder: level and All tags kept, the old folder's tags dropped
    File.Move(Path.Combine(sub, "one renamed.png"), Path.Combine(other, "one renamed.png"));
    ids.Rename(Path.Combine(sub, "one renamed.png"), Path.Combine(other, "one renamed.png"));
    var r3 = Scanner.Sync(db, root, ids, CancellationToken.None);
    var moved = db.File(one.Id)!;
    Check(r3.Renamed == 1 && moved.Folder == other && moved.Level == 1, "a moved file keeps its record and level");
    Check(!db.TagsOn(sub).ContainsKey(one.Id), "a moved file loses the old folder's tags");
    Check(db.TagsOn(Db.AllScope).ContainsKey(one.Id), "a moved file keeps its All tags");

    // deleted: record gone (the app then deletes the thumbnail)
    File.Delete(Path.Combine(sub, "two.png"));
    var r4 = Scanner.Sync(db, root, ids, CancellationToken.None);
    Check(r4.Removed == 1 && r4.RemovedIds.Count == 1, "a deleted file is noticed");
    foreach (var id in r4.RemovedIds) cache.Delete(id);
    Check(!cache.Has(r4.RemovedIds[0]), "its thumbnail is deleted");

    // changed: thumbnail to make again
    Png(Path.Combine(root, "tall.png"), 400, 400);
    File.SetLastWriteTimeUtc(Path.Combine(root, "tall.png"), DateTime.UtcNow.AddMinutes(5));
    var r5 = Scanner.Sync(db, root, ids, CancellationToken.None);
    Check(r5.Changed == 1 && db.File(tall.Id)!.Thumb == 0, "a changed file is marked for a new thumbnail");

    // another root's files are left alone
    Check(db.FilesUnder(other).Count == 1, "files are looked up by folder");
    var pruned = cache.Prune(new HashSet<long>(db.FilesUnder(root).Select(f => f.Id)));
    Check(pruned == 0, "prune keeps thumbnails of known files");
}
catch (Exception e) { fail++; Console.WriteLine("FAIL: exception " + e); }
finally { try { Directory.Delete(tmp, true); } catch { } }

// ---- operations log ----
{
    string d = Path.Combine(Path.GetTempPath(), "kestrel-oplog-" + Guid.NewGuid().ToString("N")[..8]);
    Environment.SetEnvironmentVariable("KESTREL_DATA", d);
    OpLog.Write("Deleted (Recycle Bin)", @"E:\x\a.png");
    Check(File.Exists(Path.Combine(d, "file-operations.log")) && File.ReadAllText(Path.Combine(d, "file-operations.log")).Contains("a.png"), "operations are logged as text");
    try { Directory.Delete(d, true); } catch { }
}

Console.WriteLine($"{pass} passed, {fail} failed");
return fail == 0 ? 0 : 1;

/// <summary>File IDs for tests on any system: a rename keeps the ID.</summary>
sealed class FakeIds : IFileIdProvider
{
    private readonly Dictionary<string, string> _ids = new(StringComparer.OrdinalIgnoreCase);
    private int _next;
    public string? GetFileId(string fullPath, bool isDirectory)
    {
        if (!File.Exists(fullPath)) return null;
        if (!_ids.TryGetValue(fullPath, out var id)) _ids[fullPath] = id = "id" + _next++;
        return id;
    }
    public void Rename(string from, string to) { if (_ids.Remove(from, out var id)) _ids[to] = id; }
}
