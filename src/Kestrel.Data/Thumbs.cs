using System.Collections.Concurrent;
using Kestrel.Core;
using SkiaSharp;

namespace Kestrel.Data;

/// <summary>
/// Thumbnails, made the way Ginkgo makes them (Skia for pictures, a frame from ffmpeg for videos, very long or very wide shapes
/// cropped) but kept as one small WebP file each in Cache\thumbs, so a file's thumbnail is deleted the moment the file is gone.
/// </summary>
public sealed class ThumbCache
{
    public const int Width = 640, Quality = 80;
    public const float MinAspect = 0.25f, MaxAspect = 4f;
    public string Dir { get; private set; }

    public ThumbCache(string cacheRoot) { Dir = Path.Combine(cacheRoot, "thumbs"); }

    public void MoveTo(string cacheRoot) => Dir = Path.Combine(cacheRoot, "thumbs");

    public string PathFor(long id) => Path.Combine(Dir, (id & 0xff).ToString("x2"), id + ".webp");

    public bool Has(long id) => File.Exists(PathFor(id));

    public void Delete(long id) { try { File.Delete(PathFor(id)); } catch { } }

    public static float ClampAspect(int w, int h) => h <= 0 ? 1f : Math.Clamp(w / (float)h, MinAspect, MaxAspect);

    /// <summary>Makes and saves the thumbnail. Returns the file's real size, and its length for a video.</summary>
    public (int w, int h, double dur, long taken) Make(FileRec f)
    {
        int w, h; double dur = 0; long taken = f.Kind == MediaKind.Image ? Exif.Taken(f.Path) : 0;
        SKBitmap bmp;
        if (f.Kind == MediaKind.Video)
        {
            if (!VideoTools.Available) throw new InvalidOperationException("ffmpeg isn't in the app's tools folder, so video thumbnails can't be made");
            var info = VideoTools.Probe(f.Path);
            w = info.Width; h = info.Height; dur = info.Seconds;
            bmp = VideoTools.Frame(f.Path, info.Seconds, Width * 2);
            bmp = CropToLimits(Ensure(bmp));
        }
        else bmp = DecodeCropped(f.Path, Width, out w, out h);
        try
        {
            byte[] data = Encode(bmp);
            string p = PathFor(f.Id);
            Directory.CreateDirectory(Path.GetDirectoryName(p)!);
            string tmp = p + ".tmp";
            File.WriteAllBytes(tmp, data);
            File.Move(tmp, p, overwrite: true);
        }
        finally { bmp.Dispose(); }
        return (w, h, dur, taken);
    }

    private static SKBitmap Ensure(SKBitmap b)
    {
        if (b.ColorType == SKColorType.Bgra8888) return b;
        var c = b.Copy(SKColorType.Bgra8888) ?? throw new InvalidDataException("frame unreadable");
        b.Dispose(); return c;
    }

    private static SKBitmap DecodeCropped(string path, int targetW, out int w, out int h)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16, FileOptions.SequentialScan);
        using var codec = SKCodec.Create(fs) ?? throw new InvalidDataException("this kind of picture can't be read");
        w = codec.Info.Width; h = codec.Info.Height;
        if (w <= 0 || h <= 0) throw new InvalidDataException("the picture has no size");
        float scale = Math.Min(1f, targetW / (float)w);
        var dec = new SKSizeI(w, h);
        if (scale < 1f)
        {
            float s = scale;
            for (int i = 0; i < 10; i++)
            {
                dec = codec.GetScaledDimensions(s);
                if (dec.Width >= targetW || s >= 1f) break;
                s = Math.Min(1f, s * 1.12f);
            }
            if (dec.Width < targetW) dec = new SKSizeI(w, h);
        }
        var bmp = new SKBitmap(new SKImageInfo(dec.Width, dec.Height, SKColorType.Bgra8888, SKAlphaType.Premul));
        var res = codec.GetPixels(bmp.Info, bmp.GetPixels());
        if (res != SKCodecResult.Success && res != SKCodecResult.IncompleteInput) { bmp.Dispose(); throw new InvalidDataException("the picture couldn't be decoded (" + res + ")"); }
        return CropToLimits(bmp);
    }

    /// <summary>Very tall pictures keep their top part, very wide ones their middle, so tiles stay a sensible shape.</summary>
    private static SKBitmap CropToLimits(SKBitmap bmp)
    {
        float aspect = bmp.Width / (float)bmp.Height;
        int x = 0, cw = bmp.Width, ch = bmp.Height;
        if (aspect < MinAspect) ch = Math.Max(1, (int)Math.Round(bmp.Width / MinAspect));
        else if (aspect > MaxAspect) { cw = Math.Max(1, (int)Math.Round(bmp.Height * MaxAspect)); x = (bmp.Width - cw) / 2; }
        else return bmp;
        var copy = new SKBitmap(new SKImageInfo(cw, ch, SKColorType.Bgra8888, SKAlphaType.Premul));
        using (var canvas = new SKCanvas(copy)) canvas.DrawBitmap(bmp, -x, 0);
        bmp.Dispose();
        return copy;
    }

    private static byte[] Encode(SKBitmap src)
    {
        SKBitmap? small = null;
        try
        {
            var use = src;
            if (src.Width > Width)
            {
                int h = Math.Max(1, (int)Math.Round(src.Height * (Width / (double)src.Width)));
                small = src.Resize(new SKImageInfo(Width, h, SKColorType.Bgra8888, SKAlphaType.Premul), SKFilterQuality.Medium);
                if (small is not null) use = small;
            }
            using var img = SKImage.FromBitmap(use);
            using var data = img.Encode(SKEncodedImageFormat.Webp, Quality);
            return data.ToArray();
        }
        finally { small?.Dispose(); }
    }

    /// <summary>Decodes a saved thumbnail to BGRA pixels (premultiplied), at most <paramref name="maxW"/> wide. Null when it isn't
    /// there or can't be read.</summary>
    public (byte[] px, int w, int h)? Load(long id, int maxW)
    {
        try
        {
            string p = PathFor(id);
            if (!File.Exists(p)) return null;
            using var src = SKBitmap.Decode(p);
            if (src is null) return null;
            SKBitmap use = src; SKBitmap? tmp = null;
            try
            {
                if (use.ColorType != SKColorType.Bgra8888) { tmp = use.Copy(SKColorType.Bgra8888); if (tmp is null) return null; use = tmp; }
                if (maxW > 0 && use.Width > maxW)
                {
                    int h = Math.Max(1, (int)Math.Round(use.Height * (maxW / (double)use.Width)));
                    var r = use.Resize(new SKImageInfo(maxW, h, SKColorType.Bgra8888, SKAlphaType.Premul), SKFilterQuality.Medium);
                    if (r is not null) { tmp?.Dispose(); tmp = r; use = r; }
                }
                return (use.Bytes, use.Width, use.Height);
            }
            finally { tmp?.Dispose(); }
        }
        catch { return null; }
    }

    /// <summary>The ids of every thumbnail in the cache: one look at the folder instead of one per file.</summary>
    public HashSet<long> AllIds()
    {
        var set = new HashSet<long>();
        try
        {
            if (Directory.Exists(Dir))
                foreach (var f in Directory.EnumerateFiles(Dir, "*.webp", SearchOption.AllDirectories))
                    if (long.TryParse(Path.GetFileNameWithoutExtension(f), out long id)) set.Add(id);
        }
        catch { }
        return set;
    }

    /// <summary>Removes thumbnails whose file Kestrel no longer knows (after a reset, or files gone while it was closed).</summary>
    public int Prune(HashSet<long> keep)
    {
        int n = 0;
        if (!Directory.Exists(Dir)) return 0;
        foreach (var f in Directory.EnumerateFiles(Dir, "*.webp", SearchOption.AllDirectories))
        {
            if (long.TryParse(Path.GetFileNameWithoutExtension(f), out long id) && keep.Contains(id)) continue;
            try { File.Delete(f); n++; } catch { }
        }
        return n;
    }
}

/// <summary>
/// Makes missing thumbnails in the background, the folder being looked at first. Reports progress for the status bar and
/// says when each one is ready so the grid can show it.
/// </summary>
public sealed class ThumbWorker : IDisposable
{
    private readonly Db _db;
    private readonly ThumbCache _cache;
    private readonly object _lock = new();
    private readonly LinkedList<FileRec> _queue = new();
    private readonly Dictionary<long, LinkedListNode<FileRec>> _nodes = new();
    private readonly SemaphoreSlim _signal = new(0);
    private readonly CancellationTokenSource _stop = new();
    private readonly Thread[] _threads;
    private int _busy;

    public JobProgress? Job { get; private set; }
    public event Action<long, int, int, double, long>? Made;       // id, w, h, duration, taken
    public event Action<long, string>? Failed;
    public event Action? Idle;
    public volatile bool Paused;
    private long _holdUntil;

    /// <summary>Stands back for a moment (the owner is clicking, typing or opening something), so the drive is theirs first.</summary>
    public void Hold(int ms) => Interlocked.Exchange(ref _holdUntil, Math.Max(Interlocked.Read(ref _holdUntil), Environment.TickCount64 + ms));

    public ThumbWorker(Db db, ThumbCache cache, int threads)
    {
        _db = db; _cache = cache;
        _threads = new Thread[Math.Max(1, threads)];
        for (int i = 0; i < _threads.Length; i++)
        {
            _threads[i] = new Thread(Run) { IsBackground = true, Name = "Kestrel thumbnails " + i, Priority = ThreadPriority.BelowNormal };
            _threads[i].Start();
        }
    }

    public int Waiting { get { lock (_lock) return _queue.Count; } }

    /// <summary>Adds files that need a thumbnail (already queued ones are left where they are).</summary>
    public void Add(IEnumerable<FileRec> files)
    {
        int n = 0;
        lock (_lock)
        {
            foreach (var f in files)
            {
                if (_nodes.ContainsKey(f.Id)) continue;
                _nodes[f.Id] = _queue.AddLast(f); n++;
            }
            if (n > 0)
            {
                if (Job is null || Job.Finished) Job = new JobProgress("Making thumbnails", n);
                else Job.Total += n;
            }
        }
        for (int i = 0; i < n; i++) _signal.Release();
    }

    /// <summary>Moves these to the front (the folder on screen).</summary>
    public void Prioritise(IEnumerable<long> ids)
    {
        lock (_lock)
        {
            foreach (long id in ids.Reverse())
                if (_nodes.TryGetValue(id, out var node)) { _queue.Remove(node); _queue.AddFirst(node); }
        }
    }

    /// <summary>Takes a file out of the queue (it was deleted or moved away).</summary>
    public void Forget(long id)
    {
        lock (_lock)
        {
            if (_nodes.Remove(id, out var node)) { _queue.Remove(node); if (Job is not null) Job.Total = Math.Max(Job.Done, Job.Total - 1); }
        }
    }

    public void Clear()
    {
        lock (_lock) { _queue.Clear(); _nodes.Clear(); Job?.Finish(); }
    }

    private void Run()
    {
        while (!_stop.IsCancellationRequested)
        {
            try { _signal.Wait(_stop.Token); } catch (OperationCanceledException) { return; }
            while ((Paused || Environment.TickCount64 < Interlocked.Read(ref _holdUntil)) && !_stop.IsCancellationRequested) Thread.Sleep(100);
            FileRec? f = null;
            lock (_lock)
            {
                if (_queue.First is { } first) { f = first.Value; _queue.RemoveFirst(); _nodes.Remove(f.Id); }
                if (f is not null) { _busy++; if (Job is not null) Job.Current = f.Name; }
            }
            if (f is null) continue;
            try
            {
                if (!File.Exists(f.Path)) { lock (_lock) Job?.Step(); continue; }
                var (w, h, dur, taken) = _cache.Make(f);
                _db.SetThumb(f.Id, 1, w, h, dur, taken);
                Made?.Invoke(f.Id, w, h, dur, taken);
            }
            catch (Exception e)
            {
                _db.SetThumb(f.Id, 2, 0, 0, 0);
                lock (_lock) if (Job is not null) Job.Failed++;
                AppLog.Warn($"No thumbnail for {f.Path}: {e.Message}");
                Failed?.Invoke(f.Id, e.Message);
            }
            finally
            {
                bool idle;
                lock (_lock) { Job?.Step(); _busy--; idle = _queue.Count == 0 && _busy == 0; if (idle) Job?.Finish(); }
                if (idle) Idle?.Invoke();
            }
        }
    }

    public void Dispose() { _stop.Cancel(); }
}
