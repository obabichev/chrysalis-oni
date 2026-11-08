using OniNextgen.Scripting;

namespace OniNextgen.Formats.Tests.Saves.State;

/// <summary>Plain bytes for testing the script engine's state without the simulation's writer (Task 4 uses the real ones through this interface only).</summary>
internal sealed class ListVisitor : IScriptStateVisitor
{
    private readonly List<object?> _values;
    private int _next;

    public ListVisitor() => _values = new List<object?>();

    public ListVisitor(ListVisitor written)
    {
        _values = written._values;
        Loading = true;
    }

    public bool Loading { get; }
    public IReadOnlyList<object?> Values => _values;

    private T Pass<T>(T value)
    {
        if (Loading) return (T)_values[_next++]!;
        _values.Add(value);
        return value;
    }

    public bool Bool(bool value) => Pass(value);
    public int Int(int value) => Pass(value);
    public uint UInt(uint value) => Pass(value);
    public float Float(float value) => Pass(value);
    public string? Str(string? value)
    {
        if (Loading) return (string?)_values[_next++];
        _values.Add(value);
        return value;
    }
    public int Count(int count) => Pass(count);
}
