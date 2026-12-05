using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Kestrel.Data;

namespace Kestrel.App;

/// <summary>
/// Thumbnails ready to draw, held in memory up to a budget (the least recently drawn go first). The grid asks for what it is
/// drawing; anything not in memory is read from the cache on background threads, newest requests first, and the grid redraws
/// as they arrive. Sizes come in steps (160, 320, 480, 640 px wide) so small tiles don't hold big pictures.
/// </summary>
public sealed class ThumbImages
{
    private sealed class Entry { public BitmapSource Bmp = null!; public long Bytes; public LinkedListNode<(long, int)> Node = null!; }

    private readonly ThumbCache _cache;
    private readonly Dispatcher _ui;
    private readonly Dictionary<(long id, int tier), Entry> _have = new();
    private readonly LinkedList<(long, int)> _lru = new();
    private readonly HashSet<(long, int)> _loading = new();
    private readonly object _qLock = new();
    private readonly List<(long id, int tier)> _queue = new();
    private readonly SemaphoreSlim _signal = new(0);
    private HashSet<long> _wanted = new();
    private long _bytes;
    private bool _changePosted;

    public long BudgetBytes { get; set; } = 600L << 20;
    public event Action? Arrived;

    public static readonly int[] Tiers = { 160, 320, 480, ThumbCache.Width };

    public ThumbImages(ThumbCache cache, Dispatcher ui, int threads = 3)
    {
        _cache = cache; _ui = ui;
        for (int i = 0; i < threads; i++) new Thread(Run) { IsBackground = true, Name = "Kestrel thumbnail reader " + i }.Start();
    }

    public static int TierFor(double px)
    {
        foreach (int t in Tiers) if (px <= t * 1.05) return t;
        return Tiers[^1];
    }

    /// <summary>The picture for a tile <paramref name="px"/> device pixels wide: the right size if loaded, else any size already
    /// loaded (while the right one comes), else null. Asks for the right size when it isn't there.</summary>
    public BitmapSource? Get(long id, double px)
    {
        int tier = TierFor(px);
        if (_have.TryGetValue((id, tier), out var e)) { Touch(e); return e.Bmp; }
        Request(id, tier);
        for (int i = Tiers.Length - 1; i >= 0; i--)
            if (_have.TryGetValue((id, Tiers[i]), out var o)) return o.Bmp;
        return null;
    }

    /// <summary>What's on screen (or nearly). Requests for anything else are dropped before they're read.</summary>
    public void SetWanted(HashSet<long> ids) => Volatile.Write(ref _wanted, ids);

    private void Touch(Entry e) { _lru.Remove(e.Node); _lru.AddLast(e.Node); }

    private void Request(long id, int tier)
    {
        var key = (id, tier);
        if (_loading.Contains(key)) return;
        _loading.Add(key);
        lock (_qLock) _queue.Add(key);
        _signal.Release();
    }

    /// <summary>Forgets a file's pictures (its thumbnail was made again, or the file is gone).</summary>
    public void Forget(long id)
    {
        foreach (int t in Tiers)
            if (_have.Remove((id, t), out var e)) { _lru.Remove(e.Node); _bytes -= e.Bytes; }
    }

    public void Clear() { _have.Clear(); _lru.Clear(); _bytes = 0; }

    private void Run()
    {
        while (true)
        {
            _signal.Wait();
            (long id, int tier) key;
            lock (_qLock)
            {
                if (_queue.Count == 0) continue;
                key = _queue[^1]; _queue.RemoveAt(_queue.Count - 1);     // newest first: what's on screen now
            }
            if (!Volatile.Read(ref _wanted).Contains(key.id)) { _ui.BeginInvoke(() => _loading.Remove(key)); continue; }
            BitmapSource? bmp = null;
            var px = _cache.Load(key.id, key.tier);
            if (px is { } p)
            {
                try
                {
                    bmp = BitmapSource.Create(p.w, p.h, 96, 96, PixelFormats.Pbgra32, null, p.px, p.w * 4);
                    bmp.Freeze();
                }
                catch { bmp = null; }
            }
            var got = bmp;
            _ui.BeginInvoke(DispatcherPriority.Background, () =>
            {
                _loading.Remove(key);
                if (got is null) return;
                if (_have.ContainsKey(key)) return;
                var e = new Entry { Bmp = got, Bytes = (long)got.PixelWidth * got.PixelHeight * 4 };
                e.Node = _lru.AddLast(key);
                _have[key] = e; _bytes += e.Bytes;
                while (_bytes > BudgetBytes && _lru.First is { } old)
                {
                    _lru.RemoveFirst();
                    if (_have.Remove(old.Value, out var ex)) _bytes -= ex.Bytes;
                }
                if (!_changePosted)
                {
                    _changePosted = true;
                    _ui.BeginInvoke(DispatcherPriority.Render, () => { _changePosted = false; Arrived?.Invoke(); });
                }
            });
        }
    }
}
