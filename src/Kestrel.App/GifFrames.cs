using System.Diagnostics;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SkiaSharp;

namespace Kestrel.App;

/// <summary>
/// Animated GIFs (from Ginkgo's GifAnimator). The GIFs asked for are decoded in the background at the size they're shown, then
/// play; until then (and for GIFs past the limit) the still thumbnail shows. Long GIFs can be capped to their first few seconds
/// in the grid. GIFs no longer asked for are let go.
/// </summary>
public sealed class GifFrames
{
    public int Limit { get; set; } = 20;
    public long BudgetPerGif { get; set; } = 24L << 20;
    public int MaxFrames { get; set; } = 400;
    /// <summary>Only the first this many seconds play (0: all of it).</summary>
    public double CapSec { get; set; } = 5;

    private sealed class Anim
    {
        public int W, H;
        public BitmapSource[]? Frames;
        public int[] Ends = Array.Empty<int>();
        public int Total;
        public long Start;
        public volatile bool Ready;
        public int Shown = -1;
        public readonly CancellationTokenSource Cts = new();
    }

    private readonly Dictionary<long, Anim> _anims = new();
    private readonly HashSet<string> _still = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _gate = new(2);
    private readonly Action _ready;

    public GifFrames(Action ready) { _ready = ready; }

    private static long NowMs => Stopwatch.GetTimestamp() * 1000 / Stopwatch.Frequency;

    private static int FrameAt(Anim a, long now)
    {
        if (a.Total <= 0) return 0;
        int t = (int)((now - a.Start) % a.Total);
        int lo = 0, hi = a.Ends.Length - 1;
        while (lo < hi) { int mid = (lo + hi) / 2; if (a.Ends[mid] <= t) lo = mid + 1; else hi = mid; }
        return lo;
    }

    /// <summary>The frame to show now for a file, or null for its still picture.</summary>
    public BitmapSource? Frame(long id)
    {
        if (!_anims.TryGetValue(id, out var a) || !a.Ready || a.Frames is null) return null;
        int f = FrameAt(a, NowMs);
        a.Shown = f;
        return a.Frames[f];
    }

    /// <summary>True when a playing GIF should now show a different frame.</summary>
    public bool Due()
    {
        long now = NowMs;
        foreach (var a in _anims.Values) if (a.Ready && a.Frames is not null && FrameAt(a, now) != a.Shown) return true;
        return false;
    }

    public bool Any => _anims.Values.Any(a => a.Ready);

    /// <summary>The GIFs to play (nearest the middle of the screen first), with the pixel size they're shown at.</summary>
    public void SetWanted(List<(long id, string path, int w, int h)> wanted)
    {
        var keep = new HashSet<long>();
        foreach (var (id, path, w, h) in wanted)
        {
            if (Limit > 0 && keep.Count >= Limit) break;
            if (w < 24 || h < 24) continue;
            lock (_still) if (_still.Contains(path)) continue;
            keep.Add(id);
            // a size change of less than a third keeps what's decoded
            if (_anims.TryGetValue(id, out var a) && Math.Abs(a.W - w) < w / 3 && Math.Abs(a.H - h) < h / 3) continue;
            a?.Cts.Cancel();
            var n = new Anim { W = w, H = h };
            _anims[id] = n;
            _ = Task.Run(() => Load(n, path));
        }
        foreach (var k in _anims.Keys.Where(k => !keep.Contains(k)).ToList()) { _anims[k].Cts.Cancel(); _anims.Remove(k); }
    }

    public void Clear() { foreach (var a in _anims.Values) a.Cts.Cancel(); _anims.Clear(); }

    private async Task Load(Anim a, string path)
    {
        var ct = a.Cts.Token;
        try
        {
            await _gate.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16);
                using var codec = SKCodec.Create(stream);
                if (codec is null) return;
                int count = codec.FrameCount;
                if (count <= 1) { lock (_still) _still.Add(path); return; }
                var infos = codec.FrameInfo;
                // only the frames within the cap
                if (CapSec > 0)
                {
                    int t0 = 0, n = 0;
                    for (; n < count; n++) { int d = infos[n].Duration; t0 += d <= 10 ? 100 : d; if (t0 >= CapSec * 1000) { n++; break; } }
                    count = Math.Max(2, Math.Min(count, n));
                }
                count = Math.Min(count, MaxFrames);
                double scale = Math.Min(1, Math.Sqrt(BudgetPerGif / ((double)count * a.W * a.H * 4)));
                // never larger than the GIF itself
                double fit = Math.Min(a.W / (double)codec.Info.Width, a.H / (double)codec.Info.Height);
                int ow = Math.Max(8, (int)(codec.Info.Width * Math.Min(1, Math.Max(fit, 0.01)) * scale));
                int oh = Math.Max(8, (int)(codec.Info.Height * Math.Min(1, Math.Max(fit, 0.01)) * scale));
                var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
                using var canvas = new SKBitmap(info);
                canvas.Erase(SKColors.Transparent);
                var frames = new BitmapSource[count];
                var ends = new int[count];
                int t = 0;
                var keep = new Dictionary<int, int>();
                for (int f = 0; f < count; f++) { int rq = infos[f].RequiredFrame; if (rq >= 0 && rq != f - 1) keep[rq] = f; }
                var saved = new Dictionary<int, byte[]>();
                int bytes = info.Width * info.Height * 4, have = -1;
                for (int f = 0; f < count; f++)
                {
                    ct.ThrowIfCancellationRequested();
                    int req = infos[f].RequiredFrame;
                    if (req < 0) canvas.Erase(SKColors.Transparent);
                    else if (req != have)
                    {
                        if (saved.TryGetValue(req, out var st)) System.Runtime.InteropServices.Marshal.Copy(st, 0, canvas.GetPixels(), bytes);
                        else canvas.Erase(SKColors.Transparent);
                    }
                    var res = codec.GetPixels(info, canvas.GetPixels(), new SKCodecOptions(f, req));
                    if (res != SKCodecResult.Success && res != SKCodecResult.IncompleteInput) { count = f; break; }
                    have = f;
                    if (keep.ContainsKey(f)) { var cp = new byte[bytes]; System.Runtime.InteropServices.Marshal.Copy(canvas.GetPixels(), cp, 0, bytes); saved[f] = cp; }
                    foreach (var done in keep.Where(p => p.Value == f).Select(p => p.Key).ToList()) { saved.Remove(done); keep.Remove(done); }
                    SKBitmap use = canvas; SKBitmap? small = null;
                    if (ow != info.Width || oh != info.Height)
                    {
                        small = canvas.Resize(new SKImageInfo(ow, oh, SKColorType.Bgra8888, SKAlphaType.Premul), SKFilterQuality.Medium);
                        if (small is null) { count = f; break; }
                        use = small;
                    }
                    var bmp = BitmapSource.Create(use.Width, use.Height, 96, 96, PixelFormats.Pbgra32, null, use.GetPixels(), use.ByteCount, use.RowBytes);
                    bmp.Freeze();
                    small?.Dispose();
                    frames[f] = bmp;
                    int d = infos[f].Duration;
                    t += d <= 10 ? 100 : d;
                    ends[f] = t;
                }
                if (count <= 1) return;
                if (count < frames.Length) { Array.Resize(ref frames, count); Array.Resize(ref ends, count); }
                a.Frames = frames; a.Ends = ends; a.Total = t; a.Start = NowMs; a.Ready = true;
            }
            finally { _gate.Release(); }
            _ready();
        }
        catch (OperationCanceledException) { }
        catch { lock (_still) _still.Add(path); }
    }
}
