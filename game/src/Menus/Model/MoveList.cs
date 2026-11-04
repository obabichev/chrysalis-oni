using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using OniNextgen.Game.Controls;

namespace OniNextgen.Game.Menus;

/// <summary>The groups of the info screen's list, in the order it shows them.</summary>
public enum MoveSection { Combos, Specials, Standing, Crouched, Running, Air, GettingUp, Throws, Escapes, Defence }

/// <summary>
/// A row of the list: <paramref name="Id"/> names its text in our string table (<see cref="MoveList.NameKey"/>,
/// <see cref="MoveList.NoteKey"/>); <paramref name="Keys"/> is its input, with <c>{action}</c> for a rebindable action's
/// input and <c>{word}</c> for a word of the table (<see cref="MoveList.WordKey"/>); <paramref name="Picture"/> is the
/// picture naming the data's diary page that teaches it (null: no page does).
/// </summary>
public sealed record MoveEntry(string Id, MoveSection Section, string Keys, string? Picture = null);

/// <summary>
/// What Konoko can do hand to hand (the info screen, hud.md §3.5): our own list and words, from
/// docs/formats/throws-and-inputs.md §2, with the moves that have no diary page too. <c>MoveListRealDataTests</c> plays
/// every row through the player's input in both data sets, so a row that stops working fails a test. The inputs are those
/// of the fight stance: a direction counts from the camera heading (movement.md §11). Pure C# (no Godot types) so the
/// tests can compile it.
/// </summary>
public static class MoveList
{
    /// <summary>The word shown for an action without an input.</summary>
    public const string Unbound = "unbound";

    private const string Prefix = "move";
    private const string P = "{punch}", K = "{kick}", F = "{move_forward}", B = "{move_back}", C = "{crouch}", J = "{jump}";
    private const string Side = "{move_left} / {move_right}";

    private static readonly Regex Token = new(@"\{([a-z0-9_]+)\}", RegexOptions.CultureInvariant);

    public static IReadOnlyList<MoveEntry> All { get; } = new MoveEntry[]
    {
        new("punch_punch_punch", MoveSection.Combos, $"{P}, {P}, {P}", "Level02move"),
        new("punch_punch_kick", MoveSection.Combos, $"{P}, {P}, {K}", "Lev01PPK"),
        new("kick_kick_kick", MoveSection.Combos, $"{K}, {K}, {K}", "Level03move"),
        new("kick_kick_forward_kick", MoveSection.Combos, $"{K}, {K}, {F} + {K}", "Level06move"),

        new("back_forward_kick", MoveSection.Specials, $"{B}, {F} + {K}", "Level04move"),
        new("side_forward_kick", MoveSection.Specials, $"{Side}, {F} + {K}", "Level12move"),
        new("rising_kick", MoveSection.Specials, $"{C}, {{release}}, {K}", "Level08move"),
        new("rising_punch", MoveSection.Specials, $"{C}, {{release}}, {P}", "Level10move"),

        new("punch", MoveSection.Standing, P),
        new("kick", MoveSection.Standing, K),
        new("forward_punch", MoveSection.Standing, $"{F} + {P}"),
        new("forward_kick", MoveSection.Standing, $"{F} + {K}"),
        new("back_punch", MoveSection.Standing, $"{B} + {P}"),
        new("back_kick", MoveSection.Standing, $"{B} + {K}"),
        new("side_punch", MoveSection.Standing, $"{Side} + {P}"),
        new("side_kick", MoveSection.Standing, $"{Side} + {K}"),
        new("low_punch", MoveSection.Standing, $"{C} + {P}"),
        new("low_kick", MoveSection.Standing, $"{C} + {K}"),

        new("crouched_punch", MoveSection.Crouched, $"{C} + {P}"),
        new("crouched_kick", MoveSection.Crouched, $"{C} + {K}"),
        new("crouched_forward_punch", MoveSection.Crouched, $"{C} + {F} + {P}"),
        new("crouched_forward_kick", MoveSection.Crouched, $"{C} + {F} + {K}"),

        new("run_punch", MoveSection.Running, $"{F} + {P}"),
        new("run_kick", MoveSection.Running, $"{F} + {K}"),
        new("run_back_punch", MoveSection.Running, $"{B} + {P}"),
        new("run_back_kick", MoveSection.Running, $"{B} + {K}"),
        new("run_side_punch", MoveSection.Running, $"{Side} + {P}"),
        new("run_side_kick", MoveSection.Running, $"{Side} + {K}"),

        new("flip", MoveSection.Air, $"{J}, {C}", "Lev01Flip"),
        new("air_punch", MoveSection.Air, $"{J}, {P}"),
        new("air_kick", MoveSection.Air, $"{J}, {K}"),
        new("air_back_punch", MoveSection.Air, $"{J}, {B} + {P}"),
        new("air_back_kick", MoveSection.Air, $"{J}, {B} + {K}"),

        new("getup_punch", MoveSection.GettingUp, P),
        new("getup_kick", MoveSection.GettingUp, K),
        new("getup_back_kick", MoveSection.GettingUp, $"{B} + {K}"),

        new("throw_punch", MoveSection.Throws, $"{F} + {P}", "Lev01Throw"),
        new("throw_kick", MoveSection.Throws, $"{F} + {K}", "Lev01Throw"),
        new("throw_behind_punch", MoveSection.Throws, $"{F} + {P}", "Level11move"),
        new("throw_behind_kick", MoveSection.Throws, $"{F} + {K}", "Level11move"),
        new("run_throw_punch", MoveSection.Throws, $"{F} + {P}", "Level09move"),
        new("run_throw_kick", MoveSection.Throws, $"{F} + {K}", "Lev01RunThrow"),
        new("disarm_punch", MoveSection.Throws, $"{F} + {P}", "Lev01Disarm"),
        new("disarm_kick", MoveSection.Throws, $"{F} + {K}", "Level19move"),

        new("roll", MoveSection.Escapes, $"{C} + {F}", "Lev01Escape"),
        new("cartwheel", MoveSection.Escapes, $"{C} + {B}", "Lev01Escape"),
        new("side_escape", MoveSection.Escapes, $"{C} + {Side}", "Lev01Escape"),
        new("slide", MoveSection.Escapes, $"{F} × 2, {C}", "Lev01Slide"),

        new("block", MoveSection.Defence, "{no_keys}", "Lev01Block"),
        new("block_low", MoveSection.Defence, C, "Lev01Block"),
    };

    public static string NameKey(MoveEntry entry) => $"{Prefix}.{entry.Id}.name";

    public static string NoteKey(MoveEntry entry) => $"{Prefix}.{entry.Id}.note";

    public static string SectionKey(MoveSection section) => $"{Prefix}.section.{section.ToString().ToLowerInvariant()}";

    public static string WordKey(string word) => $"{Prefix}.word.{word}";

    /// <summary>The tokens of a row's input, in order.</summary>
    public static IEnumerable<string> Tokens(string keys) => Token.Matches(keys).Select(m => m.Groups[1].Value);

    /// <summary>
    /// A row's input in the player's bindings: on the keyboard and mouse an action's first input (its second slot when the
    /// first is empty), with <paramref name="pad"/> its pad input; <paramref name="label"/> names an input, <paramref name="word"/>
    /// a word of the table (<see cref="Unbound"/> for an action without an input).
    /// </summary>
    public static string Keys(MoveEntry entry, InputBindings bindings, bool pad, Func<InputBinding, string> label, Func<string, string> word) =>
        Token.Replace(entry.Keys, match =>
        {
            string token = match.Groups[1].Value;
            if (ActionCatalog.Find(token) is null) return word(token);
            var input = pad ? bindings.Get(token, BindingColumn.Pad) : bindings.Get(token, BindingColumn.Primary);
            if (!pad && input.IsNone) input = bindings.Get(token, BindingColumn.Secondary);
            return input.IsNone ? word(Unbound) : label(input);
        });
}
