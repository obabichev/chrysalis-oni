using System.Collections;
using System.Reflection;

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

    /// <summary>
    /// Empties every list for the length of the scope, so a test over a small sample world sees only its own lines (the real lists
    /// would all be stale there). Put back when disposed, after the lines added later are undone.
    /// </summary>
    public ManifestScope Cleared()
    {
        foreach (var field in typeof(StateManifest).GetFields(BindingFlags.Public | BindingFlags.Static))
        {
            if (field.GetValue(null) is IDictionary dictionary)
            {
                var entries = dictionary.Keys.Cast<object>().Select(k => (k, dictionary[k])).ToList();
                dictionary.Clear();
                _undo.Add(() =>
                {
                    dictionary.Clear();
                    foreach (var (k, v) in entries) dictionary[k] = v;
                });
            }
            else if (field.GetValue(null) is HashSet<Type> set)
            {
                var items = set.ToList();
                set.Clear();
                _undo.Add(() =>
                {
                    set.Clear();
                    set.UnionWith(items);
                });
            }
        }
        return this;
    }

    public void Dispose()
    {
        for (int i = _undo.Count - 1; i >= 0; i--) _undo[i]();
        _undo.Clear();
        StateManifest.Lock.ExitWriteLock();
    }
}

/// <summary>
/// The test classes that edit <see cref="StateManifest"/>'s static lists (<see cref="ManifestScope"/>) or read them whole: one xUnit collection, so they never
/// run in parallel. <c>RestoreTests.Nothing_is_pending</c> once failed in three runs when a scope of another class had added a pending line.
/// </summary>
[CollectionDefinition(Name)]
public sealed class StateManifestCollection
{
    public const string Name = "State manifest";
}
