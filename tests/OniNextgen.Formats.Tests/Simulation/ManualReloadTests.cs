using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>
/// R-ManualReload (docs/formats/weapons.md, playtest 2): the player reloads with R only; the AutoReload setting brings
/// back the original's press-to-reload; AI holders keep reloading on an empty pull or a trigger held into an empty
/// magazine. An empty pull without a reload clicks (the weapon's EmptyWeaponSound).
/// </summary>
public class ManualReloadTests
{
    private sealed class Cues : ISoundSink
    {
        public List<SoundCue> All { get; } = new();
        public void Cue(SoundCue cue) => All.Add(cue);
        public int Clicks => All.Count(c => c.Name == "weapon_empty");
    }

    /// <summary>An armed Konoko with <paramref name="rule"/>, a pistol (data's empty sound <c>weapon_empty</c>) and spares.</summary>
    private static (CombatDriver D, Fighter K, Cues Sounds) Armed(ReloadRule rule, int magazine, int clips = 1)
    {
        var d = new CombatDriver(null, null, WeaponClasses.Library());
        var sounds = new Cues();
        d.World.Sounds = sounds;
        var k = d.Add(Vector3.Zero, 0, setup: CombatDriver.KonokoArmed);
        k.ReloadRule = rule;
        var pistol = WeaponClasses.Pistol();
        k.Arm(new Weapon(new WeaponClass { Data = pistol.Data with { EmptyWeaponSound = "weapon_empty" } }, magazine));
        k.Inventory.Clips = clips;
        return (d, k, sounds);
    }

    [Fact]
    public void Rule_table()
    {
        // (rule, dry pull, held) → starts a reload
        Assert.True(Reloads.Starts(ReloadRule.Ai, dryPull: true, held: false));
        Assert.True(Reloads.Starts(ReloadRule.Ai, dryPull: false, held: true));
        Assert.True(Reloads.Starts(ReloadRule.Original, dryPull: true, held: false));
        Assert.False(Reloads.Starts(ReloadRule.Original, dryPull: false, held: true));
        Assert.False(Reloads.Starts(ReloadRule.Manual, dryPull: true, held: false));
        Assert.False(Reloads.Starts(ReloadRule.Manual, dryPull: false, held: true));
        Assert.False(Reloads.Starts(ReloadRule.Manual, dryPull: false, held: false));
        // clicks: the original clicks on a press only without a spare, and when a held trigger runs dry
        Assert.False(Reloads.Clicks(ReloadRule.Original, dryPull: true, ranDry: false, spare: true));
        Assert.True(Reloads.Clicks(ReloadRule.Original, dryPull: true, ranDry: false, spare: false));
        Assert.True(Reloads.Clicks(ReloadRule.Original, dryPull: false, ranDry: true, spare: true));
        Assert.True(Reloads.Clicks(ReloadRule.Manual, dryPull: true, ranDry: false, spare: true));
        Assert.False(Reloads.Clicks(ReloadRule.Ai, dryPull: true, ranDry: true, spare: false));
    }

    [Fact]
    public void Player_empty_with_a_spare_stays_empty_until_the_reload_key()
    {
        var (d, k, sounds) = Armed(ReloadRule.Manual, magazine: 0);
        d.Scripts[k.Id] = t => new CombatIntent(MovementIntent.None, Fire: t is 1 or 30 or 60, Reload: t == 120);
        d.Run(1);
        Assert.True(k.LastFire.Dry);
        Assert.False(k.Reloading);
        Assert.Equal(1, sounds.Clicks);
        d.Run(100);
        Assert.Equal((0, 1, false), (k.Weapon!.Magazine, k.Inventory.Clips, k.Reloading));
        Assert.Equal(3, sounds.Clicks);   // every press clicks
        d.Run(20);   // tick 120: R
        Assert.True(k.Reloading);
        d.Run(70);
        Assert.Equal((10, 0), (k.Weapon.Magazine, k.Inventory.Clips));
    }

    [Fact]
    public void Player_holding_through_the_last_round_clicks_once_and_does_not_reload()
    {
        var (d, k, sounds) = Armed(ReloadRule.Manual, magazine: 2);
        d.Hold(k, new CombatIntent(MovementIntent.None, Fire: true));
        d.RunUntil(() => k.Weapon!.Magazine == 0, 40);
        d.Run(120);
        Assert.Equal((2, 0, 1, false), (k.Weapon!.ShotsFired, k.Weapon.Magazine, k.Inventory.Clips, k.Reloading));
        Assert.Equal(1, sounds.Clicks);
    }

    [Fact]
    public void AutoReload_setting_is_the_original_a_press_reloads_holding_does_not()
    {
        var (d, k, sounds) = Armed(ReloadRule.Original, magazine: 0);
        d.Scripts[k.Id] = t => new CombatIntent(MovementIntent.None, Fire: t == 1);
        d.Run(1);
        Assert.True(k.Reloading);
        Assert.Equal(0, sounds.Clicks);   // a spare: the reload, no click
        d.Run(60);
        Assert.Equal((10, 0), (k.Weapon!.Magazine, k.Inventory.Clips));

        var (d2, held, heldSounds) = Armed(ReloadRule.Original, magazine: 2);
        d2.Hold(held, new CombatIntent(MovementIntent.None, Fire: true));
        d2.RunUntil(() => held.Weapon!.Magazine == 0, 40);
        d2.Run(120);
        Assert.Equal((0, 1, false), (held.Weapon!.Magazine, held.Inventory.Clips, held.Reloading));
        Assert.Equal(1, heldSounds.Clicks);   // [L]: "we can't reload our weapon by just holding the trigger down"

        var (d3, dry, drySounds) = Armed(ReloadRule.Original, magazine: 0, clips: 0);
        d3.Scripts[dry.Id] = t => new CombatIntent(MovementIntent.None, Fire: t == 1);
        d3.Run(5);
        Assert.Equal(1, drySounds.Clicks);
    }

    [Fact]
    public void AI_holders_keep_reloading_by_themselves_and_stay_silent()
    {
        foreach (bool hold in new[] { false, true })
        {
            var (d, k, sounds) = Armed(ReloadRule.Ai, magazine: hold ? 2 : 0);
            if (hold) d.Hold(k, new CombatIntent(MovementIntent.None, Fire: true));
            else d.Scripts[k.Id] = t => new CombatIntent(MovementIntent.None, Fire: t == 1);
            d.RunUntil(() => k.Reloading, 40);
            d.RunUntil(() => k.Weapon!.Magazine == 10, 70);
            Assert.Equal(0, k.Inventory.Clips);
            Assert.Equal(0, sounds.Clicks);
        }
    }

    [Fact]
    public void A_new_fighter_is_an_AI_holder_and_the_level_player_reloads_by_hand_unless_AutoReload()
    {
        var d = new CombatDriver(null, null, WeaponClasses.Library());
        Assert.Equal(ReloadRule.Ai, d.Add(Vector3.Zero, 0).ReloadRule);

        var manual = LevelWorlds.World(LevelWorlds.Data(new[] { "func void main(void) { }" }));
        manual.Start();
        Assert.Equal(ReloadRule.Manual, manual.Player!.ReloadRule);
        Assert.Equal(ReloadRule.Manual, manual.RespawnPlayer()!.ReloadRule);

        var original = LevelWorlds.World(LevelWorlds.Data(new[] { "func void main(void) { }" }), new LevelWorldOptions { AutoReload = true });
        original.Start();
        Assert.Equal(ReloadRule.Original, original.Player!.ReloadRule);
    }

    /// <summary>The AutoReload setting applies at once (the final review, Minor 4): the player's rule follows, and a respawn keeps it.</summary>
    [Fact]
    public void AutoReload_changes_apply_to_the_player_at_once()
    {
        var world = LevelWorlds.World(LevelWorlds.Data(new[] { "func void main(void) { }" }));
        world.Start();
        Assert.False(world.AutoReload);
        world.AutoReload = true;
        Assert.Equal(ReloadRule.Original, world.Player!.ReloadRule);
        Assert.Equal(ReloadRule.Original, world.RespawnPlayer()!.ReloadRule);
        world.AutoReload = false;
        Assert.Equal(ReloadRule.Manual, world.Player!.ReloadRule);
    }
}
