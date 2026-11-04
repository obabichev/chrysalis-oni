using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;

namespace OniNextgen.Formats.Tests.Saves.State;

/// <summary>
/// The field guard (spec §8.2): every instance field of every owner of state is saved by its owner's <c>VisitState</c> or listed in
/// <see cref="StateManifest"/>. A problem reads <c>KIND Owner.Field (Type): what to do</c>, and <see cref="Report"/> is what the failing test prints.
/// </summary>
internal static class FieldGuard
{
    public static IReadOnlyList<string> Problems(Type? root = null, Assembly? also = null)
    {
        StateManifest.Lock.EnterReadLock();
        try { return Check(root, also); }
        finally { StateManifest.Lock.ExitReadLock(); }
    }

    private static IReadOnlyList<string> Check(Type? root, Assembly? also)
    {
        var problems = new List<string>();
        var owners = StateGraph.Owners(root, also);
        foreach (var type in owners.OrderBy(StateGraph.TypeName, StringComparer.Ordinal))
        {
            if (type.IsInterface || StateManifest.PendingTypes.ContainsKey(type)) continue;
            var fields = StateGraph.FieldsOf(type).Where(f => !typeof(Delegate).IsAssignableFrom(f.FieldType)).ToList();
            if (fields.Count == 0) continue;
            CheckOwner(type, fields, problems);
        }
        Stale(owners, problems);
        return problems;
    }

    /// <summary>One type's problems (the guard's own tests); <paramref name="codec"/> judges it as a value, without a line in the manifest.</summary>
    public static IReadOnlyList<string> ProblemsOf(Type type, (Type Holder, string Method)? codec = null)
    {
        StateManifest.Lock.EnterReadLock();
        try
        {
            var problems = new List<string>();
            CheckOwner(type, StateGraph.FieldsOf(type).Where(f => !typeof(Delegate).IsAssignableFrom(f.FieldType)).ToList(), problems, codec);
            return problems;
        }
        finally { StateManifest.Lock.ExitReadLock(); }
    }

    /// <summary>What the failing test prints: a headline, then one problem per line.</summary>
    public static string Report(IReadOnlyList<string> problems)
    {
        var text = new StringBuilder($"State field guard: {problems.Count} problem(s). See the plan's \"Field guard\" section.\n");
        foreach (string p in problems) text.Append("  ").Append(p).Append('\n');
        return text.ToString();
    }

    private static void CheckOwner(Type type, List<FieldInfo> fields, List<string> problems, (Type Holder, string Method)? codec = null)
    {
        string name = StateGraph.TypeName(type);
        codec ??= StateManifest.Values.TryGetValue(type, out var listed) ? listed : null;
        var entries = Entries(type, codec, out var host, out string howToAdd);
        if (entries.Count == 0)
        {
            problems.Add($"NO STATE {name}: {fields.Count} field(s) and no way to save them. Give it `void VisitState(IStateVisitor v)`, a codec in StateManifest.Values, a StateManifest.InlinedIn line, or StateManifest.Static.");
            return;
        }
        var (reads, writes) = IlScan.Touched(entries, m => Follow(m, type, host, codec is not null));
        bool value = codec is not null;
        foreach (var f in fields)
        {
            string key = StateGraph.Key(f);
            string shown = $"{key} ({Short(f.FieldType)})";
            if (StateManifest.Ignored.ContainsKey(key) || StateManifest.SavedElsewhere.ContainsKey(key) || StateManifest.PendingFields.ContainsKey(key)) continue;
            string field = StateGraph.FieldName(f);
            bool read = reads.Contains(f), written = writes.Contains(f);
            if (value ? !read : !read && !written)   // a codec's new X(...) writes every field through the constructor, so only a read counts
                problems.Add(value
                    ? $"UNSAVED {shown}: {howToAdd} never reads it, so a load loses it. Read it there and pass it to the constructor, or list it in StateManifest.Ignored or SavedElsewhere with a reason."
                    : $"UNSAVED {shown}: {howToAdd} neither reads nor writes it. Add `{field} = v.Int({field});` (the method for its type), or list it in StateManifest.Ignored or SavedElsewhere with a reason.");
            else if (!value && !f.IsInitOnly && !written)
                problems.Add($"NOT LOADED {shown}: {howToAdd} reads it but never assigns it, so a load loses it. Write `{field} = v.Int({field});`, not `v.Int({field});`.");
            if (HashOrdered(f.FieldType) && !StateManifest.LookupOnly.ContainsKey(key))
                problems.Add($"UNORDERED {shown}: its enumeration order depends on its history. Make it a SortedDictionary or SortedSet, or if the code only looks things up and removes, add it to StateManifest.LookupOnly with a reason.");
        }
    }

    private static List<MethodBase> Entries(Type type, (Type Holder, string Method)? value, out Type? host, out string how)
    {
        host = null;
        if (value is { } codec)
        {
            host = codec.Holder;
            how = $"the codec {codec.Holder.Name}.{codec.Method}";
            return codec.Holder.GetMethods(BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Where(m => m.Name == codec.Method).Cast<MethodBase>().ToList();
        }
        var owner = StateManifest.InlinedIn.GetValueOrDefault(type) ?? type;
        host = owner;
        how = $"{StateGraph.TypeName(owner)}.VisitState";
        return owner.GetMethods(StateGraph.Declared).Where(m => m.Name == "VisitState").Cast<MethodBase>().ToList();
    }

    /// <summary>
    /// A VisitState's reach: its own type's methods and accessors, its nested types and lambdas, and the holder's helpers. A value
    /// codec's reach is the holder's helpers and the record's property getters only: its synthesized members (<c>&lt;Clone&gt;$</c>
    /// behind <c>with</c>, the copy constructor, Equals, ToString, Deconstruct) read every field and would hide a dropped one.
    /// </summary>
    private static bool Follow(MethodBase callee, Type owner, Type? host, bool value)
    {
        var declaring = callee.DeclaringType;
        if (declaring is null) return false;
        if (declaring.IsGenericType) declaring = declaring.GetGenericTypeDefinition();
        if (value && declaring == owner) return callee.IsSpecialName && callee.Name.StartsWith("get_", StringComparison.Ordinal);
        return Within(declaring, owner) || (host is not null && Within(declaring, host));
    }

    private static bool Within(Type t, Type outer)
    {
        for (var c = t; c is not null; c = c.DeclaringType)
            if (c == outer) return true;
        return false;
    }

    private static bool HashOrdered(Type t) =>
        t.IsGenericType && (t.GetGenericTypeDefinition() == typeof(Dictionary<,>) || t.GetGenericTypeDefinition() == typeof(HashSet<>));

    private static string Short(Type t) => t.IsGenericType
        ? $"{t.Name.Split('`')[0]}<{string.Join(",", t.GetGenericArguments().Select(Short))}>"
        : t.Name;

    private static void Stale(IReadOnlyCollection<Type> owners, List<string> problems)
    {
        var known = new HashSet<string>(owners.SelectMany(StateGraph.FieldsOf).Select(StateGraph.Key));
        foreach (var (list, keys) in new (string, IEnumerable<string>)[]
                 {
                     ("Ignored", StateManifest.Ignored.Keys), ("SavedElsewhere", StateManifest.SavedElsewhere.Keys),
                     ("PendingFields", StateManifest.PendingFields.Keys), ("LookupOnly", StateManifest.LookupOnly.Keys),
                     ("GhostFields", StateManifest.GhostFields.SelectMany(g => g.Value.Select(n => $"{StateGraph.TypeName(g.Key)}.{n}"))),
                 })
            problems.AddRange(StaleLines(list, keys, known));
    }

    /// <summary>One line per key of <paramref name="list"/> that names no known field.</summary>
    public static IEnumerable<string> StaleLines(string list, IEnumerable<string> keys, IReadOnlySet<string> known) =>
        keys.Where(k => !known.Contains(k) && !OwnerGone(k)).Select(k => $"STALE {k}: StateManifest.{list} names a field that does not exist. Remove the line.");

    /// <summary>A line about a type the walk stopped before (a pending owner's field) is not stale.</summary>
    private static bool OwnerGone(string key)
    {
        string typeName = key[..key.LastIndexOf('.')];
        return StateManifest.PendingTypes.Keys.Any(t => StateGraph.TypeName(t) == typeName);
    }
}
