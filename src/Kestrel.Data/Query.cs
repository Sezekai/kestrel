using System.Text.Json.Serialization;
using Kestrel.Core;

namespace Kestrel.Data;

/// <summary>
/// How the files of a place are sorted and which are shown. Every filter combines with the others and with the sort; each one
/// can be cleared on its own. Folders are never filtered (only the files).
/// </summary>
public sealed class ViewQuery
{
    public const string DefaultSort = "Name";

    public static readonly (string key, string label)[] Sorts =
    {
        ("Name", "Name"), ("Folder", "Folder"), ("Size", "File size"), ("Resolution", "Resolution (megapixels)"),
        ("Width", "Width"), ("Height", "Height"), ("Shape", "Shape (tall to wide)"), ("Length", "Video length"),
        ("Modified", "Date modified"), ("Created", "Date created"), ("Taken", "Date taken"), ("Added", "Date added to Kestrel"),
        ("Type", "Type"), ("Tags", "Number of tags"), ("Level", "General / NSFW / Very"), ("Random", "Random"),
    };

    public string Sort { get; set; } = DefaultSort;
    public bool Reverse { get; set; }
    public int Seed { get; set; } = 1;

    // ---- filters (null or empty: not filtering) ----
    public List<MediaKind>? Kinds { get; set; }
    public List<string>? Formats { get; set; }
    /// <summary>-1 for no level, 0 General, 1 NSFW, 2 Very.</summary>
    public List<int>? Levels { get; set; }
    public List<long>? TagsHave { get; set; }
    public List<long>? TagsNot { get; set; }
    /// <summary>With several tags under "has": all of them (true) or any of them.</summary>
    public bool TagsAll { get; set; }
    public bool Untagged { get; set; }
    public double? MinMB { get; set; }
    public double? MaxMB { get; set; }
    public int? MinW { get; set; }
    public int? MaxW { get; set; }
    public int? MinH { get; set; }
    public int? MaxH { get; set; }
    public double? MinMP { get; set; }
    public double? MaxMP { get; set; }
    /// <summary>Portrait, Square, Landscape, Wide.</summary>
    public List<string>? Shapes { get; set; }
    public double? MinLen { get; set; }
    public double? MaxLen { get; set; }
    /// <summary>Modified, Created, Taken or Added.</summary>
    public string DateField { get; set; } = "Modified";
    /// <summary>Days back from now (1, 7, 30, 365), or 0 for the From/To range.</summary>
    public int? WithinDays { get; set; }
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
    public string Text { get; set; } = "";

    public ViewQuery Copy()
    {
        var q = (ViewQuery)MemberwiseClone();
        q.Kinds = Kinds?.ToList(); q.Formats = Formats?.ToList(); q.Levels = Levels?.ToList();
        q.TagsHave = TagsHave?.ToList(); q.TagsNot = TagsNot?.ToList(); q.Shapes = Shapes?.ToList();
        return q;
    }

    /// <summary>The same without anything that belongs to one folder (its tags): what a default may hold.</summary>
    public ViewQuery AsDefault()
    {
        var q = Copy();
        q.TagsHave = null; q.TagsNot = null; q.Untagged = false; q.Text = "";
        return q;
    }

    [JsonIgnore] public bool SortIsDefault => Sort == DefaultSort && !Reverse;

    // ---- the filters in use, each as a chip with its own clear ----

    public sealed record Chip(string Label, Action<ViewQuery> Clear);

    public List<Chip> Chips(Func<long, string> tagName)
    {
        var list = new List<Chip>();
        if (Kinds is { Count: > 0 }) list.Add(new("Type: " + string.Join(", ", Kinds.Select(k => k switch { MediaKind.Gif => "GIFs", MediaKind.Video => "Videos", _ => "Images" })), q => q.Kinds = null));
        if (Formats is { Count: > 0 }) list.Add(new("Format: " + string.Join(", ", Formats.Select(f => f.ToUpperInvariant())), q => q.Formats = null));
        if (Levels is { Count: > 0 }) list.Add(new("Level: " + string.Join(", ", Levels.Select(LevelName)), q => q.Levels = null));
        if (TagsHave is { Count: > 0 }) list.Add(new((TagsHave.Count > 1 ? (TagsAll ? "Has all of: " : "Has any of: ") : "Has: ") + string.Join(", ", TagsHave.Select(tagName)), q => q.TagsHave = null));
        if (TagsNot is { Count: > 0 }) list.Add(new("Hasn't: " + string.Join(", ", TagsNot.Select(tagName)), q => q.TagsNot = null));
        if (Untagged) list.Add(new("No tags", q => q.Untagged = false));
        if (MinMB is not null || MaxMB is not null) list.Add(new("Size " + Range(MinMB, MaxMB, v => $"{v:0.##} MB"), q => { q.MinMB = null; q.MaxMB = null; }));
        if (MinW is not null || MaxW is not null) list.Add(new("Width " + Range(MinW, MaxW, v => $"{v:0} px"), q => { q.MinW = null; q.MaxW = null; }));
        if (MinH is not null || MaxH is not null) list.Add(new("Height " + Range(MinH, MaxH, v => $"{v:0} px"), q => { q.MinH = null; q.MaxH = null; }));
        if (MinMP is not null || MaxMP is not null) list.Add(new("Resolution " + Range(MinMP, MaxMP, v => $"{v:0.#} MP"), q => { q.MinMP = null; q.MaxMP = null; }));
        if (Shapes is { Count: > 0 }) list.Add(new("Shape: " + string.Join(", ", Shapes), q => q.Shapes = null));
        if (MinLen is not null || MaxLen is not null) list.Add(new("Length " + Range(MinLen, MaxLen, v => Human.Clock(v)), q => { q.MinLen = null; q.MaxLen = null; }));
        if (WithinDays is > 0) list.Add(new($"{DateLabel(DateField)}: last {Days(WithinDays.Value)}", q => q.WithinDays = null));
        else if (From is not null || To is not null)
            list.Add(new($"{DateLabel(DateField)} " + (From is { } f && To is { } t ? $"{f:d MMM yyyy} to {t:d MMM yyyy}" : From is { } f2 ? $"from {f2:d MMM yyyy}" : $"up to {To:d MMM yyyy}"), q => { q.From = null; q.To = null; }));
        if (Text.Trim().Length > 0) list.Add(new($"Name has \"{Text.Trim()}\"", q => q.Text = ""));
        return list;
    }

    public bool Filtering => Chips(_ => "").Count > 0;

    public void ClearFilters()
    {
        Kinds = null; Formats = null; Levels = null; TagsHave = null; TagsNot = null; TagsAll = false; Untagged = false;
        MinMB = MaxMB = null; MinW = MaxW = MinH = MaxH = null; MinMP = MaxMP = null; Shapes = null; MinLen = MaxLen = null;
        WithinDays = null; From = To = null; Text = "";
    }

    public void ClearSort() { Sort = DefaultSort; Reverse = false; }

    public static string LevelName(int l) => l switch { 0 => "General", 1 => "NSFW", 2 => "Very", _ => "No level" };
    public static string DateLabel(string f) => f switch { "Created" => "Created", "Taken" => "Taken", "Added" => "Added", _ => "Modified" };
    private static string Days(int d) => d switch { 1 => "24 hours", 7 => "7 days", 30 => "30 days", 365 => "year", _ => $"{d} days" };
    private static string Range<T>(T? lo, T? hi, Func<T, string> s) where T : struct =>
        lo is { } a && hi is { } b ? $"{s(a)} to {s(b)}" : lo is { } a2 ? $"at least {s(a2)}" : $"up to {s(hi!.Value)}";

    public static string ShapeOf(int w, int h)
    {
        if (w <= 0 || h <= 0) return "";
        double r = w / (double)h;
        return r < 0.9 ? "Portrait" : r <= 1.1 ? "Square" : r <= 2.2 ? "Landscape" : "Wide";
    }

    private long DateOf(FileRec f) => DateField switch { "Created" => f.Ctime, "Taken" => f.Taken, "Added" => f.Added, _ => f.Mtime };

    // ---- applying it ----

    /// <param name="tagsOf">The tags each file has in this place.</param>
    public List<FileRec> Apply(IEnumerable<FileRec> files, Func<long, IReadOnlyCollection<long>?> tagsOf, DateTime? now = null)
    {
        var nowUtc = (now ?? DateTime.UtcNow).ToUniversalTime();
        long? since = WithinDays is > 0 ? new DateTimeOffset(nowUtc.AddDays(-WithinDays.Value)).ToUnixTimeSeconds() : null;
        long? from = WithinDays is > 0 ? null : From is { } f ? new DateTimeOffset(DateTime.SpecifyKind(f.Date, DateTimeKind.Local)).ToUnixTimeSeconds() : null;
        long? to = WithinDays is > 0 ? null : To is { } t ? new DateTimeOffset(DateTime.SpecifyKind(t.Date.AddDays(1), DateTimeKind.Local)).ToUnixTimeSeconds() : null;
        string text = Text.Trim();
        var kinds = Kinds is { Count: > 0 } ? Kinds.ToHashSet() : null;
        var formats = Formats is { Count: > 0 } ? Formats.Select(x => x.ToLowerInvariant()).ToHashSet() : null;
        var levels = Levels is { Count: > 0 } ? Levels.ToHashSet() : null;
        var shapes = Shapes is { Count: > 0 } ? Shapes.ToHashSet(StringComparer.OrdinalIgnoreCase) : null;

        var list = new List<FileRec>();
        foreach (var x in files)
        {
            if (kinds is not null && !kinds.Contains(x.Kind)) continue;
            if (formats is not null && !formats.Contains(x.Ext)) continue;
            if (levels is not null && !levels.Contains(x.Level ?? -1)) continue;
            if (TagsHave is { Count: > 0 } || TagsNot is { Count: > 0 } || Untagged)
            {
                var tags = tagsOf(x.Id);
                int n = tags?.Count ?? 0;
                if (Untagged && n > 0) continue;
                if (TagsHave is { Count: > 0 })
                {
                    if (n == 0) continue;
                    bool ok = TagsAll ? TagsHave.All(tags!.Contains) : TagsHave.Any(tags!.Contains);
                    if (!ok) continue;
                }
                if (TagsNot is { Count: > 0 } && n > 0 && TagsNot.Any(tags!.Contains)) continue;
            }
            double mb = x.Size / 1048576.0;
            if (MinMB is { } a && mb < a) continue;
            if (MaxMB is { } b && mb > b) continue;
            if (MinW is { } c && x.W < c) continue;
            if (MaxW is { } d && x.W > d) continue;
            if (MinH is { } e && x.H < e) continue;
            if (MaxH is { } g && x.H > g) continue;
            if (MinMP is { } h && x.Megapixels < h) continue;
            if (MaxMP is { } i && x.Megapixels > i) continue;
            if (shapes is not null && !shapes.Contains(ShapeOf(x.W, x.H))) continue;
            if (MinLen is not null || MaxLen is not null)
            {
                if (x.Kind != MediaKind.Video) continue;
                if (MinLen is { } l1 && x.Duration < l1) continue;
                if (MaxLen is { } l2 && x.Duration > l2) continue;
            }
            if (since is not null || from is not null || to is not null)
            {
                long when = DateOf(x);
                if (when <= 0) continue;
                if (since is { } s && when < s) continue;
                if (from is { } fr && when < fr) continue;
                if (to is { } tt && when >= tt) continue;
            }
            if (text.Length > 0 && x.Name.IndexOf(text, StringComparison.OrdinalIgnoreCase) < 0) continue;
            list.Add(x);
        }
        Order(list, tagsOf);
        return list;
    }

    private void Order(List<FileRec> list, Func<long, IReadOnlyCollection<long>?> tagsOf)
    {
        var nat = NaturalComparer.Instance;
        int ByName(FileRec a, FileRec b) { int c = nat.Compare(a.Folder, b.Folder); return c != 0 ? c : nat.Compare(a.Name, b.Name); }
        int NameOnly(FileRec a, FileRec b) { int c = nat.Compare(a.Name, b.Name); return c != 0 ? c : nat.Compare(a.Folder, b.Folder); }
        // unknown values (no size read yet, no date taken) go last whichever way round
        Comparison<FileRec> cmp = Sort switch
        {
            "Folder" => ByName,
            "Size" => (a, b) => a.Size.CompareTo(b.Size),
            "Resolution" => (a, b) => Known(a.W * (long)a.H, b.W * (long)b.H),
            "Width" => (a, b) => Known(a.W, b.W),
            "Height" => (a, b) => Known(a.H, b.H),
            "Shape" => (a, b) => Known(a.H > 0 ? a.W / (double)a.H : 0, b.H > 0 ? b.W / (double)b.H : 0),
            "Length" => (a, b) => Known(a.Kind == MediaKind.Video ? a.Duration : 0, b.Kind == MediaKind.Video ? b.Duration : 0),
            "Modified" => (a, b) => a.Mtime.CompareTo(b.Mtime),
            "Created" => (a, b) => a.Ctime.CompareTo(b.Ctime),
            "Taken" => (a, b) => Known(a.Taken, b.Taken),
            "Added" => (a, b) => a.Added.CompareTo(b.Added),
            "Type" => (a, b) => { int c = a.Kind.CompareTo(b.Kind); return c != 0 ? c : string.CompareOrdinal(a.Ext, b.Ext); },
            "Tags" => (a, b) => (tagsOf(a.Id)?.Count ?? 0).CompareTo(tagsOf(b.Id)?.Count ?? 0),
            "Level" => (a, b) => (a.Level ?? -1).CompareTo(b.Level ?? -1),
            "Random" => (a, b) => Mix(a.Id).CompareTo(Mix(b.Id)),
            _ => NameOnly,
        };
        int unknownLast(FileRec a, FileRec b)
        {
            bool ua = Unknown(a), ub = Unknown(b);
            if (ua != ub) return ua ? 1 : -1;
            int c = cmp(a, b);
            if (Reverse) c = -c;
            return c != 0 ? c : NameOnly(a, b);
        }
        list.Sort(unknownLast);
    }

    private bool Unknown(FileRec f) => Sort switch
    {
        "Resolution" or "Width" or "Height" or "Shape" => f.W <= 0 || f.H <= 0,
        "Length" => f.Kind != MediaKind.Video || f.Duration <= 0,
        "Taken" => f.Taken <= 0,
        _ => false,
    };

    private static int Known(double a, double b) => a.CompareTo(b);
    private ulong Mix(long id)
    {
        ulong x = (ulong)id * 0x9E3779B97F4A7C15UL ^ (ulong)Seed * 0xBF58476D1CE4E5B9UL;
        x ^= x >> 31; x *= 0x94D049BB133111EBUL; x ^= x >> 29;
        return x;
    }
}
