namespace NeonSidekick.App;

/// <summary>
/// The isolated starts setting up their container (2026-11-30, the shell sandboxing plan's §4): a first grant on a large folder, or a wait on a
/// pending reconcile or on another copy's lock, held by the shell tools' <c>preparing</c> callback for as long as there is real work. The
/// <see cref="PendingPictures"/> shape: the lower rule reads <see cref="Count"/> from any thread at draw and tick, so every member is under one lock.
/// </summary>
public sealed class ShellPreparing
{
    private readonly Lock _lock = new();
    private readonly List<Entry> _entries = [];

    /// <summary>How many starts are setting up now.</summary>
    public int Count
    {
        get
        {
            lock (_lock)
            {
                return _entries.Count;
            }
        }
    }

    /// <summary>The oldest one's status line (<see cref="Shell.ShellText.IsolationPreparing"/>), null with none.</summary>
    public string? Oldest
    {
        get
        {
            lock (_lock)
            {
                return _entries.Count == 0 ? null : _entries[0].Label;
            }
        }
    }

    /// <summary>One start setting up from now: disposing the handle drops it (twice is harmless).</summary>
    public IDisposable Begin(string label)
    {
        ArgumentNullException.ThrowIfNull(label);
        var entry = new Entry(this, label);
        lock (_lock)
        {
            _entries.Add(entry);
        }

        return entry;
    }

    private void End(Entry entry)
    {
        lock (_lock)
        {
            _entries.Remove(entry);
        }
    }

    private sealed class Entry(ShellPreparing owner, string label) : IDisposable
    {
        public string Label { get; } = label;

        public void Dispose() => owner.End(this);
    }
}
