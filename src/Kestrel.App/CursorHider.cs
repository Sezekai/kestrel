using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;

namespace Kestrel.App;

/// <summary>
/// Hides the mouse pointer when it rests on something playing (a video in the grid or the viewer, a GIF in the viewer) and
/// brings it back the moment the mouse moves.
/// </summary>
public sealed class CursorHider
{
    private readonly FrameworkElement _el;
    private readonly Func<Point, bool> _playingAt;
    private readonly DispatcherTimer _timer;
    private Point _last;
    private bool _hidden;

    public CursorHider(FrameworkElement el, Func<Point, bool> playingAt, int afterMs = 1200)
    {
        _el = el; _playingAt = playingAt;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(afterMs) };
        _timer.Tick += (_, _) =>
        {
            _timer.Stop();
            if (!_el.IsMouseOver || Mouse.LeftButton == MouseButtonState.Pressed) return;
            if (!_playingAt(Mouse.GetPosition(_el))) return;
            _hidden = true;
            _el.Cursor = Cursors.None;
        };
        el.PreviewMouseMove += (_, e) =>
        {
            var p = e.GetPosition(el);
            if (Math.Abs(p.X - _last.X) < 2 && Math.Abs(p.Y - _last.Y) < 2 && _hidden) return;   // a wobble of a pixel doesn't count
            _last = p;
            Show();
            _timer.Stop(); _timer.Start();
        };
        el.MouseLeave += (_, _) => { _timer.Stop(); Show(); };
    }

    /// <summary>Something started playing under a still mouse: start counting from now.</summary>
    public void Poke() { if (_el.IsMouseOver) { _timer.Stop(); _timer.Start(); } }

    public void Show()
    {
        if (!_hidden) return;
        _hidden = false;
        _el.ClearValue(FrameworkElement.CursorProperty);
    }
}
