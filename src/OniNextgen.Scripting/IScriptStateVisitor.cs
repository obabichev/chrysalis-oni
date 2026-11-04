namespace OniNextgen.Scripting;

/// <summary>
/// One walk over state, for saving, loading and the strict hash alike (mid-level saves spec §4.1). Each method takes the
/// current value and returns the value to keep: a writer or hasher returns what it was given, a reader what the snapshot
/// holds, so <c>_ticks = v.Int(_ticks);</c> is the whole of saving and loading that field, for fields and properties alike.
/// This part is what the script engine needs; the simulation's <c>IStateVisitor</c> extends it with references.
/// </summary>
public interface IScriptStateVisitor
{
    /// <summary>True in the reader: the values passed in mean nothing and nothing may be dereferenced from them.</summary>
    bool Loading { get; }

    bool Bool(bool value);
    int Int(int value);
    uint UInt(uint value);

    /// <summary>By its bits: NaN and −0 come back as they went in.</summary>
    float Float(float value);

    /// <summary>Null stays null.</summary>
    string? Str(string? value);

    /// <summary>A collection's length; the reader refuses a negative one or one longer than the bytes left.</summary>
    int Count(int count);
}

/// <summary>A snapshot that cannot be read into this world: a broken file, or one made by other data or code.</summary>
public class SnapshotException(string message) : Exception(message);

public static class ScriptStateVisit
{
    public static BslValue Bsl(this IScriptStateVisitor v, BslValue value)
    {
        var type = (BslType)v.Int((int)value.Type);
        int i = v.Int(value.Int);
        float f = v.Float(value.Float);
        string? s = v.Str(value.String);
        return new BslValue(type, i, f, s);
    }

    public static SourcePos Pos(this IScriptStateVisitor v, SourcePos value)
    {
        string file = v.Str(value.File) ?? "";
        return new SourcePos(file, v.Int(value.Line));
    }

    /// <summary>
    /// A string-keyed map in ordinal key order. The reader adds to the map as it is (after <see cref="Dictionary{TKey,TValue}.Clear"/>).
    /// Use only for maps the code looks up and never enumerates (the rule in the plan's "Canonical dictionary order").
    /// </summary>
    public static void BslMap(this IScriptStateVisitor v, Dictionary<string, BslValue> map)
    {
        int count = v.Count(map.Count);
        if (v.Loading)
        {
            map.Clear();
            for (int i = 0; i < count; i++)
            {
                string key = v.Str(null) ?? throw new SnapshotException("a null variable name");
                map[key] = v.Bsl(default);
            }
            return;
        }
        foreach (var (key, value) in map.OrderBy(e => e.Key, StringComparer.Ordinal))
        {
            v.Str(key);
            v.Bsl(value);
        }
    }
}
