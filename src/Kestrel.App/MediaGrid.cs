using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Kestrel.Core;
using Kestrel.Core.Layout;
using Kestrel.Data;

namespace Kestrel.App;

/// <summary>A folder shown as a tile: its name, how many files are in it and below it, and a cover picture.</summary>
public sealed class FolderInfo
{
    public string Path = "";
    public string Name = "";
    public int Files;          // in it and below
    public int Subfolders;
    public long Size;
    public long CoverId = -1;
}

/// <summary>One tile: a folder or a file.</summary>
public sealed class GridEntry
{
    public FolderInfo? Folder;
    public FileRec? File;
    public bool IsFolder => Folder is not null;
}

/// <summary>What the grid draws on a file's tile beyond its picture: the level pill and one ring per tag.</summary>
public readonly record struct TileMarks(int? Level, Color[] Rings);

/// <summary>
/// The grid of folders and files. Folders come first as equal "covers" with their names underneath; files follow in the chosen
/// layout (Masonry columns, justified Rows, or a Grid of equal cells, all from Ginkgo's layouts). Draws only what is on screen,
/// scrolls smoothly, and leaves clicks, keys and what they mean to the window.
/// </summary>
public sealed class MediaGrid : FrameworkElement
{
    public const double Pad = 12, CaptionH = 42, CoverAspect = 0.8, SectionGap = 22;

    private List<GridEntry> _items = new();
    private int _folderCount;
    private MasonryResult? _layout;
    private double _offset, _target;
    private bool _animating;
    private double _layoutWidth = -1;
    private readonly List<int> _visible = new();
    private int _selected = -1, _hover = -1, _down = -1;
    private Point _downAt;

    public ThumbImages? Images { get; set; }
    public Func<long, bool>? IsTicked { get; set; }
    public Func<FileRec, TileMarks>? Marks { get; set; }
    public bool AnyTicked { get; set; }
    /// <summary>A live picture for a tile instead of its thumbnail: a GIF's current frame, or a playing video's.</summary>
    public Func<FileRec, Rect, ImageSource?>? Live { get; set; }
    /// <summary>The file tiles drawn this time (index, file, rectangle on screen), so GIFs and videos know what's showing.</summary>
    public Action<List<(int index, FileRec file, Rect rect)>>? Shown { get; set; }
    /// <summary>Files drawn faded (cut, waiting to be pasted).</summary>
    public Func<FileRec, bool>? Dim { get; set; }
    /// <summary>How far a previewing video is (0..1), NaN when it isn't playing.</summary>
    public Func<long, double>? Progress { get; set; }
    public event Action<int>? HoverChanged;
    public int HoverIndex => _hover;

    public event Action? OffsetChanged;
    public event Action<int>? Activated;
    public event Action<int, ModifierKeys>? Clicked;
    public event Action<int>? ContextRequested;
    public event Action<double>? TileSizeChanged;

    public IReadOnlyList<GridEntry> Items => _items;
    public int FolderCount => _folderCount;

    private string _mode = "Masonry";
    public string Mode { get => _mode; set { if (_mode == value) return; _mode = value; Relayout(); } }
    private double _tile = 240;
    public double TileSize { get => _tile; set { value = Math.Clamp(value, MinTile, MaxTile); if (Math.Abs(_tile - value) < 0.5) return; _tile = value; Relayout(true); } }
    public const double MinTile = 80, MaxTile = 900;
    private double _gap = 6;
    public double Gap { get => _gap; set { _gap = value; Relayout(); } }
    private double _folderTile = 170;
    public double FolderTile { get => _folderTile; set { _folderTile = value; Relayout(); } }

    public MediaGrid()
    {
        Focusable = true;
        FocusVisualStyle = null;
        ClipToBounds = true;
        SizeChanged += (_, _) => Relayout(true);
    }

    // ---- items and layout ----

    public void SetItems(List<GridEntry> items, bool keepPosition)
    {
        _items = items;
        _folderCount = 0;
        while (_folderCount < items.Count && items[_folderCount].IsFolder) _folderCount++;
        _selected = Math.Min(_selected, items.Count - 1);
        _hover = -1;
        _layoutWidth = -1;
        Relayout(keepPosition);
        if (!keepPosition) { _offset = _target = 0; OffsetChanged?.Invoke(); }
        InvalidateVisual();
    }

    /// <summary>A file's size became known (its thumbnail was made): the layout changes shape.</summary>
    public void ShapesChanged() => Relayout(true);

    private void Relayout(bool keep = true)
    {
        double width = ActualWidth - 2 * Pad;
        if (width < 40) { _layout = null; InvalidateVisual(); return; }
        // keep the tile at the top of the screen in place
        int anchor = -1; double anchorDy = 0;
        if (keep && _layout is not null && _visible.Count > 0)
        {
            anchor = _visible[0];
            if (anchor < _layout.Count) anchorDy = _layout.Y[anchor] - _offset; else anchor = -1;
        }
        int files = _items.Count - _folderCount;
        var specs = new ItemSpec[files];
        for (int i = 0; i < files; i++)
        {
            var f = _items[_folderCount + i].File!;
            specs[i] = new ItemSpec(f.W > 0 && f.H > 0 ? ThumbCache.ClampAspect(f.W, f.H) : 1f);
        }
        float w = (float)width, gap = (float)_gap, tile = (float)_tile;
        MasonryResult? rest = null;
        if (files > 0)
        {
            rest = _mode switch
            {
                "Rows" => JustifiedLayout.Compute(specs, w, tile * 0.8f, gap),
                "Grid" => UniformGrid.Compute(specs, w, MasonryLayout.ColumnsFor(w, tile, gap), gap, fit: true),
                _ => MasonryLayout.Compute(specs, w, MasonryLayout.ColumnsFor(w, tile, gap), gap),
            };
        }
        _layout = CoverGridLayout.Compose(_folderCount, w, (float)_folderTile, (float)CoverAspect, (float)CaptionH, 14, rest, (float)SectionGap);
        _layoutWidth = width;
        if (anchor >= 0 && anchor < _layout.Count) _offset = _target = Math.Clamp(_layout.Y[anchor] - anchorDy, 0, MaxOffset);
        else _offset = _target = Math.Clamp(_offset, 0, MaxOffset);
        OffsetChanged?.Invoke();
        InvalidateVisual();
    }

    public double ContentHeight => _layout is null ? 0 : _layout.TotalHeight + 2 * Pad;
    public double MaxOffset => Math.Max(0, ContentHeight - ActualHeight);
    public double Offset
    {
        get => _offset;
        set { _offset = _target = Math.Clamp(value, 0, MaxOffset); OffsetChanged?.Invoke(); InvalidateVisual(); }
    }

    public Rect RectOf(int i) => _layout is null || i < 0 || i >= _layout.Count ? Rect.Empty
        : new Rect(Pad + _layout.X[i], Pad + _layout.Y[i] - _offset, Math.Max(0, _layout.W[i]), Math.Max(0, _layout.H[i]));

    // ---- selection (the tile with the outline; ticks are kept by the window) ----

    public int SelectedIndex
    {
        get => _selected;
        set { value = _items.Count == 0 ? -1 : Math.Clamp(value, -1, _items.Count - 1); if (_selected == value) return; _selected = value; InvalidateVisual(); }
    }

    public void Reveal(int i)
    {
        if (_layout is null || i < 0 || i >= _layout.Count) return;
        double top = Pad + _layout.Y[i], bottom = top + _layout.H[i] + (i < _folderCount ? CaptionH : 0);
        if (top - Pad < _target) ScrollTo(top - Pad);
        else if (bottom + Pad > _target + ActualHeight) ScrollTo(bottom + Pad - ActualHeight);
    }

    /// <summary>The tile next to <paramref name="from"/> in a direction, as laid out (from Ginkgo's grid); -1 when there's none.</summary>
    public int Neighbour(int from, int dx, int dy)
    {
        if (_layout is null || _layout.Count == 0) return -1;
        int n = _layout.Count;
        if (from < 0 || from >= n) return 0;
        if (dy == 0)
        {
            int i = from + dx;
            return i >= 0 && i < n ? i : -1;
        }
        double cx = _layout.X[from] + _layout.W[from] / 2, top = _layout.Y[from], bottom = top + _layout.H[from];
        int best = -1; double bestScore = double.MaxValue;
        int lo = Math.Max(0, from - 800), hi = Math.Min(n - 1, from + 800);
        for (int i = lo; i <= hi; i++)
        {
            if (i == from || _layout.W[i] <= 0) continue;
            double ty = _layout.Y[i], tb = ty + _layout.H[i];
            if (dy > 0 ? ty < bottom - 1 : tb > top + 1) continue;
            double vd = dy > 0 ? ty - bottom : top - tb;
            double ix = _layout.X[i] + _layout.W[i] / 2;
            double score = vd * 3 + Math.Abs(ix - cx);
            if (score < bestScore) { bestScore = score; best = i; }
        }
        return best;
    }

    /// <summary>How many tiles a screen holds, for Page Up / Page Down.</summary>
    public int PageJump(int from, int dir)
    {
        if (_layout is null || from < 0) return from;
        double y = _layout.Y[from] + dir * ActualHeight * 0.9;
        int best = from; double bestD = double.MaxValue;
        for (int i = 0; i < _layout.Count; i++)
        {
            double d = Math.Abs(_layout.Y[i] - y) * 2 + Math.Abs(_layout.X[i] - _layout.X[from]);
            if (d < bestD) { bestD = d; best = i; }
        }
        return best;
    }

    public int HitTest(Point p)
    {
        if (_layout is null) return -1;
        foreach (int i in _visible)
        {
            var r = RectOf(i);
            if (i < _folderCount) r.Height += CaptionH;
            if (r.Contains(p)) return i;
        }
        return -1;
    }

    // ---- scrolling ----

    public void ScrollBy(double dy) => ScrollTo(_target + dy);

    public void ScrollTo(double y)
    {
        _target = Math.Clamp(y, 0, MaxOffset);
        if (!_animating) { _animating = true; CompositionTarget.Rendering += Animate; }
    }

    private void Animate(object? s, EventArgs e)
    {
        double d = _target - _offset;
        if (Math.Abs(d) < 0.5) { _offset = _target; _animating = false; CompositionTarget.Rendering -= Animate; }
        else _offset += d * 0.28;
        OffsetChanged?.Invoke();
        InvalidateVisual();
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            double f = e.Delta > 0 ? 1.12 : 1 / 1.12;
            TileSize = _tile * f;
            TileSizeChanged?.Invoke(_tile);
        }
        else ScrollBy(-e.Delta / 120.0 * Math.Max(120, ActualHeight * 0.18));
        e.Handled = true;
    }

    // ---- mouse ----

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int h = HitTest(e.GetPosition(this));
        if (h != _hover) { _hover = h; InvalidateVisual(); HoverChanged?.Invoke(h); }
    }

    protected override void OnMouseLeave(MouseEventArgs e) { if (_hover != -1) { _hover = -1; InvalidateVisual(); HoverChanged?.Invoke(-1); } }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Focus();
        _downAt = e.GetPosition(this);
        _down = HitTest(_downAt);
        if (e.ClickCount == 2 && _down >= 0) { Activated?.Invoke(_down); _down = -1; e.Handled = true; }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        int i = HitTest(e.GetPosition(this));
        if (i >= 0 && i == _down) Clicked?.Invoke(i, Keyboard.Modifiers);
        _down = -1;
    }

    protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
    {
        int i = HitTest(e.GetPosition(this));
        if (i >= 0) { ContextRequested?.Invoke(i); e.Handled = true; }
    }

    // ---- drawing ----

    private static Brush Res(string key) => (Brush)Application.Current.Resources[key];
    private static readonly Brush LabelBack = Freeze(new SolidColorBrush(Color.FromArgb(0xCC, 0, 0, 0)));
    private static readonly Brush White = Brushes.White;
    private static readonly Typeface Face = new(new FontFamily(new Uri("pack://application:,,,/"), "./Assets/Fonts/inter/#Inter"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    private static readonly Typeface FaceBold = new(new FontFamily(new Uri("pack://application:,,,/"), "./Assets/Fonts/inter/#Inter"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    private static readonly Typeface IconFace = new("Segoe Fluent Icons");
    public static Color[] LevelColours = { Color.FromRgb(0x52, 0xd3, 0x9a), Color.FromRgb(0xf2, 0xb6, 0x4c), Color.FromRgb(0xf0, 0x61, 0x6d) };
    public static readonly string[] LevelNames = { "General", "NSFW", "Very" };
    private static T Freeze<T>(T f) where T : Freezable { f.Freeze(); return f; }

    private FormattedText Text(string s, double size, Brush b, bool bold = false, double maxW = 0)
    {
        var ft = new FormattedText(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, bold ? FaceBold : Face, size, b, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        if (maxW > 0) { ft.MaxTextWidth = Math.Max(1, maxW); ft.MaxLineCount = 1; ft.Trimming = TextTrimming.CharacterEllipsis; }
        return ft;
    }

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));      // the whole area takes the mouse
        if (_layout is null || Images is null) return;
        if (Math.Abs(_layoutWidth - (ActualWidth - 2 * Pad)) > 0.5) Relayout(true);
        double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        float top = (float)(_offset - Pad - CaptionH), bottom = (float)(_offset + ActualHeight);
        _layout.GetVisible(top, bottom, _visible);

        // what's on screen and a screen either side: the thumbnail reader skips anything else
        var wanted = new HashSet<long>();
        var near = new List<int>();
        _layout.GetVisible((float)(_offset - ActualHeight), (float)(_offset + 2 * ActualHeight), near);
        foreach (int i in near) { var e = _items[i]; if (e.File is not null) wanted.Add(e.File.Id); else if (e.Folder!.CoverId >= 0) wanted.Add(e.Folder.CoverId); }
        Images.SetWanted(wanted);

        Brush stage = Res("Stage"), raised = Res("Raised"), text = Res("Text"), faint = Res("Faint"), accent = Res("Accent"), sel = Res("SelTint");
        double ow = Application.Current.Resources["OutlineWidth"] is double w0 ? w0 : 2;
        var accentPen = new Pen(Res("OutlineBrush"), ow); accentPen.Freeze();
        var shown = new List<(int, FileRec, Rect)>();
        var hoverPen = new Pen(Res("Line2"), 1); hoverPen.Freeze();
        foreach (int i in _visible)
        {
            var r = RectOf(i);
            if (r.Width <= 0) continue;
            var entry = _items[i];
            if (entry.Folder is { } fo) { DrawFolder(dc, fo, r, i, scale, raised, stage, text, faint, accentPen, hoverPen); continue; }
            var f = entry.File!;
            shown.Add((i, f, r));
            double rc = Math.Max(0, (Application.Current.Resources["RcValue"] is double rv ? rv : 6) - 1);
            bool dim = Dim?.Invoke(f) == true;
            if (dim) dc.PushOpacity(0.4);
            dc.PushClip(new RectangleGeometry(r, rc, rc));
            dc.DrawRectangle(stage, null, r);
            ImageSource? bmp = Live?.Invoke(f, r) ?? Images.Get(f.Id, r.Width * scale);
            if (bmp is not null) DrawFill(dc, bmp, r, true);
            else if (f.Thumb == 2) DrawGlyph(dc, "", r, faint);     // couldn't be made
            bool ticked = IsTicked?.Invoke(f.Id) == true;
            if (ticked) dc.DrawRectangle(sel, null, r);

            var marks = Marks?.Invoke(f) ?? default;
            if (marks.Rings is { Length: > 0 })
            {
                double inset = 0;
                foreach (var c in marks.Rings)
                {
                    var pen = new Pen(new SolidColorBrush(c), 3); pen.Freeze();
                    var rr = new Rect(r.X + inset + 1.5, r.Y + inset + 1.5, Math.Max(0, r.Width - 2 * inset - 3), Math.Max(0, r.Height - 2 * inset - 3));
                    dc.DrawRoundedRectangle(null, pen, rr, Math.Max(0, 5 - inset), Math.Max(0, 5 - inset));
                    inset += 3;
                }
            }
            if (marks.Level is int lv and >= 0 and <= 2) DrawPill(dc, LevelNames[lv], LevelColours[lv], new Point(r.X + 6, r.Y + 6));
            double prog = Progress?.Invoke(f.Id) ?? double.NaN;
            if (!double.IsNaN(prog)) TimelineArt.Draw(dc, r.X, r.Width, r.Bottom - 2, prog, double.NaN, false, f.Duration, VisualTreeHelper.GetDpi(this).PixelsPerDip, double.NaN);
            else if (f.Kind == MediaKind.Video) DrawLabel(dc, f.Duration > 0 ? Human.Clock(f.Duration) : "Video", r, true);
            else if (f.Kind == MediaKind.Gif) DrawLabel(dc, "GIF", r, true);
            if (ticked || (AnyTicked && i == _hover)) DrawTick(dc, r, ticked, accent);
            dc.Pop();
            if (dim) dc.Pop();
            if (i == _selected) dc.DrawRoundedRectangle(null, accentPen, Rect.Inflate(r, ow * 0.75, ow * 0.75), rc + 1, rc + 1);
            else if (i == _hover) dc.DrawRoundedRectangle(null, hoverPen, Rect.Inflate(r, 0.5, 0.5), rc + 0.5, rc + 0.5);
        }
        Shown?.Invoke(shown);
    }

    private void DrawFolder(DrawingContext dc, FolderInfo fo, Rect r, int i, double scale, Brush raised, Brush stage, Brush text, Brush faint, Pen accentPen, Pen hoverPen)
    {
        dc.PushClip(new RectangleGeometry(r, 6, 6));
        dc.DrawRectangle(stage, null, r);
        var bmp = fo.CoverId >= 0 ? Images!.Get(fo.CoverId, r.Width * scale) : null;
        if (bmp is not null) DrawFill(dc, bmp, r, true);
        else DrawGlyph(dc, "", r, faint);
        dc.Pop();
        var name = Text(fo.Name, 13, text, true, r.Width);
        dc.DrawText(name, new Point(r.X, r.Bottom + 6));
        string detail = fo.Files == 0 && fo.Subfolders == 0 ? "Empty"
            : Human.Count(fo.Files, "file", "files") + (fo.Subfolders > 0 ? " · " + Human.Count(fo.Subfolders, "folder", "folders") : "") + (fo.Size > 0 ? " · " + Human.Size(fo.Size) : "");
        dc.DrawText(Text(detail, 12, faint, false, r.Width), new Point(r.X, r.Bottom + 24));
        if (i == _selected) dc.DrawRoundedRectangle(null, accentPen, Rect.Inflate(r, 1.5, 1.5), 7, 7);
        else if (i == _hover) dc.DrawRoundedRectangle(null, hoverPen, Rect.Inflate(r, 0.5, 0.5), 6.5, 6.5);
    }

    /// <summary>Draws a picture filling the tile (cropping what overflows) or, for Grid's contained tiles, as laid out.</summary>
    private static void DrawFill(DrawingContext dc, ImageSource bmp, Rect r, bool fill)
    {
        double bw = bmp.Width, bh = bmp.Height;
        if (bw <= 0 || bh <= 0) return;
        double s = fill ? Math.Max(r.Width / bw, r.Height / bh) : Math.Min(r.Width / bw, r.Height / bh);
        double w = bw * s, h = bh * s;
        // tall pictures keep their top, others their middle
        double y = fill && bh > bw * 1.5 ? r.Y : r.Y + (r.Height - h) / 2;
        dc.DrawImage(bmp, new Rect(r.X + (r.Width - w) / 2, y, w, h));
    }

    private void DrawGlyph(DrawingContext dc, string glyph, Rect r, Brush b)
    {
        var ft = new FormattedText(glyph, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, IconFace, Math.Min(28, r.Height / 3), b, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        dc.DrawText(ft, new Point(r.X + (r.Width - ft.Width) / 2, r.Y + (r.Height - ft.Height) / 2));
    }

    private void DrawLabel(DrawingContext dc, string s, Rect r, bool bottomRight)
    {
        var ft = Text(s, 11, White, true);
        double w = ft.Width + 10, h = 18;
        var box = new Rect(r.Right - w - 6, r.Bottom - h - 6, w, h);
        if (box.X < r.X + 2) return;
        dc.DrawRoundedRectangle(LabelBack, null, box, 4, 4);
        dc.DrawText(ft, new Point(box.X + 5, box.Y + (h - ft.Height) / 2));
    }

    private void DrawPill(DrawingContext dc, string s, Color c, Point at)
    {
        var ft = Text(s, 10.5, new SolidColorBrush(Color.FromRgb(0x0b, 0x0c, 0x0f)), true);
        double w = ft.Width + 12, h = 18;
        var box = new Rect(at.X, at.Y, w, h);
        var brush = new SolidColorBrush(c); brush.Freeze();
        dc.DrawRoundedRectangle(brush, null, box, 9, 9);
        dc.DrawText(ft, new Point(box.X + 6, box.Y + (h - ft.Height) / 2));
    }

    private void DrawTick(DrawingContext dc, Rect r, bool on, Brush accent)
    {
        var box = new Rect(r.Right - 26, r.Y + 6, 20, 20);
        if (box.X < r.X) return;
        var pen = new Pen(on ? accent : White, 1.5); pen.Freeze();
        dc.DrawRoundedRectangle(on ? accent : LabelBack, pen, box, 4, 4);
        if (on)
        {
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(new Point(box.X + 5, box.Y + 10.5), false, false);
                ctx.LineTo(new Point(box.X + 8.5, box.Y + 14), true, false);
                ctx.LineTo(new Point(box.X + 15, box.Y + 6.5), true, false);
            }
            g.Freeze();
            var p = new Pen(Res("OnAccent"), 2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; p.Freeze();
            dc.DrawGeometry(null, p, g);
        }
    }
}
