using System.Collections.Concurrent;
using System.Text;

namespace Kestrel.Data;

/// <summary>Everything the app does, in memory for the log drawer and on disk (logs\kestrel-*.log, the last 8 runs kept).</summary>
public static class AppLog
{
    public enum Level { Info, Warn, Error }
    public sealed record Line(DateTime At, Level Level, string Text)
    {
        public override string ToString() => $"{At:HH:mm:ss}  {(Level == Level.Info ? "" : Level.ToString().ToUpperInvariant() + "  ")}{Text}";
    }

    private static readonly ConcurrentQueue<Line> _lines = new();
    private static readonly object _fileLock = new();
    private static string? _file;
    public static event Action<Line>? Added;

    public static void Start()
    {
        try
        {
            Directory.CreateDirectory(AppPaths.Logs);
            _file = Path.Combine(AppPaths.Logs, $"kestrel-{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.log");
            var old = new DirectoryInfo(AppPaths.Logs).GetFiles("kestrel-*.log").OrderByDescending(f => f.Name).Skip(8);
            foreach (var f in old) try { f.Delete(); } catch { }
        }
        catch { _file = null; }
    }

    public static IEnumerable<Line> All => _lines.ToArray();

    public static void Info(string text) => Write(Level.Info, text);
    public static void Warn(string text) => Write(Level.Warn, text);
    public static void Error(string text) => Write(Level.Error, text);

    private static void Write(Level level, string text)
    {
        var line = new Line(DateTime.Now, level, text);
        _lines.Enqueue(line);
        while (_lines.Count > 5000 && _lines.TryDequeue(out _)) { }
        if (_file is not null)
            lock (_fileLock) { try { File.AppendAllText(_file, line + Environment.NewLine, Encoding.UTF8); } catch { } }
        Added?.Invoke(line);
    }

    public static void Clear() { while (_lines.TryDequeue(out _)) { } }

    /// <summary>logs\crash-&lt;date&gt;.txt with what was happening.</summary>
    public static string? Crash(Exception? ex, string doing)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.Logs);
            string p = Path.Combine(AppPaths.Logs, $"crash-{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.txt");
            var sb = new StringBuilder();
            sb.AppendLine($"Kestrel crashed at {DateTime.Now:yyyy-MM-dd HH:mm:ss} while {doing}.");
            sb.AppendLine(ex?.ToString() ?? "(no details)");
            sb.AppendLine(); sb.AppendLine("Last log lines:");
            foreach (var l in _lines.ToArray().TakeLast(60)) sb.AppendLine(l.ToString());
            File.WriteAllText(p, sb.ToString());
            return p;
        }
        catch { return null; }
    }
}

/// <summary>
/// The plain text record of every file operation (delete, copy, move, rename) in file-operations.log, so the owner can check
/// what happened. There is no undo (PRODUCT.md).
/// </summary>
public static class OpLog
{
    private static readonly object _lock = new();

    public static void Write(string action, string from, string? to = null, string? note = null)
    {
        string line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}\t{action}\t{from}" + (to is null ? "" : $"\t→ {to}") + (note is null ? "" : $"\t({note})");
        lock (_lock)
        {
            try { Directory.CreateDirectory(AppPaths.Data); File.AppendAllText(AppPaths.OperationsLog, line + Environment.NewLine, Encoding.UTF8); }
            catch (Exception e) { AppLog.Error("Couldn't write to the file operations log: " + e.Message); }
        }
        AppLog.Info(action + ": " + from + (to is null ? "" : " → " + to) + (note is null ? "" : $" ({note})"));
    }
}
