namespace Kestrel.Core;

/// <summary>Back and forward through places, like a web browser. Going somewhere new clears forward.</summary>
public sealed class History<T> where T : class
{
    private readonly List<T> _back = new();
    private readonly List<T> _forward = new();
    public T? Current { get; private set; }

    public bool CanBack => _back.Count > 0;
    public bool CanForward => _forward.Count > 0;

    public void Go(T place)
    {
        if (Current is not null && Equals(Current, place)) return;
        if (Current is not null) _back.Add(Current);
        _forward.Clear();
        Current = place;
    }

    public T? Back()
    {
        if (_back.Count == 0) return null;
        if (Current is not null) _forward.Add(Current);
        Current = _back[^1]; _back.RemoveAt(_back.Count - 1);
        return Current;
    }

    public T? Forward()
    {
        if (_forward.Count == 0) return null;
        if (Current is not null) _back.Add(Current);
        Current = _forward[^1]; _forward.RemoveAt(_forward.Count - 1);
        return Current;
    }

    /// <summary>Replaces where you are now without adding a step (for example after a rename).</summary>
    public void Replace(T place) => Current = place;

    public void Clear() { _back.Clear(); _forward.Clear(); Current = null; }
}
