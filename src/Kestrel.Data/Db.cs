using Kestrel.Core;
using Microsoft.Data.Sqlite;

namespace Kestrel.Data;

/// <summary>One file Kestrel knows about.</summary>
public sealed class FileRec
{
    public long Id;
    public string Path = "";
    public string Folder = "";       // the folder it lies in (full path)
    public string Name = "";
    public string Ext = "";          // lower case, no dot
    public MediaKind Kind;
    public long Size;
    public long Mtime, Ctime, Added;  // unix seconds
    public int W, H;                  // 0 until read
    public double Duration;           // videos, seconds
    public string? Fid;               // the Windows file ID: survives renames
    public int? Level;                // null: none; 0 General, 1 NSFW, 2 Very
    public long Taken;                // when a photo was taken (EXIF), unix seconds; 0 when not known
    public byte Thumb;                // 0 not made, 1 made, 2 couldn't be made
    public float Aspect => W > 0 && H > 0 ? W / (float)H : 1f;
    public double Megapixels => W * (double)H / 1_000_000;
}

/// <summary>A tag of a folder (or of All, scope "*"): a name, a key and a colour.</summary>
public sealed class TagRec
{
    public long Id;
    public string Scope = "";
    public string Name = "";
    public string Key = "";
    public string Colour = "#9b86ff";
    public int Order;
}

/// <summary>
/// Kestrel's database (SQLite in the data folder): the files under the roots that have been opened, their level and tags, the
/// tags of each folder and the tag presets. Every call opens its own connection, so it can be used from any thread.
/// </summary>
public sealed class Db
{
    private readonly string _cs;
    public const string AllScope = "*";

    public Db(string path)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        _cs = new SqliteConnectionStringBuilder { DataSource = path, Cache = SqliteCacheMode.Shared, Pooling = true }.ToString();
        using var c = Open();
        Exec(c, """
            PRAGMA journal_mode=WAL;
            CREATE TABLE IF NOT EXISTS files(
                id INTEGER PRIMARY KEY, path TEXT NOT NULL UNIQUE COLLATE NOCASE, folder TEXT NOT NULL COLLATE NOCASE,
                name TEXT NOT NULL, ext TEXT NOT NULL, kind INTEGER NOT NULL, size INTEGER NOT NULL, mtime INTEGER NOT NULL,
                ctime INTEGER NOT NULL, added INTEGER NOT NULL, w INTEGER NOT NULL DEFAULT 0, h INTEGER NOT NULL DEFAULT 0,
                dur REAL NOT NULL DEFAULT 0, fid TEXT, level INTEGER, thumb INTEGER NOT NULL DEFAULT 0);
            CREATE INDEX IF NOT EXISTS files_folder ON files(folder);
            CREATE INDEX IF NOT EXISTS files_fid ON files(fid);
            CREATE TABLE IF NOT EXISTS tags(
                id INTEGER PRIMARY KEY, scope TEXT NOT NULL COLLATE NOCASE, name TEXT NOT NULL, key TEXT NOT NULL,
                colour TEXT NOT NULL, ord INTEGER NOT NULL DEFAULT 0);
            CREATE INDEX IF NOT EXISTS tags_scope ON tags(scope);
            CREATE TABLE IF NOT EXISTS file_tags(file INTEGER NOT NULL, tag INTEGER NOT NULL, PRIMARY KEY(file, tag)) WITHOUT ROWID;
            CREATE INDEX IF NOT EXISTS file_tags_tag ON file_tags(tag);
            CREATE TABLE IF NOT EXISTS presets(id INTEGER PRIMARY KEY, name TEXT NOT NULL, key TEXT NOT NULL, colour TEXT NOT NULL);
            """);
        // added after v0.1: when a photo was taken (from its EXIF), unix seconds, 0 when not known
        bool hasTaken = false;
        using (var cmd = c.CreateCommand())
        {
            cmd.CommandText = "PRAGMA table_info(files)";
            using var r = cmd.ExecuteReader();
            while (r.Read()) if (r.GetString(1) == "taken") hasTaken = true;
        }
        if (!hasTaken) Exec(c, "ALTER TABLE files ADD COLUMN taken INTEGER NOT NULL DEFAULT 0; UPDATE files SET thumb=0 WHERE kind=0;");
    }

    private SqliteConnection Open() { var c = new SqliteConnection(_cs); c.Open(); return c; }
    private static void Exec(SqliteConnection c, string sql) { using var cmd = c.CreateCommand(); cmd.CommandText = sql; cmd.ExecuteNonQuery(); }

    private static string Under(string folder) => folder.TrimEnd('\\', '/') + System.IO.Path.DirectorySeparatorChar;

    // ---- files ----

    private const string FileCols = "id, path, folder, name, ext, kind, size, mtime, ctime, added, w, h, dur, fid, level, thumb, taken";

    private static FileRec Read(SqliteDataReader r) => new()
    {
        Id = r.GetInt64(0), Path = r.GetString(1), Folder = r.GetString(2), Name = r.GetString(3), Ext = r.GetString(4),
        Kind = (MediaKind)r.GetInt32(5), Size = r.GetInt64(6), Mtime = r.GetInt64(7), Ctime = r.GetInt64(8), Added = r.GetInt64(9),
        W = r.GetInt32(10), H = r.GetInt32(11), Duration = r.GetDouble(12), Fid = r.IsDBNull(13) ? null : r.GetString(13),
        Level = r.IsDBNull(14) ? null : r.GetInt32(14), Thumb = (byte)r.GetInt32(15), Taken = r.GetInt64(16),
    };

    /// <summary>Every file in <paramref name="root"/> and below.</summary>
    public List<FileRec> FilesUnder(string root)
    {
        using var c = Open(); using var cmd = c.CreateCommand();
        cmd.CommandText = $"SELECT {FileCols} FROM files WHERE folder = $f OR folder LIKE $u ESCAPE '|'";
        cmd.Parameters.AddWithValue("$f", root.TrimEnd('\\', '/'));
        cmd.Parameters.AddWithValue("$u", Like(Under(root)) + "%");
        var list = new List<FileRec>();
        using var r = cmd.ExecuteReader();
        while (r.Read()) list.Add(Read(r));
        return list;
    }

    private static string Like(string s) => s.Replace("|", "||").Replace("%", "|%").Replace("_", "|_");

    public FileRec? File(long id)
    {
        using var c = Open(); using var cmd = c.CreateCommand();
        cmd.CommandText = $"SELECT {FileCols} FROM files WHERE id = $id";
        cmd.Parameters.AddWithValue("$id", id);
        using var r = cmd.ExecuteReader();
        return r.Read() ? Read(r) : null;
    }

    /// <summary>Applies one scan's changes in a single transaction.</summary>
    public void Apply(IEnumerable<FileRec> added, IEnumerable<FileRec> changed, IEnumerable<(long id, string path, string folder, string name)> renamed, IEnumerable<long> removed)
    {
        using var c = Open(); using var tx = c.BeginTransaction();
        using (var ins = c.CreateCommand())
        {
            ins.Transaction = tx;
            ins.CommandText = "INSERT INTO files(path, folder, name, ext, kind, size, mtime, ctime, added, fid) VALUES($p,$f,$n,$e,$k,$s,$m,$c,$a,$i) RETURNING id";
            var p = ins.Parameters; var pp = p.Add("$p", SqliteType.Text); var pf = p.Add("$f", SqliteType.Text); var pn = p.Add("$n", SqliteType.Text);
            var pe = p.Add("$e", SqliteType.Text); var pk = p.Add("$k", SqliteType.Integer); var ps = p.Add("$s", SqliteType.Integer);
            var pm = p.Add("$m", SqliteType.Integer); var pc = p.Add("$c", SqliteType.Integer); var pa = p.Add("$a", SqliteType.Integer); var pi = p.Add("$i", SqliteType.Text);
            foreach (var f in added)
            {
                pp.Value = f.Path; pf.Value = f.Folder; pn.Value = f.Name; pe.Value = f.Ext; pk.Value = (int)f.Kind; ps.Value = f.Size;
                pm.Value = f.Mtime; pc.Value = f.Ctime; pa.Value = f.Added; pi.Value = (object?)f.Fid ?? DBNull.Value;
                f.Id = (long)ins.ExecuteScalar()!;
            }
        }
        using (var up = c.CreateCommand())
        {
            up.Transaction = tx;
            up.CommandText = "UPDATE files SET size=$s, mtime=$m, ctime=$c, w=0, h=0, dur=0, thumb=0 WHERE id=$id";
            var ps = up.Parameters.Add("$s", SqliteType.Integer); var pm = up.Parameters.Add("$m", SqliteType.Integer);
            var pc = up.Parameters.Add("$c", SqliteType.Integer); var pid = up.Parameters.Add("$id", SqliteType.Integer);
            foreach (var f in changed) { ps.Value = f.Size; pm.Value = f.Mtime; pc.Value = f.Ctime; pid.Value = f.Id; up.ExecuteNonQuery(); }
        }
        using (var mv = c.CreateCommand())
        {
            mv.Transaction = tx;
            mv.CommandText = "UPDATE files SET path=$p, folder=$f, name=$n WHERE id=$id";
            var pp = mv.Parameters.Add("$p", SqliteType.Text); var pf = mv.Parameters.Add("$f", SqliteType.Text);
            var pn = mv.Parameters.Add("$n", SqliteType.Text); var pid = mv.Parameters.Add("$id", SqliteType.Integer);
            foreach (var (id, path, folder, name) in renamed) { pp.Value = path; pf.Value = folder; pn.Value = name; pid.Value = id; mv.ExecuteNonQuery(); }
        }
        using (var del = c.CreateCommand())
        {
            del.Transaction = tx;
            del.CommandText = "DELETE FROM files WHERE id=$id; DELETE FROM file_tags WHERE file=$id;";
            var pid = del.Parameters.Add("$id", SqliteType.Integer);
            foreach (long id in removed) { pid.Value = id; del.ExecuteNonQuery(); }
        }
        tx.Commit();
    }

    /// <summary>A file moved to another folder keeps its level and its All tags, but loses its folder's tags (they belong to that folder).</summary>
    public void DropTags(IEnumerable<long> files)
    {
        using var c = Open(); using var tx = c.BeginTransaction(); using var cmd = c.CreateCommand();
        cmd.Transaction = tx; cmd.CommandText = "DELETE FROM file_tags WHERE file=$id AND tag IN (SELECT id FROM tags WHERE scope <> '*')";
        var pid = cmd.Parameters.Add("$id", SqliteType.Integer);
        foreach (long id in files) { pid.Value = id; cmd.ExecuteNonQuery(); }
        tx.Commit();
    }

    public void SetThumb(long id, byte state, int w, int h, double dur, long taken = 0)
    {
        using var c = Open(); using var cmd = c.CreateCommand();
        cmd.CommandText = "UPDATE files SET thumb=$t, w=CASE WHEN $w>0 THEN $w ELSE w END, h=CASE WHEN $h>0 THEN $h ELSE h END, dur=CASE WHEN $d>0 THEN $d ELSE dur END, taken=CASE WHEN $k>0 THEN $k ELSE taken END WHERE id=$id";
        cmd.Parameters.AddWithValue("$t", (int)state); cmd.Parameters.AddWithValue("$w", w); cmd.Parameters.AddWithValue("$h", h);
        cmd.Parameters.AddWithValue("$d", dur); cmd.Parameters.AddWithValue("$k", taken); cmd.Parameters.AddWithValue("$id", id);
        cmd.ExecuteNonQuery();
    }

    public void SetLevel(IEnumerable<long> ids, int? level)
    {
        using var c = Open(); using var tx = c.BeginTransaction(); using var cmd = c.CreateCommand();
        cmd.Transaction = tx; cmd.CommandText = "UPDATE files SET level=$l WHERE id=$id";
        var pl = cmd.Parameters.Add("$l", SqliteType.Integer); var pid = cmd.Parameters.Add("$id", SqliteType.Integer);
        foreach (long id in ids) { pl.Value = (object?)level ?? DBNull.Value; pid.Value = id; cmd.ExecuteNonQuery(); }
        tx.Commit();
    }

    /// <summary>Forgets every file, tag and tagged file (Settings → Reset). Presets stay.</summary>
    public void ForgetLibrary()
    {
        using var c = Open();
        Exec(c, "DELETE FROM files; DELETE FROM file_tags; DELETE FROM tags;");
    }

    /// <summary>Every file id known, under any root.</summary>
    public HashSet<long> AllIds()
    {
        using var c = Open(); using var cmd = c.CreateCommand(); cmd.CommandText = "SELECT id FROM files";
        var set = new HashSet<long>();
        using var r = cmd.ExecuteReader();
        while (r.Read()) set.Add(r.GetInt64(0));
        return set;
    }

    public long FileCount()
    {
        using var c = Open(); using var cmd = c.CreateCommand(); cmd.CommandText = "SELECT COUNT(*) FROM files";
        return (long)cmd.ExecuteScalar()!;
    }

    // ---- tags (used from step 2) ----

    public List<TagRec> Tags(string scope)
    {
        using var c = Open(); using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT id, scope, name, key, colour, ord FROM tags WHERE scope=$s ORDER BY ord, id";
        cmd.Parameters.AddWithValue("$s", scope);
        var list = new List<TagRec>();
        using var r = cmd.ExecuteReader();
        while (r.Read()) list.Add(new TagRec { Id = r.GetInt64(0), Scope = r.GetString(1), Name = r.GetString(2), Key = r.GetString(3), Colour = r.GetString(4), Order = r.GetInt32(5) });
        return list;
    }

    /// <summary>The tags on each file of a scope: file id → tag ids.</summary>
    public Dictionary<long, List<long>> TagsOn(string scope)
    {
        using var c = Open(); using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT ft.file, ft.tag FROM file_tags ft JOIN tags t ON t.id = ft.tag WHERE t.scope=$s";
        cmd.Parameters.AddWithValue("$s", scope);
        var d = new Dictionary<long, List<long>>();
        using var r = cmd.ExecuteReader();
        while (r.Read()) { long f = r.GetInt64(0); if (!d.TryGetValue(f, out var l)) d[f] = l = new List<long>(2); l.Add(r.GetInt64(1)); }
        return d;
    }

    public TagRec? Tag(long id)
    {
        using var c = Open(); using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT id, scope, name, key, colour, ord FROM tags WHERE id=$id";
        cmd.Parameters.AddWithValue("$id", id);
        using var r = cmd.ExecuteReader();
        return r.Read() ? new TagRec { Id = r.GetInt64(0), Scope = r.GetString(1), Name = r.GetString(2), Key = r.GetString(3), Colour = r.GetString(4), Order = r.GetInt32(5) } : null;
    }

    public TagRec AddTag(string scope, string name, string key, string colour)
    {
        using var c = Open(); using var cmd = c.CreateCommand();
        cmd.CommandText = "INSERT INTO tags(scope, name, key, colour, ord) VALUES($s, $n, $k, $c, COALESCE((SELECT MAX(ord)+1 FROM tags WHERE scope=$s), 0)) RETURNING id, ord";
        cmd.Parameters.AddWithValue("$s", scope); cmd.Parameters.AddWithValue("$n", name); cmd.Parameters.AddWithValue("$k", key); cmd.Parameters.AddWithValue("$c", colour);
        using var r = cmd.ExecuteReader(); r.Read();
        return new TagRec { Id = r.GetInt64(0), Scope = scope, Name = name, Key = key, Colour = colour, Order = r.GetInt32(1) };
    }

    public void UpdateTag(TagRec t)
    {
        using var c = Open(); using var cmd = c.CreateCommand();
        cmd.CommandText = "UPDATE tags SET name=$n, key=$k, colour=$c, ord=$o WHERE id=$id";
        cmd.Parameters.AddWithValue("$n", t.Name); cmd.Parameters.AddWithValue("$k", t.Key); cmd.Parameters.AddWithValue("$c", t.Colour);
        cmd.Parameters.AddWithValue("$o", t.Order); cmd.Parameters.AddWithValue("$id", t.Id);
        cmd.ExecuteNonQuery();
    }

    /// <summary>Removes a tag and takes it off every file.</summary>
    public void DeleteTag(long id)
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "DELETE FROM file_tags WHERE tag=$id; DELETE FROM tags WHERE id=$id;";
        cmd.Parameters.AddWithValue("$id", id);
        cmd.ExecuteNonQuery();
    }

    /// <summary>Puts a tag on files, or takes it off.</summary>
    public void SetTag(IEnumerable<long> files, long tag, bool on)
    {
        using var c = Open(); using var tx = c.BeginTransaction(); using var cmd = c.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = on ? "INSERT OR IGNORE INTO file_tags(file, tag) VALUES($f, $t)" : "DELETE FROM file_tags WHERE file=$f AND tag=$t";
        var pf = cmd.Parameters.Add("$f", SqliteType.Integer); cmd.Parameters.AddWithValue("$t", tag);
        foreach (long f in files) { pf.Value = f; cmd.ExecuteNonQuery(); }
        tx.Commit();
    }

    /// <summary>A folder was renamed or moved (everything in it went together): its tags, and those of the folders in it, follow.</summary>
    public bool MoveScope(string from, string to)
    {
        using var c = Open(); using var cmd = c.CreateCommand();
        // a folder that already has tags of its own keeps them; the arrivals then lose theirs, as for any move
        cmd.CommandText = "SELECT COUNT(*) FROM tags WHERE scope=$to"; cmd.Parameters.AddWithValue("$to", to);
        if ((long)cmd.ExecuteScalar()! > 0) return false;
        cmd.Parameters.Clear();
        cmd.CommandText = "UPDATE tags SET scope = $to || substr(scope, length($from) + 1) WHERE scope = $from OR scope LIKE $u ESCAPE '|'";
        cmd.Parameters.AddWithValue("$from", from); cmd.Parameters.AddWithValue("$to", to);
        cmd.Parameters.AddWithValue("$u", Like(Under(from)) + "%");
        cmd.ExecuteNonQuery();
        return true;
    }

    // ---- presets: tags kept to reuse in any folder ----

    public List<TagRec> Presets()
    {
        using var c = Open(); using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT id, name, key, colour FROM presets ORDER BY name COLLATE NOCASE";
        var list = new List<TagRec>();
        using var r = cmd.ExecuteReader();
        while (r.Read()) list.Add(new TagRec { Id = r.GetInt64(0), Scope = "preset", Name = r.GetString(1), Key = r.GetString(2), Colour = r.GetString(3) });
        return list;
    }

    public TagRec AddPreset(string name, string key, string colour)
    {
        using var c = Open(); using var cmd = c.CreateCommand();
        cmd.CommandText = "INSERT INTO presets(name, key, colour) VALUES($n, $k, $c) RETURNING id";
        cmd.Parameters.AddWithValue("$n", name); cmd.Parameters.AddWithValue("$k", key); cmd.Parameters.AddWithValue("$c", colour);
        return new TagRec { Id = (long)cmd.ExecuteScalar()!, Scope = "preset", Name = name, Key = key, Colour = colour };
    }

    public void UpdatePreset(TagRec p)
    {
        using var c = Open(); using var cmd = c.CreateCommand();
        cmd.CommandText = "UPDATE presets SET name=$n, key=$k, colour=$c WHERE id=$id";
        cmd.Parameters.AddWithValue("$n", p.Name); cmd.Parameters.AddWithValue("$k", p.Key); cmd.Parameters.AddWithValue("$c", p.Colour); cmd.Parameters.AddWithValue("$id", p.Id);
        cmd.ExecuteNonQuery();
    }

    public void DeletePreset(long id)
    {
        using var c = Open(); using var cmd = c.CreateCommand();
        cmd.CommandText = "DELETE FROM presets WHERE id=$id"; cmd.Parameters.AddWithValue("$id", id);
        cmd.ExecuteNonQuery();
    }

    /// <summary>The ids of the files that have a tag.</summary>
    public int CountTagged(long tag)
    {
        using var c = Open(); using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM file_tags WHERE tag=$t"; cmd.Parameters.AddWithValue("$t", tag);
        return (int)(long)cmd.ExecuteScalar()!;
    }
}
