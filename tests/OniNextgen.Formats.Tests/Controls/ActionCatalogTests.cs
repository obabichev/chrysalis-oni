using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using OniNextgen.Game.Controls;
using OniNextgen.Game.Localization;

namespace OniNextgen.Formats.Tests.Controls;

/// <summary>The rebindable actions and their defaults (the ruling "Rebindable actions"): today's keys exactly, the pad layout of the ruling.</summary>
public class ActionCatalogTests
{
    private static InputBinding Key(int code) => InputBinding.OfKey(code);

    private static InputBinding Letter(char c) => InputBinding.OfKey(c);

    private static void AssertDefaults(string action, InputBinding primary, InputBinding secondary, InputBinding pad)
    {
        var info = ActionCatalog.Find(action);
        Assert.NotNull(info);
        Assert.Equal((primary, secondary, pad), (info!.Primary, info.Secondary, info.Pad));
    }

    [Fact]
    public void Defaults_cover_every_rebindable_action_without_duplicates_per_family()
    {
        var actions = ActionCatalog.Rebindable.Select(a => a.Action).ToList();
        Assert.Equal(actions.Distinct().Count(), actions.Count);
        Assert.Equal(26, actions.Count);
        var keyboard = ActionCatalog.Rebindable.SelectMany(a => new[] { a.Primary, a.Secondary }).Where(b => !b.IsNone).ToList();
        var pad = ActionCatalog.Rebindable.Select(a => a.Pad).Where(b => !b.IsNone).ToList();
        Assert.Equal(keyboard.Distinct().Count(), keyboard.Count);
        Assert.Equal(pad.Distinct().Count(), pad.Count);
        Assert.All(keyboard, b => Assert.False(b.IsPad));
        Assert.All(pad, b => Assert.True(b.IsPad));
        Assert.DoesNotContain(keyboard, b => b.Kind == BindingKind.Key && ActionCatalog.ReservedKeys.Contains(b.Code));
        foreach (var info in ActionCatalog.Rebindable)
        {
            Assert.Same(info, ActionCatalog.Find(info.Action));
            if (info.PadOnly) Assert.True(info.Primary.IsNone && info.Secondary.IsNone && !info.Required);
            else Assert.False(info.Primary.IsNone, info.Action);
        }
        Assert.Null(ActionCatalog.Find("respawn"));
        Assert.Null(ActionCatalog.Find("nothing"));
    }

    [Fact]
    public void Defaults_match_the_milestone_5a_keys()
    {
        var none = InputBinding.None;
        AssertDefaults("move_forward", Letter('W'), Key(ActionCatalog.KeyUp), InputBinding.OfPadAxis(ActionCatalog.AxisLeftY, -1));
        AssertDefaults("move_back", Letter('S'), Key(ActionCatalog.KeyDown), InputBinding.OfPadAxis(ActionCatalog.AxisLeftY, 1));
        AssertDefaults("move_left", Letter('A'), Key(ActionCatalog.KeyLeft), InputBinding.OfPadAxis(ActionCatalog.AxisLeftX, -1));
        AssertDefaults("move_right", Letter('D'), Key(ActionCatalog.KeyRight), InputBinding.OfPadAxis(ActionCatalog.AxisLeftX, 1));
        Assert.Equal(Key(ActionCatalog.KeyCapslock), ActionCatalog.Find("sprint")!.Primary);
        Assert.Equal(Key(ActionCatalog.KeyAlt), ActionCatalog.Find("walk")!.Primary);
        Assert.Equal(Key(ActionCatalog.KeySpace), ActionCatalog.Find("jump")!.Primary);
        Assert.Equal((Key(ActionCatalog.KeyShift), Letter('C')), (ActionCatalog.Find("crouch")!.Primary, ActionCatalog.Find("crouch")!.Secondary));
        Assert.Equal(Key(ActionCatalog.KeyCtrl), ActionCatalog.Find("use")!.Primary);
        Assert.Equal(Key(ActionCatalog.KeyTab), ActionCatalog.Find("hypo")!.Primary);
        Assert.Equal(Letter('O'), ActionCatalog.Find("objective")!.Primary);
        Assert.Equal(Letter('F'), ActionCatalog.Find("punch")!.Primary);
        Assert.Equal(Letter('Q'), ActionCatalog.Find("swap")!.Primary);
        Assert.Equal(Letter('E'), ActionCatalog.Find("drop_weapon")!.Primary);
        Assert.Equal(Letter('R'), ActionCatalog.Find("reload")!.Primary);
        Assert.Equal(Letter('H'), ActionCatalog.Find(ActionCatalog.HudHelp)!.Primary);
        Assert.Equal(InputBinding.OfMouse(ActionCatalog.MouseLeft), ActionCatalog.Find("fire")!.Primary);
        Assert.Equal(InputBinding.OfMouse(ActionCatalog.MouseMiddle), ActionCatalog.Find("fire2")!.Primary);
        Assert.Equal(InputBinding.OfMouse(ActionCatalog.MouseRight), ActionCatalog.Find("kick")!.Primary);
        Assert.Equal(InputBinding.OfMouse(ActionCatalog.MouseWheelUp), ActionCatalog.Find("camera_zoom_in")!.Primary);
        Assert.Equal(InputBinding.OfMouse(ActionCatalog.MouseWheelDown), ActionCatalog.Find("camera_zoom_out")!.Primary);
        // 5a's skip was Esc, Enter and keypad Enter: Esc is now the fixed pause/back key, the rest stay rebindable.
        AssertDefaults("skip", Key(ActionCatalog.KeyEnter), Key(ActionCatalog.KeyKpEnter), InputBinding.OfPadButton(ActionCatalog.PadBack));
        Assert.Contains(ActionCatalog.KeyEscape, ActionCatalog.ReservedKeys);
        foreach (var single in new[] { "sprint", "walk", "jump", "use", "hypo", "objective", "punch", "fire", "kick", ActionCatalog.HudHelp })
            Assert.Equal(none, ActionCatalog.Find(single)!.Secondary);
        // Godot's integer codes, as GodotSharp 4.7.2 defines them.
        Assert.Equal((4194305, 4194332, 4194343, 32), (ActionCatalog.KeyEscape, ActionCatalog.KeyF1, ActionCatalog.KeyF12, ActionCatalog.KeySpace));
    }

    [Fact]
    public void Every_play_input_action_is_rebindable_or_fixed()
    {
        var names = PlayInputActionNames();
        Assert.Contains("move_forward", names);
        Assert.Contains("spar_fiercer", names);
        var rebindable = ActionCatalog.Rebindable.Select(a => a.Action).ToHashSet();
        foreach (var name in names)
            Assert.True(rebindable.Contains(name) ^ ActionCatalog.FixedActions.Contains(name), $"{name}: rebindable or fixed, exactly one");
        // PlayInput registers every catalogue action (milestone 6 Task 9 added H as an action, the right stick and the pause).
        Assert.Subset(names, rebindable);
        Assert.Subset(names, ActionCatalog.FixedActions.ToHashSet());
        Assert.Contains(ActionCatalog.Pause, ActionCatalog.FixedActions);
    }

    [Fact]
    public void Pad_defaults_follow_the_ruling()
    {
        InputBinding Pad(string action) => ActionCatalog.Find(action)!.Pad;
        Assert.Equal(InputBinding.OfPadButton(ActionCatalog.PadA), Pad("jump"));
        Assert.Equal(InputBinding.OfPadButton(ActionCatalog.PadB), Pad("crouch"));
        Assert.Equal(InputBinding.OfPadButton(ActionCatalog.PadX), Pad("punch"));
        Assert.Equal(InputBinding.OfPadButton(ActionCatalog.PadY), Pad("kick"));
        Assert.Equal(InputBinding.OfPadAxis(ActionCatalog.AxisTriggerRight, 1), Pad("fire"));
        Assert.Equal(InputBinding.OfPadAxis(ActionCatalog.AxisTriggerLeft, 1), Pad("fire2"));
        Assert.Equal(InputBinding.OfPadButton(ActionCatalog.PadRightShoulder), Pad("use"));
        Assert.Equal(InputBinding.OfPadButton(ActionCatalog.PadLeftShoulder), Pad("swap"));
        Assert.Equal(InputBinding.OfPadButton(ActionCatalog.PadDpadUp), Pad("hypo"));
        Assert.Equal(InputBinding.OfPadButton(ActionCatalog.PadDpadDown), Pad("reload"));
        Assert.Equal(InputBinding.OfPadButton(ActionCatalog.PadDpadLeft), Pad("drop_weapon"));
        Assert.Equal(InputBinding.OfPadButton(ActionCatalog.PadDpadRight), Pad("objective"));
        Assert.Equal(InputBinding.OfPadButton(ActionCatalog.PadLeftStick), Pad("sprint"));
        Assert.Equal(InputBinding.OfPadButton(ActionCatalog.PadRightStick), Pad("walk"));
        Assert.Equal(InputBinding.OfPadButton(ActionCatalog.PadBack), Pad("skip"));
        Assert.Equal(InputBinding.OfPadAxis(ActionCatalog.AxisRightX, -1), Pad(ActionCatalog.LookLeft));
        Assert.Equal(InputBinding.OfPadAxis(ActionCatalog.AxisRightX, 1), Pad(ActionCatalog.LookRight));
        Assert.Equal(InputBinding.OfPadAxis(ActionCatalog.AxisRightY, -1), Pad(ActionCatalog.LookUp));
        Assert.Equal(InputBinding.OfPadAxis(ActionCatalog.AxisRightY, 1), Pad(ActionCatalog.LookDown));
        Assert.All(new[] { ActionCatalog.LookLeft, ActionCatalog.LookRight, ActionCatalog.LookUp, ActionCatalog.LookDown },
            a => Assert.True(ActionCatalog.Find(a)!.PadOnly));
        Assert.Equal(InputBinding.None, Pad(ActionCatalog.HudHelp));
        // Start is the fixed pause button: no rebindable action holds it.
        Assert.DoesNotContain(InputBinding.OfPadButton(ActionCatalog.PadStart), ActionCatalog.Rebindable.Select(a => a.Pad));
        Assert.Equal((0, 4, 6, 14), (ActionCatalog.PadA, ActionCatalog.PadBack, ActionCatalog.PadStart, ActionCatalog.PadDpadRight));
        Assert.Equal((0, 1, 2, 3, 4, 5), (ActionCatalog.AxisLeftX, ActionCatalog.AxisLeftY, ActionCatalog.AxisRightX, ActionCatalog.AxisRightY,
            ActionCatalog.AxisTriggerLeft, ActionCatalog.AxisTriggerRight));
    }

    [Fact]
    public void Required_actions_are_the_moves_jump_punch_kick_fire_and_use()
    {
        Assert.Equal(new[] { "move_forward", "move_back", "move_left", "move_right", "jump", "punch", "kick", "fire", "use" },
            ActionCatalog.Rebindable.Where(a => a.Required).Select(a => a.Action));
    }

    [Fact]
    public void Every_label_key_is_in_the_shipped_table()
    {
        var table = StringTable.Parse(File.ReadAllText(RepoPath("game", "text", "strings.tsv")));
        Assert.All(ActionCatalog.Rebindable, a => Assert.True(table.Has(a.LabelKey), a.LabelKey));
        Assert.All(ActionCatalog.Rebindable, a => Assert.Equal("action." + a.Action, a.LabelKey));
    }

    /// <summary>The string values of <c>PlayInput</c>'s <c>public const string</c> declarations (the input map's action names).</summary>
    private static HashSet<string> PlayInputActionNames()
    {
        var names = new HashSet<string>();
        foreach (var line in File.ReadLines(RepoPath("game", "src", "PlayInput.cs")).Where(l => l.TrimStart().StartsWith("public const string ", StringComparison.Ordinal)))
            foreach (Match match in Regex.Matches(line, "\\w+\\s*=\\s*\"([a-z0-9_]+)\""))
                names.Add(match.Groups[1].Value);
        return names;
    }

    private static string RepoPath(params string[] parts) =>
        Path.GetFullPath(Path.Combine(new[] { Here(), "..", "..", ".." }.Concat(parts).ToArray()));

    private static string Here([CallerFilePath] string file = "") => Path.GetDirectoryName(file)!;

    /// <summary>
    /// The fixed keys that still act in a game from the menus (L, backquote; the Training Room's B, G, X, [ ], P, − =;
    /// 1–4 with the Developer tools setting) are reserved like Esc and F1–F12: no rebindable action takes them.
    /// </summary>
    [Fact]
    public void Fixed_keys_live_in_menu_games_are_reserved()
    {
        // Godot's Key codes: L 76, backquote 96, B 66, G 71, X 88, [ 91, ] 93, P 80, − 45, = 61, 1–4 49–52.
        foreach (int code in new[] { 76, 96, 66, 71, 88, 91, 93, 80, 45, 61, 49, 50, 51, 52 })
        {
            Assert.Contains(code, ActionCatalog.ReservedKeys);
            var bindings = InputBindings.Defaults();
            Assert.False(bindings.Bind("punch", BindingColumn.Secondary, InputBinding.OfKey(code)).Accepted);
        }
        Assert.Equal((76, 96), (ActionCatalog.KeyL, ActionCatalog.KeyQuoteleft));
    }
}
