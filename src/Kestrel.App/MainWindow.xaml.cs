using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Kestrel.Core;
using Kestrel.Data;

namespace Kestrel.App;

/// <summary>Where you are: the section (Folders or All) and, in Folders, the folder.</summary>
public sealed record Place(string Section, string Folder);

public partial class MainWindow : Window
{
    private readonly AppSettings _settings;
    private readonly Db _db;
    private readonly ThumbCache _cache;
    private readonly ThumbWorker _thumbs;
    private readonly ThumbImages _images;
    private Watcher? _watcher;

    private string _root = "";
    private bool _rootOk;
    // the files under the root, held in memory
    private readonly Dictionary<long, FileRec> _files = new();
    private readonly Dictionary<string, List<FileRec>> _byFolder = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, FolderInfo> _folderStats = new(StringComparer.OrdinalIgnoreCase);

    private readonly History<Place> _history = new();
    private Place _place = new("Folders", "");
    /// <summary>Where each place was scrolled to and which tile was chosen, this session.</summary>
    private readonly Dictionary<Place, (double offset, int selected)> _placeState = new();

    // ticked files (for actions) and the last one ticked (for Shift ranges)
    private readonly HashSet<long> _ticked = new();
    private int _tickAnchor = -1;

    private int _scanning;
    private bool _rescanAgain;
    private JobProgress? _scanJob;
    private readonly DispatcherTimer _statusTimer;

    public MainWindow()
    {
        InitializeComponent();
        _settings = AppSettings.Load();
        _settings.UncleanExits++;
        _settings.Save();
        _db = new Db(AppPaths.Database);
        _cache = new ThumbCache(_settings.CacheDir);
        _thumbs = new ThumbWorker(_db, _cache, Math.Clamp(Environment.ProcessorCount / 3, 1, 4));
        _images = new ThumbImages(_cache, Dispatcher);
        _images.Arrived += () => View.InvalidateVisual();
        _thumbs.Made += (id, w, h, dur, taken) => Dispatcher.BeginInvoke(() => ThumbMade(id, w, h, dur, taken));
        _thumbs.Failed += (id, _) => Dispatcher.BeginInvoke(() => { if (_files.TryGetValue(id, out var f)) { f.Thumb = 2; View.InvalidateVisual(); } });

        View.Images = _images;
        View.IsTicked = id => _ticked.Contains(id);
        View.Marks = MarksFor;
        View.TileSize = _settings.TileSize;
        View.Gap = _settings.Gap;
        View.FolderTile = _settings.FolderSize;
        View.OffsetChanged += SyncScrollBar;
        View.Activated += OnActivated;
        View.Clicked += OnTileClick;
        View.ContextRequested += OnTileContext;
        View.TileSizeChanged += s => { _settings.TileSize = s; SizeSlider.Value = s; _settings.Save(); };
        View.Dim = f => _cut?.Contains(f.Path) == true;
        SizeSlider.Value = _settings.TileSize;
        ApplyLevelColours();
        SetUpPlayback();
        (_settings.Layout switch { "Rows" => LayRows, "Grid" => LayGrid, _ => LayMasonry }).IsChecked = true;

        AppLog.Added += line => Dispatcher.BeginInvoke(() => { if (LogDrawer.Visibility == Visibility.Visible) AppendLog(line); if (line.Level == AppLog.Level.Error) ShowLog(); });

        RestoreWindow();
        _statusTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(400), DispatcherPriority.Background, (_, _) => UpdateStatus(), Dispatcher);
        _statusTimer.Start();
        BuildKeys();
        SizeChanged += (_, _) => { if (KeysOpen) { KeysLayer.Visibility = Visibility.Collapsed; ToggleKeys(); } };
        Loaded += (_, _) => { OpenRoot(_settings.RootFolder); View.Focus(); };
    }

    // ---- the root folder ----

    private void OpenRoot(string root)
    {
        _watcher?.Dispose(); _watcher = null;
        _thumbs.Clear();
        _files.Clear(); _byFolder.Clear(); _folderStats.Clear();
        _ticked.Clear(); _placeState.Clear(); _history.Clear(); _queries.Clear();
        _images.Clear();
        CloseViewer(); StopPreview();
        _root = root.TrimEnd('\\', '/');
        _pruned = false;
        if (_root.Length == 2 && _root[1] == ':') _root += "\\";
        _rootOk = Directory.Exists(_root);
        _place = new Place("Folders", _root);
        _history.Go(_place);
        if (!_rootOk)
        {
            AppLog.Warn($"The folder {_root} can't be reached.");
            View.SetItems(new(), false);
            ShowEmpty("", $"{_root} can't be reached. If it's on a drive that isn't connected, connect it and choose Retry; or choose another folder.",
                ("Retry", () => OpenRoot(_root), true), ("Choose another folder…", () => OnChangeRoot(this, new RoutedEventArgs()), false));
            UpdateCrumbs();
            return;
        }
        // show what's known straight away, then look at the disk
        LoadModel();
        ShowPlace(_place, false);
        Rescan(first: true);
        try
        {
            _watcher = new Watcher(_root, OwnFolders());
            _watcher.Changed += () => Dispatcher.BeginInvoke(() => Rescan(first: false));
        }
        catch (Exception e) { AppLog.Warn($"Kestrel can't watch {_root} for changes ({e.Message}); it looks again each time it starts."); }
    }

    /// <summary>Looks at every file under the root in the background and brings the database in line.</summary>
    private void Rescan(bool first)
    {
        if (!_rootOk) return;
        if (Interlocked.Exchange(ref _scanning, 1) == 1) { _rescanAgain = true; return; }
        string root = _root;
        var job = first ? new JobProgress("Looking at files", 0) { Current = root } : null;
        _scanJob = job;
        Task.Run(() =>
        {
            try { return (Scanner.Sync(_db, root, FileIdProviders.Default, CancellationToken.None, n => { if (job is not null) job.Current = $"{n:N0} found so far"; }, OwnFolders()), (Exception?)null); }
            catch (Exception e) { return ((ScanResult?)null, e); }
        }).ContinueWith(t =>
        {
            var (res, err) = t.Result;
            _scanJob = null; job?.Finish();
            Interlocked.Exchange(ref _scanning, 0);
            if (!string.Equals(root, _root, StringComparison.OrdinalIgnoreCase)) return;
            if (err is not null)
            {
                AppLog.Error($"Looking at {root} failed: {err.Message}");
                if (!Directory.Exists(root)) { OpenRoot(root); return; }
            }
            else if (res is not null)
            {
                foreach (long id in res.RemovedIds) { _cache.Delete(id); _images.Forget(id); _thumbs.Forget(id); _ticked.Remove(id); }
                foreach (long id in res.ChangedIds) { _cache.Delete(id); _images.Forget(id); }
                if (first || res.Any) AppLog.Info($"{root}: {res}");
                foreach (var e in res.Errors.Take(20)) AppLog.Warn(e);
                if (first || res.Any) { LoadModel(); ShowPlace(_place, true); }
            }
            if (_rescanAgain) { _rescanAgain = false; Rescan(false); }
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    /// <summary>Kestrel's own folders, never scanned or watched even inside the root.</summary>
    private List<string> OwnFolders() => new() { _settings.CacheDir, AppPaths.Data };

    /// <summary>Reads the files under the root from the database into memory, works out each folder's counts and cover, and
    /// queues the thumbnails that are missing.</summary>
    private void LoadModel()
    {
        var list = _db.FilesUnder(_root);
        _files.Clear(); _byFolder.Clear();
        foreach (var f in list)
        {
            _files[f.Id] = f;
            if (!_byFolder.TryGetValue(f.Folder, out var l)) _byFolder[f.Folder] = l = new List<FileRec>();
            l.Add(f);
        }
        foreach (var l in _byFolder.Values) l.Sort((a, b) => NaturalComparer.Instance.Compare(a.Name, b.Name));

        // counts, sizes and covers, added up into every folder above each file
        var stats = new Dictionary<string, FolderInfo>(StringComparer.OrdinalIgnoreCase);
        foreach (var folder in _byFolder.Keys.OrderBy(k => k, NaturalComparer.Instance))
        {
            var files = _byFolder[folder];
            long size = files.Sum(f => f.Size);
            string? d = folder;
            while (d is not null && d.Length >= _root.Length)
            {
                if (!stats.TryGetValue(d, out var s)) stats[d] = s = new FolderInfo { Path = d, Name = Path.GetFileName(d) };
                s.Files += files.Count; s.Size += size;
                if (s.CoverId < 0 && files.Count > 0) s.CoverId = files[0].Id;
                if (string.Equals(d, _root, StringComparison.OrdinalIgnoreCase)) break;
                d = Path.GetDirectoryName(d);
            }
        }
        _folderStats = stats;

        // thumbnails still to make (or whose file in the cache has gone)
        var need = list.Where(f => f.Thumb == 0 || (f.Thumb == 1 && !_cache.Has(f.Id))).ToList();
        if (need.Count > 0) _thumbs.Add(need);
        // and any thumbnails of files Kestrel no longer knows (once per root)
        if (_pruned) return;
        _pruned = true;
        Task.Run(() =>
        {
            try
            {
                var keep = _db.AllIds();
                int n = _cache.Prune(keep);
                if (n > 0) AppLog.Info($"Removed {n:N0} thumbnails of files that are gone.");
            }
            catch { }
        });
    }

    private bool _pruned;

    private void ThumbMade(long id, int w, int h, double dur, long taken)
    {
        if (!_files.TryGetValue(id, out var f)) return;
        bool shape = f.W != w || f.H != h;
        f.W = w; f.H = h; f.Thumb = 1; if (dur > 0) f.Duration = dur; if (taken > 0) f.Taken = taken;
        _images.Forget(id);
        if (shape && IsShown(id)) _shapeDirty = true;
        View.InvalidateVisual();
    }

    private bool _shapeDirty;
    private bool IsShown(long id) => _place.Section == "All" || (_files.TryGetValue(id, out var f) && string.Equals(f.Folder, _place.Folder, StringComparison.OrdinalIgnoreCase));

    // ---- showing a place ----

    private void ShowPlace(Place place, bool keepPosition)
    {
        // remember where the last place was scrolled to
        _placeState[_place] = (View.Offset, View.SelectedIndex);
        bool samePlace = place == _place;
        _place = place;
        if (place.Section == "Folders") _lastFolder = place.Folder;
        LoadTags();
        var items = new List<GridEntry>();
        if (place.Section == "Folders")
        {
            foreach (var dir in SubfoldersOf(place.Folder))
            {
                var info = _folderStats.TryGetValue(dir, out var s) ? s : new FolderInfo { Path = dir, Name = Path.GetFileName(dir) };
                try { info.Subfolders = Directory.EnumerateDirectories(dir).Count(); } catch { }
                items.Add(new GridEntry { Folder = info });
            }
        }
        var files = QueryFiles();
        foreach (var f in files) items.Add(new GridEntry { File = f });
        View.AnyTicked = _ticked.Count > 0;
        View.SetItems(items, keepPosition && samePlace);
        if (!samePlace && _placeState.TryGetValue(place, out var st)) { View.Offset = st.offset; View.SelectedIndex = st.selected; }
        else if (!samePlace) View.SelectedIndex = items.Count > 0 ? 0 : -1;

        // the files on screen get their thumbnails first
        _thumbs.Prioritise(files.Take(400).Select(f => f.Id).Concat(items.Where(i => i.IsFolder).Select(i => i.Folder!.CoverId)));

        ScreenText.Text = place.Section == "All" ? "All" : (string.Equals(place.Folder, _root, StringComparison.OrdinalIgnoreCase) ? "Folders" : Path.GetFileName(place.Folder));
        UpdateCrumbs();
        UpdateCount();
        UpdateTagKeys();
        UpdateQueryBar();
        if (items.Count == 0 && Query.Filtering && PlaceFiles().Count > 0)
            ShowEmpty("\uE71C", $"None of the {PlaceFiles().Count:N0} files here match the filters.", ("Clear filters", () => { Query.ClearFilters(); ApplyQuery(); }, true));
        else if (items.Count == 0)
            ShowEmpty("\uE8B7", place.Section == "All" ? "There are no pictures or videos under the root folder yet." : "This folder has no pictures, videos or folders.");
        else HideEmpty();
        BackBtn.IsEnabled = _history.CanBack; FwdBtn.IsEnabled = _history.CanForward;
        UpBtn.IsEnabled = place.Section == "Folders" && !string.Equals(place.Folder, _root, StringComparison.OrdinalIgnoreCase);
    }

    private IEnumerable<string> SubfoldersOf(string folder)
    {
        try
        {
            var opts = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.System | FileAttributes.Hidden };
            return Directory.EnumerateDirectories(folder, "*", opts).OrderBy(d => Path.GetFileName(d), NaturalComparer.Instance).ToList();
        }
        catch { return Array.Empty<string>(); }
    }

    private void Go(Place place)
    {
        if (place == _place) return;
        _history.Go(place);
        ShowPlace(place, false);
    }

    private void OpenFolder(string path) => Go(new Place("Folders", path));

    private void OnBack(object? s, RoutedEventArgs? e) { if (_history.Back() is { } p) ShowPlace(p, false); }
    private void OnForward(object? s, RoutedEventArgs? e) { if (_history.Forward() is { } p) ShowPlace(p, false); }
    private void OnUp(object? s, RoutedEventArgs? e)
    {
        if (_place.Section != "Folders" || string.Equals(_place.Folder, _root, StringComparison.OrdinalIgnoreCase)) return;
        string from = _place.Folder;
        if (Path.GetDirectoryName(_place.Folder) is { } up)
        {
            OpenFolder(up);
            // choose the folder we came from
            for (int i = 0; i < View.FolderCount; i++)
                if (string.Equals(View.Items[i].Folder!.Path, from, StringComparison.OrdinalIgnoreCase)) { View.SelectedIndex = i; View.Reveal(i); break; }
        }
    }

    private void OnSection(object sender, RoutedEventArgs e)
    {
        if (_db is null || !IsLoaded) return;
        if (sender == SecAll) Go(new Place("All", ""));
        else
        {
            // back to the last folder looked at
            if (_place.Section == "Folders") return;
            Go(new Place("Folders", Directory.Exists(_lastFolder) ? _lastFolder : _root));
        }
    }

    private string _lastFolder = "";

    private void UpdateCrumbs()
    {
        Crumbs.Children.Clear();
        if (SecFolders.IsChecked != (_place.Section == "Folders")) { SecFolders.IsChecked = _place.Section == "Folders"; SecAll.IsChecked = _place.Section == "All"; }
        if (_place.Section == "All") { Crumbs.Children.Add(Crumb(Path.GetFileName(_root.TrimEnd('\\')) is { Length: > 0 } n ? n : _root, null, false)); Crumbs.Children.Add(Sep()); Crumbs.Children.Add(Crumb("Everything", null, true)); return; }
        var parts = new List<string>();
        for (string? d = _place.Folder; d is not null && d.Length >= _root.Length; d = Path.GetDirectoryName(d))
        {
            parts.Insert(0, d);
            if (string.Equals(d, _root, StringComparison.OrdinalIgnoreCase)) break;
        }
        if (parts.Count == 0) parts.Add(_root);
        for (int i = 0; i < parts.Count; i++)
        {
            if (i > 0) Crumbs.Children.Add(Sep());
            string name = i == 0 ? _root : Path.GetFileName(parts[i]);
            string target = parts[i];
            Crumbs.Children.Add(Crumb(name, i == parts.Count - 1 ? null : () => OpenFolder(target), i == parts.Count - 1));
        }
    }

    private static TextBlock Sep() => new() { Text = "", FontFamily = (FontFamily)Application.Current.Resources["IconFont"], FontSize = 10, Foreground = (Brush)Application.Current.Resources["Faint"], VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 1, 4, 0) };

    private static FrameworkElement Crumb(string text, Action? click, bool current)
    {
        if (click is null)
            return new TextBlock { Text = text, FontWeight = current ? FontWeights.SemiBold : FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 320 };
        var b = new Button { Content = text, Style = (Style)Application.Current.Resources["Ghost"], Padding = new Thickness(6, 0, 6, 0), MaxWidth = 260, ToolTip = "Open this folder" };
        b.Click += (_, _) => click();
        return b;
    }

    private void UpdateCount()
    {
        int files = View.Items.Count - View.FolderCount, all = PlaceFiles().Count;
        string t = files == all ? Human.Count(files, "file", "files") : $"{files:N0} of {Human.Count(all, "file", "files")}";
        if (View.FolderCount > 0) t = Human.Count(View.FolderCount, "folder", "folders") + " · " + t;
        if (_ticked.Count > 0) t += $" · {_ticked.Count:N0} ticked";
        CountText.Text = t;
    }

    // ---- empty states ----

    private void ShowEmpty(string glyph, string text, params (string label, Action act, bool primary)[] buttons)
    {
        EmptyIcon.Text = glyph; EmptyText.Text = text;
        EmptyButtons.Children.Clear();
        foreach (var (label, act, primary) in buttons)
        {
            var b = new Button { Content = label, Margin = new Thickness(4, 0, 4, 0) };
            if (primary) b.Style = (Style)FindResource("Primary");
            b.Click += (_, _) => act();
            EmptyButtons.Children.Add(b);
        }
        Empty.Visibility = Visibility.Visible;
    }

    private void HideEmpty() => Empty.Visibility = Visibility.Collapsed;

    // ---- tiles ----

    private void OnTileClick(int i, ModifierKeys mods)
    {
        var entry = View.Items[i];
        if (entry.Folder is { } fo) { if (mods == ModifierKeys.None) OpenFolder(fo.Path); else View.SelectedIndex = i; return; }
        var f = entry.File!;
        if (mods.HasFlag(ModifierKeys.Shift) && _tickAnchor >= 0) TickRange(_tickAnchor, i);
        else if (mods.HasFlag(ModifierKeys.Control)) Tick(i);
        View.SelectedIndex = i;
        if (!mods.HasFlag(ModifierKeys.Control) && !mods.HasFlag(ModifierKeys.Shift)) _tickAnchor = i;
        _ = f;
        ChosenChanged();
    }

    private void OnActivated(int i)
    {
        var entry = View.Items[i];
        if (entry.Folder is { } fo) { OpenFolder(fo.Path); return; }
        OpenViewer(i);
    }

    private void OnTileContext(int i)
    {
        View.SelectedIndex = i;
        var entry = View.Items[i];
        var menu = new ContextMenu();
        if (entry.Folder is { } fo)
        {
            Add(menu, "Open", () => OpenFolder(fo.Path));
            Add(menu, "Rename…", () => RenameFolder(fo));
            Add(menu, "Show in Explorer", () => ShowInExplorer(fo.Path, true));
            Add(menu, "Copy path", () => Clipboard.SetText(fo.Path));
            menu.Items.Add(new Separator());
            Add(menu, "Send to the Recycle Bin…", () => DeleteFolder(fo));
        }
        else
        {
            var f = entry.File!;
            // right-clicking a file that isn't ticked acts on that file alone
            if (_ticked.Count > 0 && !_ticked.Contains(f.Id)) ClearTicks();
            int n = Targets().Count;
            string them = n > 1 ? $" ({n:N0} files)" : "";
            Add(menu, "Open in the viewer\tEnter", () => OpenViewer(i));
            Add(menu, "Open in its Windows program", () => OpenExternally(f));
            menu.Items.Add(new Separator());
            Add(menu, "Copy" + them + "\tCtrl+C", () => CopyTargets(false));
            Add(menu, "Cut" + them + "\tCtrl+X", () => CopyTargets(true));
            if (_place.Section == "Folders") Add(menu, "Paste here\tCtrl+V", Paste);
            Add(menu, "Copy to…" + them, () => CopyOrMoveTo(false));
            Add(menu, "Move to…" + them, () => CopyOrMoveTo(true));
            if (n == 1) Add(menu, "Rename…\tF2", RenameChosen);
            menu.Items.Add(new Separator());
            Add(menu, "Show in Explorer", () => ShowInExplorer(f.Path, false));
            Add(menu, "Copy path", () => Clipboard.SetText(f.Path));
            menu.Items.Add(new Separator());
            Add(menu, "Send to the Recycle Bin" + them + "\tDelete", DeleteTargets);
        }
        menu.PlacementTarget = View; menu.IsOpen = true;
    }

    private static void Add(ContextMenu m, string header, Action act)
    {
        var parts = header.Split('\t');
        var item = new MenuItem { Header = parts[0], InputGestureText = parts.Length > 1 ? parts[1] : "" };
        item.Click += (_, _) => act();
        m.Items.Add(item);
    }

    private static void ShowInExplorer(string path, bool folder)
    {
        try { System.Diagnostics.Process.Start("explorer.exe", folder ? $"\"{path}\"" : $"/select,\"{path}\""); } catch { }
    }

    // ---- ticking ----

    private void Tick(int i)
    {
        if (View.Items[i].File is not { } f) return;
        if (!_ticked.Remove(f.Id)) _ticked.Add(f.Id);
        _tickAnchor = i;
        TicksChanged();
    }

    private void TickRange(int a, int b)
    {
        for (int k = Math.Min(a, b); k <= Math.Max(a, b); k++) if (View.Items[k].File is { } f) _ticked.Add(f.Id);
        TicksChanged();
    }

    private void TickAll()
    {
        foreach (var e in View.Items) if (e.File is { } f) _ticked.Add(f.Id);
        TicksChanged();
    }

    private void ClearTicks() { if (_ticked.Count == 0) return; _ticked.Clear(); TicksChanged(); }

    private void TicksChanged() { View.AnyTicked = _ticked.Count > 0; View.InvalidateVisual(); UpdateCount(); }

    /// <summary>The files an action applies to: the ticked ones, or else the chosen one.</summary>
    private List<FileRec> Targets()
    {
        if (_ticked.Count > 0) return _ticked.Select(id => _files.TryGetValue(id, out var f) ? f : null).Where(f => f is not null).Cast<FileRec>().ToList();
        int s = View.SelectedIndex;
        return s >= 0 && s < View.Items.Count && View.Items[s].File is { } one ? new List<FileRec> { one } : new List<FileRec>();
    }

    // ---- grid look ----

    private void OnLayout(object sender, RoutedEventArgs e)
    {
        string mode = sender == LayRows ? "Rows" : sender == LayGrid ? "Grid" : "Masonry";
        View.Mode = mode;
        if (_settings is not null && _settings.Layout != mode) { _settings.Layout = mode; _settings.Save(); }
    }

    private void OnSizeSlider(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (View is null || _settings is null) return;
        View.TileSize = e.NewValue;
        _settings.TileSize = View.TileSize; _settings.Save();
    }

    private void SyncScrollBar()
    {
        _syncingBar = true;
        Scroll.Maximum = View.MaxOffset;
        Scroll.ViewportSize = View.ActualHeight;
        Scroll.LargeChange = View.ActualHeight * 0.9;
        Scroll.SmallChange = 80;
        Scroll.Value = View.Offset;
        Scroll.Visibility = View.MaxOffset > 1 ? Visibility.Visible : Visibility.Collapsed;
        _syncingBar = false;
    }

    private bool _syncingBar;
    private void OnScrollBar(object sender, RoutedPropertyChangedEventArgs<double> e) { if (!_syncingBar) View.Offset = e.NewValue; }

    // ---- choosing the root ----

    private void OnChangeRoot(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "Choose the folder Kestrel works in", Multiselect = false };
        if (Directory.Exists(_root)) dlg.InitialDirectory = _root;
        if (dlg.ShowDialog(this) != true) return;
        _settings.RootFolder = dlg.FolderName; _settings.Save();
        AppLog.Info("Root folder is now " + dlg.FolderName);
        OpenRoot(dlg.FolderName);
    }

    // ---- window ----

    private void RestoreWindow()
    {
        if (_settings.WinLeft is double left && _settings.WinTop is double top && !double.IsNaN(left) && !double.IsNaN(top))
        {
            var r = new Rect(left, top, _settings.WinWidth, _settings.WinHeight);
            if (r.IntersectsWith(new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight)))
            {
                WindowStartupLocation = WindowStartupLocation.Manual;
                Left = r.Left; Top = r.Top;
            }
        }
        Width = Math.Max(MinWidth, _settings.WinWidth); Height = Math.Max(MinHeight, _settings.WinHeight);
        if (_settings.WinMax) WindowState = WindowState.Maximized;
    }

    private void OnStateChanged(object? sender, EventArgs e)
    {
        MaxBtn.Content = WindowState == WindowState.Maximized ? "" : "";
        // a maximised borderless window hangs over the screen edge by the resize border: keep the content inside
        Frame.Margin = WindowState == WindowState.Maximized && !_fullScreen ? new Thickness(7) : new Thickness(0);
    }

    private void OnMinimize(object s, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void OnMaximize(object s, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void OnCloseClick(object s, RoutedEventArgs e) => Close();

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (!_fullScreen)
        {
            _settings.WinMax = WindowState == WindowState.Maximized;
            var b = RestoreBounds;
            if (!b.IsEmpty) { _settings.WinLeft = b.Left; _settings.WinTop = b.Top; _settings.WinWidth = b.Width; _settings.WinHeight = b.Height; }
        }
        _settings.UncleanExits = 0;
        _settings.Save();
        _watcher?.Dispose();
        _thumbs.Dispose();
        try { _vVideo?.Dispose(); _preview?.Dispose(); AudioDevice.Stop(); } catch { }
        AppLog.Info("Kestrel closed.");
    }

    private bool _fullScreen;
    private WindowState _beforeFull;

    private void ToggleFullScreen()
    {
        _fullScreen = !_fullScreen;
        if (_fullScreen)
        {
            _beforeFull = WindowState;
            TitleBar.Visibility = Visibility.Collapsed;
            Chrome.CaptionHeight = 0;
            WindowState = WindowState.Normal;
            WindowStyle = WindowStyle.None;
            WindowState = WindowState.Maximized;
            Frame.Margin = new Thickness(0);
        }
        else
        {
            TitleBar.Visibility = Visibility.Visible;
            Chrome.CaptionHeight = 32;
            WindowState = WindowState.Normal;
            WindowStyle = WindowStyle.SingleBorderWindow;
            WindowState = _beforeFull;
        }
        OnStateChanged(null, EventArgs.Empty);
    }

    private bool _panelsHidden;
    private void TogglePanels()
    {
        _panelsHidden = !_panelsHidden;
        var v = _panelsHidden ? Visibility.Collapsed : Visibility.Visible;
        TopBar.Visibility = v; StatusBar.Visibility = v;
    }
}
