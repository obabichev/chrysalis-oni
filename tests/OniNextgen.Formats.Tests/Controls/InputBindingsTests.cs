using OniNextgen.Game.Controls;

namespace OniNextgen.Formats.Tests.Controls;

/// <summary>Rebinding: one input per family, the swap on a conflict, refused keys, reset and storage (the rulings "Rebindable actions" and "Conflicts"; Review Focus 2).</summary>
public class InputBindingsTests
{
    private static readonly InputBinding W = InputBinding.OfKey('W'), J = InputBinding.OfKey('J'), K = InputBinding.OfKey('K');
    private static readonly InputBinding Space = InputBinding.OfKey(ActionCatalog.KeySpace), Up = InputBinding.OfKey(ActionCatalog.KeyUp);

    [Fact]
    public void Binding_a_free_key_replaces_only_that_slot()
    {
        var bindings = InputBindings.Defaults();
        var result = bindings.Bind("jump", BindingColumn.Primary, J);
        Assert.Equal(new BindResult(true, null, false, null), result);
        Assert.Equal(J, bindings.Get("jump", BindingColumn.Primary));
        Assert.Equal(InputBinding.None, bindings.Get("jump", BindingColumn.Secondary));
        Assert.Equal(InputBinding.OfPadButton(ActionCatalog.PadA), bindings.Get("jump", BindingColumn.Pad));
        var defaults = InputBindings.Defaults();
        foreach (var info in ActionCatalog.Rebindable.Where(a => a.Action != "jump"))
            foreach (var column in Enum.GetValues<BindingColumn>())
                Assert.Equal(defaults.Get(info.Action, column), bindings.Get(info.Action, column));
        // Binding what is already there changes nothing.
        Assert.Equal(new BindResult(true, null, false, null), bindings.Bind("jump", BindingColumn.Primary, J));
    }

    [Fact]
    public void Binding_a_used_key_swaps_with_the_other_action()
    {
        var bindings = InputBindings.Defaults();
        // W belongs to move_forward's primary: jump takes it, move_forward gets jump's Space.
        var result = bindings.Bind("jump", BindingColumn.Primary, W);
        Assert.Equal(new BindResult(true, "move_forward", false, null), result);
        Assert.Equal(W, bindings.Get("jump", BindingColumn.Primary));
        Assert.Equal(Space, bindings.Get("move_forward", BindingColumn.Primary));
        Assert.Equal(Up, bindings.Get("move_forward", BindingColumn.Secondary));
        // Within one action the two keyboard slots swap without naming anyone.
        Assert.Equal(new BindResult(true, null, false, null), bindings.Bind("move_forward", BindingColumn.Primary, Up));
        Assert.Equal((Up, Space), (bindings.Get("move_forward", BindingColumn.Primary), bindings.Get("move_forward", BindingColumn.Secondary)));
        // The pad family swaps the same way: jump takes X (punch's), punch gets A.
        Assert.Equal(new BindResult(true, "punch", false, null), bindings.Bind("jump", BindingColumn.Pad, InputBinding.OfPadButton(ActionCatalog.PadX)));
        Assert.Equal(InputBinding.OfPadButton(ActionCatalog.PadA), bindings.Get("punch", BindingColumn.Pad));
        Assert.Empty(bindings.Unbound(pad: false));
        Assert.Empty(bindings.Unbound(pad: true));
    }

    [Fact]
    public void Swapping_into_an_action_without_a_previous_binding_leaves_it_unbound_and_flagged()
    {
        var bindings = InputBindings.Defaults();
        // Jump's secondary slot is empty: taking W into it leaves move_forward's primary empty (it keeps Up).
        var first = bindings.Bind("jump", BindingColumn.Secondary, W);
        Assert.Equal(new BindResult(true, "move_forward", false, null), first);
        Assert.Equal(InputBinding.None, bindings.Get("move_forward", BindingColumn.Primary));
        Assert.Empty(bindings.Unbound(pad: false));
        // Walk's empty secondary taking Up too leaves move_forward with no keyboard or mouse binding at all: flagged.
        var second = bindings.Bind("walk", BindingColumn.Secondary, Up);
        Assert.Equal(new BindResult(true, "move_forward", true, null), second);
        Assert.Equal(InputBinding.None, bindings.Get("move_forward", BindingColumn.Secondary));
        Assert.Equal(new[] { "move_forward" }, bindings.Unbound(pad: false));
        Assert.Equal(new[] { "move_forward" }, bindings.RequiredUnbound());
        Assert.Equal(InputBinding.OfPadAxis(ActionCatalog.AxisLeftY, -1), bindings.Get("move_forward", BindingColumn.Pad));   // the pad family is untouched
    }

    /// <summary>F1 is the info action's default, an ordinary key otherwise (hud.md §3.5).</summary>
    [Fact]
    public void F1_opens_the_info_screen_and_can_be_rebound_like_any_key()
    {
        var f1 = InputBinding.OfKey(ActionCatalog.KeyF1);
        var bindings = InputBindings.Defaults();
        Assert.Equal(f1, bindings.Get("info", BindingColumn.Primary));
        Assert.DoesNotContain(ActionCatalog.KeyF1, ActionCatalog.ReservedKeys);

        // To another key: F1 is free for another action; a swap when the other action held an input.
        Assert.True(bindings.Bind("info", BindingColumn.Primary, InputBinding.OfKey('J')).Accepted);
        Assert.Equal(InputBinding.OfKey('J'), bindings.Get("info", BindingColumn.Primary));
        Assert.True(bindings.Bind("reload", BindingColumn.Secondary, f1).Accepted);
        var stored = InputBindings.Load(bindings.Save());
        Assert.Equal(f1, stored.Get("reload", BindingColumn.Secondary));
        Assert.Equal(InputBinding.OfKey('J'), stored.Get("info", BindingColumn.Primary));

        // A settings file from before the action keeps its bindings and gets the default.
        var old = InputBindings.Load(new Dictionary<string, string>(InputBindings.Defaults().Save().Where(kv => kv.Key != "bind.info")));
        Assert.Equal(f1, old.Get("info", BindingColumn.Primary));

        // Not a required action: it may stay without any input.
        bindings.Clear("info", BindingColumn.Primary);
        Assert.DoesNotContain("info", bindings.RequiredUnbound());
        Assert.Contains("info", bindings.Unbound(pad: false));
    }

    [Fact]
    public void Escape_and_function_keys_are_refused()
    {
        var bindings = InputBindings.Defaults();
        foreach (int code in new[] { ActionCatalog.KeyEscape, ActionCatalog.KeyF1 + 1, ActionCatalog.KeyF1 + 4, ActionCatalog.KeyF12 })
        {
            var key = InputBinding.OfKey(code);
            Assert.Equal(new BindResult(false, null, false, key.Encode()), bindings.Bind("jump", BindingColumn.Primary, key));
            Assert.Equal(Space, bindings.Get("jump", BindingColumn.Primary));
        }
        Assert.Equal(26, ActionCatalog.ReservedKeys.Count);   // Esc, F2–F12, L, backquote, B, G, X, [, ], P, −, = and 1–4
        Assert.True(bindings.Bind("jump", BindingColumn.Primary, InputBinding.OfKey(ActionCatalog.KeyF12 + 1)).Accepted);   // F13 is an ordinary key
    }

    [Fact]
    public void Pad_inputs_only_go_to_the_pad_column_and_keys_never_do()
    {
        var bindings = InputBindings.Defaults();
        var padA = InputBinding.OfPadButton(ActionCatalog.PadA);
        Assert.False(bindings.Bind("punch", BindingColumn.Primary, padA).Accepted);
        Assert.False(bindings.Bind("punch", BindingColumn.Secondary, InputBinding.OfPadAxis(ActionCatalog.AxisTriggerLeft, 1)).Accepted);
        Assert.False(bindings.Bind("punch", BindingColumn.Pad, J).Accepted);
        Assert.False(bindings.Bind("punch", BindingColumn.Pad, InputBinding.OfMouse(ActionCatalog.MouseLeft)).Accepted);
        Assert.Equal("padbutton:0", bindings.Bind("punch", BindingColumn.Primary, padA).RefusedKey);
        Assert.Equal(InputBindings.Defaults().Save(), bindings.Save());
        // A key held by an action's pad slot can never conflict with a keyboard slot: different families.
        Assert.True(bindings.Bind("punch", BindingColumn.Pad, padA).Accepted);
        Assert.Equal(InputBinding.OfPadButton(ActionCatalog.PadX), bindings.Get("jump", BindingColumn.Pad));
    }

    [Fact]
    public void Pad_only_actions_refuse_keyboard_columns()
    {
        var bindings = InputBindings.Defaults();
        Assert.False(bindings.Bind(ActionCatalog.LookLeft, BindingColumn.Primary, J).Accepted);
        Assert.False(bindings.Bind(ActionCatalog.LookUp, BindingColumn.Secondary, InputBinding.OfMouse(ActionCatalog.MouseRight)).Accepted);
        Assert.True(bindings.Bind(ActionCatalog.LookLeft, BindingColumn.Pad, InputBinding.OfPadAxis(ActionCatalog.AxisLeftX, -1)).Accepted);
        Assert.Equal(InputBinding.OfPadAxis(ActionCatalog.AxisRightX, -1), bindings.Get("move_left", BindingColumn.Pad));   // swapped
        Assert.DoesNotContain(ActionCatalog.LookLeft, bindings.Unbound(pad: false));   // never expected on the keyboard
        Assert.False(bindings.Bind("no_such_action", BindingColumn.Primary, J).Accepted);
    }

    [Fact]
    public void Leaving_with_a_required_action_unbound_restores_its_default()
    {
        var bindings = InputBindings.Defaults();
        bindings.Clear("jump", BindingColumn.Primary);
        bindings.Bind("punch", BindingColumn.Primary, InputBinding.OfMouse(ActionCatalog.MouseLeft));   // fire gets F
        bindings.Clear("fire", BindingColumn.Primary);
        bindings.Bind("walk", BindingColumn.Primary, Space);    // Space is free (jump was cleared)
        bindings.Clear("reload", BindingColumn.Primary);        // not required: stays unbound
        Assert.Equal(new[] { "jump", "fire" }, bindings.RequiredUnbound());
        Assert.Equal(new[] { "jump", "fire", "reload" }, bindings.Unbound(pad: false));
        var restored = bindings.RestoreRequired();
        // Whoever held a restored default loses it; punch (required) lost the left button to fire and gets its own F back.
        Assert.Equal(new[] { "jump", "fire", "punch" }, restored);
        Assert.Equal(Space, bindings.Get("jump", BindingColumn.Primary));
        Assert.Equal(InputBinding.OfMouse(ActionCatalog.MouseLeft), bindings.Get("fire", BindingColumn.Primary));
        Assert.Equal(InputBinding.None, bindings.Get("walk", BindingColumn.Primary));   // gave Space back; not required
        Assert.Empty(bindings.RequiredUnbound());
        Assert.Equal(InputBinding.OfKey('F'), bindings.Get("punch", BindingColumn.Primary));
        Assert.Equal(new[] { "walk", "reload" }, bindings.Unbound(pad: false));
        Assert.Empty(bindings.RestoreRequired());
    }

    [Fact]
    public void Reset_and_reset_all_restore_defaults()
    {
        var bindings = InputBindings.Defaults();
        bindings.Bind("jump", BindingColumn.Primary, W);   // forward gets Space
        bindings.Bind("jump", BindingColumn.Pad, InputBinding.OfPadButton(ActionCatalog.PadY));   // kick gets A
        bindings.Reset("jump");
        Assert.Equal(Space, bindings.Get("jump", BindingColumn.Primary));
        Assert.Equal(InputBinding.OfPadButton(ActionCatalog.PadA), bindings.Get("jump", BindingColumn.Pad));
        // Forward lost Space to jump's reset and kick lost A: each family stays free of duplicates.
        Assert.Equal(InputBinding.None, bindings.Get("move_forward", BindingColumn.Primary));
        Assert.Equal(InputBinding.None, bindings.Get("kick", BindingColumn.Pad));
        bindings.ResetAll();
        Assert.Equal(InputBindings.Defaults().Save(), bindings.Save());
    }

    [Fact]
    public void Save_load_round_trip()
    {
        var bindings = InputBindings.Defaults();
        bindings.Bind("jump", BindingColumn.Primary, J);
        bindings.Bind("jump", BindingColumn.Secondary, K);
        bindings.Bind("fire", BindingColumn.Pad, InputBinding.OfPadButton(ActionCatalog.PadRightShoulder));   // use gets RT
        bindings.Clear("reload", BindingColumn.Primary);
        var stored = bindings.Save();
        Assert.Equal(ActionCatalog.Rebindable.Select(a => "bind." + a.Action), stored.Keys);
        Assert.Equal("key:74;key:75;padbutton:0", stored["bind.jump"]);
        Assert.Equal("key:87;key:4194320;padaxis:1:-1", stored["bind.move_forward"]);
        Assert.Equal(";;padaxis:2:-1", stored["bind.look_left"]);
        Assert.Equal(";;padbutton:12", stored["bind.reload"]);
        var warnings = new List<string>();
        var loaded = InputBindings.Load(stored, warnings.Add);
        Assert.Empty(warnings);
        Assert.Equal(stored, loaded.Save());
        Assert.Equal(new[] { "reload" }, loaded.Unbound(pad: false));
    }

    [Fact]
    public void Unknown_action_or_garbage_in_storage_is_ignored_with_a_warning()
    {
        var warnings = new List<string>();
        var loaded = InputBindings.Load(new Dictionary<string, string>
        {
            ["bind.teleport"] = "key:84;;",          // no such action
            ["bind.jump"] = "space;;padbutton:0",    // not an input: the default Space stays
            ["bind.punch"] = "key:71",               // not three slots: the whole entry is ignored
            ["bind.kick"] = "key:75;banana;",        // the good part is kept, the bad slot keeps its default
            ["volume"] = "1",                        // not a binding
        }, warnings.Add);
        Assert.Equal(5, warnings.Count);
        Assert.Contains(warnings, w => w.Contains("teleport"));
        Assert.Equal(Space, loaded.Get("jump", BindingColumn.Primary));
        Assert.Equal(InputBinding.OfKey('F'), loaded.Get("punch", BindingColumn.Primary));
        Assert.Equal(K, loaded.Get("kick", BindingColumn.Primary));
        Assert.Equal(InputBinding.None, loaded.Get("kick", BindingColumn.Secondary));
        Assert.Equal(InputBinding.None, loaded.Get("kick", BindingColumn.Pad));   // stored empty: unbound on purpose
        Assert.Equal(InputBinding.OfPadButton(ActionCatalog.PadY), InputBindings.Defaults().Get("kick", BindingColumn.Pad));
    }

    [Fact]
    public void Stored_binding_to_a_reserved_key_is_dropped()
    {
        var warnings = new List<string>();
        var loaded = InputBindings.Load(new Dictionary<string, string>
        {
            ["bind.jump"] = "key:4194305;;padbutton:0",              // Esc
            ["bind.use"] = "key:4194336;;padbutton:10",              // F5
            ["bind.fire"] = "padbutton:3;;padaxis:5:+1",             // a pad button in a keyboard slot
            [$"bind.{ActionCatalog.LookUp}"] = "key:87;;padaxis:3:-1", // a key for a pad-only action
        }, warnings.Add);
        Assert.Equal(4, warnings.Count);
        Assert.Equal(Space, loaded.Get("jump", BindingColumn.Primary));
        Assert.Equal(InputBinding.OfKey(ActionCatalog.KeyCtrl), loaded.Get("use", BindingColumn.Primary));   // the default stays
        Assert.Equal(InputBinding.OfMouse(ActionCatalog.MouseLeft), loaded.Get("fire", BindingColumn.Primary));
        Assert.Equal(InputBinding.None, loaded.Get(ActionCatalog.LookUp, BindingColumn.Primary));
        Assert.Empty(loaded.RequiredUnbound());
    }

    [Fact]
    public void A_stored_duplicate_keeps_the_first_action_and_unbinds_the_second()
    {
        var warnings = new List<string>();
        var loaded = InputBindings.Load(new Dictionary<string, string>
        {
            ["bind.jump"] = "key:87;;padbutton:2",   // W (forward's) and X (punch's), stored for jump
        }, warnings.Add);
        // Catalogue order decides: move_forward comes first and keeps W; punch comes after jump and loses X.
        Assert.Equal(W, loaded.Get("move_forward", BindingColumn.Primary));
        Assert.Equal(InputBinding.None, loaded.Get("jump", BindingColumn.Primary));
        Assert.Equal(InputBinding.OfPadButton(ActionCatalog.PadX), loaded.Get("jump", BindingColumn.Pad));
        Assert.Equal(InputBinding.None, loaded.Get("punch", BindingColumn.Pad));
        Assert.Equal(2, warnings.Count);
        Assert.Equal(new[] { "jump" }, loaded.RequiredUnbound());
    }
}
