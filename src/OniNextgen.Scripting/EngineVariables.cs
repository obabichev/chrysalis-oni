namespace OniNextgen.Scripting;

/// <summary>
/// The engine variables scripts read and assign (docs/formats/bsl.md §9: <c>save_point</c>, fog, …). Each has a fixed
/// type; an assignment converts the value like a script assignment (R-BslTypes) and raises <see cref="Changed"/>.
/// Names are case-sensitive.
/// </summary>
public sealed class EngineVariables
{
    private readonly Dictionary<string, (BslValue Value, bool ReadOnly)> _variables = new(StringComparer.Ordinal);

    /// <summary>Raised after a successful <see cref="TrySet"/> with the converted value.</summary>
    public event Action<string, BslValue>? Changed;

    /// <summary>Adds a variable (or redefines it); its type is the initial value's.</summary>
    public void Define(string name, BslValue initial, bool readOnly = false)
    {
        if (initial.Type == BslType.Void) throw new ArgumentException("an engine variable needs a type", nameof(initial));
        _variables[name] = (initial, readOnly);
    }

    public bool Contains(string name) => _variables.ContainsKey(name);

    public bool TryGet(string name, out BslValue value)
    {
        bool found = _variables.TryGetValue(name, out var v);
        value = v.Value;
        return found;
    }

    /// <summary>Assigns with conversion; false with a message for an unknown or read-only variable or an illegal conversion.</summary>
    public bool TrySet(string name, BslValue value, out string? error)
    {
        if (!_variables.TryGetValue(name, out var v))
        {
            error = $"'{name}' is not an engine variable";
            return false;
        }
        if (v.ReadOnly)
        {
            error = $"engine variable '{name}' is read-only";
            return false;
        }
        if (!ScriptEngine.TryConvert(value, v.Value.Type, out var converted))
        {
            error = $"cannot assign a {value.Type.ToString().ToLowerInvariant()} to the {v.Value.Type.ToString().ToLowerInvariant()} '{name}'";
            return false;
        }
        _variables[name] = (converted, false);
        error = null;
        Changed?.Invoke(name, converted);
        return true;
    }

    /// <exception cref="KeyNotFoundException">No such variable.</exception>
    public BslValue this[string name] => _variables[name].Value;

    public IReadOnlyCollection<string> Names => _variables.Keys;
}
