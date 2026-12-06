namespace Kestrel.Data;

/// <summary>
/// Watches the root folder and everything under it. Any change (or Windows saying it lost track) asks for a scan once things
/// have been quiet for a moment, so a big copy in Explorer causes one scan, not thousands.
/// </summary>
public sealed class Watcher : IDisposable
{
    private readonly FileSystemWatcher _fsw;
    private readonly Timer _timer;
    private const int QuietMs = 500;
    private readonly object _lock = new();
    private HashSet<(string dir, bool deep)>? _pending = new();
    private bool _full;

    /// <summary>What changed: the folders to look at again (deep: everything below too), or null to look at everything.</summary>
    public event Action<List<(string dir, bool deep)>?>? Changed;

    private readonly List<string> _skip;

    public Watcher(string root, IEnumerable<string>? skip = null)
    {
        _skip = (skip ?? Array.Empty<string>()).Select(d => Path.GetFullPath(d).TrimEnd('\\', '/') + Path.DirectorySeparatorChar).ToList();
        _timer = new Timer(_ => Fire(), null, Timeout.Infinite, Timeout.Infinite);
        _fsw = new FileSystemWatcher(root)
        {
            IncludeSubdirectories = true, InternalBufferSize = 64 * 1024,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.Size | NotifyFilters.LastWrite,
        };
        FileSystemEventHandler poke = (_, e) => { if (!Skipped(e.FullPath)) Note(e.FullPath, e.ChangeType == WatcherChangeTypes.Changed); };
        _fsw.Created += poke; _fsw.Deleted += poke; _fsw.Changed += poke;
        _fsw.Renamed += (_, e) => { if (!Skipped(e.FullPath) || !Skipped(e.OldFullPath)) { Note(e.OldFullPath, false); Note(e.FullPath, false); } };
        _fsw.Error += (_, e) => { AppLog.Warn("Windows lost track of some folder changes; looking at everything again. " + e.GetException().Message); lock (_lock) _full = true; Poke(); };
        _fsw.EnableRaisingEvents = true;
    }

    private bool Skipped(string path) => _skip.Any(d => path.StartsWith(d, StringComparison.OrdinalIgnoreCase) || (path + Path.DirectorySeparatorChar).Equals(d, StringComparison.OrdinalIgnoreCase));

    /// <summary>A path changed: its folder is looked at again; a folder that came, went or was renamed is looked at with
    /// everything in it (a gone path without a picture or video's extension might have been a folder).</summary>
    private void Note(string path, bool contentOnly)
    {
        string? parent = Path.GetDirectoryName(path);
        lock (_lock)
        {
            if (_pending is null) return;
            if (Directory.Exists(path)) { if (!contentOnly) { _pending.Add((path, true)); if (parent is not null) _pending.Add((parent, false)); } }
            else if (File.Exists(path) || Kestrel.Core.MediaTypes.IsMedia(path)) { if (parent is not null) _pending.Add((parent, false)); }
            else if (!contentOnly) { _pending.Add((path, true)); if (parent is not null) _pending.Add((parent, false)); }
            if (_pending.Count > 400) _full = true;
        }
        Poke();
    }

    private void Fire()
    {
        List<(string, bool)>? scopes;
        lock (_lock) { scopes = _full ? null : _pending!.ToList(); _pending = new(); _full = false; }
        if (scopes is { Count: 0 }) return;
        Changed?.Invoke(scopes);
    }

    private void Poke() => _timer.Change(QuietMs, Timeout.Infinite);

    public void Dispose() { _fsw.Dispose(); _timer.Dispose(); }
}
