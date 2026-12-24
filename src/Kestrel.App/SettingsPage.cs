using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Kestrel.Core;
using Kestrel.Data;
using Kestrel.App.Phone;

namespace Kestrel.App;

/// <summary>Settings: grouped sections, each with a one-line explanation. Changes apply straight away; there's no Save.</summary>
public partial class MainWindow
{
    private JobProgress? _moveJob;

    private void OnSettings(object s, RoutedEventArgs e) { if (SettingsOpen && _settingsWin!.Title == "Settings") CloseSettings(); else OpenSettings(); }

    // ---- Settings (and Look) open in a window of their own over Kestrel's ----

    private Window? _settingsWin;
    private readonly Border SettingsHost = new();
    private TextBlock? _settingsTitle;

    public bool SettingsOpen => _settingsWin is { IsVisible: true };

    /// <summary>Where dialogs open: over the Settings window while it's open, else over Kestrel.</summary>
    private Window DialogOwner => SettingsOpen ? _settingsWin! : this;

    private void ShowSettingsWindow(string title, UIElement content)
    {
        if (_settingsWin is null)
        {
            var w = new Window
            {
                Owner = this, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.CenterOwner,
                WindowStyle = WindowStyle.SingleBorderWindow, ResizeMode = ResizeMode.CanResize, UseLayoutRounding = true,
                MinWidth = 720, MinHeight = 480, Icon = Icon,
            };
            w.SetResourceReference(BackgroundProperty, "Ground");
            w.SetResourceReference(FontFamilyProperty, "AppFont");
            w.SetResourceReference(FontSizeProperty, "BaseSize");
            w.SetResourceReference(TextElement.ForegroundProperty, "Text");
            System.Windows.Shell.WindowChrome.SetWindowChrome(w, new System.Windows.Shell.WindowChrome { CaptionHeight = 34, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(0, 0, 0, 1), UseAeroCaptionButtons = false });
            var root = new DockPanel();
            var bar = new DockPanel { Height = 34 };
            bar.SetResourceReference(BackgroundProperty, "Ground");
            var close = new Button { Content = "\uE8BB", Style = (Style)FindResource("CaptionClose"), ToolTip = "Close (Esc)" };
            System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(close, true);
            close.Click += (_, _) => w.Close();
            DockPanel.SetDock(close, Dock.Right); bar.Children.Add(close);
            var name = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            name.Children.Add(new Image { Source = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Assets/kestrel.png")), Width = 16, Height = 16, Margin = new Thickness(0, 0, 8, 0) });
            name.Children.Add(new TextBlock { Text = "Kestrel", FontSize = 12, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            name.Children.Add(new TextBlock { Text = "  ·  ", FontSize = 12, Foreground = (Brush)FindResource("Faint"), VerticalAlignment = VerticalAlignment.Center });
            _settingsTitle = new TextBlock { FontSize = 12, Foreground = (Brush)FindResource("Faint"), VerticalAlignment = VerticalAlignment.Center };
            name.Children.Add(_settingsTitle);
            bar.Children.Add(name);
            var line = new Border { Height = 1 };
            line.SetResourceReference(Border.BackgroundProperty, "Line");
            DockPanel.SetDock(bar, Dock.Top); DockPanel.SetDock(line, Dock.Top);
            root.Children.Add(bar); root.Children.Add(line);
            root.Children.Add(SettingsHost);
            w.Content = root;
            w.PreviewKeyDown += (_, e) =>
            {
                if (e.Key == System.Windows.Input.Key.Escape && !(System.Windows.Input.Keyboard.FocusedElement is TextBox { IsReadOnly: false } && e.OriginalSource is TextBox)) { w.Close(); e.Handled = true; }
                else if (e.Key == System.Windows.Input.Key.Escape) { System.Windows.Input.Keyboard.Focus(SettingsHost); SettingsHost.Focusable = true; SettingsHost.Focus(); e.Handled = true; }
            };
            w.Closed += (_, _) => { _settingsWin = null; SettingsHost.Child = null; if (root.Children.Contains(SettingsHost)) root.Children.Remove(SettingsHost); Activate(); View.Focus(); };
            _settingsWin = w;
        }
        // a comfortable size inside Kestrel's window
        if (!_settingsWin.IsVisible)
        {
            _settingsWin.Width = Math.Clamp(ActualWidth * 0.72, 760, 1200);
            _settingsWin.Height = Math.Clamp(ActualHeight * 0.86, 520, 1000);
        }
        _settingsWin.Title = title;
        _settingsTitle!.Text = title;
        SettingsHost.Child = content;
        if (!_settingsWin.IsVisible) _settingsWin.Show();
        _settingsWin.Activate();
    }

    private void CloseSettings() { _settingsWin?.Close(); }

    private void OpenSettings()
    {
        var stack = new StackPanel { Margin = new Thickness(24, 18, 24, 24), MaxWidth = 860, HorizontalAlignment = HorizontalAlignment.Left };
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        var close = new Button { Content = "Close", Style = (Style)FindResource("Ghost"), ToolTip = "Esc" };
        close.Click += (_, _) => CloseSettings();
        DockPanel.SetDock(close, Dock.Right); head.Children.Add(close);
        head.Children.Add(new TextBlock { Text = "Settings", FontSize = 15, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center });
        stack.Children.Add(head);

        // the folder Kestrel works in
        var folder = Section(stack, "Folder", "The folder Kestrel works in. Its folders are browsed in Folders; All shows every file under it.");
        var rootRow = new DockPanel();
        var change = new Button { Content = "Change…", Margin = new Thickness(8, 0, 0, 0) };
        change.Click += (_, _) => { CloseSettings(); OnChangeRoot(this, new RoutedEventArgs()); };
        DockPanel.SetDock(change, Dock.Right); rootRow.Children.Add(change);
        rootRow.Children.Add(Mono(_root));
        folder.Children.Add(rootRow);

        // the grid
        var grid = Section(stack, "Grid", "How the tiles look. The layout and tile size are also in the top bar.");
        grid.Children.Add(SliderRow("Space between tiles", 0, 24, _settings.Gap, v => $"{v:0} px", v => { _settings.Gap = v; View.Gap = v; _settings.Save(); }));
        grid.Children.Add(SliderRow("Folder tile width", 110, 320, _settings.FolderSize, v => $"{v:0} px", v => { _settings.FolderSize = v; View.FolderTile = v; _settings.Save(); }));

        // look and playback live in their own places
        var lookRow = new WrapPanel();
        var lookBtn = Ui.Btn("Look: colours, font and shape…", OpenLook); lookBtn.Margin = new Thickness(0, 0, 8, 0);
        lookRow.Children.Add(lookBtn);
        lookRow.Children.Add(Ui.Btn("GIF and video playback… (Q)", () => { CloseSettings(); OpenQuick(); }));
        Section(stack, "Look and playback", "").Children.Add(lookRow);

        // the phone app
        _phoneSection = Section(stack, "Phone", "Kestrel's phone app connects over your home Wi-Fi while Kestrel is open here. Pair a phone once with a code; it then finds this PC by itself.");
        RefreshPhoneSection();

        // move to / copy to
        var dests = Section(stack, "Move to and Copy to", "Pinned folders come first when moving or copying files, here and on the phone. Pin one with the pin in the Move to… window.");
        if (_settings.PinnedFolders.Count == 0) dests.Children.Add(Ui.Note("Nothing pinned yet."));
        foreach (var pf in _settings.PinnedFolders.ToList())
        {
            var folderPath = pf;
            var drow = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
            var unpin = Ui.Btn("Unpin", () => { PinDestination(folderPath, false); OpenSettings(); }, "Ghost");
            DockPanel.SetDock(unpin, Dock.Right); drow.Children.Add(unpin);
            drow.Children.Add(Mono(folderPath));
            dests.Children.Add(drow);
        }
        if (_settings.RecentFolders.Count > 0)
        {
            var clr = Ui.Btn("Forget the recent folders", () => { _settings.RecentFolders.Clear(); _settings.Save(); Bump(); Toast("Recent folders forgotten."); }, "Ghost");
            clr.HorizontalAlignment = HorizontalAlignment.Left; clr.Margin = new Thickness(0, 6, 0, 0);
            dests.Children.Add(clr);
        }

        // default sort and filters
        var defs = Section(stack, "Default sort and filters", "How a place starts the first time it's opened in a session, and every place when Kestrel opens. Set them with \"Make default\" in the Sort and Filters pop-outs.");
        foreach (var (label, getQ, setQ) in new (string, Func<ViewQuery>, Action<ViewQuery>)[]
        {
            ("Folders", () => _settings.DefaultFolders, q => _settings.DefaultFolders = q),
            ("All", () => _settings.DefaultAll, q => _settings.DefaultAll = q),
        })
        {
            var q = getQ();
            var drow = new DockPanel { Margin = new Thickness(0, 2, 0, 4) };
            var reset2 = Ui.Btn("Reset", () => { setQ(new ViewQuery()); _settings.Save(); OpenSettings(); }, "Ghost", "Name, A to Z, no filters");
            DockPanel.SetDock(reset2, Dock.Right); drow.Children.Add(reset2);
            drow.Children.Add(new TextBlock { Text = label, Width = 80, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            var chips = q.Chips(_ => "");
            string sort = (ViewQuery.Sorts.FirstOrDefault(x => x.key == q.Sort).label ?? q.Sort) + (q.Reverse ? ", reversed" : "");
            drow.Children.Add(new TextBlock { Text = $"Sorted by {sort}" + (chips.Count == 0 ? "; no filters" : "; " + string.Join("; ", chips.Select(c => c.Label))), Foreground = (Brush)FindResource("Sec"), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });
            defs.Children.Add(drow);
        }

        // tag presets
        var pres = Section(stack, "Tag presets", "Tags kept to add to any folder (Tags → Add from presets). ☆ on a folder's tag saves it here.");
        var presets = _db.Presets();
        if (presets.Count == 0) pres.Children.Add(Ui.Note("None yet."));
        foreach (var pr in presets)
        {
            var preset = pr;
            var drow = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
            var sw = Ui.Swatch(pr.Colour, h => { preset.Colour = h; _db.UpdatePreset(preset); });
            sw.Margin = new Thickness(0, 0, 8, 0);
            drow.Children.Add(sw);
            var key = new TextBox { Text = pr.Key, Width = 40, MaxLength = 1, CharacterCasing = CharacterCasing.Upper, FontFamily = Ui.Mono, HorizontalContentAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 8, 0), ToolTip = "Its key" };
            key.LostFocus += (_, _) =>
            {
                string k = key.Text.Trim().ToUpperInvariant();
                if (k.Length != 1 || !char.IsLetterOrDigit(k[0]) || KeyTaken(k)) { key.Text = preset.Key; Toast($"A preset's key is one letter or number that isn't one of Kestrel's own ({string.Join(" ", ReservedKeys)} G N V).", true); return; }
                preset.Key = k; _db.UpdatePreset(preset);
            };
            drow.Children.Add(key);
            var del = Ui.IconBtn("\uE74D", () => { _db.DeletePreset(preset.Id); OpenSettings(); }, "Delete this preset (folders that have the tag keep it)", "Danger");
            DockPanel.SetDock(del, Dock.Right); drow.Children.Add(del);
            var name = new TextBox { Text = pr.Name, ToolTip = "Its name" };
            name.LostFocus += (_, _) => { string n = name.Text.Trim(); if (n.Length > 0 && n != preset.Name) { preset.Name = n; _db.UpdatePreset(preset); } else name.Text = preset.Name; };
            drow.Children.Add(name);
            pres.Children.Add(drow);
        }
        var addPreset = Ui.Btn("New preset…", () =>
        {
            string? n = Ui.Ask(DialogOwner, "New tag preset", "Its name. Then set its key and colour in the list.", "", "Add", x => x.Length == 0 ? "Give it a name." : null);
            if (n is null) return;
            string k = "ABCDEJOPTUWXYZ23456789".Select(c => c.ToString()).FirstOrDefault(c => !_db.Presets().Any(p => p.Key == c)) ?? "A";
            _db.AddPreset(n, k, Looks.Category[_db.Presets().Count % Looks.Category.Length]);
            OpenSettings();
        });
        addPreset.HorizontalAlignment = HorizontalAlignment.Left; addPreset.Margin = new Thickness(0, 6, 0, 0);
        pres.Children.Add(addPreset);

        // storage
        var storage = Section(stack, "Storage", "Every place Kestrel keeps anything, with its size.");
        storage.Children.Add(StorageRow("Settings, database and logs", AppPaths.Data, canMove: false, canClear: false));
        storage.Children.Add(StorageRow("Thumbnail cache", _cache.Dir, canMove: true, canClear: true));
        storage.Children.Add(Note("The file operations log (every delete, copy, move and rename) is file-operations.log in the first folder; the look is appearance.json, and added fonts are in fonts."));

        // reset
        var reset = Section(stack, "Reset", "Each part asks first and says what is cleared. Your pictures and videos are never touched.");
        var row = new WrapPanel();
        row.Children.Add(DangerButton("Settings to defaults", "Settings go back to their defaults: the root folder, the grid's look and the window. Tags and thumbnails stay.", () =>
        {
            var fresh = new AppSettings(); fresh.Save();
            Toast("Settings are back to their defaults. They apply the next time Kestrel starts.");
        }));
        row.Children.Add(DangerButton("Forget files, levels and tags", "Kestrel forgets every file it knows, their General/NSFW/Very levels, every folder's tags and which files have them. The files stay on disk; tag presets stay. Thumbnails are made again.", () =>
        {
            _thumbs.Clear(); _db.ForgetLibrary(); _images.Clear();
            try { if (Directory.Exists(_cache.Dir)) Directory.Delete(_cache.Dir, true); } catch { }
            CloseSettings(); OpenRoot(_root);
        }));
        row.Children.Add(DangerButton("Clear thumbnails", "Every thumbnail is deleted and made again in the background.", () => ClearCache()));
        reset.Children.Add(row);

        var about = Section(stack, "About", "");
        var aboutRow = new WrapPanel();
        string state = _updateJob is { Finished: false } ? $"Downloading Kestrel {_latest?.Version}: the progress is at the bottom of the window."
            : UpdateReady ? $"Kestrel {_latest!.Version} is downloaded and ready to install."
            : _checking ? "Checking for updates…"
            : _latest is { Newer: true } nr ? $"Kestrel {nr.Version} is out."
            : _checkError is { } ce ? "Couldn't check for updates: " + ce
            : _latest is not null ? "This is the newest version." : "";
        aboutRow.Children.Add(new TextBlock { Text = $"Kestrel {AppUpdates.Current}" + (state.Length > 0 ? " · " + state : ""), Foreground = (Brush)FindResource(_latest is { Newer: true } ? "Accent" : "Sec"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0), TextWrapping = TextWrapping.Wrap, MaxWidth = 560 });
        about.Children.Add(aboutRow);
        var updRow = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        void Add(Button b) { b.Margin = new Thickness(0, 0, 8, 0); updRow.Children.Add(b); }
        if (_updateJob is { Finished: false }) Add(Ui.Btn("Stop", StopUpdate, null, "Stops the download; nothing is changed"));
        else if (UpdateReady) Add(Ui.Btn("Restart to update", FinishUpdate, "Primary"));
        else if (_latest is { Newer: true } ur) Add(Ui.Btn($"Update to {ur.Version}", () => _ = StartUpdate(), "Primary", "Downloads it here, then Kestrel restarts into the new version. Nothing to unzip."));
        if (_updateJob is not { Finished: false }) Add(Ui.Btn("Check for updates", () => _ = CheckForUpdate(quiet: false), null, "Asks GitHub for the newest release"));
        Add(Ui.Btn("All releases", () => OpenPath($"https://github.com/{AppUpdates.Repo}/releases"), "Ghost"));
        about.Children.Add(updRow);
        about.Children.Add(Ui.Note("Kestrel checks for a new version a few seconds after it starts and twice a day. Update downloads it, checks it, and restarts into it; settings, tags and thumbnails stay. Tether can update it from the phone too. By hand: replace the App folder."));

        ShowSettingsWindow("Settings", new ScrollViewer { Content = stack, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
    }

    private StackPanel? _phoneSection;
    private System.Windows.Threading.DispatcherTimer? _codeTimer;

    /// <summary>Settings → Phone: whether the server is on, this PC's address, pairing, and the paired phones.</summary>
    private void RefreshPhoneSection()
    {
        var s = _phoneSection;
        if (s is null) return;
        while (s.Children.Count > 2) s.Children.RemoveAt(s.Children.Count - 1);
        var srv = _phone;
        var on = new CheckBox { Content = "Let the phone connect", IsChecked = _settings.PhoneServer, Margin = new Thickness(0, 0, 0, 8) };
        on.Click += async (_, _) =>
        {
            _settings.PhoneServer = on.IsChecked == true; _settings.Save();
            if (_settings.PhoneServer) StartPhoneServer(); else if (_phone is not null) await _phone.Stop();
            RefreshPhoneSection();
        };
        s.Children.Add(on);
        if (!_settings.PhoneServer) { s.Children.Add(Note("Off: phones can't reach Kestrel. Paired phones stay paired.")); return; }

        string status = srv is null || !srv.Running
            ? srv?.Error ?? "Starting…"
            : PhoneServer.Addresses() is { Count: > 0 } addrs
                ? $"Listening on {string.Join(", ", addrs.Select(a => $"{a}:{srv.Port}"))}. The phone finds it by itself; if it can't, type {(addrs.Count == 1 ? "this address" : "one of these addresses")} on the phone."
                : $"Listening on port {srv.Port}, but this PC doesn't seem to be on a network right now.";
        s.Children.Add(new TextBlock { Text = status, TextWrapping = TextWrapping.Wrap, Foreground = (Brush)FindResource(srv?.Error is null ? "Sec" : "Danger"), Margin = new Thickness(0, 0, 0, 8) });

        var pairRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        if (Phones.Pairing && Phones.Code is { } code)
        {
            var codeText = new TextBlock { Text = $"{code[..3]} {code[3..]}", FontFamily = (FontFamily)FindResource("MonoFont"), FontSize = 26, FontWeight = FontWeights.Bold, Foreground = (Brush)FindResource("Accent"), Margin = new Thickness(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center };
            var left = new TextBlock { Foreground = (Brush)FindResource("Sec"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
            void Tick() { var t = Phones.CodeUntil - DateTime.UtcNow; left.Text = t.TotalSeconds > 0 ? $"Type this on the phone · works for {(int)t.TotalMinutes}:{t.Seconds:00}" : "The code ran out."; if (t.TotalSeconds <= 0 || !Phones.Pairing) { _codeTimer?.Stop(); RefreshPhoneSection(); } }
            Tick();
            _codeTimer?.Stop();
            _codeTimer = new System.Windows.Threading.DispatcherTimer(TimeSpan.FromSeconds(1), System.Windows.Threading.DispatcherPriority.Background, (_, _) => Tick(), Dispatcher);
            _codeTimer.Start();
            pairRow.Children.Add(codeText); pairRow.Children.Add(left);
            pairRow.Children.Add(Ui.Btn("Stop", () => { Phones.StopPairing(); RefreshPhoneSection(); }, "Ghost"));
        }
        else
        {
            var make = Ui.Btn("Make a pairing code", () => { Phones.NewCode(); RefreshPhoneSection(); }, "Primary", "A 6-digit code to type on the phone; it works for 5 minutes");
            make.Margin = new Thickness(0, 0, 8, 0);
            pairRow.Children.Add(make);
            pairRow.Children.Add(Ui.Btn("Allow through the firewall", AllowFirewall, null, "If the phone can't connect: lets Kestrel through Windows' firewall on private (home) networks. Windows asks first."));
        }
        s.Children.Add(pairRow);

        var phones = Phones.List();
        s.Children.Add(new TextBlock { Text = phones.Count == 0 ? "No phones paired yet." : "Paired phones", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 4, 0, 4) });
        foreach (var ph in phones)
        {
            var phone = ph;
            var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
            var forget = Ui.Btn("Forget", () => { if (Confirm($"Forget {phone.Name}?", "It can't reach Kestrel until it's paired again.", "Forget")) { Phones.Forget(phone.Id); RefreshPhoneSection(); } }, "DangerGhost");
            DockPanel.SetDock(forget, Dock.Right); row.Children.Add(forget);
            string seen = Phones.Online(phone) ? "connected now" : phone.LastSeen > 0 ? "last seen " + Human.Date(DateTimeOffset.FromUnixTimeMilliseconds(phone.LastSeen).LocalDateTime) : "never connected";
            row.Children.Add(new TextBlock { Text = $"{phone.Name}  ·  {seen}" + (phone.LastIp.Length > 0 ? $"  ·  {phone.LastIp}" : ""), VerticalAlignment = VerticalAlignment.Center });
            s.Children.Add(row);
        }
        s.Children.Add(Note("Get the phone app (Kestrel-…-android.apk) from the same GitHub release as this app. The phone's look is set on the phone."));
    }

    private void AllowFirewall()
    {
        try
        {
            string exe = Environment.ProcessPath ?? "";
            var psi = new System.Diagnostics.ProcessStartInfo("netsh.exe", $"advfirewall firewall add rule name=\"Kestrel\" dir=in action=allow program=\"{exe}\" enable=yes profile=private")
            { UseShellExecute = true, Verb = "runas", WindowStyle = System.Diagnostics.ProcessWindowStyle.Hidden };
            using var p = System.Diagnostics.Process.Start(psi);
            p?.WaitForExit(15000);
            bool ok = p?.ExitCode == 0;
            Toast(ok ? "Done: the phone can reach Kestrel on your home network." : "The firewall rule wasn't added.", !ok);
        }
        catch (Exception e) { Toast("Windows didn't allow it: " + e.Message, true); }
    }

    private void ClearCache()
    {
        _thumbs.Clear(); _images.Clear();
        long freed = DirSize(_cache.Dir);
        try { if (Directory.Exists(_cache.Dir)) Directory.Delete(_cache.Dir, true); } catch (Exception e) { AppLog.Warn("Some thumbnails couldn't be deleted: " + e.Message); }
        foreach (var f in _files.Values) f.Thumb = 0;
        _thumbs.Add(_files.Values);
        Toast($"Thumbnails cleared ({Human.Size(freed)}). They're being made again.");
        if (SettingsOpen && _settingsWin!.Title == "Settings") OpenSettings();
    }

    private StackPanel Section(StackPanel parent, string title, string note)
    {
        var card = new Border { Background = (Brush)FindResource("Panel"), BorderBrush = (Brush)FindResource("Line"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(14, 12, 14, 14), Margin = new Thickness(0, 0, 0, 10) };
        var s = new StackPanel();
        s.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, FontSize = 13 });
        if (note.Length > 0) s.Children.Add(new TextBlock { Text = note, Foreground = (Brush)FindResource("Sec"), FontSize = 12, Margin = new Thickness(0, 2, 0, 10), TextWrapping = TextWrapping.Wrap });
        card.Child = s; parent.Children.Add(card);
        return s;
    }

    private TextBlock Note(string t) => new() { Text = t, Foreground = (Brush)FindResource("Faint"), FontSize = 12, Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap };
    private TextBlock Mono(string t) => new() { Text = t, FontFamily = (FontFamily)FindResource("MonoFont"), FontSize = 12, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };

    private FrameworkElement SliderRow(string label, double min, double max, double value, Func<double, string> show, Action<double> set)
    {
        var row = new DockPanel { Margin = new Thickness(0, 2, 0, 4) };
        row.Children.Add(new TextBlock { Text = label, Width = 160, VerticalAlignment = VerticalAlignment.Center });
        var shown = new TextBlock { Text = show(value), Width = 60, Foreground = (Brush)FindResource("Sec"), VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(shown, Dock.Right);
        row.Children.Add(shown);
        var sl = new Slider { Minimum = min, Maximum = max, Value = value, Width = 260, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
        sl.ValueChanged += (_, e) => { shown.Text = show(e.NewValue); set(e.NewValue); };
        row.Children.Add(sl);
        return row;
    }

    private FrameworkElement StorageRow(string what, string path, bool canMove, bool canClear)
    {
        var box = new StackPanel { Margin = new Thickness(0, 4, 0, 8) };
        var top = new DockPanel();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        var open = new Button { Content = "Open folder", Margin = new Thickness(6, 0, 0, 0) };
        open.Click += (_, _) => { Directory.CreateDirectory(path); OpenPath(path); };
        buttons.Children.Add(open);
        if (canMove)
        {
            var move = new Button { Content = "Move…", Margin = new Thickness(6, 0, 0, 0) };
            move.Click += (_, _) => MoveCache();
            buttons.Children.Add(move);
        }
        if (canClear)
        {
            var clear = new Button { Content = "Clear", Style = (Style)FindResource("DangerGhost"), Margin = new Thickness(6, 0, 0, 0) };
            clear.Click += (_, _) =>
            {
                if (Confirm("Clear the thumbnail cache?", $"Every thumbnail is deleted ({Human.Size(DirSize(path))} comes back) and made again in the background.", "Clear thumbnails")) ClearCache();
            };
            buttons.Children.Add(clear);
        }
        DockPanel.SetDock(buttons, Dock.Right);
        top.Children.Add(buttons);
        var size = new TextBlock { Text = "Working out…", Foreground = (Brush)FindResource("Sec"), Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        var name = new StackPanel { Orientation = Orientation.Horizontal };
        name.Children.Add(new TextBlock { Text = what, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        name.Children.Add(size);
        top.Children.Add(name);
        box.Children.Add(top);
        box.Children.Add(Mono(path));
        Task.Run(() => DirSize(path)).ContinueWith(t => size.Text = Human.Size(t.Result), TaskScheduler.FromCurrentSynchronizationContext());
        return box;
    }

    private static long DirSize(string path)
    {
        try { return Directory.Exists(path) ? new DirectoryInfo(path).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => { try { return f.Length; } catch { return 0L; } }) : 0; }
        catch { return 0; }
    }

    private Button DangerButton(string label, string explain, Action act)
    {
        var b = new Button { Content = label, Style = (Style)FindResource("DangerGhost"), Margin = new Thickness(0, 0, 8, 6) };
        b.Click += (_, _) => { if (Confirm(label + "?", explain, label)) act(); };
        return b;
    }

    /// <summary>An in-app dialog: a title, a sentence, and the action on the right. Enter confirms; Esc cancels.</summary>
    private bool Confirm(string title, string text, string action, bool danger = true) => Dialog.Ask(DialogOwner, title, text, action, danger);

    // ---- moving the thumbnail cache ----

    private void MoveCache()
    {
        if (_moveJob is { Finished: false }) { Toast("The cache is already being moved."); return; }
        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "Choose where the thumbnail cache goes" };
        if (dlg.ShowDialog(DialogOwner) != true) return;
        string fromRoot = _settings.CacheDir, toRoot = dlg.FolderName;
        if (string.Equals(Path.GetFullPath(fromRoot).TrimEnd('\\'), Path.GetFullPath(toRoot).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return;
        string from = _cache.Dir, to = Path.Combine(toRoot, "thumbs");
        var files = Directory.Exists(from) ? Directory.GetFiles(from, "*", SearchOption.AllDirectories) : Array.Empty<string>();
        var job = _moveJob = new JobProgress("Moving the thumbnail cache", files.Length);
        _scanJob = job;
        _thumbs.Paused = true;
        Task.Run(() =>
        {
            long bytes = 0;
            foreach (var f in files)
            {
                string dst = Path.Combine(to, Path.GetRelativePath(from, f));
                Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
                File.Copy(f, dst, true);
                bytes += new FileInfo(f).Length;
                job.Current = Human.Size(bytes) + " copied";
                job.Step();
            }
            // check the copy: count and sizes
            var copied = Directory.Exists(to) ? Directory.GetFiles(to, "*", SearchOption.AllDirectories) : Array.Empty<string>();
            if (copied.Length < files.Length) throw new IOException($"Only {copied.Length:N0} of {files.Length:N0} thumbnails arrived");
            return bytes;
        }).ContinueWith(t =>
        {
            job.Finish(); _scanJob = null; _thumbs.Paused = false;
            if (t.Exception is { } ex) { AppLog.Error("Moving the thumbnail cache failed, so it stays where it was: " + ex.InnerException?.Message); return; }
            _settings.CacheFolder = toRoot; _settings.Save();
            _cache.MoveTo(toRoot);
            try { Directory.Delete(from, true); } catch (Exception e) { AppLog.Warn("The old thumbnail cache couldn't all be deleted: " + e.Message); }
            Toast($"The thumbnail cache is now in {toRoot} ({Human.Size(t.Result)}).");
            AppLog.Info($"Thumbnail cache moved from {fromRoot} to {toRoot}.");
            if (SettingsOpen && _settingsWin!.Title == "Settings") OpenSettings();
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }
}
