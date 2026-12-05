namespace Kestrel.Data;

/// <summary>
/// Watches the root folder and everything under it. Any change (or Windows saying it lost track) asks for a scan once things
/// have been quiet for a moment, so a big copy in Explorer causes one scan, not thousands.
/// </summary>
public sealed class Watcher : IDisposable
{
    private readonly FileSystemWatcher _fsw;
    private readonly Timer _timer;
    private const int QuietMs = 700;
    public event Action? Changed;

    private readonly List<string> _skip;

    public Watcher(string root, IEnumerable<string>? skip = null)
    {
        _skip = (skip ?? Array.Empty<string>()).Select(d => Path.GetFullPath(d).TrimEnd('\\', '/') + Path.DirectorySeparatorChar).ToList();
        _timer = new Timer(_ => Changed?.Invoke(), null, Timeout.Infinite, Timeout.Infinite);
        _fsw = new FileSystemWatcher(root)
        {
            IncludeSubdirectories = true, InternalBufferSize = 64 * 1024,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.Size | NotifyFilters.LastWrite,
        };
        FileSystemEventHandler poke = (_, e) => { if (!Skipped(e.FullPath)) Poke(); };
        _fsw.Created += poke; _fsw.Deleted += poke; _fsw.Changed += poke;
        _fsw.Renamed += (_, e) => { if (!Skipped(e.FullPath) || !Skipped(e.OldFullPath)) Poke(); };
        _fsw.Error += (_, e) => { AppLog.Warn("Windows lost track of some folder changes; looking at everything again. " + e.GetException().Message); Poke(); };
        _fsw.EnableRaisingEvents = true;
    }

    private bool Skipped(string path) => _skip.Any(d => path.StartsWith(d, StringComparison.OrdinalIgnoreCase) || (path + Path.DirectorySeparatorChar).Equals(d, StringComparison.OrdinalIgnoreCase));

    private void Poke() => _timer.Change(QuietMs, Timeout.Infinite);

    public void Dispose() { _fsw.Dispose(); _timer.Dispose(); }
}
