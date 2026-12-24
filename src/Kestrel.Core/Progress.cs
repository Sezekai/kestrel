using System.Diagnostics;

namespace Kestrel.Core;

/// <summary>
/// How a job is going, worked out the way the standards ask: share done (held at 99% until it really finishes), time taken,
/// time left (unknown until there's a rate), and whether it has stalled (20 s with nothing new).
/// </summary>
public sealed class JobProgress
{
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private long _lastChange;
    private int _done, _total;

    public string Name { get; }
    public string Current { get; set; } = "";
    public bool Finished { get; private set; }
    public int Failed { get; set; }

    public JobProgress(string name, int total) { Name = name; _total = Math.Max(0, total); }

    public int Done => Volatile.Read(ref _done);
    public int Total { get => Volatile.Read(ref _total); set { Volatile.Write(ref _total, Math.Max(0, value)); } }

    public void Step(int n = 1) { Interlocked.Add(ref _done, n); Volatile.Write(ref _lastChange, _clock.ElapsedMilliseconds); }
    public void Finish() => Finished = true;

    /// <summary>Sets how much is done (for jobs measured as they go, like a download).</summary>
    public void SetDone(int done)
    {
        if (done == Volatile.Read(ref _done)) return;
        Volatile.Write(ref _done, Math.Max(0, done));
        Volatile.Write(ref _lastChange, _clock.ElapsedMilliseconds);
    }

    public double Elapsed => _clock.Elapsed.TotalSeconds;
    public bool SizeKnown => Total > 0;

    /// <summary>0..1; never 1 until finished.</summary>
    public double Fraction
    {
        get
        {
            if (Finished) return 1;
            if (Total <= 0) return 0;
            return Math.Min(0.99, Done / (double)Total);
        }
    }

    /// <summary>Seconds left, or NaN while the rate isn't known yet.</summary>
    public double SecondsLeft
    {
        get
        {
            int d = Done, t = Total;
            if (d <= 0 || t <= 0 || Elapsed < 1) return double.NaN;
            return Math.Max(0, (t - d) * (Elapsed / d));
        }
    }

    public double StalledFor => Finished ? 0 : (_clock.ElapsedMilliseconds - Math.Max(Volatile.Read(ref _lastChange), 0)) / 1000.0;
    public bool Stalled => StalledFor >= 20;
}
