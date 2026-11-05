using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Saves.State;

/// <summary>
/// Task 5 of the mid-level saves plan: weapons, items, the hit test and last tick's events survive a save at the tick
/// they matter, and the restored world steps as the original does (spec §8.4).
/// </summary>
public class FighterStateTests
{
    private const string Quiet = "func void main(void) { }";

    /// <summary>A level whose armory holds the weapon library, with Konoko in her armed set.</summary>
    private static LevelData ArmedData() => LevelWorlds.Data(new[] { Quiet }, particles: WeaponClasses.Library(), armory: WeaponClasses.Armory(),
        setups: new Dictionary<string, FighterSetup> { [LevelWorlds.PlayerClass] = CombatDriver.KonokoArmed });

    private static Func<LevelWorld> Fresh(LevelData data) => () => LevelWorlds.World(data, null, BoxCollisionWorld.Flat());

    /// <summary>A started world with Konoko holding a pistol of <paramref name="magazine"/> rounds and one spare clip.</summary>
    private static LevelWorld Armed(LevelData data, int magazine = 10)
    {
        var world = LevelWorlds.World(data, null, BoxCollisionWorld.Flat());
        world.Start();
        world.Player!.Arm(new Weapon(data.Armory.Find("pistol")!, magazine));
        world.Player.Inventory.Clips = 1;
        return world;
    }

    private static void StepUntil(LevelWorld world, Func<bool> done, TwinRun.InputAt? input = null, int limit = 600)
    {
        for (int i = 0; i < limit && !done(); i++) TwinRun.Steps(world, 1, input);
        Assert.True(done(), $"condition not reached in {limit} ticks");
    }

    /// <summary>How many steps a scene needs before <paramref name="done"/> holds: a probe over a world built the same way.</summary>
    private static int StepsUntil(Func<LevelWorld> build, Func<LevelWorld, bool> done, TwinRun.InputAt? input = null)
    {
        var probe = build();
        int steps = 0;
        StepUntil(probe, () => { steps = (int)probe.Tick; return done(probe); }, input);
        return steps;
    }

    /// <summary>Saves on the very tick <paramref name="done"/> first holds: the world is run to the tick before, and the check steps once and saves.</summary>
    private static void CheckOnTheTick(Func<LevelWorld> build, Func<LevelWorld, bool> done, TwinRun.InputAt? input = null)
    {
        var probe = build();
        int steps = 0;
        while (!done(probe))
        {
            Assert.True(steps < 1500, "condition not reached in 1500 ticks");
            TwinRun.Steps(probe, 1, input);
            steps++;
        }
        Assert.True(steps > 0);
        var world = build();
        TwinRun.Steps(world, steps - 1, input);
        Assert.False(done(world));
        TwinRun.Check(world, Fresh(world.Data), input, windows: 1, ticks: 300, maxGap: 1);
    }

    /// <summary>Konoko and a second fighter of her set on the Syndicate's side, <paramref name="distance"/> ahead and facing her, with no brain of its own: nothing the AI saves is in the scene.</summary>
    private static (LevelWorld World, Fighter Other) Pair(float distance = 40)
    {
        var data = ArmedData();
        var world = LevelWorlds.World(data, null, BoxCollisionWorld.Flat());
        world.Start();
        var other = world.Combat.Spawn(data.Setups[LevelWorlds.PlayerClass], new Vector3(0, 0, distance), MathF.PI, IdleBrain.Instance, team: Teams.Syndicate);
        return (world, other);
    }

    [Fact]
    public void A_gun_in_mid_cycle_comes_back_with_its_cooldown_and_magazine()
    {
        var data = ArmedData();
        var world = Armed(data);
        TwinRun.InputAt hold = _ => new PlayerInput(0, 0, 0, Fire: true);
        StepUntil(world, () => world.Player!.Weapon!.ShotsFired >= 2, hold);
        Assert.True(world.Player!.Weapon!.Magazine < 10);
        TwinRun.Check(world, Fresh(data), hold, windows: 1, ticks: 300, maxGap: 1);
    }

    [Fact]
    public void A_reload_in_progress_finishes_on_the_same_tick()
    {
        var data = ArmedData();
        var world = Armed(data, magazine: 0);
        TwinRun.InputAt press = w => new PlayerInput(0, 0, 0, Reload: w.Tick == 2);
        StepUntil(world, () => world.Player!.Controller.Overlay(OverlaySlot.Weapon) is { Animation: not null, Frame: 4 }, press);
        Assert.True(world.Player!.Reloading);
        TwinRun.Check(world, Fresh(data), press, windows: 1, ticks: 300, maxGap: 1);
    }

    [Fact]
    public void A_dropped_weapon_still_falling_lands_on_the_same_tick()
    {
        var data = ArmedData();
        var world = Armed(data);
        // She fires, then drops the gun with the shot still in flight: the item falls and the particle flies.
        TwinRun.InputAt drop = w => new PlayerInput(0, 0, 0, Fire: w.Tick < 6, DropWeapon: w.Tick == 6);
        StepUntil(world, () => world.Combat.Items.Count > 0, drop);
        Assert.False(world.Combat.Items[0].Landed);
        Assert.True(world.Combat.Particles.Particles.Count > 0);
        TwinRun.Check(world, Fresh(data), drop, windows: 1, ticks: 300, maxGap: 1);
    }

    [Fact]
    public void A_power_up_a_body_dropped_is_there_after_a_load()
    {
        var (world, other) = Pair();
        other.Inventory.Shields = 100;
        other.SetHealth(0);
        StepUntil(world, () => world.Combat.Items.Any(i => i.PowerUp == PowerUpKind.Shield));
        TwinRun.Check(world, Fresh(world.Data), windows: 1, ticks: 300, maxGap: 1);
        var restored = Fresh(world.Data)();
        restored.Restore(Snapshot.Parse(world.Capture("test").ToBytes()));
        Assert.Contains(restored.Combat.Items, i => i.PowerUp == PowerUpKind.Shield);
        Assert.Equal(new[] { other.Id }, restored.Lifecycle.Ring.Bodies.Select(b => b.Id));   // an ordinary body: it lies in the corpse ring, saved with the lifecycle system
    }

    [Fact]
    public void Last_ticks_hits_and_events_are_there_on_the_next_tick()
    {
        CheckOnTheTick(() =>
        {
            var (world, other) = Pair();
            AiFights.Jab(world, other);
            return world;
        }, w => w.Combat.Hits.Count > 0);
    }

    [Fact]
    public void A_throw_in_progress_keeps_its_synthetic_attack()
    {
        TwinRun.InputAt grab = w => new PlayerInput(1, 0, 0, Punch: w.Tick == 3);
        CheckOnTheTick(() =>
        {
            return Pair(10).World;
        }, w => w.Combat.Hits.Any(h => h.Outcome == HitOutcome.Thrown), grab);
    }

    [Fact]
    public void A_half_finished_attack_hits_each_victim_only_once_after_a_load()
    {
        // Konoko's jab lands on the first frame of a part that lasts several: without the hit test's record the restored
        // world would hit the guard again on the next frame, and its health would part from the original's.
        var (world, other) = Pair();
        AiFights.Jab(world, other);
        StepUntil(world, () => world.Combat.Hits.Any(h => h.Attacker == world.Player));
        Assert.True(other.Health < other.MaxHealth);
        TwinRun.Check(world, Fresh(world.Data), windows: 1, ticks: 60, maxGap: 1);
    }

    [Fact]
    public void A_late_event_from_a_console_line_is_kept()
    {
        var (world, _) = Pair();
        TwinRun.Steps(world, 5);
        Assert.True(world.Scripts.Execute("chr_set_health 0 0").Ok);
        var twin = Fresh(world.Data)();
        twin.Restore(Snapshot.Parse(world.Capture("test").ToBytes()));
        Assert.Equal(world.StateHash(), twin.StateHash());
        TwinRun.Steps(world, 1);
        TwinRun.Steps(twin, 1);
        Assert.Contains(world.Combat.CharacterEvents, e => e.Kind == CharacterEventKind.Died);
        Assert.Equal(world.Combat.CharacterEvents.Select(e => (e.Fighter.Id, e.Kind)), twin.Combat.CharacterEvents.Select(e => (e.Fighter.Id, e.Kind)));
        Assert.Equal(world.StateHash(), twin.StateHash());
    }
}
