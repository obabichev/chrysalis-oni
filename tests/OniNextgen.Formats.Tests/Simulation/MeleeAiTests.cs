using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Support.MeleeSamples;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>Carrying out techniques and moving in a fight (ai.md §4.2 "Carrying out a technique"): <see cref="MeleeAi"/> on Konoko's synthetic set.</summary>
public class MeleeAiTests
{
    /// <summary>
    /// Konoko standing at the origin facing +Z (no input) and a melee AI <paramref name="distance"/> ahead facing her,
    /// carrying out <paramref name="actions"/> (compiled against Konoko's set) with the given seed.
    /// </summary>
    private static (CombatDriver D, Fighter Ai, Fighter Target, MeleeAi Melee) Fight(float distance, int seed, params MeleeTechnique[] actions) =>
        Fight(new Vector3(0, 0, distance), MathF.PI, seed, actions);

    private static (CombatDriver D, Fighter Ai, Fighter Target, MeleeAi Melee) Fight(Vector3 at, float facing, int seed,
        params MeleeTechnique[] actions)
    {
        var d = new CombatDriver();
        var target = d.Add(Vector3.Zero, 0);
        var melee = new MeleeAi(MeleeKit.Compile(Profile(actions), CombatDriver.Konoko.Moves), MeleeSettings.Normal, new Random(seed));
        var ai = d.World.Spawn(CombatDriver.Konoko, at, facing, new DelegateBrain((w, self) => melee.Think(w, self, target)), Teams.Syndicate);
        return (d, ai, target, melee);
    }

    /// <summary>A technique of importance 10 with a repeat delay (so it runs once in a short test).</summary>
    private static MeleeTechnique Once(string name, int weight, params MeleeMove[] moves) => new(name, MeleeTechniqueFlags.None, weight, 10, 100000, moves);

    /// <summary>The animation types the fighter starts from now on, in order, with the tick each started.</summary>
    private static List<(int Tick, T Type)> Started(CombatDriver d, Fighter f, int ticks)
    {
        var started = new List<(int, T)>();
        int transitions = f.Controller.Transitions;
        d.Run(ticks, w =>
        {
            if (f.Controller.Transitions == transitions) return;
            transitions = f.Controller.Transitions;
            started.Add((w.Tick, f.Controller.Animation.Type));
        });
        return started;
    }

    [Fact]
    public void Close_forward_walks_or_runs_until_inside_the_run_in_band_then_attacks()
    {
        // KONCOMcomb_p: reach 13.8, ideal range 16.8; from 50 units 33 of run-in (inside the band 0–40).
        var (d, ai, target, melee) = Fight(50, 1, Once("Punch", 10, Close(0, 40, 5), Attack("P")));
        var walks = new List<bool>();
        float? at = null;
        d.Run(200, w =>
        {
            if (melee.Activity == "close in") walks.Add(ai.Intent.Move.Walk);
            if (at is null && ai.Controller.Animation.Type == T.Punch) at = Vector2.Distance(ai.Ground, target.Ground);
        });

        Assert.NotEmpty(walks);
        Assert.False(walks[0]);   // more than 20 units of run-in left: it runs
        Assert.True(walks[^1]);   // the last 20 it walks, so the punch is a standing one
        Assert.Equal(walks.Count(w => !w), walks.IndexOf(true));
        Assert.NotNull(at);
        Assert.InRange(at!.Value, 14f, 16.8f);
        Assert.Contains(d.World.Fighters, f => f == target && f.Health < f.MaxHealth);
        Assert.DoesNotContain(T.RunPunch, Started(d, ai, 1).Select(s => s.Type));
    }

    [Fact]
    public void Combo_presses_fall_inside_the_combo_window_and_produce_punch_punch_punch()
    {
        var (d, ai, _, melee) = Fight(14, 1, Once("Punch_Cmbo", 10, Attack("P"), Attack("PP"), Attack("PPP")));
        var started = Started(d, ai, 120).Where(s => s.Type is T.Punch or T.Punch2 or T.Punch3 or T.Punch4).ToList();

        Assert.Equal(new[] { T.Punch, T.Punch2, T.Punch3 }, started.Select(s => s.Type));
        // Direct links: each step follows the previous one's last frame at once (KONCOMcomb_p 16 frames, _p_p 21).
        Assert.Equal(16, started[1].Tick - started[0].Tick);
        Assert.Equal(21, started[2].Tick - started[1].Tick);
        Assert.Null(melee.Current);
    }

    [Fact]
    public void A_running_punch_starts_from_a_run_at_its_run_in_distance()
    {
        // KONOKOrun_punch: reach 30 (its own run of 30 units is inside), ideal range 33.
        var (d, ai, target, melee) = Fight(60, 1, Once("Running Punch", 10, Run(10, 40, 5), Attack("R_P")));
        float? at = null;
        bool ran = false;
        d.Run(200, w =>
        {
            ran |= CharacterController.Group(ai.Controller.State) == CharacterController.StateGroup.Running && at is null;
            if (at is null && ai.Controller.Animation.Type == T.RunPunch) at = Vector2.Distance(ai.Ground, target.Ground);
        });

        Assert.True(ran);
        Assert.NotNull(at);
        Assert.InRange(at!.Value, 28f, 33f);
        Assert.Null(melee.Current);
    }

    [Fact]
    public void A_throw_is_pressed_on_the_named_side_and_aborts_the_technique_when_it_does_not_start()
    {
        // From the front: Close then P_Front throws her with the forward punch throw (range 12).
        var (d, ai, target, _) = Fight(20, 1, Once("Throw", 10, Close(0, 10, 4.5f), Throw("P_Front")));
        d.RunUntil(() => ai.Controller.Animation.Has(AnimationFlags.ThrowSource), 200);
        Assert.Equal(T.ThrowForwardPunch, ai.Controller.Animation.Type);
        d.Run(1);
        Assert.Same(ai, target.ThrownBy);

        // From behind (she faces away): P_Behind throws her with the backward throw.
        (d, ai, target, _) = Fight(new Vector3(0, 0, -20), 0, 1, Once("Suplex", 10, Close(0, 10, 4.5f), Throw("P_Behind")));
        d.RunUntil(() => ai.Controller.Animation.Has(AnimationFlags.ThrowSource), 200);
        Assert.Equal(T.ThrowBackwardPunch, ai.Controller.Animation.Type);

        // Out of the throw's range (13.5 > 12, picked by the connect test's tolerance): the press starts the forward
        // punch instead, and the technique is aborted (seen the next tick) and shunned.
        MeleeAi melee;
        (d, ai, target, melee) = Fight(13.5f, 1, Technique("Throw", 10, Throw("P_Front")));
        var started = Started(d, ai, 3);
        Assert.Equal(T.PunchForward, started.Single().Type);
        Assert.Null(melee.Current);
        Assert.Equal(started[0].Tick + 1 + MeleeChooser.AbortShunTicks, melee.Memory.UsableAt(0));
    }

    [Fact]
    public void Pause_and_random_stop_hold_for_their_durations()
    {
        // 0.7 s is 42 ticks; it stands meanwhile.
        var (d, ai, _, melee) = Fight(6, 1, Once("Wait", 10, Pause(0.7f)));
        int paused = 0;
        d.Run(100, _ =>
        {
            if (melee.Activity != "pause") return;
            paused++;
            Assert.False(ai.Intent.Move.Moving);
        });
        Assert.Equal(42, paused);
        Assert.Equal("no technique", melee.Activity);   // 6 units off: nothing to do, no nearer to walk

        // RandomStop 30: the technique is given up (and shunned) in 30 % of the starts.
        const int Seeds = 2000;
        int stopped = 0;
        for (int seed = 0; seed < Seeds; seed++)
        {
            (d, ai, var target, melee) = Fight(6, seed, Technique("Maybe", 10, RandomStop(30), Pause(0.5f)));
            melee.Think(d.World, ai, target);
            if (melee.Current is null) stopped++;
        }
        double sigma = Math.Sqrt(Seeds * 0.3 * 0.7);
        Assert.InRange(stopped, Seeds * 0.3 - 4 * sigma, Seeds * 0.3 + 4 * sigma);
    }

    [Fact]
    public void Retreat_and_advance_stop_at_their_ranges()
    {
        // Retreat (max range 20, threshold 5) from 12 units: it backs off until farther than 25.
        var (d, ai, target, melee) = Fight(12, 1, Once("Back off", 10, Retreat(3, 20, 5)));
        d.RunUntil(() => melee.Activity == "retreat", 10);
        d.RunUntil(() => melee.Activity != "retreat", 180);
        Assert.InRange(Vector2.Distance(ai.Ground, target.Ground), 25f, 28f);

        // Advance (min range 15, threshold 5) from 40 units: it comes in until nearer than 10.
        (d, ai, target, melee) = Fight(40, 1, Once("Come on", 10, Advance(3, 15, 5)));
        d.RunUntil(() => melee.Activity == "advance", 10);
        d.RunUntil(() => melee.Activity != "advance", 180);
        Assert.InRange(Vector2.Distance(ai.Ground, target.Ground), 7f, 10f);
    }

    [Fact]
    public void Circle_left_keeps_the_target_in_front_and_stops_at_its_angle()
    {
        // 20 units off, 20° round to her right; the circle is good between 0° and 90°.
        float a = -20 * MathF.PI / 180;
        var (d, ai, target, melee) = Fight(new Vector3(20 * MathF.Sin(a), 0, 20 * MathF.Cos(a)), a + MathF.PI, 1,
            Once("Circle Left", 10, Circle(true, 5, 0, 90)));
        float Around() => MeleeSituation.Of(ai, target, true, 0).Around;
        d.RunUntil(() => melee.Activity == "circle left", 10);
        float last = Around();
        int ticks = 0;
        d.RunUntil(() =>
        {
            if (melee.Activity != "circle left") return true;
            ticks++;
            Assert.True(Around() >= last - 0.5f, $"{Around()} after {last}");
            last = Around();
            Assert.InRange(ai.BearingTo(target) * 180 / MathF.PI, 0f, 30f);
            return false;
        }, 300);

        Assert.True(ticks > 20);
        Assert.InRange(Around(), 88f, 100f);
    }

    [Fact]
    public void Taunt_plays_the_class_taunt()
    {
        var (d, ai, _, melee) = Fight(6, 1, Once("Taunt", 10, Move(MeleeMoveKind.Maneuver, "Taunt", 1.1f)));
        var started = Started(d, ai, 100);
        Assert.Contains(T.Taunt, started.Select(s => s.Type));
        Assert.Equal("no technique", melee.Activity);
    }

    [Fact]
    public void The_ai_faces_its_target_throughout()
    {
        var (d, ai, target, melee) = Fight(30, 3,
            Technique("Punch_Cmbo", 80, Close(0, 15, 5), Attack("P"), Attack("PP"), Pause(0.3f)),
            Technique("Circle Left", 20, Circle(true, 0.5f, -180, 180)),
            Technique("Circle Right", 20, Circle(false, 0.5f, -180, 180)),
            Technique("Back off", 20, Retreat(0.5f, 30, 10)));
        // She walks round in a wide circle meanwhile.
        d.Scripts[target.Id] = t => new CombatIntent(new MovementIntent(new Vector2(MathF.Cos(t / 60f), -MathF.Sin(t / 60f)), Walk: true));
        int standing = 0, facing = 0;
        var activities = new HashSet<string>();
        d.Run(900, _ =>
        {
            activities.Add(melee.Activity);
            Assert.Same(target, ai.Intent.Target);
            var face = ai.Intent.Move.Face!.Value;
            var to = Vector2.Normalize(target.Ground - ai.Ground);
            Assert.True(Vector2.Dot(Vector2.Normalize(face), to) > 0.999f, melee.Activity);
            if (ai.Controller.Animation.IsAttack || ai.Controller.HoldTicks > 0) return;
            standing++;
            if (ai.BearingTo(target) * 180 / MathF.PI <= 30) facing++;
        });
        Assert.Superset(new HashSet<string> { "close in", "circle left", "circle right", "retreat" }, activities);
        Assert.True(facing >= standing * 0.9, $"{facing} of {standing}");
    }

    [Fact]
    public void An_attack_already_playing_finishes_before_a_new_technique()
    {
        var (d, ai, _, melee) = Fight(14, 1, Technique("Kick", 10, Attack("K")));
        var presses = new List<int>();
        var kicks = new List<int>();
        int transitions = ai.Controller.Transitions;
        d.Run(150, w =>
        {
            if (ai.Intent.Kick) presses.Add(w.Tick);
            if (ai.Controller.Transitions != transitions && ai.Controller.Animation.Type == T.Kick) kicks.Add(w.Tick);
            transitions = ai.Controller.Transitions;
            if (kicks.Count == 1 && w.Tick > kicks[0] && ai.Controller.Animation.Type == T.Kick) Assert.Equal("recover", melee.Activity);
        });
        // KONCOMcomb_k is 30 frames: the next technique's press comes only after it (and its stand) is over.
        Assert.True(kicks.Count >= 2);
        Assert.True(presses[1] >= kicks[0] + 30, $"pressed at {presses[1]}, kick started at {kicks[0]}");

        // Aborting during the kick does not cut it short.
        (d, ai, _, melee) = Fight(14, 1, Technique("Kick", 10, Attack("K"), Pause(1)));
        d.RunUntil(() => ai.Controller.Animation.Type == T.Kick, 10);
        var kick = ai.Controller.Animation;
        melee.Abort();
        d.Run(25);
        Assert.Same(kick, ai.Controller.Animation);
    }

    [Fact]
    public void Abort_releases_the_guard_and_crouch()
    {
        var (d, ai, _, melee) = Fight(10, 1, Once("Duck", 10, Position("Crouch"), Pause(2)));
        d.RunUntil(() => CharacterController.Group(ai.Controller.State) == CharacterController.StateGroup.Crouched, 30);
        d.Run(5);
        Assert.True(ai.Intent.Move.Crouch || melee.Activity == "pause");
        melee.Abort();
        d.Run(1);
        Assert.False(ai.Intent.Move.Crouch);
        Assert.False(ai.Intent.Guard);
        Assert.Null(melee.Current);
    }

    /// <summary>Ground where nothing may move.</summary>
    private sealed class Nowhere : IMeleeGround
    {
        public bool Walkable(Fighter self, Vector3 from, Vector3 to) => false;
    }

    [Fact]
    public void Circling_and_retreats_never_walk_into_walls_ledges_or_danger_cells()
    {
        // One room of 4-unit cells, x 0..32, z 0..32: a wall along x 0 (column 0), a danger strip along z 24, and the
        // open east edge (x 32) a drop: beyond it there is no room. Konoko stands at (14, 14), the AI at (6, 10).
        var nav = NavWorlds.FromMap(4,
            "#........",
            "#........",
            "#........",
            "#........",
            "#........",
            "#........",
            "#~~~~~~~~",
            "#........",
            "#........");
        var world = NavWorlds.World(nav, new Vector3(14, 0, 14));
        var target = world.Player!;
        target.Invincible = true;
        var melee = new MeleeAi(MeleeKit.Compile(Profile(
                Technique("Punch", 30, Close(0, 15, 5), Attack("P")),
                Technique("Circle Left", 40, Circle(true, 1, -180, 180)),
                Technique("Circle Right", 40, Circle(false, 1, -180, 180)),
                Technique("Back off", 40, Retreat(1, 60, 10))), CombatDriver.Konoko.Moves),
            MeleeSettings.Normal, new Random(5)) { Ground = new MeleeGround(world.Combat.Level, world.Nav) };
        var ai = world.Combat.Spawn(CombatDriver.Konoko, new Vector3(6, 0, 10), 0, new DelegateBrain((w, self) => melee.Think(w, self, target)),
            Teams.Syndicate);
        var grid = nav.Rooms[0].Grid!;
        var moving = new HashSet<string>();
        for (int i = 0; i < 600; i++)
        {
            world.Step();
            if (melee.Activity is "circle left" or "circle right" or "retreat") moving.Add(melee.Activity);
            Assert.True(grid.TryCellAt(ai.Ground, out int x, out int z), $"left the room at {ai.Ground}");
            Assert.True(grid[x, z] is not (NavCellType.Impassable or NavCellType.Danger), $"tick {i}: {grid[x, z]} cell at {ai.Ground} ({melee.Activity})");
            Assert.InRange(ai.Ground.X, 2f, 32f);
        }
        Assert.Contains("retreat", moving);
        Assert.True(moving.Count >= 2, string.Join(", ", moving));

        // With nothing walkable it stands its ground and fights with what needs no step.
        var (d, fighter, her, stuck) = Fight(14, 1,
            Technique("Punch", 10, Attack("P")),
            Technique("Circle Left", 40, Circle(true, 1, -180, 180)),
            Technique("Back off", 40, Retreat(1, 60, 10)),
            Technique("Punch_Cmbo", 40, Close(0, 15, 5), Attack("P"), Attack("PP")));
        stuck.Ground = new Nowhere();
        var activities = new HashSet<string>();
        d.Run(300, _ =>
        {
            activities.Add(stuck.Activity);
            Assert.False(fighter.Intent.Move.Moving, stuck.Activity);   // only the punches' own root motion carries it
        });
        Assert.Contains("Punch #1", activities);
        Assert.DoesNotContain("circle left", activities);
        Assert.DoesNotContain("retreat", activities);
        Assert.DoesNotContain("close in", activities);
        Assert.True(her.Health < her.MaxHealth);
    }

    /// <summary>
    /// Like <see cref="Fight(Vector3, float, int, MeleeTechnique[])"/>, but for its first <paramref name="ticks"/> ticks
    /// the AI is driven by <paramref name="before"/> instead (to put it into a state before the melee AI takes over).
    /// </summary>
    private static (CombatDriver D, Fighter Ai, Fighter Target, MeleeAi Melee) FightAfter(int ticks, Func<Fighter, CombatIntent> before,
        float distance, params MeleeTechnique[] actions)
    {
        var d = new CombatDriver();
        var target = d.Add(Vector3.Zero, 0);
        var melee = new MeleeAi(MeleeKit.Compile(Profile(actions), CombatDriver.Konoko.Moves), MeleeSettings.Normal, new Random(1));
        var ai = d.World.Spawn(CombatDriver.Konoko, new Vector3(0, 0, distance), MathF.PI,
            new DelegateBrain((w, self) => w.Tick < ticks ? before(self) : melee.Think(w, self, target)), Teams.Syndicate);
        return (d, ai, target, melee);
    }

    [Fact]
    public void A_standing_attack_waits_until_the_ai_has_stood_up()
    {
        // Crouched (after a low block, say) when its punch technique starts: it lets go of crouch and presses P only once
        // it stands, so the standing punch launches, not the low punch from the crouch or the rising punch on the way up [L].
        var (d, ai, _, melee) = FightAfter(20, _ => new CombatIntent(new MovementIntent(Vector2.Zero, Crouch: true)), 14,
            Once("Punch", 10, Attack("P")));
        d.Run(19);
        Assert.Equal(CharacterController.StateGroup.Crouched, CharacterController.Group(ai.Controller.State));
        MoveAnimation? first = null;
        d.Run(60, _ => first ??= ai.Controller.Animation.IsAttack ? ai.Controller.Animation : null);
        Assert.NotNull(first);
        Assert.Equal(T.Punch, first!.Type);
        Assert.EndsWith("KONCOMcomb_p", first.Name);   // the standing punch, not the heavy rising one
    }

    [Fact]
    public void A_back_attack_waits_until_the_ai_has_turned_away()
    {
        // Facing her, already in reach, a back punch technique (CloseBack, PB, as the MELE profiles have it): it turns its
        // back to her first and presses PB only within 15 degrees of that facing [L], rather than pressing at once and
        // being snapped round by the attack (R-FaceSnap).
        var (d, ai, target, melee) = Fight(9, 1, Once("Punch Back", 10, Close(0, 15, 5, "Back"), Attack("PB")));
        float? off = null;
        float before = ai.Facing;
        d.Run(90, _ =>
        {
            if (off is null && ai.Controller.Animation.Type == T.PunchBack)
            {
                var away = Vector2.Normalize(ai.Ground - target.Ground);
                var facing = new Vector2(MathF.Sin(before), MathF.Cos(before));
                off = MathF.Acos(Math.Clamp(Vector2.Dot(facing, away), -1, 1)) * 180 / MathF.PI;
            }
            before = ai.Facing;
        });
        Assert.NotNull(off);
        Assert.True(off <= 15, $"{off:0.0} degrees off the tick before it started");
    }
}
