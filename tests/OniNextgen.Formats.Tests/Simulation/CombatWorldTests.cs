using System.Numerics;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Support.ControllerDriver;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Formats.Tests.Simulation;

public class CombatWorldTests
{
    [Fact]
    public void Fighters_spawn_on_the_floor_with_their_class_health_and_unique_ids()
    {
        var d = new CombatDriver(BoxCollisionWorld.Flat(y: -3));
        var a = d.Add(new Vector3(0, 10, 0), 0);
        var b = d.Add(new Vector3(20, -3.04f, 0), 0, health: 55);
        Assert.Equal(-3f, a.Position.Y);
        Assert.Equal(-3f, b.Position.Y);
        Assert.Equal((200, 200, true), (a.Health, a.MaxHealth, a.Alive));
        Assert.Equal(55, b.Health);
        Assert.NotEqual(a.Id, b.Id);
    }

    [Fact]
    public void Fighters_running_into_each_other_never_overlap()
    {
        var (d, a, b) = CombatDriver.Duel(40);
        d.Hold(a, new CombatIntent(Move(North))).Hold(b, new CombatIntent(Move(South)));
        float closest = float.MaxValue;
        d.Run(180, _ => closest = MathF.Min(closest, Vector2.Distance(a.Ground, b.Ground)));
        Assert.InRange(closest, 7f - 0.01f, 7.2f);   // two capsules of radius 3.5 touch, and they did meet
    }

    [Fact]
    public void Three_fighters_crowding_one_spot_end_up_apart()
    {
        var d = new CombatDriver();
        var fighters = new[]
        {
            d.Add(new Vector3(0, 0, -30), 0), d.Add(new Vector3(26, 0, 15), -2.1f, team: Teams.Syndicate), d.Add(new Vector3(-26, 0, 15), 2.1f, team: Teams.TCTF),
        };
        foreach (var f in fighters)
            d.Hold(f, new CombatIntent(new MovementIntent(-Vector2.Normalize(f.Ground))));   // all run at the origin
        float closest = float.MaxValue;
        d.Run(240, _ =>
        {
            for (int i = 0; i < 3; i++)
            for (int j = i + 1; j < 3; j++)
                closest = MathF.Min(closest, Vector2.Distance(fighters[i].Ground, fighters[j].Ground));
        });
        Assert.InRange(closest, 7f - 0.05f, 7.5f);
    }

    [Fact]
    public void A_fighter_pushed_against_a_wall_stays_out_of_it_and_the_pusher_stops()
    {
        var level = BoxCollisionWorld.Flat().Add(new Vector3(-50, 0, 20), new Vector3(50, 30, 30));   // a wall at z 20
        var d = new CombatDriver(level);
        var a = d.Add(new Vector3(0, 0, 0), 0);
        var b = d.Add(new Vector3(0, 0, 15), MathF.PI);
        d.Hold(a, new CombatIntent(Move(North)));
        d.Run(120, w => Assert.True(level.Fits(b.Position, b.Controller.Shape), $"tick {w.Tick}: b inside the wall"));
        Assert.True(b.Position.Z <= 20 - 3.5f + 0.01f);
        Assert.True(Vector2.Distance(a.Ground, b.Ground) >= 7f - 0.01f);
    }

    [Fact]
    public void Brains_think_on_the_previous_ticks_world_before_anyone_moves()
    {
        var (d, a, b) = CombatDriver.Duel(30);
        Vector3? seen = null;
        a.Brain = new DelegateBrain((w, self) =>
        {
            seen = b.Position;
            return CombatIntent.None;
        });
        d.Hold(b, new CombatIntent(Move(South)));
        d.Run(20);
        Assert.Equal(b.Controller.PreviousPosition, seen);
        Assert.NotEqual(b.Position, seen);
    }

    [Fact]
    public void A_target_in_the_intent_turns_the_fighter_toward_it()
    {
        var (d, a, b) = CombatDriver.Duel(30);
        b.Controller.SetFacing(0);   // b faces away from a
        d.Hold(b, new CombatIntent(MovementIntent.None, Target: a));
        d.Run(1);
        Assert.Equal(15f * MathF.PI / 180f, MathF.Abs(b.Facing), 4);
        d.Run(12);
        Assert.Equal(MathF.PI, MathF.Abs(b.Facing), 4);
        Assert.Same(a, b.Target);
    }

    /// <summary>b 12 units ahead of a, locked on her for a second (in combat: its BlockHigh idle facing her), then a jabs.</summary>
    private static HitEvent Jab(Func<Fighter, bool>? filter, List<Fighter> asked)
    {
        var (d, a, b) = CombatDriver.Duel(12);
        d.Hold(b, new CombatIntent(MovementIntent.None, Target: a));
        d.Run(60);
        if (filter is not null)
            b.BlockFilter = attacker =>
            {
                asked.Add(attacker);
                return filter(attacker);
            };
        a.Controller.TryStart(T.Punch, force: true);
        HitEvent? hit = null;
        d.Run(30, w => hit ??= w.Hits.FirstOrDefault());
        return hit!;
    }

    [Fact]
    public void A_block_filter_that_refuses_turns_a_block_into_a_hit()
    {
        var asked = new List<Fighter>();
        var hit = Jab(_ => false, asked);
        Assert.Equal((HitOutcome.Hit, 4), (hit.Outcome, hit.Damage));
        Assert.Equal(new[] { hit.Attacker }, asked);
    }

    [Fact]
    public void Without_a_filter_blocks_are_unchanged()
    {
        var asked = new List<Fighter>();
        var hit = Jab(null, asked);
        Assert.Equal((HitOutcome.Blocked, 0, T.Block), (hit.Outcome, hit.Damage, hit.Reaction));
        hit = Jab(_ => true, asked);
        Assert.Equal((HitOutcome.Blocked, 0), (hit.Outcome, hit.Damage));
        Assert.Single(asked);
    }

    [Fact]
    public void The_world_step_is_deterministic()
    {
        static List<(Vector3, float, string)> Fight()
        {
            var (d, a, b) = CombatDriver.Duel(25);
            d.Scripts[a.Id] = t => new CombatIntent(t % 90 < 45 ? Move(North) : Move(East), Target: t % 60 < 30 ? b : null);
            d.Scripts[b.Id] = t => new CombatIntent(t % 70 < 50 ? Move(South) : MovementIntent.None, Target: a);
            var trace = new List<(Vector3, float, string)>();
            d.Run(400, w => trace.AddRange(w.Fighters.Select(f => (f.Position, f.Facing, f.Controller.Animation.Name))));
            return trace;
        }
        Assert.Equal(Fight(), Fight());
    }

    [Fact]
    public void A_brain_may_delete_its_fighter_or_spawn_one_while_it_thinks()
    {
        // Level 13: shinatama_1a's path ends in patrolscript0100, which runs at once (in the AI's thinking) and deletes her.
        var world = new CombatWorld(BoxCollisionWorld.Flat());
        Fighter? spawned = null;
        var leaver = world.Spawn(CombatDriver.Konoko, Vector3.Zero, 0, new DelegateBrain((w, f) =>
        {
            w.Remove(f);
            spawned ??= w.Spawn(CombatDriver.Konoko, new Vector3(50, 0, 0), 0, IdleBrain.Instance);
            return CombatIntent.None;
        }));
        world.Spawn(CombatDriver.Konoko, new Vector3(-50, 0, 0), 0, IdleBrain.Instance);
        world.Step();
        world.Step();
        Assert.DoesNotContain(leaver, world.Fighters);
        Assert.Contains(spawned!, world.Fighters);
    }
}
