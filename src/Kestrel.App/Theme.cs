using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Kestrel.Data;

namespace Kestrel.App;

/// <summary>A look, in the suite's theme-file format (DESIGN.md, "Theme file"), so themes move between the apps.</summary>
public sealed class Theme
{
    [JsonPropertyName("version")] public int Version { get; set; } = 1;
    [JsonPropertyName("name")] public string Name { get; set; } = "Default";
    [JsonPropertyName("background")] public Dictionary<string, string> Background { get; set; } = new(Looks.Backgrounds["obsidian"].Colours);
    [JsonPropertyName("states")] public Dictionary<string, string> States { get; set; } = new(Looks.DefaultStates);
    [JsonPropertyName("accent")] public AccentPart Accent { get; set; } = new();
    [JsonPropertyName("font")] public FontPart Font { get; set; } = new();
    [JsonPropertyName("corners")] public CornersPart Corners { get; set; } = new();
    [JsonPropertyName("density")] public DensityPart Density { get; set; } = new();
    [JsonPropertyName("buttons")] public ButtonsPart Buttons { get; set; } = new();
    [JsonPropertyName("outline")] public OutlinePart Outline { get; set; } = new();
    [JsonPropertyName("highlight")] public HighlightPart Highlight { get; set; } = new();

    public sealed class AccentPart
    {
        [JsonPropertyName("stops")] public List<string> Stops { get; set; } = new(Looks.KestrelAccent);
        [JsonPropertyName("angle")] public double Angle { get; set; } = 135;
        [JsonPropertyName("onAccent")] public string OnAccent { get; set; } = "auto";
    }
    public sealed class FontPart { [JsonPropertyName("family")] public string Family { get; set; } = "Inter"; [JsonPropertyName("size")] public double Size { get; set; } = 13; }
    public sealed class CornersPart { [JsonPropertyName("control")] public double Control { get; set; } = 6; [JsonPropertyName("panel")] public double Panel { get; set; } = 10; }
    public sealed class DensityPart { [JsonPropertyName("control")] public double Control { get; set; } = 28; [JsonPropertyName("row")] public double Row { get; set; } = 24; }
    public sealed class ButtonsPart { [JsonPropertyName("style")] public string Style { get; set; } = "flat"; }
    public sealed class OutlinePart { [JsonPropertyName("colour")] public string Colour { get; set; } = ""; [JsonPropertyName("width")] public double Width { get; set; } = 2; }
    public sealed class HighlightPart { [JsonPropertyName("colour")] public string Colour { get; set; } = ""; }

    public Theme Copy() => JsonSerializer.Deserialize<Theme>(JsonSerializer.Serialize(this))!;

    /// <summary>Missing or wrong values fall back to the default; numbers are kept inside their limits.</summary>
    public Theme Clean()
    {
        var d = new Theme();
        Background ??= new(); States ??= new();
        foreach (var k in d.Background.Keys) if (!Background.TryGetValue(k, out var v) || !Looks.IsColour(v)) Background[k] = d.Background[k];
        foreach (var k in d.States.Keys) if (!States.TryGetValue(k, out var v) || !Looks.IsColour(v)) States[k] = d.States[k];
        Accent ??= new(); Accent.Stops = (Accent.Stops ?? new()).Where(Looks.IsColour).Take(4).ToList();
        if (Accent.Stops.Count == 0) Accent.Stops = d.Accent.Stops;
        Accent.Angle = double.IsFinite(Accent.Angle) ? ((Accent.Angle % 360) + 360) % 360 : 90;
        if (Accent.OnAccent is not ("auto" or "dark" or "light")) Accent.OnAccent = "auto";
        Font ??= new(); if (string.IsNullOrWhiteSpace(Font.Family)) Font.Family = "Inter";
        Font.Size = Math.Clamp(Font.Size is > 0 ? Font.Size : 13, 11, 16);
        Corners ??= new(); Corners.Control = Math.Clamp(Corners.Control, 0, 16); Corners.Panel = Math.Clamp(Corners.Panel, 0, 24);
        Density ??= new(); Density.Control = Math.Clamp(Density.Control is > 0 ? Density.Control : 28, 24, 44); Density.Row = Math.Clamp(Density.Row is > 0 ? Density.Row : 24, 20, 40);
        Buttons ??= new(); if (Buttons.Style is not ("flat" or "glow")) Buttons.Style = "flat";
        Outline ??= new(); if (Outline.Colour.Length > 0 && !Looks.IsColour(Outline.Colour)) Outline.Colour = ""; Outline.Width = Math.Clamp(Outline.Width is > 0 ? Outline.Width : 2, 1, 4);
        Highlight ??= new(); if (Highlight.Colour.Length > 0 && !Looks.IsColour(Highlight.Colour)) Highlight.Colour = "";
        if (string.IsNullOrWhiteSpace(Name)) Name = "Theme";
        return this;
    }
}

/// <summary>The presets and the engine that turns a theme into the window's brushes, fonts and sizes.</summary>
public static class Looks
{
    public sealed record Bg(string Name, Dictionary<string, string> Colours);

    private static Bg B(string name, string ground, string rail, string panel, string raised, string raised2, string field, string line, string line2, string text, string sec, string faint, string stage) =>
        new(name, new() { ["ground"] = ground, ["rail"] = rail, ["panel"] = panel, ["raised"] = raised, ["raised2"] = raised2, ["field"] = field, ["line"] = line, ["line2"] = line2, ["text"] = text, ["sec"] = sec, ["faint"] = faint, ["stage"] = stage });

    public static readonly Dictionary<string, Bg> Backgrounds = new()
    {
        ["obsidian"] = B("Obsidian", "#0a0a0b", "#060607", "#111113", "#19191c", "#232327", "#070708", "#212125", "#2e2e33", "#ececee", "#a0a0a7", "#7d7d84", "#040405"),
        ["carbon"] = B("Carbon", "#0e0f10", "#0a0b0c", "#151618", "#1d1f22", "#27292d", "#0a0b0c", "#25272b", "#33363b", "#eaecee", "#9fa4aa", "#7d8188", "#070808"),
        ["graphite"] = B("Graphite", "#111214", "#0d0e10", "#18191c", "#202226", "#2a2c31", "#0d0e10", "#2a2c31", "#383b42", "#e8eaed", "#9aa0a8", "#80858d", "#0a0b0c"),
        ["midnight"] = B("Midnight", "#0c0e15", "#090b11", "#121521", "#1a1e2d", "#252a3d", "#0a0c12", "#232839", "#30364b", "#e8eaf2", "#9ba1b6", "#7b8095", "#07080d"),
        ["ink"] = B("Ink blue", "#08101f", "#060c18", "#0e1829", "#152237", "#1d2d47", "#060c17", "#1b2840", "#273754", "#e6edf8", "#94a3bd", "#76849b", "#040912"),
        ["slate"] = B("Slate", "#151a21", "#10141a", "#1b2129", "#232b35", "#2d3641", "#11161c", "#2b333e", "#38424e", "#e7ebf0", "#9ba5b2", "#818a95", "#0d1116"),
        ["aubergine"] = B("Aubergine", "#110d16", "#0c0910", "#18121f", "#21192b", "#2c2239", "#0c0910", "#2a2135", "#3a2e48", "#efe9f5", "#a99cb8", "#887c95", "#08060b"),
        ["wine"] = B("Wine", "#140b0e", "#0f0709", "#1c1014", "#26161c", "#321e25", "#0f0709", "#2e1b21", "#3f262e", "#f3e9eb", "#b39aa1", "#917c82", "#0a0507"),
        ["forest"] = B("Forest", "#0b110d", "#080c09", "#111912", "#18231a", "#212e23", "#080c09", "#1d2a20", "#29392c", "#e8f1ea", "#97ab9b", "#758678", "#050906"),
        ["teal"] = B("Deep teal", "#0a1214", "#070e10", "#101a1d", "#172427", "#203033", "#070e10", "#1d2b2e", "#29393d", "#e5f0ef", "#93aaa8", "#738887", "#050b0c"),
        ["mocha"] = B("Mocha", "#13110f", "#0e0c0b", "#1a1715", "#231f1c", "#2e2925", "#0e0c0b", "#2b2622", "#3a332e", "#efebe6", "#ada49b", "#898078", "#090807"),
        ["indigo"] = B("Indigo", "#0e0f17", "#0a0b12", "#161826", "#1d2032", "#252942", "#0b0c13", "#2b3050", "#3a4170", "#e8eaf6", "#8d93b5", "#7c82a8", "#07080d"),
        ["daylight"] = B("Daylight", "#eef0f3", "#e4e7ec", "#f8f9fb", "#ffffff", "#e8ebf0", "#ffffff", "#d9dde4", "#c7ccd5", "#1b1e24", "#545b66", "#6b727c", "#dfe2e7"),
        ["linen"] = B("Linen", "#f2efe9", "#e9e4db", "#faf8f4", "#ffffff", "#ece7de", "#ffffff", "#ddd6ca", "#cbc2b3", "#25211b", "#5f574c", "#776f64", "#e4ded3"),
    };

    /// <summary>Indigo has states of its own (DESIGN.md).</summary>
    public static readonly Dictionary<string, Dictionary<string, string>> BackgroundStates = new()
    {
        ["indigo"] = new() { ["ok"] = "#5be38a", ["warn"] = "#ffbf5a", ["danger"] = "#ff5f73" },
    };

    public static readonly (string key, string label)[] BackgroundLabels =
    {
        ("ground", "Ground"), ("rail", "Side rail"), ("panel", "Panels"), ("raised", "Buttons"), ("raised2", "Hover and selected"),
        ("field", "Fields and lists"), ("line", "Lines"), ("line2", "Strong lines"), ("text", "Text"), ("sec", "Secondary text"),
        ("faint", "Faint text"), ("stage", "Image area"),
    };
    public static readonly (string key, string label)[] StateLabels = { ("ok", "Success"), ("warn", "Warning"), ("danger", "Danger") };
    public static readonly Dictionary<string, string> DefaultStates = new() { ["ok"] = "#52d39a", ["warn"] = "#f2b64c", ["danger"] = "#f0616d" };

    /// <summary>Kestrel's own accent, the colours of its icon (no other app of the owner's uses them).</summary>
    public static readonly string[] KestrelAccent = { "#ffc24b", "#ff5a36" };

    public static readonly (string name, string[] stops)[] Accents =
    {
        ("Amber → Vermilion (Kestrel)", KestrelAccent), ("Lime → Teal", new[] { "#b6f05a", "#2fd6b4" }), ("Violet → Blue", new[] { "#a497ff", "#74a0ff" }), ("Violet → Pink", new[] { "#b08cff", "#ff7ab6" }),
        ("Teal → Violet", new[] { "#2fe0c0", "#9b86ff" }), ("Blue → Cyan", new[] { "#6b98ff", "#3fd3f0" }), ("Aqua → Lime", new[] { "#3fe0e0", "#b6f05a" }),
        ("Mint → Sky", new[] { "#7ef0b6", "#7cc4ff" }), ("Amber → Pink", new[] { "#ffb547", "#ff6f91" }), ("Coral → Orange", new[] { "#ff7a6b", "#ffb04d" }),
        ("Sunset", new[] { "#ffb347", "#ff6a88", "#b47cff" }), ("Rose → Peach", new[] { "#ff8fb1", "#ffc59b" }), ("Gold → Lime", new[] { "#ffd25e", "#b6f05a" }),
        ("Aurora", new[] { "#5ef0c0", "#5aa8ff", "#c08cff" }),
        ("Lime", new[] { "#b6f05a" }), ("Teal", new[] { "#2fd6b4" }), ("Blue", new[] { "#5aa6ff" }), ("Violet", new[] { "#a497ff" }),
        ("Green", new[] { "#4cc274" }), ("Orange", new[] { "#ff9d4d" }), ("Pink", new[] { "#ff7ab6" }),
    };

    public static readonly (string name, double control, double panel)[] CornerPresets =
        { ("Square", 2, 3), ("Sharp", 4, 6), ("Standard", 6, 10), ("Soft", 8, 14), ("Round", 12, 18) };
    public static readonly (string name, double control, double row)[] DensityPresets =
        { ("Compact", 28, 24), ("Comfortable", 32, 28), ("Roomy", 36, 32) };
    public static readonly double[] TextSizes = { 12, 13, 14, 15 };

    /// <summary>The fonts in the app (folder, family). JetBrains Mono is the monospace one.</summary>
    public static readonly (string id, string family)[] Bundled =
    {
        ("inter", "Inter"), ("geist", "Geist"), ("manrope", "Manrope"), ("figtree", "Figtree"), ("onest", "Onest"), ("rubik", "Rubik"),
        ("lexend", "Lexend"), ("ibm-plex-sans", "IBM Plex Sans"), ("atkinson-hyperlegible-next", "Atkinson Hyperlegible Next"), ("ubuntu", "Ubuntu"),
        ("plus-jakarta-sans", "Plus Jakarta Sans"), ("dm-sans", "DM Sans"), ("work-sans", "Work Sans"), ("public-sans", "Public Sans"),
        ("nunito-sans", "Nunito Sans"), ("sora", "Sora"), ("space-grotesk", "Space Grotesk"), ("outfit", "Outfit"), ("red-hat-text", "Red Hat Text"),
        ("albert-sans", "Albert Sans"), ("jetbrains-mono", "JetBrains Mono"),
    };
    public static readonly string[] SystemFonts = { "Segoe UI", "Segoe UI Variable Text", "Satoshi", "Bahnschrift", "Aptos", "Calibri" };

    /// <summary>The category colours (DESIGN.md), for tags.</summary>
    public static readonly string[] Category = { "#9b86ff", "#2fe0c0", "#ff6fb1", "#ffbf5a", "#5aa8ff", "#5be38a", "#ff8a5c", "#d07bff", "#7fd4ff", "#f2e05a" };

    public static bool IsColour(string? s) => s is not null && System.Text.RegularExpressions.Regex.IsMatch(s, "^#([0-9a-fA-F]{3}|[0-9a-fA-F]{6})$");

    public static Color ToColor(string hex)
    {
        hex = hex.TrimStart('#');
        if (hex.Length == 3) hex = string.Concat(hex.Select(c => new string(c, 2)));
        if (hex.Length != 6) return Colors.Magenta;
        return Color.FromRgb(Convert.ToByte(hex[..2], 16), Convert.ToByte(hex[2..4], 16), Convert.ToByte(hex[4..], 16));
    }

    public static string Hex(Color c) => $"#{c.R:x2}{c.G:x2}{c.B:x2}";

    // ---- contrast (WCAG) ----

    private static double Lin(byte v) { double c = v / 255.0; return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4); }
    public static double Luminance(Color c) => 0.2126 * Lin(c.R) + 0.7152 * Lin(c.G) + 0.0722 * Lin(c.B);
    public static double Contrast(Color a, Color b) { double la = Luminance(a), lb = Luminance(b); return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05); }

    public static readonly Color DarkOn = ToColor("#0b0c0f");

    /// <summary>Text on the accent: dark or white, whichever reads better against every stop (or as pinned). With the worst contrast.</summary>
    public static (Color colour, double worst) OnAccent(Theme t)
    {
        var stops = t.Accent.Stops.Select(ToColor).ToList();
        double Worst(Color c) => stops.Min(s => Contrast(c, s));
        Color pick = t.Accent.OnAccent switch { "dark" => DarkOn, "light" => Colors.White, _ => Worst(DarkOn) >= Worst(Colors.White) ? DarkOn : Colors.White };
        return (pick, Worst(pick));
    }

    public static Color Mix(Color a, Color b, double t) =>
        Color.FromRgb((byte)Math.Round(a.R + (b.R - a.R) * t), (byte)Math.Round(a.G + (b.G - a.G) * t), (byte)Math.Round(a.B + (b.B - a.B) * t));

    public static LinearGradientBrush Gradient(IList<string> stops, double angle)
    {
        double rad = angle * Math.PI / 180;
        // CSS angles: 0° points up, 90° to the right
        double dx = Math.Sin(rad), dy = -Math.Cos(rad);
        var g = new LinearGradientBrush { StartPoint = new Point(0.5 - dx / 2, 0.5 - dy / 2), EndPoint = new Point(0.5 + dx / 2, 0.5 + dy / 2) };
        if (stops.Count == 1) { g.GradientStops.Add(new GradientStop(ToColor(stops[0]), 0)); g.GradientStops.Add(new GradientStop(ToColor(stops[0]), 1)); }
        else for (int i = 0; i < stops.Count; i++) g.GradientStops.Add(new GradientStop(ToColor(stops[i]), i / (double)(stops.Count - 1)));
        g.Freeze();
        return g;
    }

    /// <summary>The accent as one colour (for outlines, ticks, the timeline knob): the middle of the gradient.</summary>
    public static Color AccentColour(Theme t)
    {
        var s = t.Accent.Stops.Select(ToColor).ToList();
        if (s.Count == 1) return s[0];
        if (s.Count % 2 == 1) return s[s.Count / 2];
        return Mix(s[s.Count / 2 - 1], s[s.Count / 2], 0.5);
    }

    // ---- fonts ----

    public static string FontsDir => Path.Combine(AppPaths.Data, "fonts");

    /// <summary>Fonts the owner added: family → folder.</summary>
    public static Dictionary<string, string> AddedFonts()
    {
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            string index = Path.Combine(FontsDir, "index.json");
            if (File.Exists(index))
                foreach (var e in JsonSerializer.Deserialize<List<AddedFont>>(File.ReadAllText(index)) ?? new())
                    if (Directory.Exists(Path.Combine(FontsDir, e.Id))) d[e.Family] = Path.Combine(FontsDir, e.Id);
        }
        catch { }
        return d;
    }

    public sealed class AddedFont
    {
        public string Id { get; set; } = "";
        public string Family { get; set; } = "";
        public List<AddedFile> Files { get; set; } = new();
    }
    public sealed class AddedFile { public string File { get; set; } = ""; public int Weight { get; set; } = 400; public string Style { get; set; } = "normal"; }

    public static FontFamily FontFor(string family)
    {
        foreach (var (id, fam) in Bundled)
            if (string.Equals(fam, family, StringComparison.OrdinalIgnoreCase))
                return new FontFamily(new Uri("pack://application:,,,/"), $"./Assets/Fonts/{id}/#{fam}");
        var added = AddedFonts();
        if (added.TryGetValue(family, out var dir)) return new FontFamily(new Uri(dir.TrimEnd('\\') + "\\"), "./#" + family);
        if (Installed(family)) return new FontFamily(family);
        return FontFor("Inter");
    }

    public static bool Installed(string family) =>
        Fonts.SystemFontFamilies.Any(f => f.FamilyNames.Values.Any(n => string.Equals(n, family, StringComparison.OrdinalIgnoreCase)) || string.Equals(f.Source, family, StringComparison.OrdinalIgnoreCase));

    // ---- applying a theme ----

    public static Theme Current { get; private set; } = new();
    public static event Action? Changed;

    public static void Apply(Theme t)
    {
        t.Clean();
        Current = t;
        var r = Application.Current.Resources;
        void Brush(string key, string hex) { var b = new SolidColorBrush(ToColor(hex)); b.Freeze(); r[key] = b; }
        var map = new Dictionary<string, string> { ["ground"] = "Ground", ["rail"] = "Rail", ["panel"] = "Panel", ["raised"] = "Raised", ["raised2"] = "Raised2", ["field"] = "Field", ["line"] = "Line", ["line2"] = "Line2", ["text"] = "Text", ["sec"] = "Sec", ["faint"] = "Faint", ["stage"] = "Stage" };
        foreach (var (k, res) in map) Brush(res, t.Background[k]);
        Brush("Ok", t.States["ok"]); Brush("Warn", t.States["warn"]); Brush("Danger", t.States["danger"]);
        var acc = AccentColour(t);
        Brush("Accent", Hex(acc));
        r["Grad"] = Gradient(t.Accent.Stops, t.Accent.Angle);
        Brush("OnAccent", Hex(OnAccent(t).colour));
        var ground = ToColor(t.Background["panel"]);
        var hl = t.Highlight.Colour.Length > 0 ? ToColor(t.Highlight.Colour) : acc;
        r["SelTint"] = Frozen(new SolidColorBrush(Color.FromArgb((byte)(255 * 0.17), hl.R, hl.G, hl.B)));      // ticked
        r["SelectTint"] = Frozen(new SolidColorBrush(Color.FromArgb((byte)(255 * 0.12), hl.R, hl.G, hl.B)));   // selected
        r["BannerFill"] = Frozen(new SolidColorBrush(Color.FromArgb((byte)(255 * 0.06), acc.R, acc.G, acc.B)));
        r["BannerLine"] = Frozen(new SolidColorBrush(Color.FromArgb((byte)(255 * 0.26), acc.R, acc.G, acc.B)));
        var outline = t.Outline.Colour.Length > 0 ? ToColor(t.Outline.Colour) : acc;
        r["OutlineBrush"] = Frozen(new SolidColorBrush(outline));
        r["OutlineWidth"] = t.Outline.Width;
        r["OutlineThickness"] = new Thickness(t.Outline.Width);
        r["Rc"] = new CornerRadius(t.Corners.Control);
        r["Rp"] = new CornerRadius(t.Corners.Panel);
        r["RcValue"] = t.Corners.Control;
        r["Ch"] = t.Density.Control;
        r["ChSeg"] = t.Density.Control - 4;
        r["Rh"] = t.Density.Row;
        r["BaseSize"] = t.Font.Size;
        r["CaptionSize"] = t.Font.Size - 1;
        r["TitleSize"] = t.Font.Size + 2;
        r["AppFont"] = FontFor(t.Font.Family);
        r["PrimaryEffect"] = t.Buttons.Style == "glow" ? Frozen(new DropShadowEffect { Color = acc, BlurRadius = 16, ShadowDepth = 0, Opacity = 0.55 }) : null;
        _ = ground;
        Changed?.Invoke();
    }

    private static T Frozen<T>(T f) where T : Freezable { f.Freeze(); return f; }

    // ---- saving: appearance.json in the data folder ----

    public sealed class Store
    {
        public Theme Current { get; set; } = new();
        /// <summary>The saved theme in use, when the look still matches it (or was edited from it).</summary>
        public string Active { get; set; } = "Default";
        public List<Theme> Saved { get; set; } = new();
    }

    public static string StoreFile => Path.Combine(AppPaths.Data, "appearance.json");
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals };

    public static Store Load()
    {
        try
        {
            if (File.Exists(StoreFile))
            {
                var s = JsonSerializer.Deserialize<Store>(File.ReadAllText(StoreFile), Json) ?? new Store();
                s.Current = (s.Current ?? new Theme()).Clean();
                // the look as it came, before Kestrel had its own accent: it moves to the new default
                if (s.Current.Accent.Stops.SequenceEqual(new[] { "#b6f05a", "#2fd6b4" }, StringComparer.OrdinalIgnoreCase) && (s.Active is "Default" or ""))
                { s.Current.Accent.Stops = new(KestrelAccent); s.Current.Accent.Angle = 135; }
                s.Saved = (s.Saved ?? new()).Select(x => x.Clean()).ToList();
                return s;
            }
        }
        catch (Exception e) { AppLog.Warn("The look couldn't be read, so the default is used: " + e.Message); }
        return new Store();
    }

    public static void Save(Store s)
    {
        try { AppPaths.WriteAtomic(StoreFile, JsonSerializer.Serialize(s, Json)); }
        catch (Exception e) { AppLog.Error("The look couldn't be saved: " + e.Message); }
    }

    public static string ToFile(Theme t) => JsonSerializer.Serialize(t, Json);
    public static Theme FromFile(string text) => (JsonSerializer.Deserialize<Theme>(text, Json) ?? throw new InvalidDataException("not a theme file")).Clean();

    /// <summary>"Obsidian · Amber → Vermilion · Inter · Standard · Compact" (Custom where it matches no preset).</summary>
    public static string Describe(Theme t)
    {
        string bg = Backgrounds.FirstOrDefault(b => b.Value.Colours.All(kv => string.Equals(t.Background.GetValueOrDefault(kv.Key), kv.Value, StringComparison.OrdinalIgnoreCase))).Value?.Name ?? "Custom background";
        string acc = Accents.FirstOrDefault(a => a.stops.SequenceEqual(t.Accent.Stops, StringComparer.OrdinalIgnoreCase)).name ?? "Custom accent";
        string corners = CornerPresets.FirstOrDefault(c => c.control == t.Corners.Control && c.panel == t.Corners.Panel).name ?? "Custom corners";
        string density = DensityPresets.FirstOrDefault(d => d.control == t.Density.Control && d.row == t.Density.Row).name ?? "Custom density";
        return $"{bg} · {acc} · {t.Font.Family} · {corners} · {density}";
    }
}
