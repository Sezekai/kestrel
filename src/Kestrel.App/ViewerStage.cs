using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Kestrel.App;

/// <summary>
/// Where the viewer draws the picture, GIF frame or video frame: on the stage colour, fitted to the space, with nothing over it.
/// Zoom (wheel, ↑ ↓, + −) keeps the centre of the view still; drag to move around a zoomed picture; double-click switches
/// between fitted and actual size.
/// </summary>
public sealed class ViewerStage : FrameworkElement
{
    private ImageSource? _source;
    private double _natW, _natH;
    private double? _zoom;          // null: fitted
    private Vector _pan;
    private Point? _drag;
    private Vector _dragPan;

    public event Action? ZoomChanged;
    public event Action? DoubleClicked;

    public ViewerStage()
    {
        ClipToBounds = true;
        Focusable = false;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        SizeChanged += (_, _) => { ClampPan(); InvalidateVisual(); };
    }

    /// <summary>Shows a picture of the file's real size <paramref name="w"/> x <paramref name="h"/> (a thumbnail can stand in at first).</summary>
    public void Show(ImageSource? src, double w, double h, bool resetView)
    {
        _source = src;
        if (w > 0 && h > 0) { _natW = w; _natH = h; }
        else if (src is not null) { _natW = src.Width; _natH = src.Height; }
        if (resetView) { _zoom = null; _pan = default; ZoomChanged?.Invoke(); }
        InvalidateVisual();
    }

    /// <summary>A new frame of the same thing (GIF, video): the view stays.</summary>
    public void Frame(ImageSource? src) { _source = src; InvalidateVisual(); }

    public double FitScale => _natW <= 0 || _natH <= 0 || ActualWidth <= 0 ? 1 : Math.Min(ActualWidth / _natW, ActualHeight / _natH);
    public double Scale => _zoom ?? FitScale;
    public bool Fitted => _zoom is null;

    public void Fit() { _zoom = null; _pan = default; ZoomChanged?.Invoke(); InvalidateVisual(); }
    public void Actual() { SetZoom(1); }

    public void ZoomBy(double f) => SetZoom(Scale * f);

    public void SetZoom(double z)
    {
        double old = Scale;
        z = Math.Clamp(z, Math.Min(0.05, FitScale), 32);
        // keep what's at the centre of the view at the centre
        _pan *= z / Math.Max(old, 1e-6);
        _zoom = Math.Abs(z - FitScale) < 1e-3 ? null : z;
        if (_zoom is null) _pan = default;
        ClampPan();
        ZoomChanged?.Invoke();
        InvalidateVisual();
    }

    private void ClampPan()
    {
        double s = Scale, w = _natW * s, h = _natH * s;
        double mx = Math.Max(0, (w - ActualWidth) / 2), my = Math.Max(0, (h - ActualHeight) / 2);
        _pan = new Vector(Math.Clamp(_pan.X, -mx, mx), Math.Clamp(_pan.Y, -my, my));
    }

    public void PanBy(double dx, double dy) { _pan += new Vector(dx, dy); ClampPan(); InvalidateVisual(); }

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle((Brush)Application.Current.Resources["Stage"], null, new Rect(RenderSize));
        if (_source is null || _natW <= 0) return;
        double s = Scale, w = _natW * s, h = _natH * s;
        var r = new Rect((ActualWidth - w) / 2 + _pan.X, (ActualHeight - h) / 2 + _pan.Y, w, h);
        dc.DrawImage(_source, r);
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        ZoomBy(e.Delta > 0 ? 1.15 : 1 / 1.15);
        e.Handled = true;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2) { DoubleClicked?.Invoke(); e.Handled = true; return; }
        if (Scale * _natW > ActualWidth + 1 || Scale * _natH > ActualHeight + 1)
        {
            _drag = e.GetPosition(this); _dragPan = _pan; CaptureMouse(); Cursor = Cursors.SizeAll;
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_drag is not { } d) return;
        var p = e.GetPosition(this);
        _pan = _dragPan + (p - d);
        ClampPan();
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (_drag is null) return;
        _drag = null; ReleaseMouseCapture(); Cursor = null;
    }
}
