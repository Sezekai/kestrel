using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Kestrel.Data;

namespace Kestrel.App;

/// <summary>
/// GIFs and videos in the grid (Ginkgo's options): GIFs on screen animate (long ones only their first few seconds), and a video
/// plays in its tile, one at a time, where the mouse rests (or on the chosen tile, for the keyboard). Quick (Q) sets them.
/// </summary>
public partial class MainWindow
{
    private GifFrames? _gridGif;
    private VideoEngine? _preview;
    private readonly FrameSink _previewSink = new();
    private long _previewId = -1;
    private DispatcherTimer? _hoverTimer;
    private int _hoverWant = -1;
    private CursorHider? _gridCursor;
    private bool _playbackReady;

    private void SetUpPlayback()
    {
        _gridGif = new GifFrames(() => Dispatcher.BeginInvoke(() => { View.InvalidateVisual(); Ticking(true); })) { Limit = _settings.GifLimit, CapSec = _settings.GifCapSec };
        View.Live = (f, r) =>
        {
            if (f.Id == _previewId && _previewSink.Bitmap is { } vb) return vb;
            if (f.Kind == Kestrel.Core.MediaKind.Gif && _settings.GridGifs) return _gridGif.Frame(f.Id);
            return null;
        };
        View.Shown = shown =>
        {
            if (!_settings.GridGifs || ViewerOpen) { _gridGif.SetWanted(new()); return; }
            double scale = VisualTreeHelper.GetDpi(View).DpiScaleX, cy = View.ActualHeight / 2;
            var gifs = shown.Where(s => s.file.Kind == Kestrel.Core.MediaKind.Gif)
                .OrderBy(s => Math.Abs(s.rect.Y + s.rect.Height / 2 - cy))
                .Select(s => (s.file.Id, s.file.Path, (int)(s.rect.Width * scale), (int)(s.rect.Height * scale))).ToList();
            _gridGif.SetWanted(gifs);
        };
        View.Progress = id => id == _previewId && _preview is { LengthSec: > 0 } p ? p.PositionSec / p.LengthSec : double.NaN;
        View.HoverChanged += OnHover;
        _hoverTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(Math.Max(0, _settings.HoverDelayMs)) };
        _hoverTimer.Tick += (_, _) => { _hoverTimer.Stop(); StartPreviewAt(_hoverWant); };
        _gridCursor = new CursorHider(View, p => _previewId >= 0 && View.HitTest(p) is int i and >= 0 && i < View.Items.Count && View.Items[i].File?.Id == _previewId);
        _playbackReady = true;
        ThreadPool.QueueUserWorkItem(_ => { VideoEngine.Warm(); AudioDevice.Start(); });
    }

    private bool _ticking;

    /// <summary>Redrawing every frame only while something plays (a GIF on screen, a video in a tile).</summary>
    private void Ticking(bool on)
    {
        if (on == _ticking) return;
        _ticking = on;
        if (on) CompositionTarget.Rendering += GridTick; else CompositionTarget.Rendering -= GridTick;
    }

    private void GridTick(object? s, EventArgs e)
    {
        if (ViewerOpen || !_playbackReady || !((_settings.GridGifs && _gridGif!.Any) || _previewId >= 0)) { Ticking(false); return; }
        bool redraw = _settings.GridGifs && _gridGif!.Due();
        if (_previewId >= 0 && _preview is not null)
        {
            var before = _previewSink.Bitmap;
            var wb = _previewSink.Update(_preview);
            if (wb is not null) redraw = true;      // the frame, and the line under it, move on
            _ = before;
        }
        if (redraw) View.InvalidateVisual();
    }

    private void OnHover(int i)
    {
        if (_settings.GridVideos != "Hover") return;
        _hoverTimer!.Stop();
        _hoverWant = i;
        if (i < 0 || i >= View.Items.Count || View.Items[i].File is not { Kind: Kestrel.Core.MediaKind.Video })
        {
            StopPreview();
            return;
        }
        if (View.Items[i].File!.Id == _previewId) return;
        if (_settings.HoverDelayMs <= 0) { StartPreviewAt(i); return; }      // at once
        _hoverTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(0, _settings.HoverDelayMs));
        _hoverTimer.Start();
    }

    /// <summary>The chosen tile changed (keys or a click): in "Chosen" mode its video plays.</summary>
    private void ChosenChanged()
    {
        if (_settings.GridVideos != "Chosen") return;
        int i = View.SelectedIndex;
        if (i >= 0 && i < View.Items.Count && View.Items[i].File is { Kind: Kestrel.Core.MediaKind.Video }) StartPreviewAt(i);
        else StopPreview();
    }

    private void StartPreviewAt(int i)
    {
        if (ViewerOpen || _settings.GridVideos == "Off") return;
        if (i < 0 || i >= View.Items.Count || View.Items[i].File is not { Kind: Kestrel.Core.MediaKind.Video } f) return;
        if (f.Id == _previewId) return;
        var r = View.RectOf(i);
        double scale = VisualTreeHelper.GetDpi(View).DpiScaleX;
        _preview ??= new VideoEngine { Loop = true };
        _previewSink.Reset();
        _previewId = f.Id;
        _preview.Volume = _settings.Volume;
        _preview.Play(f.Id, f.Path, 0, !_settings.PreviewSound, Math.Max(160, (int)(r.Width * scale)), Math.Max(160, (int)(r.Height * scale)), true, srcPixels: (long)f.W * f.H);
        Ticking(true);
        _gridCursor?.Poke();
    }

    private void StopPreview()
    {
        if (_previewId < 0) return;
        _previewId = -1;
        _preview?.Stop();
        _previewSink.Reset();
        View.InvalidateVisual();
    }

    // ---- the Playback pop-out (Q) ----

    private void OnQuickButton(object s, RoutedEventArgs e) => OpenQuick();

    private void OpenQuick()
    {
        var stack = new StackPanel();
        stack.Children.Add(Ui.Title("Playback"));
        stack.Children.Add(Ui.Head("GIFs in the grid"));
        stack.Children.Add(Ui.Check("Animate GIFs", _settings.GridGifs, v => { _settings.GridGifs = v; _settings.Save(); if (!v) _gridGif?.Clear(); else Ticking(true); View.InvalidateVisual(); }, "GIFs on screen play; off shows their first frame"));
        stack.Children.Add(SliderRow("Play the first", 0, 30, _settings.GifCapSec, v => v < 0.5 ? "all of it" : $"{v:0} s", v =>
        {
            _settings.GifCapSec = Math.Round(v); _settings.Save();
            if (_gridGif is not null) { _gridGif.CapSec = _settings.GifCapSec; _gridGif.Clear(); View.InvalidateVisual(); }
        }));
        stack.Children.Add(SliderRow("At once, at most", 1, 60, _settings.GifLimit, v => $"{v:0} GIFs", v =>
        {
            _settings.GifLimit = (int)v; _settings.Save();
            if (_gridGif is not null) { _gridGif.Limit = _settings.GifLimit; View.InvalidateVisual(); }
        }));
        stack.Children.Add(Ui.Note("Long GIFs play only their first seconds in the grid (all of it in the viewer). The ones nearest the middle of the screen play first."));

        stack.Children.Add(Ui.Head("Videos in the grid (one at a time)"));
        var modes = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (k, label, tip) in new[] { ("Hover", "Where the mouse rests", "A video plays in its tile when the mouse rests on it"), ("Chosen", "The chosen tile", "The chosen tile's video plays (for moving with the keys)"), ("Off", "Off", "Videos show their thumbnail") })
        {
            string key = k;
            var rb = new RadioButton { Content = label, Style = Ui.S("Seg"), IsChecked = _settings.GridVideos == k, GroupName = "gridvideo", ToolTip = tip };
            rb.Checked += (_, _) => { _settings.GridVideos = key; _settings.Save(); StopPreview(); ChosenChanged(); };
            modes.Children.Add(rb);
        }
        stack.Children.Add(new Border { Style = Ui.S("Track"), Child = modes, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 6) });
        stack.Children.Add(Ui.Check("With sound", _settings.PreviewSound, v => { _settings.PreviewSound = v; _settings.Save(); StopPreview(); }));
        stack.Children.Add(SliderRow("Wait before playing", 0, 1500, _settings.HoverDelayMs, v => v < 1 ? "none" : $"{v:0} ms", v => { _settings.HoverDelayMs = (int)v; _settings.Save(); }));

        stack.Children.Add(Ui.Head("The viewer"));
        stack.Children.Add(Ui.Check("Videos start playing by themselves", _settings.ViewerAutoplay, v => { _settings.ViewerAutoplay = v; _settings.Save(); }));
        stack.Children.Add(Ui.Check("Play again from the start when they end", _settings.ViewerLoop, v => { _settings.ViewerLoop = v; _settings.Save(); if (_vVideo is not null) _vVideo.Loop = v; }));
        stack.Children.Add(Ui.Check("Start with the sound off", _settings.ViewerMuted, v => SetMuted(v)));
        var pop = Ui.Pop(QuickBtn, stack, 380);
        pop.Closed += (_, _) => View.Focus();
        pop.IsOpen = true;
    }
}
