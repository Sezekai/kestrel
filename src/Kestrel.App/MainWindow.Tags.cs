using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Kestrel.Data;

namespace Kestrel.App;

/// <summary>
/// Tags. Each folder (and All) has its own set: a name, a key and a colour. The key puts the tag on the ticked files (or the
/// chosen one, or the one in the viewer); pressing it again takes it off. General, NSFW and Very are built in everywhere (G, N, V)
/// and are one level per file. Presets keep tags to add to any folder.
/// </summary>
public partial class MainWindow
{
    private string _scope = "";
    private List<TagRec> _tags = new();
    private Dictionary<long, List<long>> _tagsOn = new();

    private string ScopeOf(Place p) => p.Section == "All" ? Db.AllScope : p.Folder;

    private void LoadTags()
    {
        _scope = ScopeOf(_place);
        _tags = _scope.Length == 0 ? new() : _db.Tags(_scope);
        _tagsOn = _scope.Length == 0 ? new() : _db.TagsOn(_scope);
        TagsBtnText.Text = _tags.Count > 0 ? $"Tags ({_tags.Count})" : "Tags";
        foreach (var t in _tags.Where(t => KeyTaken(t.Key.ToUpperInvariant())))
            Toast($"The tag {t.Name} has the key {t.Key}, which Kestrel now uses itself (X ticks files). Give it another key in Tags.", true);
    }

    private IReadOnlyCollection<long>? TagsOf(long file) => _tagsOn.TryGetValue(file, out var l) ? l : null;

    private TileMarks MarksFor(FileRec f)
    {
        Color[] rings = Array.Empty<Color>();
        if (_tagsOn.TryGetValue(f.Id, out var on) && on.Count > 0)
            rings = _tags.Where(t => on.Contains(t.Id)).Select(t => Looks.ToColor(t.Colour)).ToArray();
        return new TileMarks(f.Level, rings);
    }

    /// <summary>Letters and numbers Kestrel uses itself, plus G, N and V.</summary>
    public static bool KeyTaken(string key) => ReservedKeys.Contains(key) || key is "G" or "N" or "V";

    public static string? KeyText(Key k) => k switch
    {
        >= Key.A and <= Key.Z => k.ToString(),
        >= Key.D0 and <= Key.D9 => ((char)('0' + (k - Key.D0))).ToString(),
        >= Key.NumPad0 and <= Key.NumPad9 => ((char)('0' + (k - Key.NumPad0))).ToString(),
        _ => null,
    };

    /// <summary>A tag of this place with that key, if any.</summary>
    private TagRec? TagForKey(string key) => _tags.FirstOrDefault(t => string.Equals(t.Key, key, StringComparison.OrdinalIgnoreCase));

    /// <summary>Puts a tag on the files, or takes it off when they all have it already.</summary>
    private void ToggleTag(TagRec tag, List<FileRec> files)
    {
        if (files.Count == 0) { Toast("Choose or tick a file first, then press the tag's key."); return; }
        bool on = !files.All(f => _tagsOn.TryGetValue(f.Id, out var l) && l.Contains(tag.Id));
        _db.SetTag(files.Select(f => f.Id), tag.Id, on);
        foreach (var f in files)
        {
            if (!_tagsOn.TryGetValue(f.Id, out var l)) _tagsOn[f.Id] = l = new List<long>(2);
            if (on) { if (!l.Contains(tag.Id)) l.Add(tag.Id); } else l.Remove(tag.Id);
        }
        Bump();
        View.InvalidateVisual();
        UpdateTagKeys();
        ViewerChanged();
        if (files.Count > 1) Toast($"{(on ? "Tagged" : "Took the tag off")} {files.Count:N0} files: {tag.Name}.");
    }

    private void SetLevelOn(List<FileRec> t, int level)
    {
        if (t.Count == 0) { Toast("Choose or tick a file first, then press G, N or V."); return; }
        int? to = t.All(f => f.Level == level) ? null : level;
        _db.SetLevel(t.Select(f => f.Id), to);
        foreach (var f in t) f.Level = to;
        Bump();
        View.InvalidateVisual();
        UpdateTagKeys();
        ViewerChanged();
    }

    // ---- the bottom bar: this place's keys, always shown ----

    private void UpdateTagKeys()
    {
        TagKeys.Children.Clear();
        var files = PlaceFiles();
        for (int lv = 0; lv < 3; lv++)
        {
            int count = files.Count(f => f.Level == lv), l = lv;
            TagKeys.Children.Add(TagChip(MediaGrid.LevelNames[lv][0].ToString(), MediaGrid.LevelNames[lv], MediaGrid.LevelColours[lv], count, () => SetLevelOn(ActionTargets(), l)));
        }
        foreach (var t in _tags)
        {
            int count = files.Count(f => _tagsOn.TryGetValue(f.Id, out var on) && on.Contains(t.Id));
            var tag = t;
            TagKeys.Children.Add(TagChip(t.Key, t.Name, Looks.ToColor(t.Colour), count, () => ToggleTag(tag, ActionTargets())));
        }
    }

    /// <summary>Every file of this place (before filtering).</summary>
    private List<FileRec> PlaceFiles() => _place.Section == "All" ? _files.Values.ToList() : _byFolder.TryGetValue(_place.Folder, out var l) ? l : new List<FileRec>();

    private FrameworkElement TagChip(string key, string name, Color colour, int count, Action click)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(Ui.Keycap(key, colour));
        row.Children.Add(new TextBlock { Text = name, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, MaxWidth = 140, TextTrimming = TextTrimming.CharacterEllipsis });
        row.Children.Add(new TextBlock { Text = count.ToString("N0"), Margin = new Thickness(5, 0, 0, 0), Foreground = (Brush)FindResource("Faint"), VerticalAlignment = VerticalAlignment.Center });
        var b = new Button { Content = row, Style = (Style)FindResource("Ghost"), Padding = new Thickness(5, 0, 5, 0), Height = 26, Margin = new Thickness(2, 0, 0, 0), Focusable = false };
        b.ToolTip = $"{key}: put {name} on the ticked files (or the chosen one); again takes it off. {count:N0} here have it.";
        b.Click += (_, _) => click();
        return b;
    }

    // ---- the Tags pop-out ----

    private Popup? _tagsPop;
    private void OnTagsButton(object s, RoutedEventArgs e) => OpenTags();

    private void OpenTags()
    {
        if (_scope.Length == 0) return;
        var stack = new StackPanel();
        _tagsPop = Ui.Pop(TagsBtn, new ScrollViewer { Content = stack, MaxHeight = Math.Max(300, ActualHeight - 160), VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, 470, PlacementMode.Bottom);
        BuildTagsPanel(stack);
        _tagsPop.Closed += (_, _) => { _capture = null; View.Focus(); };
        _tagsPop.IsOpen = true;
    }

    private TagRec? _capture;       // a tag waiting for its new key

    private void BuildTagsPanel(StackPanel stack)
    {
        stack.Children.Clear();
        string where = _scope == Db.AllScope ? "All" : Path.GetFileName(_scope.TrimEnd('\\')) is { Length: > 0 } n ? n : _scope;
        stack.Children.Add(Ui.Title($"Tags for {where}"));
        stack.Children.Add(Ui.Note(_scope == Db.AllScope
            ? "These tags belong to All and stay with a file wherever it moves. Press a tag's key to put it on the ticked files (or the chosen one); press it again to take it off."
            : "These tags belong to this folder only. Press a tag's key to put it on the ticked files (or the chosen one); press it again to take it off. A file moved to another folder loses them."));

        // built in
        stack.Children.Add(Ui.Head("Built in, in every folder: one per file"));
        for (int lv = 0; lv < 3; lv++)
        {
            int l = lv;
            var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
            var sw = Ui.Swatch(Looks.Hex(MediaGrid.LevelColours[lv]), h => { _settings.LevelColours[l] = h; _settings.Save(); ApplyLevelColours(); }, "Change the pill's colour");
            sw.Margin = new Thickness(0, 0, 8, 0);
            row.Children.Add(sw);
            var cap = Ui.Keycap(MediaGrid.LevelNames[lv][0].ToString(), MediaGrid.LevelColours[lv]); cap.Margin = new Thickness(0, 0, 8, 0);
            row.Children.Add(cap);
            row.Children.Add(Ui.Text(MediaGrid.LevelNames[lv]));
            stack.Children.Add(row);
        }

        // this folder's own
        stack.Children.Add(Ui.Head(_tags.Count == 0 ? "No tags of its own yet" : "Its own tags"));
        foreach (var t in _tags.ToList()) stack.Children.Add(TagRow(t, stack));

        // add one
        stack.Children.Add(Ui.Head("Add a tag"));
        var addRow = new DockPanel();
        var nameBox = new TextBox { ToolTip = "The tag's name" };
        var keyBox = new TextBox { Width = 44, MaxLength = 1, ToolTip = "Its key: a letter or number Kestrel doesn't use", FontFamily = Ui.Mono, HorizontalContentAlignment = HorizontalAlignment.Center, CharacterCasing = CharacterCasing.Upper };
        string colour = NextColour();
        var sw2 = Ui.Swatch(colour, h => colour = h);
        sw2.Margin = new Thickness(6, 0, 0, 0);
        var add = Ui.Btn("Add", () => { }, "Primary"); add.Margin = new Thickness(6, 0, 0, 0);
        var err = new TextBlock { Foreground = (Brush)FindResource("Danger"), FontSize = Ui.Caption, TextWrapping = TextWrapping.Wrap };
        void DoAdd()
        {
            string name = nameBox.Text.Trim(), key = keyBox.Text.Trim().ToUpperInvariant();
            string? problem = TagProblem(name, key, null);
            if (problem is not null) { err.Text = problem; return; }
            var t = _db.AddTag(_scope, name, key, colour);
            _tags.Add(t);
            AppLog.Info($"Added the tag {name} ({key}) to {where}.");
            AfterTagsChanged(); BuildTagsPanel(stack);
        }
        add.Click += (_, _) => DoAdd();
        nameBox.KeyDown += (_, e) => { if (e.Key == Key.Enter) { DoAdd(); e.Handled = true; } };
        keyBox.KeyDown += (_, e) => { if (e.Key == Key.Enter) { DoAdd(); e.Handled = true; } };
        DockPanel.SetDock(add, Dock.Right); addRow.Children.Add(add);
        DockPanel.SetDock(sw2, Dock.Right); addRow.Children.Add(sw2);
        keyBox.Margin = new Thickness(6, 0, 0, 0);
        DockPanel.SetDock(keyBox, Dock.Right); addRow.Children.Add(keyBox);
        addRow.Children.Add(nameBox);
        stack.Children.Add(addRow);
        stack.Children.Add(err);
        stack.Children.Add(Ui.Note("Taken keys: " + string.Join(" ", ReservedKeys) + " G N V, and this folder's own."));

        // presets
        var presets = _db.Presets();
        stack.Children.Add(Ui.Head(presets.Count == 0 ? "Presets: none yet (☆ on a tag saves it as one)" : "Add from presets"));
        var wrap = new WrapPanel();
        foreach (var p in presets)
        {
            var preset = p;
            bool here = _tags.Any(t => string.Equals(t.Name, p.Name, StringComparison.OrdinalIgnoreCase));
            string? problem = here ? "This folder already has it." : TagProblem(p.Name, p.Key, null);
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(Ui.Keycap(p.Key, Looks.ToColor(p.Colour)));
            row.Children.Add(new TextBlock { Text = p.Name, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            var b = new Button { Content = row, Margin = new Thickness(0, 0, 6, 6), IsEnabled = problem is null, ToolTip = problem ?? $"Add {p.Name} to this folder" };
            ToolTipService.SetShowOnDisabled(b, true);
            b.Click += (_, _) =>
            {
                var t = _db.AddTag(_scope, preset.Name, preset.Key, preset.Colour);
                _tags.Add(t);
                AfterTagsChanged(); BuildTagsPanel(stack);
            };
            wrap.Children.Add(b);
        }
        stack.Children.Add(wrap);
        if (presets.Count > 0)
        {
            var all = Ui.Btn("Add every preset that fits", () =>
            {
                int n = 0;
                foreach (var p in _db.Presets())
                    if (!_tags.Any(t => string.Equals(t.Name, p.Name, StringComparison.OrdinalIgnoreCase)) && TagProblem(p.Name, p.Key, null) is null) { _tags.Add(_db.AddTag(_scope, p.Name, p.Key, p.Colour)); n++; }
                AfterTagsChanged(); BuildTagsPanel(stack);
                Toast(n == 0 ? "Every preset is here already, or its key is taken." : $"Added {n} presets.");
            }, null, "Adds each preset whose name and key aren't used here yet");
            all.HorizontalAlignment = HorizontalAlignment.Left;
            stack.Children.Add(all);
        }
        stack.Children.Add(Ui.Note("Presets can be renamed and deleted in Settings → Tag presets."));
    }

    private FrameworkElement TagRow(TagRec t, StackPanel stack)
    {
        int count = _tagsOn.Values.Count(l => l.Contains(t.Id));
        var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
        var sw = Ui.Swatch(t.Colour, h => { t.Colour = h; _db.UpdateTag(t); AfterTagsChanged(); });
        sw.Margin = new Thickness(0, 0, 8, 0);
        row.Children.Add(sw);
        var keyBtn = new Button { Content = t.Key, FontFamily = Ui.Mono, Width = 34, Padding = new Thickness(0), ToolTip = "Change the key: click, then press the new one", Margin = new Thickness(0, 0, 8, 0) };
        keyBtn.Click += (_, _) =>
        {
            _capture = t; keyBtn.Content = "…";
            keyBtn.Focus();
        };
        keyBtn.PreviewKeyDown += (_, e) =>
        {
            if (_capture != t) return;
            e.Handled = true;
            if (e.Key == Key.Escape) { _capture = null; keyBtn.Content = t.Key; return; }
            string? k = KeyText(e.Key);
            if (k is null) return;
            string? problem = TagProblem(t.Name, k, t);
            if (problem is not null) { Toast(problem, true); return; }
            t.Key = k; _db.UpdateTag(t); _capture = null; keyBtn.Content = k;
            AfterTagsChanged();
        };
        row.Children.Add(keyBtn);
        var remove = Ui.IconBtn("", () =>
        {
            if (count > 0 && !Confirm($"Remove the tag {t.Name}?", $"It comes off the {count:N0} files that have it here. The files themselves stay.", "Remove tag")) return;
            _db.DeleteTag(t.Id); _tags.Remove(t);
            foreach (var l in _tagsOn.Values) l.Remove(t.Id);
            AppLog.Info($"Removed the tag {t.Name}.");
            AfterTagsChanged(); BuildTagsPanel(stack);
        }, "Remove this tag", "Danger");
        DockPanel.SetDock(remove, Dock.Right); row.Children.Add(remove);
        var star = Ui.IconBtn("", () =>
        {
            var presets = _db.Presets();
            var same = presets.FirstOrDefault(p => string.Equals(p.Name, t.Name, StringComparison.OrdinalIgnoreCase));
            if (same is not null) { same.Key = t.Key; same.Colour = t.Colour; _db.UpdatePreset(same); Toast($"Updated the preset {t.Name}."); }
            else { _db.AddPreset(t.Name, t.Key, t.Colour); Toast($"Saved {t.Name} as a preset."); }
            BuildTagsPanel(stack);
        }, "Save as a preset, to add to other folders");
        DockPanel.SetDock(star, Dock.Right); row.Children.Add(star);
        var cnt = Ui.Text($"{count:N0}", "Faint"); cnt.Margin = new Thickness(8, 0, 6, 0); cnt.ToolTip = "Files here with this tag";
        DockPanel.SetDock(cnt, Dock.Right); row.Children.Add(cnt);
        var name = new TextBox { Text = t.Name, ToolTip = "Rename: type and press Enter" };
        void Rename()
        {
            string n = name.Text.Trim();
            if (n == t.Name) return;
            if (n.Length == 0 || _tags.Any(o => o != t && string.Equals(o.Name, n, StringComparison.OrdinalIgnoreCase))) { name.Text = t.Name; Toast("Each tag here needs its own name.", true); return; }
            t.Name = n; _db.UpdateTag(t); AfterTagsChanged();
        }
        name.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Rename(); e.Handled = true; } };
        name.LostFocus += (_, _) => Rename();
        row.Children.Add(name);
        return row;
    }

    /// <summary>Why a tag can't have this name or key here, or null when it can.</summary>
    private string? TagProblem(string name, string key, TagRec? self) => TagProblemIn(_tags, name, key, self);

    /// <summary>Why a tag can't have this name or key among <paramref name="tags"/>, or null when it can.</summary>
    internal static string? TagProblemIn(List<TagRec> tags, string name, string key, TagRec? self)
    {
        if (name.Length == 0) return "Give the tag a name.";
        if (key.Length != 1 || !char.IsLetterOrDigit(key[0]) || key[0] > 'z') return "Give it a key: one letter or number.";
        key = key.ToUpperInvariant();
        if (KeyTaken(key)) return $"{key} is one of Kestrel's own keys. Taken: {string.Join(" ", ReservedKeys)} G N V.";
        if (tags.FirstOrDefault(t => t.Id != self?.Id && string.Equals(t.Key, key, StringComparison.OrdinalIgnoreCase)) is { } other) return $"{key} is already the key of {other.Name} here.";
        if (tags.Any(t => t.Id != self?.Id && string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase))) return $"There's already a tag called {name} here.";
        return null;
    }

    private string NextColour()
    {
        foreach (var c in Looks.Category) if (!_tags.Any(t => string.Equals(t.Colour, c, StringComparison.OrdinalIgnoreCase))) return c;
        return Looks.Category[_tags.Count % Looks.Category.Length];
    }

    private void AfterTagsChanged()
    {
        Bump();
        TagsBtnText.Text = _tags.Count > 0 ? $"Tags ({_tags.Count})" : "Tags";
        View.InvalidateVisual();
        UpdateTagKeys();
        ViewerChanged();
        BuildKeys();
    }

    private void ApplyLevelColours()
    {
        MediaGrid.LevelColours = _settings.LevelColours.Select(h => Looks.IsColour(h) ? Looks.ToColor(h) : Colors.Gray).ToArray();
        View.InvalidateVisual();
        UpdateTagKeys();
        ViewerChanged();
    }
}
