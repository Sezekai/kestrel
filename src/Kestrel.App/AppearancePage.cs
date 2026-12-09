using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Kestrel.Data;

namespace Kestrel.App;

/// <summary>
/// Look (DESIGN.md, "Appearance"): saved themes on the left; on the right a preview, then the background, accent, font, shape,
/// spacing, buttons, outline and highlight. Everything applies as it changes and is kept in appearance.json; themes export to
/// the suite's *.theme.json files.
/// </summary>
public partial class MainWindow
{
    private Looks.Store _looks = Looks.Load();
    private StackPanel? _lookRight, _lookLeft;

    private void OnLookButton(object s, RoutedEventArgs e) => OpenLook();

    private void OpenLook()
    {
        if (ViewerOpen) CloseViewer();
        var grid = new Grid { Margin = new Thickness(12) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(280) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        _lookLeft = new StackPanel();
        var leftCard = new Border { Background = Ui.R("Panel"), BorderBrush = Ui.R("Line"), BorderThickness = new Thickness(1), CornerRadius = (CornerRadius)FindResource("Rp"), Padding = new Thickness(12), Margin = new Thickness(0, 0, 10, 0), Child = new ScrollViewer { Content = _lookLeft, VerticalScrollBarVisibility = ScrollBarVisibility.Auto } };
        grid.Children.Add(leftCard);
        _lookRight = new StackPanel { Margin = new Thickness(0, 0, 8, 0) };
        var right = new ScrollViewer { Content = _lookRight, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Grid.SetColumn(right, 1);
        grid.Children.Add(right);
        SettingsHost.Child = grid;
        SettingsHost.Visibility = Visibility.Visible;
        ScreenText.Text = "Look";
        BuildLookLeft();
        BuildLookRight();
    }

    private Theme Cur => _looks.Current;

    /// <summary>Uses the look as changed, saves it, and (when asked) redraws the screen's controls.</summary>
    private void LookChanged(bool rebuild = false)
    {
        Looks.Apply(Cur);
        Looks.Save(_looks);
        View.InvalidateVisual();
        UpdateTagKeys();
        if (rebuild) { BuildLookLeft(); BuildLookRight(); }
        else BuildLookLeft();
    }

    // ---- themes (left) ----

    private void BuildLookLeft()
    {
        if (_lookLeft is null) return;
        var p = _lookLeft; p.Children.Clear();
        p.Children.Add(Ui.Title("Themes"));
        p.Children.Add(Ui.Note(Looks.Describe(Cur)));
        p.Children.Add(ThemeCard(new Theme(), "Default", builtIn: true));
        foreach (var t in _looks.Saved.ToList()) p.Children.Add(ThemeCard(t, t.Name, builtIn: false));
        var row = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        void B(string label, Action a, string tip) { var b = Ui.Btn(label, a, null, tip); b.Margin = new Thickness(0, 0, 6, 6); row.Children.Add(b); }
        B("Save as theme…", () =>
        {
            string? name = Ui.Ask(this, "Save as theme", "A name for this look.", "My theme", "Save", n => n.Length == 0 ? "Give it a name." : _looks.Saved.Any(x => string.Equals(x.Name, n, StringComparison.OrdinalIgnoreCase)) ? "There's already a theme with that name." : null);
            if (name is null) return;
            var t = Cur.Copy(); t.Name = name;
            _looks.Saved.Add(t); _looks.Active = name; Cur.Name = name;
            Looks.Save(_looks); BuildLookLeft();
        }, "Keep this look as a theme");
        B("Import…", ImportTheme, "Use a .theme.json file from any of the apps");
        B("Export…", () => ExportTheme(Cur), "Save this look as a .theme.json file for the other apps");
        p.Children.Add(row);
    }

    private FrameworkElement ThemeCard(Theme t, string name, bool builtIn)
    {
        bool active = string.Equals(_looks.Active, name, StringComparison.OrdinalIgnoreCase);
        bool edited = active && JsonSerializer.Serialize(Strip(t)) != JsonSerializer.Serialize(Strip(Cur));
        var stack = new StackPanel();
        var strip = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
        foreach (var k in new[] { "ground", "panel", "raised" })
            strip.Children.Add(new Border { Width = 34, Height = 16, Background = Ui.Brush(t.Background[k]), BorderBrush = Ui.R("Line2"), BorderThickness = new Thickness(1, 1, 0, 1) });
        strip.Children.Add(new Border { Width = 70, Height = 16, Background = Looks.Gradient(t.Accent.Stops, t.Accent.Angle), BorderBrush = Ui.R("Line2"), BorderThickness = new Thickness(1) });
        stack.Children.Add(strip);
        stack.Children.Add(new TextBlock { Text = name + (edited ? " (edited)" : ""), FontWeight = FontWeights.SemiBold });
        stack.Children.Add(new TextBlock { Text = t.Font.Family, Foreground = Ui.R("Faint"), FontSize = Ui.Caption, FontFamily = Looks.FontFor(t.Font.Family) });
        var card = new Border
        {
            Child = stack, Background = Ui.R("Raised"), BorderBrush = active ? Ui.R("Accent") : Ui.R("Line"), BorderThickness = new Thickness(1),
            CornerRadius = (CornerRadius)FindResource("Rc"), Padding = new Thickness(10, 8, 10, 8), Margin = new Thickness(0, 0, 0, 8), Cursor = System.Windows.Input.Cursors.Hand,
            ToolTip = "Use this theme",
        };
        card.MouseLeftButtonUp += (_, _) =>
        {
            _looks.Current = t.Copy(); _looks.Current.Name = name; _looks.Active = name;
            LookChanged(rebuild: true);
        };
        if (!builtIn)
        {
            var acts = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            void A(string label, Action a, string tip) { var b = new Button { Content = label, Style = Ui.S("Ghost"), Height = 22, Padding = new Thickness(6, 0, 6, 0), ToolTip = tip }; b.Click += (_, _) => a(); acts.Children.Add(b); }
            if (edited && !builtIn) A("Update", () => { var c = Cur.Copy(); c.Name = name; _looks.Saved[_looks.Saved.IndexOf(t)] = c; Looks.Save(_looks); BuildLookLeft(); }, "Save the changes into this theme");
            A("Rename", () =>
            {
                string? n = Ui.Ask(this, "Rename theme", "A new name.", name, "Rename", x => x.Length == 0 ? "Give it a name." : _looks.Saved.Any(o => o != t && string.Equals(o.Name, x, StringComparison.OrdinalIgnoreCase)) ? "That name is taken." : null);
                if (n is null) return;
                if (active) { _looks.Active = n; Cur.Name = n; }
                t.Name = n; Looks.Save(_looks); BuildLookLeft();
            }, "Rename");
            A("Duplicate", () => { var c = t.Copy(); c.Name = FreeThemeName(t.Name + " copy"); _looks.Saved.Add(c); Looks.Save(_looks); BuildLookLeft(); }, "A copy to change");
            A("Export", () => ExportTheme(t), "Save as a .theme.json file");
            A("Delete", () =>
            {
                if (!Confirm($"Delete the theme {name}?", "Only the saved theme goes; the look you're using stays as it is.", "Delete theme")) return;
                _looks.Saved.Remove(t); if (active) _looks.Active = ""; Looks.Save(_looks); BuildLookLeft();
            }, "Delete this saved theme");
            stack.Children.Add(acts);
        }
        return card;
    }

    private static Theme Strip(Theme t) { var c = t.Copy(); c.Name = ""; return c; }
    private string FreeThemeName(string n) { string x = n; int i = 2; while (_looks.Saved.Any(t => string.Equals(t.Name, x, StringComparison.OrdinalIgnoreCase))) x = $"{n} {i++}"; return x; }

    private void ImportTheme()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Themes (*.theme.json;*.json)|*.theme.json;*.json", Title = "Import a theme" };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            var t = Looks.FromFile(File.ReadAllText(dlg.FileName));
            t.Name = FreeThemeName(t.Name);
            _looks.Saved.Add(t);
            _looks.Current = t.Copy(); _looks.Active = t.Name;
            LookChanged(rebuild: true);
            Toast($"Imported {t.Name}.");
        }
        catch (Exception e) { Toast("That file isn't a theme Kestrel can read: " + e.Message, true); }
    }

    private void ExportTheme(Theme t)
    {
        var dlg = new Microsoft.Win32.SaveFileDialog { Filter = "Theme (*.theme.json)|*.theme.json", FileName = (t.Name.Length > 0 ? t.Name : "Kestrel") + ".theme.json", Title = "Export the theme" };
        if (dlg.ShowDialog(this) != true) return;
        try { File.WriteAllText(dlg.FileName, Looks.ToFile(t)); Toast("Exported. Import it in any of your apps."); }
        catch (Exception e) { Toast("Couldn't save it: " + e.Message, true); }
    }

    // ---- the look (right) ----

    private StackPanel Card(StackPanel parent, string title, string note)
    {
        var card = new Border { Background = Ui.R("Panel"), BorderBrush = Ui.R("Line"), BorderThickness = new Thickness(1), CornerRadius = (CornerRadius)FindResource("Rp"), Padding = new Thickness(14, 12, 14, 14), Margin = new Thickness(0, 0, 0, 10) };
        var s = new StackPanel();
        var head = new DockPanel();
        s.Children.Add(head);
        head.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold });
        if (note.Length > 0) s.Children.Add(new TextBlock { Text = note, Foreground = Ui.R("Sec"), FontSize = Ui.Caption, Margin = new Thickness(0, 2, 0, 10), TextWrapping = TextWrapping.Wrap });
        card.Child = s; parent.Children.Add(card);
        return s;
    }

    private void BuildLookRight()
    {
        if (_lookRight is null) return;
        var p = _lookRight; p.Children.Clear();
        var top = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        var close = Ui.Btn("Close", CloseSettings, "Ghost");
        DockPanel.SetDock(close, Dock.Right); top.Children.Add(close);
        var reset = Ui.Btn("Reset to default", () => { _looks.Current = new Theme(); _looks.Active = "Default"; LookChanged(rebuild: true); }, null, "Obsidian, Amber → Vermilion, Inter, Standard, Compact, Flat; saved themes stay");
        DockPanel.SetDock(reset, Dock.Right); reset.Margin = new Thickness(0, 0, 8, 0); top.Children.Add(reset);
        top.Children.Add(new TextBlock { Text = "Look", FontSize = (double)FindResource("TitleSize"), FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center });
        p.Children.Add(top);

        // preview
        var prev = Card(p, "Preview", "");
        var pw = new WrapPanel();
        pw.Children.Add(new Button { Content = "Main action", Style = Ui.S("Primary"), Margin = new Thickness(0, 0, 8, 8) });
        pw.Children.Add(new Button { Content = "Button", Margin = new Thickness(0, 0, 8, 8) });
        pw.Children.Add(new Button { Content = "Quiet", Style = Ui.S("Ghost"), Margin = new Thickness(0, 0, 8, 8) });
        pw.Children.Add(new Button { Content = "Delete", Style = Ui.S("DangerGhost"), Margin = new Thickness(0, 0, 8, 8) });
        var segs = new StackPanel { Orientation = Orientation.Horizontal };
        segs.Children.Add(new RadioButton { Content = "Masonry", Style = Ui.S("Seg"), IsChecked = true, GroupName = "pv" });
        segs.Children.Add(new RadioButton { Content = "Rows", Style = Ui.S("Seg"), GroupName = "pv" });
        pw.Children.Add(new Border { Style = Ui.S("Track"), Child = segs, Margin = new Thickness(0, 0, 8, 8) });
        pw.Children.Add(new CheckBox { Content = "A checkbox", IsChecked = true, Foreground = Ui.R("Text"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 8) });
        pw.Children.Add(new TextBox { Text = "A text box", Width = 140, Margin = new Thickness(0, 0, 8, 8) });
        prev.Children.Add(pw);
        var pr = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
        pr.Children.Add(new ProgressBar { Width = 180, Value = 0.62, Maximum = 1, VerticalAlignment = VerticalAlignment.Center });
        pr.Children.Add(Ui.Text("  62%  ·  0:41 elapsed · about 25 s left", "Sec"));
        prev.Children.Add(pr);
        var st = new WrapPanel();
        foreach (var (k, label) in new[] { ("Ok", "Done"), ("Warn", "Needs attention"), ("Danger", "Failed") })
            st.Children.Add(new TextBlock { Text = "● " + label, Foreground = Ui.R(k), Margin = new Thickness(0, 0, 14, 4) });
        for (int i = 0; i < 3; i++) st.Children.Add(Ui.Chip(Looks.Category[i] == "#9b86ff" ? "Tag" : "Another tag", null, null, Looks.ToColor(Looks.Category[i])));
        prev.Children.Add(st);
        prev.Children.Add(new TextBlock { Text = "Faint text for hints and details", Foreground = Ui.R("Faint"), FontSize = Ui.Caption });

        // background
        var bg = Card(p, "Background", "A preset, then any colour can be changed.");
        var bgw = new WrapPanel();
        foreach (var (key, b) in Looks.Backgrounds)
        {
            var sw = new StackPanel { Orientation = Orientation.Horizontal };
            sw.Children.Add(new Border { Width = 14, Height = 14, Background = Ui.Brush(b.Colours["ground"]), BorderBrush = Ui.R("Line2"), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 2, 0) });
            sw.Children.Add(new Border { Width = 14, Height = 14, Background = Ui.Brush(b.Colours["raised"]), BorderBrush = Ui.R("Line2"), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 6, 0) });
            sw.Children.Add(new TextBlock { Text = b.Name, VerticalAlignment = VerticalAlignment.Center });
            var btn = new Button { Content = sw, Margin = new Thickness(0, 0, 6, 6) };
            bool on = b.Colours.All(kv => string.Equals(Cur.Background.GetValueOrDefault(kv.Key), kv.Value, StringComparison.OrdinalIgnoreCase));
            if (on) btn.BorderBrush = Ui.R("Accent");
            string k = key;
            btn.Click += (_, _) =>
            {
                Cur.Background = new(Looks.Backgrounds[k].Colours);
                Cur.States = new(Looks.BackgroundStates.TryGetValue(k, out var stt) ? stt : Looks.DefaultStates);
                if (k == "indigo") Cur.Accent.Stops = new() { "#2fe0c0", "#9b86ff" };
                LookChanged(rebuild: true);
            };
            bgw.Children.Add(btn);
        }
        bg.Children.Add(bgw);
        var tokens = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        foreach (var (key, label) in Looks.BackgroundLabels) tokens.Children.Add(ColourField(label, Cur.Background[key], h => { Cur.Background[key] = h; LookChanged(); }));
        foreach (var (key, label) in Looks.StateLabels) tokens.Children.Add(ColourField(label, Cur.States[key], h => { Cur.States[key] = h; LookChanged(); }));
        bg.Children.Add(tokens);
        var panelC = Looks.ToColor(Cur.Background["panel"]);
        double worst = new[] { "text", "sec", "faint" }.Min(k => Looks.Contrast(Looks.ToColor(Cur.Background[k]), panelC));
        bg.Children.Add(new TextBlock { Text = worst >= 4.5 ? $"Text contrast on panels: {worst:0.0}:1 (all at 4.5:1 or more)." : $"Some text is hard to read on panels: {worst:0.0}:1 (aim for 4.5:1 or more).", Foreground = Ui.R(worst >= 4.5 ? "Faint" : "Warn"), FontSize = Ui.Caption, Margin = new Thickness(0, 6, 0, 0) });

        // accent
        var ac = Card(p, "Accent", "Used for the main button, progress, ticks, focus and the chosen item only.");
        var aw = new WrapPanel();
        foreach (var (name, stops) in Looks.Accents)
        {
            var sw = new StackPanel { Orientation = Orientation.Horizontal };
            sw.Children.Add(new Border { Width = 34, Height = 14, Background = Looks.Gradient(stops, 90), CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 0, 6, 0) });
            sw.Children.Add(new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center });
            var btn = new Button { Content = sw, Margin = new Thickness(0, 0, 6, 6) };
            if (stops.SequenceEqual(Cur.Accent.Stops, StringComparer.OrdinalIgnoreCase)) btn.BorderBrush = Ui.R("Accent");
            var st2 = stops;
            btn.Click += (_, _) => { Cur.Accent.Stops = st2.ToList(); LookChanged(rebuild: true); };
            aw.Children.Add(btn);
        }
        ac.Children.Add(aw);
        ac.Children.Add(Ui.Head("Colours of the gradient (1 to 4)"));
        var stopsRow = new WrapPanel();
        for (int i = 0; i < Cur.Accent.Stops.Count; i++)
        {
            int k = i;
            stopsRow.Children.Add(ColourField($"Stop {i + 1}", Cur.Accent.Stops[i], h => { Cur.Accent.Stops[k] = h; LookChanged(); }));
        }
        if (Cur.Accent.Stops.Count < 4) stopsRow.Children.Add(Ui.Btn("Add a colour", () => { Cur.Accent.Stops.Add(Cur.Accent.Stops[^1]); LookChanged(rebuild: true); }));
        if (Cur.Accent.Stops.Count > 1) { var rm = Ui.Btn("Remove the last", () => { Cur.Accent.Stops.RemoveAt(Cur.Accent.Stops.Count - 1); LookChanged(rebuild: true); }, "Ghost"); rm.Margin = new Thickness(6, 0, 0, 0); stopsRow.Children.Add(rm); }
        ac.Children.Add(stopsRow);
        ac.Children.Add(SliderRow("Direction", 0, 360, Cur.Accent.Angle, v => $"{v:0}°", v => { Cur.Accent.Angle = Math.Round(v); Looks.Apply(Cur); Looks.Save(_looks); }));
        var onRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
        onRow.Children.Add(new TextBlock { Text = "Text on the accent", Width = 160, VerticalAlignment = VerticalAlignment.Center });
        var onSeg = new StackPanel { Orientation = Orientation.Horizontal };
        var (_, contrast) = Looks.OnAccent(Cur);
        var readout = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0), FontSize = Ui.Caption };
        void Readout() { var (_, c) = Looks.OnAccent(Cur); readout.Text = c >= 4.5 ? $"{c:0.0}:1" : $"{c:0.0}:1, below 4.5:1: hard to read"; readout.Foreground = Ui.R(c >= 4.5 ? "Faint" : "Warn"); }
        foreach (var (k, label) in new[] { ("auto", "Auto"), ("dark", "Dark"), ("light", "Light") })
        {
            string key = k;
            var rb = new RadioButton { Content = label, Style = Ui.S("Seg"), IsChecked = Cur.Accent.OnAccent == k, GroupName = "onacc" };
            rb.Checked += (_, _) => { Cur.Accent.OnAccent = key; Looks.Apply(Cur); Looks.Save(_looks); Readout(); };
            onSeg.Children.Add(rb);
        }
        onRow.Children.Add(new Border { Style = Ui.S("Track"), Child = onSeg });
        onRow.Children.Add(readout); Readout();
        ac.Children.Add(onRow);

        // font
        var fo = Card(p, "Font", "Every font is shown in its own face.");
        var fw = new WrapPanel();
        foreach (var (_, fam) in Looks.Bundled.Where(b => b.family != "JetBrains Mono"))
            fw.Children.Add(FontButton(fam, true));
        fo.Children.Add(fw);
        fo.Children.Add(Ui.Head("Fonts on this computer"));
        var sw2 = new WrapPanel();
        foreach (var fam in Looks.SystemFonts) sw2.Children.Add(FontButton(fam, Looks.Installed(fam)));
        fo.Children.Add(sw2);
        var added = Looks.AddedFonts();
        if (added.Count > 0)
        {
            fo.Children.Add(Ui.Head("Fonts you added"));
            var aw2 = new WrapPanel();
            foreach (var fam in added.Keys) aw2.Children.Add(FontButton(fam, true));
            fo.Children.Add(aw2);
        }
        var addFont = Ui.Btn("Add font…", AddFont, null, "Choose a font's files (all its weights at once)");
        addFont.HorizontalAlignment = HorizontalAlignment.Left; addFont.Margin = new Thickness(0, 4, 0, 8);
        fo.Children.Add(addFont);
        var sizes = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var size in Looks.TextSizes)
        {
            double sz = size;
            var rb = new RadioButton { Content = $"{size:0} px", Style = Ui.S("Seg"), IsChecked = Math.Abs(Cur.Font.Size - size) < 0.1, GroupName = "tsize" };
            rb.Checked += (_, _) => { Cur.Font.Size = sz; LookChanged(rebuild: true); };
            sizes.Children.Add(rb);
        }
        var sizeRow = new StackPanel { Orientation = Orientation.Horizontal };
        sizeRow.Children.Add(new TextBlock { Text = "Text size", Width = 160, VerticalAlignment = VerticalAlignment.Center });
        sizeRow.Children.Add(new Border { Style = Ui.S("Track"), Child = sizes });
        fo.Children.Add(sizeRow);

        // shape and spacing
        var sh = Card(p, "Shape, spacing and buttons", "");
        sh.Children.Add(PresetRow("Corners", Looks.CornerPresets.Select(c => (c.name, Cur.Corners.Control == c.control && Cur.Corners.Panel == c.panel, (Action)(() => { Cur.Corners.Control = c.control; Cur.Corners.Panel = c.panel; LookChanged(rebuild: true); })))));
        sh.Children.Add(SliderRow("Control corners", 0, 16, Cur.Corners.Control, v => $"{v:0} px", v => { Cur.Corners.Control = Math.Round(v); Looks.Apply(Cur); Looks.Save(_looks); View.InvalidateVisual(); }));
        sh.Children.Add(SliderRow("Panel corners", 0, 24, Cur.Corners.Panel, v => $"{v:0} px", v => { Cur.Corners.Panel = Math.Round(v); Looks.Apply(Cur); Looks.Save(_looks); }));
        sh.Children.Add(PresetRow("Density", Looks.DensityPresets.Select(d => (d.name, Cur.Density.Control == d.control && Cur.Density.Row == d.row, (Action)(() => { Cur.Density.Control = d.control; Cur.Density.Row = d.row; LookChanged(rebuild: true); })))));
        sh.Children.Add(SliderRow("Control height", 24, 44, Cur.Density.Control, v => $"{v:0} px", v => { Cur.Density.Control = Math.Round(v); Looks.Apply(Cur); Looks.Save(_looks); }));
        sh.Children.Add(SliderRow("Row height", 20, 40, Cur.Density.Row, v => $"{v:0} px", v => { Cur.Density.Row = Math.Round(v); Looks.Apply(Cur); Looks.Save(_looks); }));
        sh.Children.Add(PresetRow("Buttons", new[] { ("Flat", Cur.Buttons.Style == "flat", (Action)(() => { Cur.Buttons.Style = "flat"; LookChanged(rebuild: true); })), ("Glow", Cur.Buttons.Style == "glow", (Action)(() => { Cur.Buttons.Style = "glow"; LookChanged(rebuild: true); })) }));

        // outline and highlight
        var ol = Card(p, "Outline and highlight", "The outline goes around whatever is chosen or has the keyboard; the highlight tints ticked and chosen things.");
        ol.Children.Add(AccentOrColour("Outline colour", Cur.Outline.Colour, h => { Cur.Outline.Colour = h; LookChanged(rebuild: true); }));
        ol.Children.Add(SliderRow("Outline width", 1, 4, Cur.Outline.Width, v => $"{v:0} px", v => { Cur.Outline.Width = Math.Round(v); Looks.Apply(Cur); Looks.Save(_looks); View.InvalidateVisual(); }));
        ol.Children.Add(AccentOrColour("Highlight colour", Cur.Highlight.Colour, h => { Cur.Highlight.Colour = h; LookChanged(rebuild: true); }));
    }

    private FrameworkElement ColourField(string label, string hex, Action<string> set)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Width = 250, Margin = new Thickness(0, 2, 8, 2) };
        var sw = Ui.Swatch(hex, h => { set(h); }, "Pick a colour");
        row.Children.Add(sw);
        row.Children.Add(new TextBlock { Text = label, Width = 130, Margin = new Thickness(8, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });
        var box = new TextBox { Text = hex, Width = 82, FontFamily = Ui.Mono };
        void Commit()
        {
            string h = box.Text.Trim(); if (!h.StartsWith('#')) h = "#" + h;
            if (!Looks.IsColour(h)) { box.BorderBrush = Ui.R("Danger"); return; }
            box.ClearValue(Control.BorderBrushProperty);
            sw.Background = Ui.Brush(h);
            if (!string.Equals(h, hex, StringComparison.OrdinalIgnoreCase)) { hex = h; set(h.ToLowerInvariant()); }
        }
        box.LostFocus += (_, _) => Commit();
        box.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) { Commit(); e.Handled = true; } };
        row.Children.Add(box);
        return row;
    }

    private FrameworkElement PresetRow(string label, IEnumerable<(string name, bool on, Action pick)> items)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 6) };
        row.Children.Add(new TextBlock { Text = label, Width = 160, VerticalAlignment = VerticalAlignment.Center });
        var seg = new StackPanel { Orientation = Orientation.Horizontal };
        string group = "preset" + label;
        foreach (var (name, on, pick) in items)
        {
            var rb = new RadioButton { Content = name, Style = Ui.S("Seg"), IsChecked = on, GroupName = group };
            var p = pick;
            rb.Checked += (_, _) => { if (rb.IsLoaded) p(); };
            seg.Children.Add(rb);
        }
        row.Children.Add(new Border { Style = Ui.S("Track"), Child = seg });
        return row;
    }

    private FrameworkElement AccentOrColour(string label, string current, Action<string> set)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 6) };
        row.Children.Add(new TextBlock { Text = label, Width = 160, VerticalAlignment = VerticalAlignment.Center });
        var useAcc = new RadioButton { Content = "The accent", Style = Ui.S("Seg"), IsChecked = current.Length == 0, GroupName = label };
        var own = new RadioButton { Content = "Its own", Style = Ui.S("Seg"), IsChecked = current.Length > 0, GroupName = label };
        useAcc.Checked += (_, _) => { if (useAcc.IsLoaded) set(""); };
        own.Checked += (_, _) => { if (own.IsLoaded) set(Looks.Hex(Looks.AccentColour(Cur))); };
        var seg = new StackPanel { Orientation = Orientation.Horizontal };
        seg.Children.Add(useAcc); seg.Children.Add(own);
        row.Children.Add(new Border { Style = Ui.S("Track"), Child = seg });
        if (current.Length > 0) { var sw = Ui.Swatch(current, set); sw.Margin = new Thickness(10, 0, 0, 0); row.Children.Add(sw); }
        return row;
    }

    private Button FontButton(string family, bool available)
    {
        var b = new Button { Margin = new Thickness(0, 0, 6, 6), IsEnabled = available, ToolTip = available ? $"Use {family}" : $"{family} isn't installed on this computer" };
        ToolTipService.SetShowOnDisabled(b, true);
        var st = new StackPanel { Orientation = Orientation.Horizontal };
        st.Children.Add(new TextBlock { Text = family, FontFamily = available ? Looks.FontFor(family) : Ui.Mono, VerticalAlignment = VerticalAlignment.Center });
        if (!available) st.Children.Add(new TextBlock { Text = "  not installed", Foreground = Ui.R("Faint"), FontSize = Ui.Caption, VerticalAlignment = VerticalAlignment.Center });
        b.Content = st;
        if (string.Equals(Cur.Font.Family, family, StringComparison.OrdinalIgnoreCase)) b.BorderBrush = Ui.R("Accent");
        b.Click += (_, _) => { Cur.Font.Family = family; LookChanged(rebuild: true); };
        return b;
    }

    /// <summary>Add font…: the files are copied into the data folder (fonts\&lt;id&gt;) and listed in fonts\index.json.</summary>
    private void AddFont()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Fonts (*.ttf;*.otf)|*.ttf;*.otf", Multiselect = true, Title = "Choose a font's files (every weight)" };
        if (dlg.ShowDialog(this) != true || dlg.FileNames.Length == 0) return;
        string guess;
        try { guess = new GlyphTypeface(new Uri(dlg.FileNames[0])).FamilyNames.Values.FirstOrDefault() ?? ""; }
        catch { guess = ""; }
        if (guess.Length == 0) guess = System.Text.RegularExpressions.Regex.Replace(Path.GetFileNameWithoutExtension(dlg.FileNames[0]), @"[-_ ]?(Regular|Bold|SemiBold|Medium|Light|Italic|\d{3}).*$", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        string? name = Ui.Ask(this, "Add font", "The font's name, as it should be listed.", guess, "Add", n => n.Length == 0 ? "Give it a name." : null);
        if (name is null) return;
        try
        {
            string id = System.Text.RegularExpressions.Regex.Replace(name.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
            string dir = Path.Combine(Looks.FontsDir, id);
            Directory.CreateDirectory(dir);
            var entry = new Looks.AddedFont { Id = id, Family = name };
            foreach (var f in dlg.FileNames)
            {
                string dest = Path.Combine(dir, Path.GetFileName(f));
                File.Copy(f, dest, true);
                int weight = 400;
                try { var gt = new GlyphTypeface(new Uri(dest)); weight = gt.Weight.ToOpenTypeWeight(); } catch { }
                entry.Files.Add(new Looks.AddedFile { File = Path.GetFileName(f), Weight = weight, Style = f.Contains("italic", StringComparison.OrdinalIgnoreCase) ? "italic" : "normal" });
            }
            string index = Path.Combine(Looks.FontsDir, "index.json");
            var list = File.Exists(index) ? JsonSerializer.Deserialize<List<Looks.AddedFont>>(File.ReadAllText(index)) ?? new() : new();
            list.RemoveAll(x => x.Id == id);
            list.Add(entry);
            AppPaths.WriteAtomic(index, JsonSerializer.Serialize(list, new JsonSerializerOptions { WriteIndented = true }));
            Cur.Font.Family = name;
            LookChanged(rebuild: true);
            Toast($"Added {name}.");
        }
        catch (Exception e) { Toast("The font couldn't be added: " + e.Message, true); }
    }
}
