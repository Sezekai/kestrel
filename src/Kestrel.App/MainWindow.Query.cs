using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Kestrel.Core;
using Kestrel.Data;

namespace Kestrel.App;

/// <summary>
/// Sorting and filtering. Each place has its own, kept for the session; the first time a place opens (and every time Kestrel
/// opens) it starts from the defaults in Settings. Filters combine with each other and with the sort; each shows as a chip with
/// its own ×, and Clear sort / Clear filters put everything back to the default.
/// </summary>
public partial class MainWindow
{
    private readonly Dictionary<Place, ViewQuery> _queries = new();
    private bool _searchSync;

    private ViewQuery Query
    {
        get
        {
            if (!_queries.TryGetValue(_place, out var q))
                _queries[_place] = q = (_place.Section == "All" ? _settings.DefaultAll : _settings.DefaultFolders).Copy();
            return q;
        }
    }

    private ViewQuery DefaultFor(Place p) => p.Section == "All" ? _settings.DefaultAll : _settings.DefaultFolders;

    /// <summary>The place's files, filtered and sorted.</summary>
    private List<FileRec> QueryFiles() => Query.Apply(PlaceFiles(), TagsOf);

    private void ApplyQuery()
    {
        ShowPlace(_place, true);
    }

    /// <summary>The summary line: the sort button, reverse, the filter count and a chip for each filter.</summary>
    private void UpdateQueryBar()
    {
        var q = Query;
        SortText.Text = ViewQuery.Sorts.FirstOrDefault(s => s.key == q.Sort).label ?? q.Sort;
        ReverseBtn.IsChecked = q.Reverse;
        ReverseBtn.ToolTip = q.Reverse ? "Reversed: click for the usual order" : "Reverse the order";
        if (!_searchSync && SearchBox.Text != q.Text) { _searchSync = true; SearchBox.Text = q.Text; _searchSync = false; }
        SearchHint.Visibility = SearchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        var chips = q.Chips(TagName);
        FiltersText.Text = chips.Count == 0 ? "Filters" : $"Filters ({chips.Count})";
        Chips.Children.Clear();
        foreach (var c in chips.Where(c => !c.Label.StartsWith("Name has")))
        {
            var chip = c;
            Chips.Children.Add(Ui.Chip(c.Label, () => { chip.Clear(Query); ApplyQuery(); }));
        }
        if (!q.SortIsDefault)
            Chips.Children.Add(Ui.Btn("Clear sort", () => { Query.ClearSort(); ApplyQuery(); }, "Ghost", "Back to sorting by name, A to Z"));
        if (chips.Count > 0)
            Chips.Children.Add(Ui.Btn("Clear filters", () => { Query.ClearFilters(); ApplyQuery(); }, "Ghost", "Show every file again"));
    }

    private string TagName(long id) => _tags.FirstOrDefault(t => t.Id == id)?.Name ?? "(removed tag)";

    private void OnSearchChanged(object s, TextChangedEventArgs e)
    {
        SearchHint.Visibility = SearchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (_searchSync || _db is null) return;
        Query.Text = SearchBox.Text;
        _searchSync = true;
        ApplyQuery();
        _searchSync = false;
    }

    private void OnReverse(object s, RoutedEventArgs e) { Query.Reverse = ReverseBtn.IsChecked == true; ApplyQuery(); }

    /// <summary>R: a new random order (switching to Random if it wasn't).</summary>
    private void Reshuffle()
    {
        var q = Query;
        if (q.Sort != "Random") q.Sort = "Random";
        q.Seed = Environment.TickCount;
        ApplyQuery();
        Toast("Shuffled.");
    }

    // ---- the Sort pop-out ----

    private void OnSortButton(object s, RoutedEventArgs e)
    {
        var stack = new StackPanel();
        Popup? pop = null;
        stack.Children.Add(Ui.Title("Sort"));
        foreach (var (key, label) in ViewQuery.Sorts)
        {
            if (key == "Folder" && _place.Section != "All") continue;
            var rb = new RadioButton { Content = label, IsChecked = Query.Sort == key, Foreground = Ui.R("Text"), Margin = new Thickness(0, 3, 0, 3), GroupName = "sort" };
            string k = key;
            rb.Checked += (_, _) => { Query.Sort = k; if (k == "Random") Query.Seed = Environment.TickCount; ApplyQuery(); };
            stack.Children.Add(rb);
        }
        stack.Children.Add(Ui.Check("Reversed", Query.Reverse, v => { Query.Reverse = v; ApplyQuery(); }, "Largest, newest or Z first"));
        stack.Children.Add(Ui.Note("Unknown values (no date taken, a size not read yet) always go last."));
        var row = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        row.Children.Add(Ui.Btn("Clear sort", () => { Query.ClearSort(); ApplyQuery(); if (pop is not null) pop.IsOpen = false; }, null, "Name, A to Z"));
        var def = Ui.Btn(_place.Section == "All" ? "Make default for All" : "Make default for folders", () =>
        {
            var d = DefaultFor(_place);
            d.Sort = Query.Sort; d.Reverse = Query.Reverse;
            _settings.Save();
            Toast($"Places in {(_place.Section == "All" ? "All" : "Folders")} now start sorted by {SortText.Text}{(Query.Reverse ? ", reversed" : "")}.");
        }, null, "Every place you open for the first time (and every place when Kestrel opens) starts sorted like this");
        def.Margin = new Thickness(8, 0, 0, 0);
        row.Children.Add(def);
        stack.Children.Add(row);
        pop = Ui.Pop(SortBtn, stack, 260);
        pop.Closed += (_, _) => View.Focus();
        pop.IsOpen = true;
    }

    // ---- the Filters pop-out ----

    private Popup? _filterPop;

    private void OnFiltersButton(object s, RoutedEventArgs e) => OpenFilters();

    private void OpenFilters()
    {
        var stack = new StackPanel();
        _filterPop = Ui.Pop(FiltersBtn, new ScrollViewer { Content = stack, MaxHeight = Math.Max(320, ActualHeight - 150), VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, 560);
        BuildFilters(stack);
        _filterPop.Closed += (_, _) => View.Focus();
        _filterPop.IsOpen = true;
    }

    private void BuildFilters(StackPanel stack)
    {
        stack.Children.Clear();
        var q = Query;
        void Changed() { ApplyQuery(); }
        var head = new DockPanel();
        var clear = Ui.Btn("Clear filters", () => { Query.ClearFilters(); ApplyQuery(); BuildFilters(stack); }, "Ghost");
        DockPanel.SetDock(clear, Dock.Right); head.Children.Add(clear);
        head.Children.Add(Ui.Title("Filters"));
        stack.Children.Add(head);
        stack.Children.Add(Ui.Note("Everything here combines: a file shows when it matches all of them. Folders are never hidden."));

        // type
        stack.Children.Add(Ui.Head("Type"));
        var types = new WrapPanel();
        foreach (var (k, label) in new[] { (MediaKind.Image, "Images"), (MediaKind.Gif, "GIFs"), (MediaKind.Video, "Videos") })
        {
            var kind = k;
            types.Children.Add(Ui.Check(label, q.Kinds?.Contains(k) == true, on => { Toggle(q.Kinds ??= new(), kind, on); if (q.Kinds.Count == 0) q.Kinds = null; Changed(); }));
        }
        stack.Children.Add(types);

        // level
        stack.Children.Add(Ui.Head("General / NSFW / Very"));
        var levels = new WrapPanel();
        foreach (int lv in new[] { 0, 1, 2, -1 })
        {
            int l = lv;
            levels.Children.Add(Ui.Check(ViewQuery.LevelName(lv), q.Levels?.Contains(lv) == true, on => { Toggle(q.Levels ??= new(), l, on); if (q.Levels.Count == 0) q.Levels = null; Changed(); }));
        }
        stack.Children.Add(levels);

        // tags
        stack.Children.Add(Ui.Head(_place.Section == "All" ? "All's tags" : "This folder's tags"));
        if (_tags.Count == 0) stack.Children.Add(Ui.Note("No tags here yet (Tags in the top bar adds them)."));
        foreach (var t in _tags)
        {
            var tag = t;
            var row = new DockPanel { Margin = new Thickness(0, 1, 0, 1) };
            var seg = new StackPanel { Orientation = Orientation.Horizontal };
            string state = q.TagsHave?.Contains(t.Id) == true ? "has" : q.TagsNot?.Contains(t.Id) == true ? "not" : "any";
            foreach (var (key, label) in new[] { ("any", "Either"), ("has", "Has it"), ("not", "Hasn't") })
            {
                var rb = new RadioButton { Content = label, Style = Ui.S("Seg"), IsChecked = state == key, GroupName = "tag" + t.Id };
                string k = key;
                rb.Checked += (_, _) =>
                {
                    q.TagsHave?.Remove(tag.Id); q.TagsNot?.Remove(tag.Id);
                    if (k == "has") (q.TagsHave ??= new()).Add(tag.Id);
                    if (k == "not") (q.TagsNot ??= new()).Add(tag.Id);
                    if (q.TagsHave is { Count: 0 }) q.TagsHave = null;
                    if (q.TagsNot is { Count: 0 }) q.TagsNot = null;
                    Changed();
                };
                seg.Children.Add(rb);
            }
            var track = new Border { Style = Ui.S("Track"), Child = seg };
            DockPanel.SetDock(track, Dock.Right); row.Children.Add(track);
            var label2 = new StackPanel { Orientation = Orientation.Horizontal };
            label2.Children.Add(Ui.Keycap(t.Key, Looks.ToColor(t.Colour)));
            label2.Children.Add(new TextBlock { Text = t.Name, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            row.Children.Add(label2);
            stack.Children.Add(row);
        }
        var tagOpts = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        if (_tags.Count > 1) tagOpts.Children.Add(Ui.Check("Must have all the \"Has it\" tags (not just one)", q.TagsAll, v => { q.TagsAll = v; Changed(); }));
        tagOpts.Children.Add(Ui.Check("Only files with no tags", q.Untagged, v => { q.Untagged = v; Changed(); }));
        stack.Children.Add(tagOpts);

        // format
        var formats = PlaceFiles().Select(f => f.Ext).Distinct().OrderBy(x => x).ToList();
        if (formats.Count > 1)
        {
            stack.Children.Add(Ui.Head("Format"));
            var fw = new WrapPanel();
            foreach (var fmt in formats)
            {
                string x = fmt;
                fw.Children.Add(Ui.Check(fmt.ToUpperInvariant(), q.Formats?.Contains(fmt) == true, on => { Toggle(q.Formats ??= new(), x, on); if (q.Formats.Count == 0) q.Formats = null; Changed(); }));
            }
            stack.Children.Add(fw);
        }

        // sizes
        stack.Children.Add(Ui.Head("Size"));
        stack.Children.Add(RangeRow("File size", "MB", q.MinMB, q.MaxMB, (a, b) => { q.MinMB = a; q.MaxMB = b; Changed(); }));
        stack.Children.Add(RangeRow("Width", "px", q.MinW, q.MaxW, (a, b) => { q.MinW = (int?)a; q.MaxW = (int?)b; Changed(); }));
        stack.Children.Add(RangeRow("Height", "px", q.MinH, q.MaxH, (a, b) => { q.MinH = (int?)a; q.MaxH = (int?)b; Changed(); }));
        stack.Children.Add(RangeRow("Resolution", "MP", q.MinMP, q.MaxMP, (a, b) => { q.MinMP = a; q.MaxMP = b; Changed(); }));
        stack.Children.Add(RangeRow("Video length", "s", q.MinLen, q.MaxLen, (a, b) => { q.MinLen = a; q.MaxLen = b; Changed(); }));

        stack.Children.Add(Ui.Head("Shape"));
        var shapes = new WrapPanel();
        foreach (var (k, tip) in new[] { ("Portrait", "Taller than wide"), ("Square", "About as wide as tall"), ("Landscape", "Wider than tall"), ("Wide", "More than twice as wide as tall") })
        {
            string x = k;
            shapes.Children.Add(Ui.Check(k, q.Shapes?.Contains(k) == true, on => { Toggle(q.Shapes ??= new(), x, on); if (q.Shapes.Count == 0) q.Shapes = null; Changed(); }, tip));
        }
        stack.Children.Add(shapes);

        // dates
        stack.Children.Add(Ui.Head("Date"));
        var which = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var f in new[] { "Modified", "Created", "Taken", "Added" })
        {
            string x = f;
            var rb = new RadioButton { Content = f, Style = Ui.S("Seg"), IsChecked = q.DateField == f, GroupName = "datefield" };
            rb.Checked += (_, _) => { q.DateField = x; if (q.WithinDays is > 0 || q.From is not null || q.To is not null) Changed(); };
            which.Children.Add(rb);
        }
        stack.Children.Add(new Border { Style = Ui.S("Track"), Child = which, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 6) });
        var spans = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (days, label) in new[] { (0, "Any time"), (1, "24 hours"), (7, "7 days"), (30, "30 days"), (365, "Year") })
        {
            int d = days;
            bool on = days == 0 ? (q.WithinDays is null or 0) && q.From is null && q.To is null : q.WithinDays == days;
            var rb = new RadioButton { Content = label, Style = Ui.S("Seg"), IsChecked = on, GroupName = "within" };
            rb.Checked += (_, _) => { q.WithinDays = d == 0 ? null : d; q.From = q.To = null; Changed(); BuildFilters(stack); };
            spans.Children.Add(rb);
        }
        stack.Children.Add(new Border { Style = Ui.S("Track"), Child = spans, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 6) });
        var range = new StackPanel { Orientation = Orientation.Horizontal };
        range.Children.Add(Ui.Text("Or from ", "Sec"));
        TextBox DateBox(DateTime? v, Action<DateTime?> set)
        {
            var b = new TextBox { Text = v?.ToString("yyyy-MM-dd") ?? "", Width = 110, Margin = new Thickness(4, 0, 8, 0), ToolTip = "A date like 2026-12-05 (empty: no limit)" };
            void Commit()
            {
                string t = b.Text.Trim();
                DateTime? d = t.Length == 0 ? null : DateTime.TryParse(t, System.Globalization.CultureInfo.CurrentCulture, System.Globalization.DateTimeStyles.None, out var x) ? x.Date : (DateTime?)null;
                if (t.Length > 0 && d is null) { b.BorderBrush = Ui.R("Danger"); return; }
                b.ClearValue(Control.BorderBrushProperty);
                set(d);
            }
            b.LostFocus += (_, _) => Commit();
            b.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Commit(); e.Handled = true; } };
            return b;
        }
        var from = DateBox(q.From, d => { if (d == q.From) return; q.From = d; if (q.From is not null || q.To is not null) q.WithinDays = null; Changed(); });
        var to = DateBox(q.To, d => { if (d == q.To) return; q.To = d; if (q.From is not null || q.To is not null) q.WithinDays = null; Changed(); });
        range.Children.Add(from); range.Children.Add(Ui.Text("to", "Sec")); range.Children.Add(to);
        stack.Children.Add(range);
        stack.Children.Add(Ui.Note("Taken is the date a camera wrote into a photo; files without one are left out when filtering by it."));

        // defaults
        var bottom = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        bottom.Children.Add(Ui.Btn(_place.Section == "All" ? "Make these the default for All" : "Make these the default for folders", () =>
        {
            var d = Query.AsDefault();
            var cur = DefaultFor(_place);
            d.Sort = cur.Sort; d.Reverse = cur.Reverse;
            if (_place.Section == "All") _settings.DefaultAll = d; else _settings.DefaultFolders = d;
            _settings.Save();
            Toast("Saved. Tag filters and name searches belong to one place, so they aren't part of a default.");
        }, null, "Every place you open for the first time (and every place when Kestrel opens) starts filtered like this"));
        stack.Children.Add(bottom);
    }

    private static void Toggle<T>(List<T> list, T value, bool on) { if (on) { if (!list.Contains(value)) list.Add(value); } else list.Remove(value); }

    private FrameworkElement RangeRow(string label, string unit, double? min, double? max, Action<double?, double?> set)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 2) };
        row.Children.Add(new TextBlock { Text = label, Width = 100, VerticalAlignment = VerticalAlignment.Center });
        var lo = new TextBox { Width = 80, Text = min?.ToString("0.##") ?? "", ToolTip = "At least (empty: no limit)" };
        var hi = new TextBox { Width = 80, Text = max?.ToString("0.##") ?? "", ToolTip = "At most (empty: no limit)" };
        void Commit()
        {
            double? a = double.TryParse(lo.Text.Trim(), out var x) && x >= 0 ? x : null;
            double? b = double.TryParse(hi.Text.Trim(), out var y) && y >= 0 ? y : null;
            if (a == min && b == max) return;
            min = a; max = b;
            set(a, b);
        }
        foreach (var box in new[] { lo, hi })
        {
            box.LostFocus += (_, _) => Commit();
            box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Commit(); e.Handled = true; } };
        }
        row.Children.Add(lo);
        row.Children.Add(Ui.Text("  to  ", "Sec"));
        row.Children.Add(hi);
        row.Children.Add(Ui.Text("  " + unit, "Faint"));
        return row;
    }
}
