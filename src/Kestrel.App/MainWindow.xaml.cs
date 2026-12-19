using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Kestrel.Core;
using Kestrel.Data;
using Kestrel.App.Phone;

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
    private Dictionary<long, FileRec> _files = new();
    private Dictionary<string, List<FileRec>> _byFolder = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, FolderInfo> _folderStats = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Each folder's subfolders (in name order), read in the background so opening a folder never waits for the disk.</summary>
    private Dictionary<string, List<string>> _children = new(StringComparer.OrdinalIgnoreCase);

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
        // the taskbar's icon: set from the picture too, so it shows even where an .ico frame can't be read
        try { Icon = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Assets/kestrel.png")); } catch { }
        _settings = AppSettings.Load();
        _settings.UncleanExits++;
        _settings.Save();
        _db = new Db(AppPaths.Database);
        _cache = new ThumbCache(_settings.CacheDir);
        // two at most: the pictures and their thumbnails usually share one hard drive, and the window needs it too
        _thumbs = new ThumbWorker(_db, _cache, Math.Clamp(Environment.ProcessorCount / 4, 1, 2));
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
        VersionText.Text = App.Version;
        Loaded += (_, _) => { if (!App.SelfTest) _ = CheckForUpdate(quiet: true); };
        Loaded += (_, _) => { Phones.Load(); Phones.Changed += () => Dispatcher.BeginInvoke(() => { if (SettingsOpen && _settingsWin?.Title == "Settings") RefreshPhoneSection(); }); StartPhoneServer(); };
        Loaded += (_, _) => { OnStateChanged(null, EventArgs.Empty); Dispatcher.BeginInvoke(DispatcherPriority.Background, () => OnStateChanged(null, EventArgs.Empty)); OpenRoot(_settings.RootFolder); View.Focus(); };
        SourceInitialized += (_, _) => OnStateChanged(null, EventArgs.Empty);
        LocationChanged += (_, _) => { if (WindowState == WindowState.Maximized) OnStateChanged(null, EventArgs.Empty); };
        // the drive is the owner's first: thumbnails stand back while they click, type or scroll
        PreviewMouseDown += (_, _) => _thumbs.Hold(800);
        PreviewMouseWheel += (_, _) => _thumbs.Hold(800);
        PreviewKeyDown += (_, _) => _thumbs.Hold(800);
    }

    // ---- the root folder ----

    private void OpenRoot(string root)
    {
        _watcher?.Dispose(); _watcher = null;
        _thumbs.Clear();
        _files = new(); _byFolder = new(StringComparer.OrdinalIgnoreCase); _folderStats = new(StringComparer.OrdinalIgnoreCase); _children = new(StringComparer.OrdinalIgnoreCase);
        _ticked.Clear(); _placeState.Clear(); _history.Clear(); _queries.Clear();
        _images.Clear();
        CloseViewer(); StopPreview();
        _root = root.TrimEnd('\\', '/');
        _pruned = false;
        Bump();
        _rootGen++;
        if (_root.Length == 2 && _root[1] == ':') _root += "\\";
        _rootOk = Directory.Exists(_root);
        _place = new Place("Folders", _root);
        _history.Go(_place);
        if (!_rootOk)
        {
            AppLog.Warn($"The folder {_root} can't be reached.");
            View.SetItems(new(), false);
            ShowEmpty("\uE7BA", $"{_root} can't be reached. If it's on a drive that isn't connected, connect it and choose Retry; or choose another folder.",
                ("Retry", () => OpenRoot(_root), true), ("Choose another folder…", () => OnChangeRoot(this, new RoutedEventArgs()), false));
            UpdateCrumbs();
            return;
        }
        ShowPlace(_place, false);
        // what's already known shows as soon as it's read (in the background), then the disk is looked at
        string r = _root; int gen = _rootGen;
        Task.Run(() => BuildModel(r, checkCache: true)).ContinueWith(t =>
        {
            if (gen != _rootGen) return;
            if (t.Exception is { } ex) { AppLog.Error("Reading what Kestrel knows failed: " + ex.InnerException?.Message); return; }
            ApplyModel(t.Result);
            ShowPlace(_place, true);
        }, TaskScheduler.FromCurrentSynchronizationContext());
        Rescan(null, first: true);
        try
        {
            _watcher = new Watcher(_root, OwnFolders());
            _watcher.Changed += scopes => Dispatcher.BeginInvoke(() => Rescan(scopes));
        }
        catch (Exception e) { AppLog.Warn($"Kestrel can't watch {_root} for changes ({e.Message}); it looks again each time it starts."); }
    }

    private int _rootGen;
    private List<(string dir, bool deep)>? _pendingScopes;
    private bool _pendingFull, _pendingAny;

    /// <summary>Looks at the disk in the background and brings the database in line: only <paramref name="scopes"/> (the folders
    /// that changed), or everything under the root when null. Then the files shown are brought up to date.</summary>
    private void Rescan(List<(string dir, bool deep)>? scopes, bool first = false, bool force = false)
    {
        if (!_rootOk) return;
        if (Interlocked.Exchange(ref _scanning, 1) == 1)
        {
            // one scan at a time; what's asked for meanwhile is gathered into the next
            _pendingAny = true;
            if (scopes is null) _pendingFull = true; else (_pendingScopes ??= new()).AddRange(scopes);
            return;
        }
        string root = _root; int gen = _rootGen;
        var job = first ? new JobProgress("Looking at files", 0) { Current = root } : null;
        _scanJob = job;
        var own = OwnFolders();
        Task.Run(() =>
        {
            try
            {
                var res = Scanner.Sync(_db, root, FileIdProviders.Default, CancellationToken.None, n => { if (job is not null) { job.Current = $"{n:N0} found so far"; job.Step(500); } }, own, scopes);
                // files changed, or a folder came, went or was renamed: the window's picture of things is read again
                Model? m = first || force || res.Any || scopes is null || scopes.Any(x => x.deep) ? BuildModel(root, checkCache: false) : null;
                return (res, m, (Exception?)null);
            }
            catch (Exception e) { return ((ScanResult?)null, (Model?)null, e); }
        }).ContinueWith(t =>
        {
            var (res, model, err) = t.Result;
            _scanJob = null; job?.Finish();
            Interlocked.Exchange(ref _scanning, 0);
            if (gen != _rootGen) return;
            if (err is not null)
            {
                AppLog.Error($"Looking at {root} failed: {err.Message}");
                if (!Directory.Exists(root)) { OpenRoot(root); return; }
            }
            else if (res is not null)
            {
                foreach (long id in res.RemovedIds) { _cache.Delete(id); _images.Forget(id); _thumbs.Forget(id); _ticked.Remove(id); }
                foreach (long id in res.ChangedIds) { _cache.Delete(id); _images.Forget(id); }
                if (first || res.Any) AppLog.Info($"{(scopes is null ? root : string.Join(", ", scopes.Select(x => x.dir).Distinct().Take(4)))}: {res}");
                foreach (var e in res.Errors.Take(20)) AppLog.Warn(e);
                if (model is not null) { ApplyModel(model); if (ViewerOpen) ViewerFilesChanged(); ShowPlace(_place, true); }
            }
            if (_pendingAny)
            {
                force = false;
                var next = _pendingFull ? null : _pendingScopes;
                _pendingAny = false; _pendingFull = false; _pendingScopes = null;
                Rescan(next);
            }
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    /// <summary>Kestrel's own folders, never scanned or watched even inside the root.</summary>
    private List<string> OwnFolders() => new() { _settings.CacheDir, AppPaths.Data };

    /// <summary>Everything the window needs about the files under the root, worked out away from the window.</summary>
    private sealed class Model
    {
        public Dictionary<long, FileRec> Files = new();
        public Dictionary<string, List<FileRec>> ByFolder = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, FolderInfo> Stats = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, List<string>> Children = new(StringComparer.OrdinalIgnoreCase);
        public List<FileRec> Need = new();
        public bool CacheChecked;
    }

    /// <summary>Reads the files under the root from the database, each folder's subfolders from the disk, works out each
    /// folder's counts and cover, and which thumbnails are missing. Runs in the background.</summary>
    private Model BuildModel(string root, bool checkCache)
    {
        var m = new Model();
        var list = _db.FilesUnder(root);
        foreach (var f in list)
        {
            m.Files[f.Id] = f;
            if (!m.ByFolder.TryGetValue(f.Folder, out var l)) m.ByFolder[f.Folder] = l = new List<FileRec>();
            l.Add(f);
        }
        foreach (var l in m.ByFolder.Values) l.Sort((a, b) => NaturalComparer.Instance.Compare(a.Name, b.Name));

        // the folder tree
        var own = OwnFolders().Select(d => d.TrimEnd('\\') + "\\").ToList();
        var opts = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.System | FileAttributes.Hidden };
        try
        {
            foreach (var dir in Directory.EnumerateDirectories(root, "*", opts))
            {
                if (own.Any(o => (dir + "\\").StartsWith(o, StringComparison.OrdinalIgnoreCase))) continue;
                string parent = Path.GetDirectoryName(dir) ?? root;
                if (!m.Children.TryGetValue(parent, out var c)) m.Children[parent] = c = new List<string>();
                c.Add(dir);
            }
        }
        catch (Exception e) { AppLog.Warn($"Couldn't read the folders under {root}: {e.Message}"); }
        foreach (var c in m.Children.Values) c.Sort((a, b) => NaturalComparer.Instance.Compare(Path.GetFileName(a), Path.GetFileName(b)));

        // counts, sizes and covers, added up into every folder above each file
        foreach (var folder in m.ByFolder.Keys.OrderBy(k => k, NaturalComparer.Instance))
        {
            var files = m.ByFolder[folder];
            long size = files.Sum(f => f.Size);
            string? d = folder;
            while (d is not null && d.Length >= root.Length)
            {
                if (!m.Stats.TryGetValue(d, out var st)) m.Stats[d] = st = new FolderInfo { Path = d, Name = Path.GetFileName(d) };
                st.Files += files.Count; st.Size += size;
                if (st.CoverId < 0 && files.Count > 0) st.CoverId = files[0].Id;
                if (string.Equals(d, root, StringComparison.OrdinalIgnoreCase)) break;
                d = Path.GetDirectoryName(d);
            }
        }
        foreach (var (dir, kids) in m.Children)
            if (m.Stats.TryGetValue(dir, out var st)) st.Subfolders = kids.Count;

        // thumbnails still to make; on opening, also any whose file in the cache has gone (one look at the cache folder)
        HashSet<long>? have = checkCache ? _cache.AllIds() : null;
        m.CacheChecked = checkCache;
        foreach (var f in list)
            if (f.Thumb == 0 || (have is not null && f.Thumb == 1 && !have.Contains(f.Id))) m.Need.Add(f);
        return m;
    }

    /// <summary>Puts a freshly read model in place, keeping what the window learned since it was read.</summary>
    private void ApplyModel(Model m)
    {
        foreach (var (id, f) in m.Files)
        {
            if (!_files.TryGetValue(id, out var old)) continue;
            // a thumbnail made (or a level set) while the database was being read
            if (f.Thumb == 0 && old.Thumb != 0 && old.Size == f.Size && old.Mtime == f.Mtime) { f.Thumb = old.Thumb; f.W = old.W; f.H = old.H; f.Duration = old.Duration; f.Taken = old.Taken; }
            f.Level = old.Level;
        }
        _files = m.Files; _byFolder = m.ByFolder; _folderStats = m.Stats; _children = m.Children;
        Bump();
        _ticked.RemoveWhere(id => !_files.ContainsKey(id));
        var need = m.Need.Where(f => f.Thumb != 1 || m.CacheChecked).ToList();
        if (need.Count > 0) _thumbs.Add(need);
        // and thumbnails of files Kestrel no longer knows (once per root)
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
        // ticks belong to the place they were made in
        if (!samePlace && _ticked.Count > 0) { _ticked.Clear(); _tickAnchor = -1; }
        _place = place;
        if (place.Section == "Folders") _lastFolder = place.Folder;
        LoadTags();
        var items = new List<GridEntry>();
        if (place.Section == "Folders")
        {
            foreach (var dir in SubfoldersOf(place.Folder))
            {
                var info = _folderStats.TryGetValue(dir, out var s) ? s : new FolderInfo { Path = dir, Name = Path.GetFileName(dir), Subfolders = _children.TryGetValue(dir, out var k) ? k.Count : 0 };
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
        if (_children.TryGetValue(folder, out var kids)) return kids;
        if (_children.Count > 0) return Array.Empty<string>();      // the tree is known: this folder has none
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
        // only ticked files that are shown here now (one moved away meanwhile is left out)
        if (_ticked.Count > 0) return View.Items.Where(e => e.File is { } f && _ticked.Contains(f.Id)).Select(e => e.File!).ToList();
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
        // a maximised borderless window hangs over the screen's edges: keep the content exactly inside, so the window buttons
        // reach the very corner (throw the mouse into the top right and click to close), with no resize border there
        bool max = WindowState == WindowState.Maximized && !_fullScreen;
        Frame.Margin = max ? Overhang() : new Thickness(0);
        Chrome.ResizeBorderThickness = max || _fullScreen ? new Thickness(0) : new Thickness(6);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr mon, ref MONITORINFO mi);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out RECT r);
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] private struct RECT { public int L, T, R, B; }
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] private struct MONITORINFO { public int cbSize; public RECT Monitor, Work; public uint Flags; }

    /// <summary>How far the maximised window reaches past the screen's work area on each side, in the window's units.</summary>
    private Thickness Overhang()
    {
        try
        {
            var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero || !GetWindowRect(hwnd, out var w)) return new Thickness(7);
            var mi = new MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<MONITORINFO>() };
            if (!GetMonitorInfo(MonitorFromWindow(hwnd, 2), ref mi)) return new Thickness(7);
            var dpi = VisualTreeHelper.GetDpi(this);
            double sx = dpi.DpiScaleX, sy = dpi.DpiScaleY;
            return new Thickness(Math.Max(0, mi.Work.L - w.L) / sx, Math.Max(0, mi.Work.T - w.T) / sy, Math.Max(0, w.R - mi.Work.R) / sx, Math.Max(0, w.B - mi.Work.B) / sy);
        }
        catch { return new Thickness(7); }
    }

    // ---- a newer version ----

    private Updates.Release? _update;

    /// <summary>Asks GitHub for the latest release. Quiet (at startup) only shows the button when there's a newer one.</summary>
    private async Task CheckForUpdate(bool quiet)
    {
        if (quiet) await Task.Delay(2500);
        var r = await Updates.Latest();
        if (r is null) { if (!quiet) Toast("GitHub couldn't be reached to check for a new version. Is the internet on?", true); return; }
        if (Updates.IsNewer(r))
        {
            _update = r;
            UpdateBtn.Content = $"Update to {r.Tag}";
            UpdateBtn.ToolTip = $"You have {App.Version}. {r.Tag} is out: this opens its download page.";
            UpdateBtn.Visibility = Visibility.Visible;
            AppLog.Info($"{r.Tag} is out (this is {App.Version}).");
            Toast($"Kestrel {r.Tag} is out. Update in the title bar opens its download page.");
        }
        else
        {
            UpdateBtn.Visibility = Visibility.Collapsed;
            if (!quiet) Toast($"You have the latest version ({App.Version}).");
        }
        if (SettingsOpen && _settingsWin!.Title == "Settings") OpenSettings();
    }

    private void OnUpdateClick(object s, RoutedEventArgs e) => OpenPath(_update?.Page ?? Updates.ReleasesPage);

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
        try { _phone?.Stop().Wait(1500); } catch { }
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
