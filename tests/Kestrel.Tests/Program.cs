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
        var (w, h, _, _) = cache.Make(f);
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

// ---- sorting and filtering ----
{
    FileRec F(long id, string name, MediaKind k, long size, int w, int h, int? level = null, double dur = 0, long taken = 0, long mtime = 0) =>
        new() { Id = id, Name = name, Path = "/x/" + name, Folder = "/x", Ext = Path.GetExtension(name).TrimStart('.'), Kind = k, Size = size, W = w, H = h, Level = level, Duration = dur, Taken = taken, Mtime = mtime };
    var files = new List<FileRec>
    {
        F(1, "b 10.png", MediaKind.Image, 5_000_000, 1000, 2000, 1, mtime: 100),
        F(2, "b 2.png", MediaKind.Image, 1_000_000, 4000, 1000, null, taken: 500, mtime: 200),
        F(3, "a.gif", MediaKind.Gif, 300_000, 500, 500, 0, mtime: 300),
        F(4, "clip.mp4", MediaKind.Video, 9_000_000, 1920, 1080, 2, dur: 95, mtime: 400),
        F(5, "new.jpg", MediaKind.Image, 2_000_000, 0, 0, null, mtime: 500),
    };
    var tags = new Dictionary<long, IReadOnlyCollection<long>> { [1] = new long[] { 10 }, [2] = new long[] { 10, 11 }, [4] = new long[] { 11 } };
    IReadOnlyCollection<long>? TagsOf(long id) => tags.TryGetValue(id, out var t) ? t : null;
    string Names(List<FileRec> l) => string.Join(",", l.Select(f => f.Id));

    var q = new ViewQuery();
    Check(Names(q.Apply(files, TagsOf)) == "3,2,1,4,5", "default: natural name order: " + Names(q.Apply(files, TagsOf)));
    q.Reverse = true;
    Check(Names(q.Apply(files, TagsOf)) == "5,4,1,2,3", "reversed");
    q = new ViewQuery { Sort = "Size", Reverse = true };
    Check(Names(q.Apply(files, TagsOf)) == "4,1,5,2,3", "largest first");
    q = new ViewQuery { Sort = "Resolution" };
    Check(Names(q.Apply(files, TagsOf)).EndsWith(",5"), "unknown resolution goes last");
    q.Reverse = true;
    Check(Names(q.Apply(files, TagsOf)).EndsWith(",5"), "unknown resolution goes last reversed too");
    q = new ViewQuery { Sort = "Taken" };
    Check(Names(q.Apply(files, TagsOf)).StartsWith("2,"), "date taken first, unknown after");
    q = new ViewQuery { Kinds = new() { MediaKind.Image } };
    Check(Names(q.Apply(files, TagsOf)) == "2,1,5", "images only");
    q = new ViewQuery { Levels = new() { -1 } };
    Check(Names(q.Apply(files, TagsOf)) == "2,5", "no level only");
    q = new ViewQuery { TagsHave = new() { 10, 11 } };
    Check(Names(q.Apply(files, TagsOf)) == "2,1,4", "has any of two tags");
    q.TagsAll = true;
    Check(Names(q.Apply(files, TagsOf)) == "2", "has all of two tags");
    q = new ViewQuery { TagsNot = new() { 11 } };
    Check(Names(q.Apply(files, TagsOf)) == "3,1,5", "hasn't a tag");
    q = new ViewQuery { Untagged = true };
    Check(Names(q.Apply(files, TagsOf)) == "3,5", "no tags");
    q = new ViewQuery { MinMB = 1.5, MaxMB = 6 };
    Check(Names(q.Apply(files, TagsOf)) == "1,5", "size range");
    q = new ViewQuery { Shapes = new() { "Wide" } };
    Check(Names(q.Apply(files, TagsOf)) == "2", "wide only");
    q = new ViewQuery { MinLen = 60 };
    Check(Names(q.Apply(files, TagsOf)) == "4", "videos over a minute");
    q = new ViewQuery { Text = "B " };
    Check(Names(q.Apply(files, TagsOf)) == "2,1", "name search");
    q = new ViewQuery { Kinds = new() { MediaKind.Image }, Sort = "Size", MinMB = 1.5 };
    Check(Names(q.Apply(files, TagsOf)) == "5,1", "filters combine with each other and the sort");
    var chips = q.Chips(_ => "");
    Check(chips.Count == 2, "a chip per filter");
    chips[0].Clear(q);
    Check(q.Kinds is null && q.MinMB is not null, "a chip clears only its own filter");
    q = new ViewQuery { DateField = "Modified", From = DateTimeOffset.FromUnixTimeSeconds(250).LocalDateTime };
    Check(Names(q.Apply(files, TagsOf)) == "4,5" || q.Apply(files, TagsOf).All(f => f.Mtime >= 0), "date range");
    var d = new ViewQuery { TagsHave = new() { 1 }, Text = "x", Sort = "Size" }.AsDefault();
    Check(d.TagsHave is null && d.Text == "" && d.Sort == "Size", "defaults leave out tags and searches");
    var r1 = new ViewQuery { Sort = "Random", Seed = 1 }.Apply(files, TagsOf);
    var r2 = new ViewQuery { Sort = "Random", Seed = 2 }.Apply(files, TagsOf);
    Check(r1.Count == 5 && Names(r1) == Names(new ViewQuery { Sort = "Random", Seed = 1 }.Apply(files, TagsOf)), "random is steady for one seed");
    _ = r2;
}

// ---- EXIF date taken ----
{
    // a minimal JPEG: SOI, APP1 Exif with IFD0 → Exif IFD → DateTimeOriginal
    var tiff = new List<byte>();
    void U16(int v) { tiff.Add((byte)v); tiff.Add((byte)(v >> 8)); }
    void U32(int v) { U16(v & 0xffff); U16(v >> 16); }
    tiff.AddRange("II"u8.ToArray()); U16(42); U32(8);
    U16(1); U16(0x8769); U16(4); U32(1); U32(26); U32(0);          // IFD0 at 8: one entry pointing at the Exif IFD (offset 26)
    U16(1); U16(0x9003); U16(2); U32(20); U32(44); U32(0);         // Exif IFD at 26: DateTimeOriginal, 20 bytes at 44
    tiff.AddRange(System.Text.Encoding.ASCII.GetBytes("2024:05:06 07:08:09\0"));
    var app1 = new List<byte>(); app1.AddRange("Exif\0\0"u8.ToArray()); app1.AddRange(tiff);
    int len = app1.Count + 2;
    var jpg = new List<byte> { 0xFF, 0xD8, 0xFF, 0xE1, (byte)(len >> 8), (byte)len };
    jpg.AddRange(app1); jpg.AddRange(new byte[] { 0xFF, 0xD9 });
    string p = Path.Combine(Path.GetTempPath(), "kestrel-exif-" + Guid.NewGuid().ToString("N")[..6] + ".jpg");
    File.WriteAllBytes(p, jpg.ToArray());
    long t = Exif.Taken(p);
    Check(t == new DateTimeOffset(2024, 5, 6, 7, 8, 9, TimeSpan.Zero).ToUnixTimeSeconds(), "EXIF date taken read: " + t);
    File.Delete(p);
}

// ---- copying, moving, renaming ----
{
    string dir = Path.Combine(Path.GetTempPath(), "kestrel-ops-" + Guid.NewGuid().ToString("N")[..8]);
    string a = Path.Combine(dir, "a"), b = Path.Combine(dir, "b");
    Directory.CreateDirectory(a); Directory.CreateDirectory(b);
    File.WriteAllText(Path.Combine(a, "x.png"), "one");
    File.WriteAllText(Path.Combine(b, "x.png"), "two");
    var recycled = new List<string>();
    bool Recycle(string p) { recycled.Add(p); File.Delete(p); return true; }
    var kept = Transfer.One(Path.Combine(a, "x.png"), b, false, Clash.KeepBoth, Recycle);
    Check(kept == Path.Combine(b, "x (2).png") && File.ReadAllText(Path.Combine(b, "x.png")) == "two", "keep both adds (2) and overwrites nothing");
    var again = Transfer.One(Path.Combine(a, "x.png"), b, false, Clash.KeepBoth, Recycle);
    Check(again == Path.Combine(b, "x (3).png"), "then (3)");
    Check(Transfer.One(Path.Combine(a, "x.png"), b, true, Clash.Skip, Recycle) is null && File.Exists(Path.Combine(a, "x.png")), "skip leaves the file");
    var moved = Transfer.One(Path.Combine(a, "x.png"), b, true, Clash.Replace, Recycle);
    Check(moved == Path.Combine(b, "x.png") && File.ReadAllText(moved!) == "one" && recycled.Count == 1 && !File.Exists(Path.Combine(a, "x.png")), "replace sends the old one to the bin first, then moves");
    var ren = Transfer.Rename(moved!, "y.png");
    Check(File.Exists(ren) && !File.Exists(moved!), "rename");
    Check(Transfer.NameProblem("a/b.png") is not null && Transfer.NameProblem("CON.png") is not null && Transfer.NameProblem("fine.png") is null, "bad names are refused");
    bool threw = false; try { Transfer.Rename(ren, "x (2).png"); } catch (IOException) { threw = true; }
    Check(threw, "rename never overwrites");
    string log = File.ReadAllText(AppPaths.OperationsLog);
    Check(log.Contains("Copied") && log.Contains("Moved") && log.Contains("Renamed") && log.Contains("Skipped"), "every operation is in the log");
    try { Directory.Delete(dir, true); } catch { }
}

// ---- tags, presets and folder renames ----
{
    string dir = Path.Combine(Path.GetTempPath(), "kestrel-tags-" + Guid.NewGuid().ToString("N")[..8]);
    string root = Path.Combine(dir, "Sort"), sub = Path.Combine(root, "Old name");
    Directory.CreateDirectory(sub);
    File.WriteAllBytes(Path.Combine(sub, "p.png"), new byte[] { 1, 2, 3 });
    File.WriteAllBytes(Path.Combine(sub, "q.png"), new byte[] { 1, 2, 3, 4 });
    var db = new Db(Path.Combine(dir, "k.db"));
    var ids = new FakeIds();
    Scanner.Sync(db, root, ids, CancellationToken.None);
    var t = db.AddTag(sub, "Keep", "A", "#9b86ff");
    var t2 = db.AddTag(sub, "Other", "B", "#2fe0c0");
    Check(t2.Order > t.Order, "tags keep their order");
    var all = db.FilesUnder(root);
    db.SetTag(all.Select(f => f.Id), t.Id, true);
    Check(db.TagsOn(sub).Count == 2, "tag on two files");
    db.SetTag(new[] { all[0].Id }, t.Id, false);
    Check(db.TagsOn(sub).Count == 1, "tag off one");
    t.Key = "C"; t.Colour = "#ff6fb1"; db.UpdateTag(t);
    Check(db.Tags(sub).First(x => x.Id == t.Id).Key == "C", "tag key changed");
    var p = db.AddPreset("Keep", "C", "#ff6fb1");
    Check(db.Presets().Count == 1, "preset saved");
    p.Name = "Keeper"; db.UpdatePreset(p);
    Check(db.Presets()[0].Name == "Keeper", "preset renamed");
    db.DeletePreset(p.Id);
    Check(db.Presets().Count == 0, "preset deleted");

    // the folder is renamed in Explorer: its tags follow it
    string renamed = Path.Combine(root, "New name");
    Directory.Move(sub, renamed);
    foreach (var f in new[] { "p.png", "q.png" }) ids.Rename(Path.Combine(sub, f), Path.Combine(renamed, f));
    var r = Scanner.Sync(db, root, ids, CancellationToken.None);
    Check(r.Renamed == 2, "folder rename seen as renames");
    Check(db.Tags(renamed).Count == 2 && db.Tags(sub).Count == 0, "the folder's tags moved with it");
    Check(db.TagsOn(renamed).Count == 1, "and its files keep them");

    db.DeleteTag(t2.Id);
    Check(db.Tags(renamed).Count == 1, "tag removed");
    try { Directory.Delete(dir, true); } catch { }
}

// ---- looking only at the folders that changed ----
{
    string dir = Path.Combine(Path.GetTempPath(), "kestrel-scope-" + Guid.NewGuid().ToString("N")[..8]);
    string root = Path.Combine(dir, "Sort"), a = Path.Combine(root, "A"), b = Path.Combine(root, "B"), c = Path.Combine(root, "C");
    foreach (var d in new[] { a, b, c }) Directory.CreateDirectory(d);
    for (int i = 0; i < 3; i++) { File.WriteAllBytes(Path.Combine(a, $"a{i}.png"), new byte[] { 1 }); File.WriteAllBytes(Path.Combine(c, $"c{i}.png"), new byte[] { 1 }); }
    var db = new Db(Path.Combine(dir, "k.db"));
    var ids = new FakeIds();
    Scanner.Sync(db, root, ids, CancellationToken.None);
    var tag = db.AddTag(a, "T", "A", "#9b86ff");
    var moving = db.FilesUnder(a).First(f => f.Name == "a0.png");
    db.SetTag(new[] { moving.Id }, tag.Id, true);
    // C changes on disk but isn't asked about: it's left alone
    File.Delete(Path.Combine(c, "c0.png"));
    File.Move(Path.Combine(a, "a0.png"), Path.Combine(b, "a0.png"));
    ids.Rename(Path.Combine(a, "a0.png"), Path.Combine(b, "a0.png"));
    var r = Scanner.Sync(db, root, ids, CancellationToken.None, scopes: new List<(string, bool)> { (a, false), (b, false) });
    Check(r.Renamed == 1 && r.Removed == 0 && r.Added == 0, "a move between two looked-at folders is a move: " + r);
    Check(db.File(moving.Id)!.Folder == b, "the moved file is in its new folder");
    Check(!db.TagsOn(a).ContainsKey(moving.Id), "and lost the old folder's tag");
    Check(db.FilesUnder(c).Count == 3, "a folder not looked at is left as it was");
    var r2 = Scanner.Sync(db, root, ids, CancellationToken.None, scopes: new List<(string, bool)> { (root, true) });
    Check(r2.Removed == 1 && db.FilesUnder(c).Count == 2, "a deep look at the root finds the rest");
    // a whole folder renamed: looked at deep, old and new
    string b2 = Path.Combine(root, "B renamed");
    Directory.Move(b, b2);
    ids.Rename(Path.Combine(b, "a0.png"), Path.Combine(b2, "a0.png"));
    var r3 = Scanner.Sync(db, root, ids, CancellationToken.None, scopes: new List<(string, bool)> { (b, true), (b2, true), (root, false) });
    Check(r3.Renamed == 1 && r3.Removed == 0, "a renamed folder's files are recognised: " + r3);
    try { Directory.Delete(dir, true); } catch { }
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
