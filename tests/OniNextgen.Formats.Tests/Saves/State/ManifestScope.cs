namespace OniNextgen.Formats.Tests.Saves.State;

/// <summary>A test's edit of <see cref="StateManifest"/>: holds the write lock, and puts every list back when disposed.</summary>
internal sealed class ManifestScope : IDisposable
{
    private readonly List<Action> _undo = new();

    public ManifestScope() => StateManifest.Lock.EnterWriteLock();

    public ManifestScope Add<TKey, TValue>(Dictionary<TKey, TValue> list, TKey key, TValue value) where TKey : notnull
    {
        list.Add(key, value);
        _undo.Add(() => list.Remove(key));
        return this;
    }

    public ManifestScope Add<T>(HashSet<T> list, T item)
    {
        list.Add(item);
        _undo.Add(() => list.Remove(item));
        return this;
    }

    public void Dispose()
    {
        for (int i = _undo.Count - 1; i >= 0; i--) _undo[i]();
        _undo.Clear();
        StateManifest.Lock.ExitWriteLock();
    }
}
