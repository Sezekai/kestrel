using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Kestrel.Core;
using Kestrel.Data;
using SkiaSharp;

namespace Kestrel.App;

/// <summary>Turns a video player's latest frame into a picture WPF can draw.</summary>
public sealed class FrameSink
{
    private byte[]? _buf;
    private WriteableBitmap? _wb;
    private int _seq = -1;
    public WriteableBitmap? Bitmap => _wb;

    /// <summary>The newest frame (the same bitmap, updated). Null until the first frame.</summary>
    public WriteableBitmap? Update(VideoEngine e)
    {
        if (e.FrameSeq == _seq) return _wb;
        if (!e.CopyFrame(ref _buf, out int w, out int h) || _buf is null || w <= 0 || h <= 0) return _wb;
        _seq = e.FrameSeq;
        if (_wb is null || _wb.PixelWidth != w || _wb.PixelHeight != h) _wb = new WriteableBitmap(w, h, 96, 96, PixelFormats.Bgra32, null);
        _wb.WritePixels(new Int32Rect(0, 0, w, h), _buf, w * 4, 0);
        return _wb;
    }

    public void Reset() { _seq = -1; _wb = null; }
}

/// <summary>
/// The viewer (DESIGN.md's Gallery): one picture, GIF or video with nothing over it, and a 300 px panel on the right with the
/// file's details, its level and tag buttons (lit when on), and the actions. It covers the top bar and the grid; the bottom bar
/// with the tag keys stays. ← → go through the files as the grid shows them (sorted and filtered).
/// </summary>
public partial class MainWindow
{
    private List<FileRec> _vList = new();
    private int _vIndex;
    private ViewerStage? _stage;
    private StackPanel? _vPanel;
    private Border? _vSide, _vControls;
    private VideoEngine? _vVideo;
    private readonly FrameSink _vSink = new();
    private GifFrames? _vGif;
    private VideoTimeline? _vTimeline;
    private TextBlock? _vTime;
    private Button? _vPlay, _vMute;
    private Slider? _vVolume;
    private long _vLoading;
    private readonly Dictionary<long, BitmapSource> _vCache = new();
    private CursorHider? _stageCursor;

    public bool ViewerOpen => ViewerHost.Visibility == Visibility.Visible;
    private FileRec? ViewerFile => ViewerOpen && _vIndex >= 0 && _vIndex < _vList.Count ? _vList[_vIndex] : null;

    private void OpenViewer(int gridIndex)
    {
        var files = View.Items.Where(e => e.File is not null).Select(e => e.File!).ToList();
        var f = View.Items[gridIndex].File;
        if (f is null || files.Count == 0) return;
        _vList = files;
        _vIndex = Math.Max(0, files.IndexOf(f));
        BuildViewer();
        ViewerHost.Visibility = Visibility.Visible;
        CompositionTarget.Rendering -= ViewerTick;
        CompositionTarget.Rendering += ViewerTick;
        StopPreview();
        ShowViewerFile(true);
        Keyboard.Focus(this);
    }

    private void CloseViewer()
    {
        if (!ViewerOpen) return;
        var f = ViewerFile;
        _vVideo?.Stop();
        _vGif?.Clear();
        _vCache.Clear();
        ViewerHost.Visibility = Visibility.Collapsed;
        CompositionTarget.Rendering -= ViewerTick;
        Ticking(true);       // the grid's GIFs carry on
        StatusBar.Visibility = _panelsHidden ? Visibility.Collapsed : Visibility.Visible;
        ScreenText.Text = _place.Section == "All" ? "All" : (string.Equals(_place.Folder, _root, StringComparison.OrdinalIgnoreCase) ? "Folders" : Path.GetFileName(_place.Folder));
        // back on the file you were looking at
        if (f is not null)
            for (int i = 0; i < View.Items.Count; i++)
                if (View.Items[i].File?.Id == f.Id) { View.SelectedIndex = i; View.Reveal(i); break; }
        View.Focus();
    }

    private void BuildViewer()
    {
        if (_stage is not null) { ApplyViewerPanel(); return; }
        _stage = new ViewerStage();
        _stage.ZoomChanged += () => { if (_vPanel is not null) UpdateZoomText(); };
        _stage.DoubleClicked += () => { if (_stage.Fitted) _stage.Actual(); else _stage.Fit(); };
        _stageCursor = new CursorHider(_stage, _ => ViewerFile is { Kind: MediaKind.Video or MediaKind.Gif });
        _vGif = new GifFrames(() => { }) { Limit = 1, CapSec = 0, BudgetPerGif = 400L << 20, MaxFrames = 3000 };
        _vVideo = new VideoEngine { Loop = _settings.ViewerLoop };
        _vVideo.FailedToPlay += _ => Dispatcher.BeginInvoke(() => Toast($"This video can't be played: {_vVideo.Error}.", true));

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var left = new Grid();
        left.RowDefinitions.Add(new RowDefinition());
        left.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        left.Children.Add(_stage);

        // video controls, under the picture (never over it)
        _vPlay = Ui.IconBtn("", () => _vVideo?.TogglePause(), "Play or pause (Space)");
        _vTime = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 10, 0), Foreground = Ui.R("Sec"), Width = 96 };
        Typography.SetNumeralAlignment(_vTime, FontNumeralAlignment.Tabular);
        _vTimeline = new VideoTimeline { Height = 28, VerticalAlignment = VerticalAlignment.Center };
        _vTimeline.Source = () => _vVideo is { FileId: >= 0 } v && v.LengthSec > 0 ? (v.PositionSec / v.LengthSec, v.LengthSec) : (0, 0);
        _vTimeline.SeekTo += (frac, final) => { if (_vVideo is { LengthSec: > 0 } v) { if (final) v.EndScrub(frac * v.LengthSec); else { if (!v.Scrubbing) v.BeginScrub(); v.Seek(frac * v.LengthSec); } } };
        _vMute = Ui.IconBtn("", () => SetMuted(!_settings.ViewerMuted), "Sound on or off (M)");
        _vVolume = new Slider { Width = 90, Minimum = 0, Maximum = 100, Value = _settings.Volume, VerticalAlignment = VerticalAlignment.Center, IsTabStop = false, ToolTip = "Volume (↑ ↓ while a video plays)" };
        _vVolume.ValueChanged += (_, e) => { _settings.Volume = (int)e.NewValue; if (_vVideo is not null) _vVideo.Volume = _settings.Volume; _settings.Save(); };
        var loop = new ToggleButton { Style = Ui.S("ToggleIcon"), Content = "", IsChecked = _settings.ViewerLoop, ToolTip = "Play again from the start when it ends" };
        loop.Click += (_, _) => { _settings.ViewerLoop = loop.IsChecked == true; if (_vVideo is not null) _vVideo.Loop = _settings.ViewerLoop; _settings.Save(); };
        var bar = new DockPanel { Margin = new Thickness(10, 4, 10, 4) };
        DockPanel.SetDock(_vPlay, Dock.Left); bar.Children.Add(_vPlay);
        DockPanel.SetDock(_vTime, Dock.Left); bar.Children.Add(_vTime);
        DockPanel.SetDock(_vVolume, Dock.Right); bar.Children.Add(_vVolume);
        DockPanel.SetDock(_vMute, Dock.Right); bar.Children.Add(_vMute);
        DockPanel.SetDock(loop, Dock.Right); bar.Children.Add(loop);
        bar.Children.Add(_vTimeline);
        _vControls = new Border { Child = bar, Background = Ui.R("Panel"), BorderBrush = Ui.R("Line"), BorderThickness = new Thickness(0, 1, 0, 0), Visibility = Visibility.Collapsed };
        Grid.SetRow(_vControls, 1);
        left.Children.Add(_vControls);
        grid.Children.Add(left);

        _vPanel = new StackPanel { Margin = new Thickness(14, 12, 14, 16) };
        _vSide = new Border
        {
            Width = 300, Background = Ui.R("Panel"), BorderBrush = Ui.R("Line"), BorderThickness = new Thickness(1, 0, 0, 0),
            Child = new ScrollViewer { Content = _vPanel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false },
        };
        Grid.SetColumn(_vSide, 1);
        grid.Children.Add(_vSide);
        ViewerHost.Children.Add(grid);
        ApplyViewerPanel();
    }

    private void ApplyViewerPanel()
    {
        if (_vSide is null) return;
        _vSide.Visibility = _settings.ViewerPanel ? Visibility.Visible : Visibility.Collapsed;
        StatusBar.Visibility = _settings.ViewerPanel && !_panelsHidden ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>H in the viewer: the panel and the bottom bar go, leaving just the picture.</summary>
    private void ToggleViewerPanel() { _settings.ViewerPanel = !_settings.ViewerPanel; _settings.Save(); ApplyViewerPanel(); }

    private void SetMuted(bool muted)
    {
        _settings.ViewerMuted = muted; _settings.Save();
        if (_vVideo is not null) _vVideo.Muted = muted;
        if (_vMute is not null) _vMute.Content = muted ? "" : "";
    }

    private void ViewerGo(int to)
    {
        if (_vList.Count == 0) return;
        to = Math.Clamp(to, 0, _vList.Count - 1);
        if (to == _vIndex) return;
        _vIndex = to;
        ShowViewerFile(true);
    }

    /// <summary>Shows the current file: its thumbnail at once, then the full picture, GIF or video.</summary>
    private void ShowViewerFile(bool resetView)
    {
        var f = ViewerFile;
        if (f is null || _stage is null) { CloseViewer(); return; }
        long token = ++_vLoading;
        _thumbs.Hold(2500);      // the picture comes off the drive first
        _vVideo?.Stop();
        _vSink.Reset();
        _vGif?.Clear();
        ScreenText.Text = f.Name;
        // the thumbnail first, so there's never a blank screen
        _stage.Show(_vCache.TryGetValue(f.Id, out var cached) ? cached : _images.Get(f.Id, ThumbCache.Width), f.W, f.H, resetView);
        _vControls!.Visibility = f.Kind == MediaKind.Video ? Visibility.Visible : Visibility.Collapsed;
        if (f.Kind == MediaKind.Video)
        {
            _vVideo!.Loop = _settings.ViewerLoop;
            _vVideo.Volume = _settings.Volume;
            _vVideo.Play(f.Id, f.Path, 0, _settings.ViewerMuted, 3840, 2160, false, startPaused: !_settings.ViewerAutoplay, srcPixels: (long)f.W * f.H);
            SetMuted(_settings.ViewerMuted);
        }
        else if (f.Kind == MediaKind.Gif && f.W > 0)
            _vGif!.SetWanted(new() { (f.Id, f.Path, f.W, f.H) });
        if (f.Kind != MediaKind.Video && !_vCache.ContainsKey(f.Id))
            LoadFull(f).ContinueWith(t => { if (t.Result is { } bmp && token == _vLoading && ViewerFile?.Id == f.Id) { _vCache[f.Id] = bmp; _stage.Show(bmp, bmp.PixelWidth, bmp.PixelHeight, false); } }, TaskScheduler.FromCurrentSynchronizationContext());
        // the ones either side, ready for ← →
        foreach (int d in new[] { 1, -1 })
        {
            int k = _vIndex + d;
            if (k < 0 || k >= _vList.Count) continue;
            var n = _vList[k];
            if (n.Kind == MediaKind.Video || _vCache.ContainsKey(n.Id)) continue;
            LoadFull(n).ContinueWith(t => { if (t.Result is { } bmp && ViewerOpen && _vList.Skip(Math.Max(0, _vIndex - 2)).Take(5).Any(x => x.Id == n.Id)) _vCache[n.Id] = bmp; }, TaskScheduler.FromCurrentSynchronizationContext());
        }
        // keep only nearby pictures in memory
        var near = _vList.Skip(Math.Max(0, _vIndex - 2)).Take(5).Select(x => x.Id).ToHashSet();
        foreach (var id in _vCache.Keys.Where(id => !near.Contains(id)).ToList()) _vCache.Remove(id);
        RebuildViewerPanel();
        if (f.Kind is MediaKind.Video or MediaKind.Gif) _stageCursor?.Poke(); else _stageCursor?.Show();
    }

    /// <summary>The whole picture, decoded in the background (very large ones at most 8,000 px across).</summary>
    private static Task<BitmapSource?> LoadFull(FileRec f) => Task.Run(() =>
    {
        try
        {
            using var fs = new FileStream(f.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16);
            using var codec = SKCodec.Create(fs);
            if (codec is null) return null;
            int w = codec.Info.Width, h = codec.Info.Height;
            float scale = Math.Min(1f, 8000f / Math.Max(w, h));
            var size = scale < 1 ? codec.GetScaledDimensions(scale) : new SKSizeI(w, h);
            var info = new SKImageInfo(size.Width, size.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
            using var bmp = new SKBitmap(info);
            var r = codec.GetPixels(info, bmp.GetPixels());
            if (r != SKCodecResult.Success && r != SKCodecResult.IncompleteInput)
            {
                if (size.Width == w) return null;
                using var full = SKBitmap.Decode(f.Path);
                if (full is null) return null;
                using var small = full.Resize(info, SKFilterQuality.High);
                if (small is null) return null;
                var b2 = BitmapSource.Create(small.Width, small.Height, 96, 96, PixelFormats.Pbgra32, null, small.GetPixels(), small.ByteCount, small.RowBytes);
                b2.Freeze(); return b2;
            }
            var src = BitmapSource.Create(bmp.Width, bmp.Height, 96, 96, PixelFormats.Pbgra32, null, bmp.GetPixels(), bmp.ByteCount, bmp.RowBytes);
            src.Freeze();
            return src;
        }
        catch (Exception e) { AppLog.Warn($"Couldn't open {f.Path} in the viewer: {e.Message}"); return null; }
    });

    /// <summary>Each frame while the viewer is open: the GIF's or video's newest picture, and the video's time.</summary>
    private void ViewerTick(object? s, EventArgs e)
    {
        if (!ViewerOpen || _stage is null) return;
        var f = ViewerFile;
        if (f is null || f.Kind == MediaKind.Image) return;
        if (f.Kind == MediaKind.Gif && _vGif is not null && _vGif.Due() && _vGif.Frame(f.Id) is { } gf) _stage.Frame(gf);
        if (f.Kind == MediaKind.Video && _vVideo is not null)
        {
            var before = _vSink.Bitmap;
            var wb = _vSink.Update(_vVideo);
            if (wb is not null && wb != before) _stage.Show(wb, f.W > 0 ? f.W : wb.PixelWidth, f.H > 0 ? f.H : wb.PixelHeight, false);
            else if (wb is not null) _stage.InvalidateVisual();
            _vTimeline?.InvalidateVisual();
            if (_vTime is not null) _vTime.Text = $"{Human.Clock(_vVideo.PositionSec)} / {Human.Clock(_vVideo.LengthSec > 0 ? _vVideo.LengthSec : f.Duration)}";
            if (_vPlay is not null) _vPlay.Content = _vVideo.Playing ? "" : "";
        }
    }

    /// <summary>Something about the file changed (level, tags, name): the panel shows it.</summary>
    private void ViewerChanged() { if (ViewerOpen) RebuildViewerPanel(); }

    /// <summary>Files were deleted or moved: the viewer goes on with the next one still here.</summary>
    private void ViewerFilesChanged()
    {
        if (!ViewerOpen) return;
        var cur = ViewerFile;
        int at = _vIndex;
        _vList = _vList.Where(x => _files.ContainsKey(x.Id) && File.Exists(x.Path)).ToList();
        if (_vList.Count == 0) { CloseViewer(); return; }
        int stillAt = cur is null ? -1 : _vList.FindIndex(x => x.Id == cur.Id);
        _vIndex = stillAt >= 0 ? stillAt : Math.Min(at, _vList.Count - 1);
        ShowViewerFile(stillAt < 0);
    }

    private TextBlock? _zoomText;
    private void UpdateZoomText() { if (_zoomText is not null && _stage is not null) _zoomText.Text = _stage.Fitted ? $"Fitted ({_stage.Scale * 100:0}%)" : $"{_stage.Scale * 100:0}%"; }

    private void RebuildViewerPanel()
    {
        var f = ViewerFile;
        if (_vPanel is null || f is null) return;
        var p = _vPanel;
        p.Children.Clear();
        p.Children.Add(new TextBlock { Text = f.Name, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap, FontSize = (double)FindResource("TitleSize") });
        var pos = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
        var tick = new CheckBox { Content = "Ticked", IsChecked = _ticked.Contains(f.Id), Foreground = Ui.R("Text"), ToolTip = "Ctrl+Space", Focusable = false };
        tick.Click += (_, _) => { if (tick.IsChecked == true) _ticked.Add(f.Id); else _ticked.Remove(f.Id); TicksChanged(); };
        DockPanel.SetDock(tick, Dock.Right); pos.Children.Add(tick);
        pos.Children.Add(Ui.Text($"{_vIndex + 1:N0} of {_vList.Count:N0}", "Sec"));
        p.Children.Add(pos);

        // level
        p.Children.Add(Ui.Head("General / NSFW / Very"));
        var lv = new WrapPanel();
        for (int i = 0; i < 3; i++)
        {
            int l = i;
            bool on = f.Level == i;
            var c = MediaGrid.LevelColours[i];
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(new TextBlock { Text = MediaGrid.LevelNames[i][0].ToString(), FontFamily = Ui.Mono, FontSize = 11, Opacity = 0.75, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });
            row.Children.Add(new TextBlock { Text = MediaGrid.LevelNames[i], VerticalAlignment = VerticalAlignment.Center });
            var b = new Button { Content = row, Margin = new Thickness(0, 0, 6, 6), Focusable = false, ToolTip = $"{MediaGrid.LevelNames[i][0]}: {(on ? "clear it" : "set it")}" };
            if (on) { b.Background = new SolidColorBrush(c); b.Foreground = new SolidColorBrush(Looks.DarkOn); b.BorderBrush = new SolidColorBrush(c); }
            else { b.BorderBrush = new SolidColorBrush(c); }
            b.Click += (_, _) => SetLevelOn(new List<FileRec> { f }, l);
            lv.Children.Add(b);
        }
        p.Children.Add(lv);

        // tags
        var tagHead = new DockPanel();
        var edit = new Button { Content = "Edit tags…", Style = Ui.S("Ghost"), Height = 24, Focusable = false, ToolTip = "Add tags, change keys and colours, presets" };
        edit.Click += (_, _) => OpenTagsFrom(edit);
        DockPanel.SetDock(edit, Dock.Right); tagHead.Children.Add(edit);
        var th = Ui.Head(_scope == Db.AllScope ? "All's tags" : "This folder's tags"); tagHead.Children.Add(th);
        p.Children.Add(tagHead);
        if (_tags.Count == 0) p.Children.Add(Ui.Note("None yet. Edit tags… adds some, each with its own key."));
        var tw = new WrapPanel();
        var on2 = _tagsOn.TryGetValue(f.Id, out var l2) ? l2 : new List<long>();
        foreach (var t in _tags)
        {
            var tag = t;
            bool on = on2.Contains(t.Id);
            var c = Looks.ToColor(t.Colour);
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(Ui.Keycap(t.Key, on ? Looks.DarkOn : c, clear: on));
            row.Children.Add(new TextBlock { Text = t.Name, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            var b = new Button { Content = row, Margin = new Thickness(0, 0, 6, 6), Focusable = false, BorderBrush = new SolidColorBrush(c), ToolTip = $"{t.Key}: {(on ? "take it off" : "put it on")}" };
            if (on) { b.Background = new SolidColorBrush(c); b.Foreground = new SolidColorBrush(Looks.DarkOn); }
            b.Click += (_, _) => ToggleTag(tag, new List<FileRec> { f });
            tw.Children.Add(b);
        }
        p.Children.Add(tw);

        // details
        p.Children.Add(Ui.Head("Details"));
        void Row(string k, string v, bool mono = false)
        {
            if (string.IsNullOrEmpty(v)) return;
            var r = new DockPanel { Margin = new Thickness(0, 1, 0, 1) };
            var key = new TextBlock { Text = k, Width = 88, Foreground = Ui.R("Sec") };
            r.Children.Add(key);
            var val = new TextBlock { Text = v, TextWrapping = TextWrapping.Wrap };
            if (mono) val.FontFamily = Ui.Mono;
            r.Children.Add(val);
            p.Children.Add(r);
        }
        Row("Folder", f.Folder, true);
        Row("Size", Human.Size(f.Size));
        if (f.W > 0) Row("Dimensions", $"{f.W:N0} × {f.H:N0} px");
        if (f.W > 0) Row("Resolution", $"{f.Megapixels:0.0#} MP · {ViewQuery.ShapeOf(f.W, f.H).ToLowerInvariant()}");
        Row("Format", f.Ext.ToUpperInvariant() + (f.Kind == MediaKind.Gif ? " (animated)" : f.Kind == MediaKind.Video ? " video" : ""));
        if (f.Kind == MediaKind.Video && f.Duration > 0) Row("Length", Human.Clock(f.Duration));
        string D(long u) => u > 0 ? Human.Date(DateTimeOffset.FromUnixTimeSeconds(u).LocalDateTime) : "";
        Row("Modified", D(f.Mtime));
        Row("Created", D(f.Ctime));
        if (f.Taken > 0) Row("Taken", Human.Date(DateTimeOffset.FromUnixTimeSeconds(f.Taken).UtcDateTime));
        Row("Added", D(f.Added));

        // actions
        p.Children.Add(Ui.Head("Actions"));
        var acts = new WrapPanel();
        void Act(string label, Action a, string tip, string? style = null) { var b = Ui.Btn(label, a, style, tip); b.Margin = new Thickness(0, 0, 6, 6); b.Focusable = false; acts.Children.Add(b); }
        Act("Delete", () => DeleteFiles(new List<FileRec> { f }), "Send it to the Recycle Bin (Delete)", "DangerGhost");
        Act("Copy", () => CopyTargets(false), "Ctrl+C: paste it in a folder here or in Explorer");
        Act("Cut", () => CopyTargets(true), "Ctrl+X: paste to move it");
        Act("Copy to…", () => CopyOrMoveTo(false), "Copy it into a folder you choose");
        Act("Move to…", () => CopyOrMoveTo(true), "Move it into a folder you choose");
        Act("Rename", RenameChosen, "F2");
        Act("Show in Explorer", () => ShowInExplorer(f.Path, false), "Open its folder with it chosen");
        Act("Open in Windows", () => OpenExternally(f), "Open it in its usual Windows program");
        p.Children.Add(acts);

        // zoom and moving
        p.Children.Add(Ui.Head("View"));
        var zoom = new WrapPanel();
        void Z(string label, Action a, string tip) { var b = Ui.Btn(label, a, null, tip); b.Margin = new Thickness(0, 0, 6, 6); b.Focusable = false; zoom.Children.Add(b); }
        Z("Fit", () => _stage!.Fit(), "0, or double-click");
        Z("100%", () => _stage!.Actual(), "1, or double-click");
        Z("−", () => _stage!.ZoomBy(1 / 1.25), "↓, − or the mouse wheel");
        Z("+", () => _stage!.ZoomBy(1.25), "↑, + or the mouse wheel");
        _zoomText = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Foreground = Ui.R("Sec"), Margin = new Thickness(4, 0, 0, 6) };
        zoom.Children.Add(_zoomText);
        p.Children.Add(zoom);
        UpdateZoomText();
        var nav = new WrapPanel();
        void N(string label, Action a, string tip) { var b = Ui.Btn(label, a, null, tip); b.Margin = new Thickness(0, 0, 6, 6); b.Focusable = false; nav.Children.Add(b); }
        N("← Previous", () => ViewerGo(_vIndex - 1), "← or Page Up");
        N("Next →", () => ViewerGo(_vIndex + 1), "→ or Page Down");
        N("Close", CloseViewer, "Esc, Backspace or the mouse's back button");
        p.Children.Add(nav);

        p.Children.Add(Ui.Head("Keys"));
        p.Children.Add(Ui.Note("← → next and previous · ↑ ↓ zoom (volume for videos) · 0 fit · 1 actual size · Space play/pause · Shift+← → 5 s back/on · M sound · G N V and tag keys · Delete · Ctrl+C / Ctrl+X · F2 rename · H hide this panel · F full screen · Esc close"));
    }

    private void OpenTagsFrom(FrameworkElement anchor)
    {
        var stack = new StackPanel();
        _tagsPop = Ui.Pop(anchor, new ScrollViewer { Content = stack, MaxHeight = Math.Max(300, ActualHeight - 160), VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, 470, PlacementMode.Left);
        BuildTagsPanel(stack);
        _tagsPop.Closed += (_, _) => { _capture = null; Keyboard.Focus(this); };
        _tagsPop.IsOpen = true;
    }

    private void OpenExternally(FileRec f)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(f.Path) { UseShellExecute = true }); }
        catch (Exception e) { Toast($"Windows couldn't open {f.Name}: {e.Message}", true); }
    }

    /// <summary>Keys while the viewer is open. True when the key was used.</summary>
    private bool ViewerKey(Key key, ModifierKeys mods)
    {
        var f = ViewerFile;
        bool video = f?.Kind == MediaKind.Video && _vVideo is not null;
        if (mods == ModifierKeys.Shift && video)
        {
            if (key == Key.Left) { _vVideo!.Seek(Math.Max(0, _vVideo.PositionSec - 5)); return true; }
            if (key == Key.Right) { _vVideo!.Seek(Math.Min(_vVideo.LengthSec, _vVideo.PositionSec + 5)); return true; }
        }
        if (mods != ModifierKeys.None) return false;
        switch (key)
        {
            case Key.Escape or Key.Back: CloseViewer(); return true;
            case Key.Left or Key.PageUp: ViewerGo(_vIndex - 1); return true;
            case Key.Right or Key.PageDown: ViewerGo(_vIndex + 1); return true;
            case Key.Home: ViewerGo(0); return true;
            case Key.End: ViewerGo(_vList.Count - 1); return true;
            case Key.Up:
                if (video) { _vVolume!.Value = Math.Min(100, _vVolume.Value + 5); } else _stage!.ZoomBy(1.25);
                return true;
            case Key.Down:
                if (video) { _vVolume!.Value = Math.Max(0, _vVolume.Value - 5); } else _stage!.ZoomBy(1 / 1.25);
                return true;
            case Key.OemPlus or Key.Add: _stage!.ZoomBy(1.25); return true;
            case Key.OemMinus or Key.Subtract: _stage!.ZoomBy(1 / 1.25); return true;
            case Key.D0 or Key.NumPad0: _stage!.Fit(); return true;
            case Key.D1 or Key.NumPad1: _stage!.Actual(); return true;
            case Key.Space: if (video) _vVideo!.TogglePause(); return true;
            case Key.M: if (video) SetMuted(!_settings.ViewerMuted); return true;
            case Key.H: ToggleViewerPanel(); return true;
            case Key.Enter: return true;
        }
        return false;
    }
}
