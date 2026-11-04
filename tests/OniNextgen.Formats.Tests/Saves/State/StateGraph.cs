using System.Reflection;
using System.Runtime.CompilerServices;
using OniNextgen.Scripting;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Saves.State;

/// <summary>Every type of ours reachable from a level world by its instance fields: the owners of state.</summary>
internal static class StateGraph
{
    public const BindingFlags Declared = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    private static readonly Assembly SimulationAssembly = typeof(LevelWorld).Assembly, ScriptingAssembly = typeof(ScriptEngine).Assembly;

    public static bool Ours(Type t) => t.Assembly == SimulationAssembly || t.Assembly == ScriptingAssembly;

    /// <summary>"Fighter" or "Consoles.ConsoleUse": what the manifest and the messages call a type.</summary>
    public static string TypeName(Type t) => t.IsNested ? $"{TypeName(t.DeclaringType!)}.{Bare(t)}" : Bare(t);

    private static string Bare(Type t) => t.Name.Split('`')[0];

    /// <summary>"Health" for an auto-property's backing field, "random" for a primary constructor's captured parameter, else the field's name.</summary>
    public static string FieldName(FieldInfo f)
    {
        string n = f.Name;
        if (n.StartsWith('<'))
        {
            int end = n.IndexOf('>');
            return n[1..end];
        }
        return n;
    }

    public static string Key(FieldInfo f) => $"{TypeName(f.DeclaringType!)}.{FieldName(f)}";

    public static IEnumerable<FieldInfo> FieldsOf(Type t)
    {
        for (var c = t; c is not null && c != typeof(object) && (Ours(c) || c.Assembly == typeof(StateGraph).Assembly); c = c.BaseType)
            foreach (var f in (c.IsGenericType ? c.GetGenericTypeDefinition() : c).GetFields(Declared)) yield return f;
    }

    public static IReadOnlyCollection<Type> Owners()
    {
        var all = SimulationAssembly.GetTypes().Concat(ScriptingAssembly.GetTypes()).ToArray();
        var seen = new HashSet<Type>();
        var todo = new Queue<Type>();
        void Add(Type t)
        {
            if (t.IsGenericType && !t.IsGenericTypeDefinition) t = t.GetGenericTypeDefinition();
            if (!Ours(t) || t.IsEnum || StateManifest.Static.ContainsKey(t) || StateManifest.StaticKeys.ContainsKey(t)) return;
            if (seen.Add(t)) todo.Enqueue(t);
        }
        Add(typeof(LevelWorld));
        while (todo.TryDequeue(out var t))
        {
            if (t.IsInterface || t.IsAbstract)
                foreach (var impl in all.Where(x => !x.IsAbstract && t.IsAssignableFrom(x) && !x.IsDefined(typeof(CompilerGeneratedAttribute)))) Add(impl);
            if (StateManifest.PendingTypes.ContainsKey(t)) continue;
            foreach (var f in FieldsOf(t))
            {
                if (typeof(Delegate).IsAssignableFrom(f.FieldType) || StateManifest.Ignored.ContainsKey(Key(f)) || StateManifest.PendingFields.ContainsKey(Key(f))) continue;
                foreach (var part in Parts(f.FieldType)) Add(part);
            }
        }
        return seen;
    }

    private static IEnumerable<Type> Parts(Type t)
    {
        if (t.IsArray) return Parts(t.GetElementType()!);
        if (t.IsGenericType) return t.GetGenericArguments().SelectMany(Parts).Append(t);
        return new[] { t };
    }
}
