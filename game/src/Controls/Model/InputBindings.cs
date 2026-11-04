using System;
using System.Collections.Generic;
using System.Linq;

namespace OniNextgen.Game.Controls;

/// <summary>An action's three slots: two keyboard/mouse inputs and one gamepad input.</summary>
public enum BindingColumn { Primary, Secondary, Pad }

/// <summary>
/// What a <see cref="InputBindings.Bind"/> did: accepted or not; on a conflict the action that gave its input up
/// (<see cref="SwappedWith"/>, which got the bound slot's previous input) and whether that left it without any input
/// of that family (<see cref="OtherLeftUnbound"/>: shown in red); a refused input, encoded (a reserved key, or an input
/// of the wrong family for the slot).
/// </summary>
public sealed record BindResult(bool Accepted, string? SwappedWith, bool OtherLeftUnbound, string? RefusedKey);

/// <summary>
/// The player's bindings of the rebindable actions (milestone 6, the rulings "Rebindable actions" and "Conflicts";
/// Review Focus 2). Two families never mix: keys and mouse buttons go in the primary and secondary slots, gamepad
/// inputs in the pad slot; pad-only actions take no keyboard input; Esc and F2–F12 are refused. Within a family an input
/// belongs to one slot: binding X to (A, s) when (B, t) holds X gives (B, t) A's previous input of slot s — a swap — and
/// when that was empty B's slot becomes empty (flagged when B has nothing left in the family). Leaving the Controls tab
/// restores the defaults of a required action left without a keyboard/mouse input (<see cref="RestoreRequired"/>).
/// Stored as <c>[controls] bind.&lt;action&gt; = "&lt;primary&gt;;&lt;secondary&gt;;&lt;pad&gt;"</c>; stored garbage, an
/// unknown action, a reserved key or an input of the wrong family is dropped with a warning (that slot keeps its
/// default), and a duplicate keeps the action that comes first in <see cref="ActionCatalog.Rebindable"/>. Pure C# (no
/// Godot types) so the tests can compile it.
/// </summary>
public sealed class InputBindings
{
    private static readonly BindingColumn[] KeyboardColumns = { BindingColumn.Primary, BindingColumn.Secondary };
    private static readonly BindingColumn[] PadColumns = { BindingColumn.Pad };

    // Action → its three slots, indexed by BindingColumn; in catalogue order.
    private readonly Dictionary<string, InputBinding[]> _slots;

    private InputBindings() =>
        _slots = ActionCatalog.Rebindable.ToDictionary(a => a.Action, a => new[] { a.Primary, a.Secondary, a.Pad });

    public static InputBindings Defaults() => new();

    /// <summary>The input in <paramref name="column"/> of <paramref name="action"/> (none for an unknown action).</summary>
    public InputBinding Get(string action, BindingColumn column) => _slots.TryGetValue(action, out var slots) ? slots[(int)column] : InputBinding.None;

    /// <summary>Binds <paramref name="input"/> to one slot (none clears it), swapping with whoever held it in the same family.</summary>
    public BindResult Bind(string action, BindingColumn column, InputBinding input)
    {
        if (ActionCatalog.Find(action) is not { } info || !Fits(info, column, input)) return new BindResult(false, null, false, input.Encode());
        var slots = _slots[action];
        var previous = slots[(int)column];
        if (input.IsNone)
        {
            slots[(int)column] = InputBinding.None;
            return new BindResult(true, null, false, null);
        }
        if (previous == input) return new BindResult(true, null, false, null);
        var holder = Holder(input, except: (action, column));
        slots[(int)column] = input;
        if (holder is not { } held) return new BindResult(true, null, false, null);
        var (other, otherColumn) = held;
        _slots[other][(int)otherColumn] = Fits(ActionCatalog.Find(other)!, otherColumn, previous) ? previous : InputBinding.None;
        if (other == action) return new BindResult(true, null, false, null);   // the action's own other slot: a swap within it
        return new BindResult(true, other, !HasAny(other, input.IsPad), null);
    }

    public void Clear(string action, BindingColumn column)
    {
        if (_slots.TryGetValue(action, out var slots)) slots[(int)column] = InputBinding.None;
    }

    /// <summary>Restores every slot of <paramref name="action"/>; any other action holding one of those defaults loses it.</summary>
    public void Reset(string action) => ResetColumns(action, KeyboardColumns.Concat(PadColumns));

    public void ResetAll()
    {
        foreach (var info in ActionCatalog.Rebindable) _slots[info.Action] = new[] { info.Primary, info.Secondary, info.Pad };
    }

    /// <summary>
    /// The actions without any input of one family that should have one: on the keyboard and mouse every action but
    /// the pad-only ones; on the pad every action whose default has a pad input. In catalogue order.
    /// </summary>
    public IReadOnlyList<string> Unbound(bool pad) =>
        ActionCatalog.Rebindable.Where(a => pad ? !a.Pad.IsNone : !a.PadOnly).Where(a => !HasAny(a.Action, pad)).Select(a => a.Action).ToList();

    /// <summary>The required actions (moves, jump, punch, kick, fire, use) without a keyboard/mouse input.</summary>
    public IReadOnlyList<string> RequiredUnbound() =>
        ActionCatalog.Rebindable.Where(a => a.Required && !HasAny(a.Action, pad: false)).Select(a => a.Action).ToList();

    /// <summary>
    /// Leaving the Controls tab: every required action without a keyboard/mouse input gets its default keyboard/mouse
    /// inputs back (taken from whoever holds them, which may restore another required action in turn); returns the
    /// restored actions in the order they were restored.
    /// </summary>
    public IReadOnlyList<string> RestoreRequired()
    {
        var restored = new List<string>();
        for (int round = 0; round < ActionCatalog.Rebindable.Count; round++)
        {
            var missing = RequiredUnbound();
            if (missing.Count == 0) break;
            foreach (var action in missing.Where(a => !HasAny(a, pad: false)))
            {
                ResetColumns(action, KeyboardColumns);
                restored.Add(action);
            }
        }
        return restored;
    }

    /// <summary>Every action's slots as <c>bind.&lt;action&gt;</c> → <c>"&lt;primary&gt;;&lt;secondary&gt;;&lt;pad&gt;"</c>, in catalogue order.</summary>
    public IReadOnlyDictionary<string, string> Save()
    {
        var stored = new Dictionary<string, string>();
        foreach (var (action, slots) in _slots) stored["bind." + action] = string.Join(";", slots.Select(b => b.Encode()));
        return stored;
    }

    /// <summary>The defaults with the stored slots over them (see the class summary for what is dropped).</summary>
    public static InputBindings Load(IReadOnlyDictionary<string, string> stored, Action<string>? warn = null)
    {
        var bindings = new InputBindings();
        foreach (var (key, value) in stored)
        {
            if (!key.StartsWith("bind.", StringComparison.Ordinal))
            {
                warn?.Invoke($"controls: '{key}' is not a binding; ignored");
                continue;
            }
            string action = key["bind.".Length..];
            if (ActionCatalog.Find(action) is not { } info)
            {
                warn?.Invoke($"controls: no action '{action}'; its binding is ignored");
                continue;
            }
            var parts = value.Split(';');
            if (parts.Length != 3)
            {
                warn?.Invoke($"controls: {key} = '{value}' does not have three slots; the defaults stay");
                continue;
            }
            for (int i = 0; i < 3; i++)
            {
                var column = (BindingColumn)i;
                InputBinding input;
                try
                {
                    input = InputBinding.Decode(parts[i]);
                }
                catch (FormatException ex)
                {
                    warn?.Invoke($"controls: {key}: {ex.Message}; the default stays");
                    continue;
                }
                if (!Fits(info, column, input))
                {
                    warn?.Invoke($"controls: {key}: {input} cannot be bound to the {column} slot; the default stays");
                    continue;
                }
                bindings._slots[action][i] = input;
            }
        }
        bindings.DropDuplicates(warn);
        return bindings;
    }

    /// <summary><paramref name="input"/> may go in <paramref name="column"/> of <paramref name="info"/>: the right family, not a reserved key.</summary>
    private static bool Fits(ActionInfo info, BindingColumn column, InputBinding input)
    {
        if (input.IsNone) return true;
        if (input.Kind == BindingKind.Key && ActionCatalog.ReservedKeys.Contains(input.Code)) return false;
        return column == BindingColumn.Pad ? input.IsPad : !input.IsPad && !info.PadOnly;
    }

    private static BindingColumn[] Family(bool pad) => pad ? PadColumns : KeyboardColumns;

    private bool HasAny(string action, bool pad) => Family(pad).Any(c => !_slots[action][(int)c].IsNone);

    /// <summary>The slot holding <paramref name="input"/> in its family, other than <paramref name="except"/>.</summary>
    private (string Action, BindingColumn Column)? Holder(InputBinding input, (string Action, BindingColumn Column) except)
    {
        foreach (var (action, slots) in _slots)
            foreach (var column in Family(input.IsPad))
                if (slots[(int)column] == input && (action, column) != except)
                    return (action, column);
        return null;
    }

    /// <summary>Sets <paramref name="columns"/> of <paramref name="action"/> to their defaults, clearing those inputs wherever else they are.</summary>
    private void ResetColumns(string action, IEnumerable<BindingColumn> columns)
    {
        var info = ActionCatalog.Find(action);
        if (info is null) return;
        var defaults = new[] { info.Primary, info.Secondary, info.Pad };
        foreach (var column in columns)
        {
            var input = defaults[(int)column];
            if (!input.IsNone && Holder(input, except: (action, column)) is { } held) _slots[held.Action][(int)held.Column] = InputBinding.None;
            _slots[action][(int)column] = input;
        }
    }

    /// <summary>Within each family an input stays only in its first slot in catalogue order (columns left to right).</summary>
    private void DropDuplicates(Action<string>? warn)
    {
        var seen = new Dictionary<InputBinding, string>();
        foreach (var (action, slots) in _slots)
            for (int i = 0; i < 3; i++)
            {
                var input = slots[i];
                if (input.IsNone) continue;
                if (seen.TryGetValue(input, out var first))
                {
                    warn?.Invoke($"controls: {input} is bound to {first} and {action}; {action} loses it");
                    slots[i] = InputBinding.None;
                }
                else seen[input] = action;
            }
    }
}
