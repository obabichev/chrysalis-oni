using System.Collections;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using OniNextgen.Scripting;

namespace OniNextgen.Formats.Tests.Saves.State;

/// <summary>
/// Compares two object graphs field by field (spec §8.1) and reports where they differ, as a path such as
/// <c>Combat._fighters[3].Controller._jumpBuffer: 2 != 0</c>. What it skips is <see cref="StateManifest"/>; floats compare by their
/// bits. Identity counts: where one side shares an object between two places (a shared generator), the other must too.
/// </summary>
internal sealed class DeepCompare
{
    private readonly List<string> _diffs = new();
    private readonly Dictionary<object, object> _seen = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<object, object> _seenBack = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<object> _ghosts = new(ReferenceEqualityComparer.Instance);
    private readonly int _limit;

    private DeepCompare(int limit) => _limit = limit;

    /// <summary>The differences, at most <paramref name="limit"/>; <paramref name="ghostsOfA"/> are objects of <paramref name="a"/>'s graph compared by their ghost fields only.</summary>
    public static IReadOnlyList<string> Diff(object a, object b, IEnumerable<object>? ghostsOfA = null, int limit = 20)
    {
        StateManifest.Lock.EnterReadLock();
        try
        {
            var compare = new DeepCompare(limit);
            foreach (var g in ghostsOfA ?? Array.Empty<object>()) compare._ghosts.Add(g);
            // On a stack of its own: the walk goes as deep as the graph's longest chain of references, and a real level with every character spawned overflows a test thread's.
            System.Runtime.ExceptionServices.ExceptionDispatchInfo? failed = null;
            var walk = new Thread(() =>
            {
                try
                {
                    compare.Visit("", a, b, a.GetType());
                }
                catch (Exception e)
                {
                    failed = System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e);
                }
            }, 512 * 1024 * 1024);
            walk.Start();
            walk.Join();
            failed?.Throw();
            return compare._diffs;
        }
        finally { StateManifest.Lock.ExitReadLock(); }
    }

    private void Report(string path, string what)
    {
        if (_diffs.Count < _limit) _diffs.Add($"{(path.Length == 0 ? "(root)" : path)}: {what}");
    }

    private void Visit(string path, object? a, object? b, Type declared)
    {
        if (_diffs.Count >= _limit) return;
        if (a is null || b is null)
        {
            // The ghost rule's last line: a task no longer alive reads back as null, since a dead task's only use is Alive.
            if ((a ?? b) is ScriptTask { Alive: false }) return;
            if (a is not null || b is not null) Report(path, $"{Show(a)} != {Show(b)}");
            return;
        }
        var type = a.GetType();
        if (type != b.GetType())
        {
            // A field typed IReadOnlyList<T> holds an array or a List by how it was made; the code behind that type cannot tell which, so a list by value may come back as the other.
            if (declared.IsGenericType && declared.GetGenericTypeDefinition() == typeof(IReadOnlyList<>) && a is IEnumerable sa && b is IEnumerable sb)
            {
                Sequences(path, sa, sb, false);
                return;
            }
            Report(path, $"{type.Name} != {b.GetType().Name}");
            return;
        }
        if (a is Delegate) return;
        if (a is float x)
        {
            if (BitConverter.SingleToInt32Bits(x) != BitConverter.SingleToInt32Bits((float)b)) Report(path, $"{x:R} != {(float)b:R}");
            return;
        }
        if (a is double dx)
        {
            if (BitConverter.DoubleToInt64Bits(dx) != BitConverter.DoubleToInt64Bits((double)b)) Report(path, $"{dx:R} != {(double)b:R}");
            return;
        }
        if (type.IsPrimitive || type.IsEnum || a is string || a is decimal)
        {
            if (!a.Equals(b)) Report(path, $"{Show(a)} != {Show(b)}");
            return;
        }
        if (StateManifest.StaticKeys.TryGetValue(type, out var key))
        {
            if (!key(a).Equals(key(b))) Report(path, $"{key(a)} != {key(b)}");
            return;
        }
        if (StateManifest.Static.ContainsKey(type))
        {
            if (!ReferenceEquals(a, b) && !a.Equals(b)) Report(path, $"a different {type.Name}");
            return;
        }
        if (!type.IsValueType)
        {
            if (ReferenceEquals(a, b)) return;
            if (!StateManifest.CopiedByValue.Contains(type))
            {
                bool knownA = _seen.TryGetValue(a, out var partner), knownB = _seenBack.TryGetValue(b, out var back);
                if (knownA || knownB)
                {
                    if (!(knownA && knownB && ReferenceEquals(partner, b) && ReferenceEquals(back, a)))
                        Report(path, $"this {type.Name} is shared with another place on one side only");
                    return;
                }
                _seen[a] = b;
                _seenBack[b] = a;
            }
        }
        if (a is IDictionary da)
        {
            Dictionaries(path, da, (IDictionary)b);
            return;
        }
        if (a is not string && a is IEnumerable ea && (type.IsArray || IsCollection(type)))
        {
            Sequences(path, ea, (IEnumerable)b, IsHashSet(type));
            return;
        }
        Fields(path, a, b, type);
    }

    private void Fields(string path, object a, object b, Type type)
    {
        if (StateManifest.PendingTypes.ContainsKey(type)) return;
        bool ghost = _ghosts.Contains(a);
        var only = ghost ? StateManifest.GhostFields[type] : null;
        for (var c = type; c is not null && c != typeof(object) && c != typeof(ValueType); c = c.BaseType)
            foreach (var f in c.GetFields(StateGraph.Declared))
            {
                string name = StateGraph.FieldName(f);
                if (only is not null && !only.Contains(name)) continue;
                string k = StateGraph.Key(f);
                if (StateManifest.Ignored.ContainsKey(k) || StateManifest.PendingFields.ContainsKey(k)) continue;
                Visit(path.Length == 0 ? name : $"{path}.{name}", f.GetValue(a), f.GetValue(b), f.FieldType);
            }
    }

    private void Sequences(string path, IEnumerable a, IEnumerable b, bool unordered)
    {
        var la = a.Cast<object?>().ToList();
        var lb = b.Cast<object?>().ToList();
        if (unordered)
        {
            la = la.OrderBy(SortKey, StringComparer.Ordinal).ToList();
            lb = lb.OrderBy(SortKey, StringComparer.Ordinal).ToList();
        }
        if (la.Count != lb.Count)
        {
            Report(path, $"{la.Count} items != {lb.Count} items");
            return;
        }
        for (int i = 0; i < la.Count; i++) Visit($"{path}[{i}]", la[i], lb[i], typeof(object));
    }

    private void Dictionaries(string path, IDictionary a, IDictionary b)
    {
        if (a.Count != b.Count) Report(path, $"{a.Count} entries != {b.Count} entries");
        var ka = a.Keys.Cast<object>().OrderBy(SortKey, StringComparer.Ordinal).ToList();
        var kb = b.Keys.Cast<object>().OrderBy(SortKey, StringComparer.Ordinal).ToList();
        for (int i = 0; i < Math.Min(ka.Count, kb.Count); i++)
        {
            string shown = SortKey(ka[i]);
            Visit($"{path}[{shown}].key", ka[i], kb[i], typeof(object));
            Visit($"{path}[{shown}]", a[ka[i]], b[kb[i]], typeof(object));
        }
    }

    /// <summary>What orders the entries of a dictionary or set for the comparison: an id where the key has one.</summary>
    private static string SortKey(object? key)
    {
        switch (key)
        {
            case null: return "";
            case int i: return i.ToString("D11");
        }
        foreach (string id in new[] { "Id", "Index" })
            if (key.GetType().GetProperty(id, BindingFlags.Public | BindingFlags.Instance)?.GetValue(key) is int n)
                return n.ToString("D11");
        return key.ToString() ?? "";
    }

    private static bool IsCollection(Type t) =>
        t.IsGenericType && t.GetGenericTypeDefinition() is var d && (d == typeof(List<>) || d == typeof(Queue<>) || IsHashSet(t) || d == typeof(SortedSet<>));

    private static bool IsHashSet(Type t) => t.IsGenericType && t.GetGenericTypeDefinition() == typeof(HashSet<>);

    private static string Show(object? v) => v is null ? "null" : v.GetType().IsPrimitive || v is string || v.GetType().IsEnum ? v.ToString()! : v.GetType().Name;
}
