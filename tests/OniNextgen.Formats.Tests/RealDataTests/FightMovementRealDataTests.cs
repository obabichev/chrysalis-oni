using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>
/// The ruling "Fight movement" (docs/formats/movement.md §11): in the unarmed fight stance the player moves as she does
/// out of it, and every direction + attack, combo, throw and special still comes out.
/// </summary>
public class FightMovementRealDataTests(Xunit.Abstractions.ITestOutputHelper output)
{
    private const float LookNorth = MathF.PI;

    private static readonly Lazy<(CombatClass Konoko, CombatClass Striker)> Level1 = new(() =>
    {
        using var data = GameData.Open(RealData.DataSets().First().Folder);
        var classes = CombatClassLoader.LoadPlaced(data, 1);
        return (classes.First(c => c.Name == "konoko_generic"), classes.First(c => c.Name == "striker_easy_1"));
    });

    private static readonly Lazy<Armory> Armory = new(() =>
    {
        using var data = GameData.Open(RealData.DataSets().First().Folder);
        return OniNextgen.Simulation.Armory.Load(data);
    });

    public static readonly (string Name, float Forward, float Right)[] Directions =
    {
        ("F", 1, 0), ("B", -1, 0), ("L", 0, -1), ("R", 0, 1), ("FL", 1, -1), ("FR", 1, 1), ("BL", -1, -1), ("BR", -1, 1),
    };

    /// <summary>A player-driven Konoko on a flat floor; <see cref="Tick"/> keeps her in fight mode when asked.</summary>
    private sealed class Player
    {
        public CombatWorld World = new(BoxCollisionWorld.Flat());
        public readonly PlayerBrain Brain = new();
        public readonly Fighter Fighter;
        public readonly List<string> Played = new();
        private readonly bool _fight;

        public Player(bool fight, Vector3? strikerAt = null, float strikerFacing = MathF.PI, string? weapon = null)
        {
            _fight = fight;
            if (weapon is not null) World = new CombatWorld(BoxCollisionWorld.Flat(), null, Armory.Value.Particles);
            Fighter = World.Spawn(FighterSetup.From(Level1.Value.Konoko), Vector3.Zero, 0, Brain, team: 0);
            if (weapon is not null) Fighter.Arm(Armory.Value.Create(weapon, infiniteAmmo: true));
            if (strikerAt is { } at) World.Spawn(FighterSetup.From(Level1.Value.Striker), at, strikerFacing, IdleBrain.Instance, team: Teams.Syndicate);
        }

        public Player Tick(PlayerInput input, int ticks = 1)
        {
            for (int i = 0; i < ticks; i++)
            {
                if (_fight) Fighter.EnterCombat();
                Brain.Input = input;
                World.Step();
                var name = Fighter.Controller.Animation.ShortName;
                if (Played.Count == 0 || Played[^1] != name) Played.Add(name);
            }
            return this;
        }

        public Player Idle(int ticks = 10) => Tick(new PlayerInput(0, 0, LookNorth), ticks);
    }

    private static PlayerInput Hold(float forward, float right, string gait = "run", bool punch = false, bool kick = false, bool crouch = false, bool jump = false) =>
        new(forward, right, LookNorth, Walk: gait == "walk", Sprint: gait == "sprint", Punch: punch, Kick: kick, Crouch: crouch, Jump: jump);

    /// <summary>What a direction does over three seconds from a standstill, or after 90 ticks of moving forward.</summary>
    private readonly record struct Run(int MovedOneUnitAt, int AlignedAt, float At30, float At60, float Speed, float Across, float FacingDegrees);

    private static Run Measure(bool fight, string gait, bool moving, float forward, float right) =>
        Measure(new Player(fight), gait, moving, forward, right);

    private static Run Measure(Player p, string gait, bool moving, float forward, float right)
    {
        p.Idle();
        if (moving) p.Tick(Hold(1, 0, gait), 90);
        var wanted = Vector2.Normalize(MovementIntent.FromCamera(forward, right, LookNorth));
        var start = p.Fighter.Ground;
        int movedAt = -1, alignedAt = -1;
        var path = new List<Vector2>();
        for (int t = 1; t <= 180; t++)
        {
            p.Tick(Hold(forward, right, gait));
            path.Add(p.Fighter.Ground);
            if (movedAt < 0 && Vector2.Dot(p.Fighter.Ground - start, wanted) >= 1) movedAt = t;
            var v = p.Fighter.Controller.Velocity;
            if (alignedAt < 0 && v.Length() > 0.1f && Vector2.Dot(v, wanted) / v.Length() > MathF.Cos(15 * MathF.PI / 180)) alignedAt = t;
        }
        var last60 = (path[^1] - path[^61]) / 60;
        return new Run(movedAt, alignedAt, Vector2.Dot(path[29] - start, wanted), Vector2.Dot(path[59] - start, wanted),
            Vector2.Dot(last60, wanted), Vector2.Dot(last60, new Vector2(wanted.Y, -wanted.X)), p.Fighter.Facing * 180 / MathF.PI);
    }

    [RealDataFact(RealData.AeVar)]
    public void In_fight_mode_she_moves_as_out_of_it()
    {
        var wrong = new List<string>();
        foreach (var gait in new[] { "walk", "run", "sprint" })
        foreach (var moving in new[] { false, true })
        foreach (var d in Directions)
        {
            var plain = Measure(false, gait, moving, d.Forward, d.Right);
            var fight = Measure(true, gait, moving, d.Forward, d.Right);
            if (MathF.Abs(plain.Speed - fight.Speed) >= 0.01f || MathF.Abs(fight.Across) >= 0.01f
                || Math.Abs(plain.AlignedAt - fight.AlignedAt) > 2
                || Math.Abs(plain.MovedOneUnitAt - fight.MovedOneUnitAt) > 3     // the KONCOM first step is a little quicker
                || MathF.Abs(plain.At60 - fight.At60) >= 1.5f)
                wrong.Add($"{gait} {(moving ? "moving" : "standing")} {d.Name}: plain {plain}, fight {fight}");
        }
        Assert.True(wrong.Count == 0, $"{wrong.Count} cases differ:\n{string.Join("\n", wrong)}");
    }

    [RealDataFact(RealData.AeVar)]
    public void Sprinting_in_fight_mode_left_and_right_answer_at_once_at_sprint_speed()
    {
        foreach (var (name, right) in new[] { ("L", -1f), ("R", 1f) })
        {
            var run = Measure(true, "sprint", moving: true, 0, right);
            Assert.True(run.MovedOneUnitAt <= 3, $"{name}: {run}");     // 9 before the ruling (a 22-tick atomic run_ss)
            Assert.True(run.AlignedAt <= 7, $"{name}: {run}");          // 24
            Assert.True(run.Speed > 1.2f, $"{name}: {run}");            // 0.83
        }
    }

    /// <summary>The move a press brings out within 12 ticks: an attack, throw, escape or flip; "none" when it is dropped.</summary>
    private static string Press(Player p, PlayerInput press)
    {
        var before = p.Fighter.Controller.Transitions;
        p.Tick(press);
        var rest = press with { Punch = false, Kick = false, Jump = false };
        for (int i = 0; i < 12; i++)
        {
            var a = p.Fighter.Controller.Animation;
            if (p.Fighter.Controller.Transitions != before
                && (a.Attacks.Count > 0 || a.Throw is not null || a.Type is AnimationType.CrouchForward or AnimationType.CrouchBack
                    or AnimationType.CrouchLeft or AnimationType.CrouchRight or AnimationType.Flip))
                return a.ShortName;
            p.Tick(rest);
        }
        return "none";
    }

    /// <summary>Every direction + attack and special, by situation; the keys read "situation direction button".</summary>
    internal static SortedDictionary<string, string> Moves(Action<PlayerBrain>? setUp = null)
    {
        var moves = new SortedDictionary<string, string>(StringComparer.Ordinal);
        Player New(Vector3? striker = null, float facing = MathF.PI)
        {
            var p = new Player(true, striker, facing);
            setUp?.Invoke(p.Brain);
            return p.Idle();
        }
        foreach (var (name, f, r) in Directions.Prepend(("-", 0f, 0f)))
        foreach (var kick in new[] { false, true })
        {
            string button = kick ? "K" : "P";
            PlayerInput Button(PlayerInput i) => i with { Punch = !kick, Kick = kick };
            void Cell(string situation, Func<Player, string> run) => moves[$"{situation} {name} {button}"] = run(New());
            Cell("standing", p => Press(p, Button(Hold(f, r))));
            Cell("step1", p => Press(p.Tick(Hold(f, r), 1), Button(Hold(f, r))));
            Cell("step5", p => Press(p.Tick(Hold(f, r), 5), Button(Hold(f, r))));
            Cell("run", p => Press(p.Tick(Hold(f, r), 60), Button(Hold(f, r))));
            Cell("sprint", p => Press(p.Tick(Hold(f, r, "sprint"), 60), Button(Hold(f, r, "sprint"))));
            Cell("walk", p => Press(p.Tick(Hold(f, r, "walk"), 60), Button(Hold(f, r, "walk"))));
            Cell("crouched", p => Press(p.Tick(Hold(0, 0, crouch: true), 20), Button(Hold(f, r, crouch: true))));
            Cell("crouchrun", p => Press(p.Tick(Hold(f, r, crouch: true), 40), Button(Hold(f, r, crouch: true))));
            Cell("rising", p => Press(p.Tick(Hold(0, 0, crouch: true), 20).Tick(Hold(0, 0), 2), Button(Hold(f, r))));
            Cell("airrun", p => Press(p.Tick(Hold(1, 0), 60).Tick(Hold(1, 0, jump: true), 1).Tick(Hold(1, 0), 15), Button(Hold(f, r))));
            Cell("airrunheld", p => Press(p.Tick(Hold(f, r), 60).Tick(Hold(f, r, jump: true), 1).Tick(Hold(f, r), 15), Button(Hold(f, r))));
            Cell("airstand", p => Press(p.Tick(Hold(0, 0, jump: true), 1).Tick(Hold(0, 0), 15), Button(Hold(f, r))));
        }
        foreach (var (name, f, r) in Directions.Prepend(("-", 0f, 0f)))
        {
            void Special(string what, Func<Player, string> run) => moves[$"special {what} {name}"] = run(New());
            Special("crouch-with-direction", p => Press(p, Hold(f, r, crouch: true)));
            Special("crouch-after-step1", p => Press(p.Tick(Hold(f, r), 1), Hold(f, r, crouch: true)));
            Special("crouch-while-running", p => Press(p.Tick(Hold(f, r), 60), Hold(f, r, crouch: true)));
            Special("crouch-while-sprinting", p => Press(p.Tick(Hold(f, r, "sprint"), 60), Hold(f, r, "sprint", crouch: true)));
            Special("flip", p => Press(p.Tick(Hold(f, r), 60).Tick(Hold(f, r, jump: true), 1).Tick(Hold(f, r), 15), Hold(f, r, crouch: true)));
            foreach (int ticks in new[] { 1, 3, 8 })
                Special($"then-forward-kick-after-{ticks}", p => Press(p.Tick(Hold(f, r), ticks), Hold(1, 0, kick: true)));
        }
        return moves;
    }

    [RealDataFact(RealData.AeVar)]
    public void Every_direction_attack_and_special_comes_out_as_before_the_ruling()
    {
        var before = Moves(b => b.MoveFreelyInFight = false);
        var now = Moves();
        // Moves the stance left out and the free movement gains; nothing else may change.
        // Walking: the stance ran back and sideways whatever the walk key said; she now really walks, and a walk takes the standing attacks.
        bool Walked(string key, string move) => key.StartsWith("walk ") && !key.StartsWith("walk F") && !key.StartsWith("walk -")
            && move is "KONCOMkick_bk" or "KONCOMpunch_bk" or "KONCOMkick_lt" or "KONCOMpunch_lt" or "KONCOMkick_rt" or "KONCOMpunch_rt";
        bool Gained(string key, string was, string move) => Walked(key, move) || was == "none" && (
            (key.StartsWith("special crouch-after-step1 ") && move is "KONCOMcrouch_lt" or "KONCOMcrouch_rt")     // the side escapes also a tick after the direction
            || (key.StartsWith("special crouch-while-running ") && move == "KONCOMcrouch_fw")                       // the roll, in every direction
            || (key.StartsWith("special crouch-while-sprinting ") && move == "KONOKOrun_slide")                     // the slide, in every direction
            || (key.StartsWith("special then-forward-kick-after-1 ") && move == "KONCOMbk_fw_kick"));               // the Willow kick at once, not at the first step's end
        var wrong = before.Where(kv => now[kv.Key] != kv.Value && !Gained(kv.Key, kv.Value, now[kv.Key]))
            .Select(kv => $"{kv.Key}: {kv.Value} became {now[kv.Key]}").ToList();
        Assert.True(wrong.Count == 0, $"{wrong.Count} moves changed:\n{string.Join("\n", wrong)}");
        Assert.DoesNotContain("none", new[] { "run F P", "run L K", "run B P", "sprint R P", "sprint F K", "standing L K", "step1 R P", "crouched L P",
            "airrunheld L K", "special flip R", "special then-forward-kick-after-3 B", "special then-forward-kick-after-3 L" }.Select(k => now[k]));
    }

    private static float Degrees(float radians) => radians * 180 / MathF.PI;

    [RealDataFact(RealData.AeVar)]
    public void A_diagonal_run_turns_no_attack_throw_or_roll_off_the_camera_heading()
    {
        // Fix round 1 (R-DiagonalRun): W+A turns her body 45° only while she runs held to the camera; every attack and
        // roll still starts on the camera heading (facing 0 here), unarmed (the original stance) and armed.
        foreach (var (what, make) in new (string, Func<Player>)[]
        {
            ("unarmed stance", () => { var p = new Player(true); p.Brain.MoveFreelyInFight = false; return p; }),
            ("pistol", () => new Player(false, weapon: "w1_tap")),
            ("rifle", () => new Player(false, weapon: "w3_phr")),
        })
        {
            foreach (var (press, input) in new (string, PlayerInput)[]
            {
                ("punch", Hold(1, -1, punch: true)), ("kick", Hold(1, -1, kick: true)), ("roll", Hold(1, -1, crouch: true)),
            })
            {
                var p = make();
                p.Idle().Tick(Hold(1, -1), 60);
                Assert.Equal(45f, Degrees(p.Fighter.Facing), 0);
                p.Tick(input);
                var started = p.Fighter.Controller.Animation;
                Assert.True(started.IsAttack || started.Type is AnimationType.CrouchForward, $"{what} {press}: {started.ShortName}");
                Assert.True(MathF.Abs(Degrees(p.Fighter.Facing)) < 0.5f, $"{what} {press} ({started.ShortName}) starts at {Degrees(p.Fighter.Facing)}°");
            }
        }

        // Free movement (the default unarmed stance) already runs her where she is told: the rule changes nothing there.
        (Vector3, float) Free(bool rule)
        {
            var p = new Player(true);
            p.Brain.DiagonalRun = rule;
            p.Idle().Tick(Hold(1, -1, "sprint"), 90).Tick(Hold(1, -1, punch: true), 20);
            return (p.Fighter.Position, p.Fighter.Facing);
        }
        Assert.Equal(Free(false), Free(true));
    }

    [RealDataFact(RealData.AeVar)]
    public void Armed_she_rolls_and_slides_sideways_and_back_from_the_strafe_and_the_back_run()
    {
        // Bug "armed, no side roll": with a gun she keeps facing the camera (FacingType), and crouch was never asked
        // for in the first sidestep step, the strafe or the back run. Now: the first step is the side escape as from
        // standing (modern ruling), the strafe and the back run take Oni's own Slide (KONOKOss_*_slide, run_bk_slide).
        var wrong = new List<string>();
        foreach (var weapon in new[] { "w1_tap", "w3_phr" })
        foreach (var (what, forward, right, ticks, state, expected) in new (string, float, float, int, AnimationState[], string)[]
        {
            ("first step L", 0, -1, 2, new[] { AnimationState.SidestepLeftStart }, "KONCOMcrouch_lt"),
            ("first step R", 0, 1, 2, new[] { AnimationState.SidestepRightStart }, "KONCOMcrouch_rt"),
            ("strafe L", 0, -1, 40, new[] { AnimationState.SidestepLeftLeftDown, AnimationState.SidestepLeftRightDown }, "KONOKOss_lt_slide"),
            ("strafe R", 0, 1, 40, new[] { AnimationState.SidestepRightLeftDown, AnimationState.SidestepRightRightDown }, "KONOKOss_rt_slide"),
            ("back run", -1, 0, 60, new[] { AnimationState.RunningBackLeftDown, AnimationState.RunningBackRightDown }, "KONOKOrun_bk_slide"),
        })
        {
            var p = new Player(false, weapon: weapon).Idle().Tick(Hold(forward, right), ticks);
            var before = p.Fighter.Controller.State;
            int played = p.Played.Count;
            p.Tick(Hold(forward, right, crouch: true), 12);
            var after = p.Played.Skip(played).ToList();
            if (!state.Contains(before) || !after.Contains(expected))
                wrong.Add($"{weapon} {what}: from {before}, played {string.Join(" ", after)}; wanted {expected}");
        }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));

        // The press is used up by the slide: the strafe carries on after it, with no second slide or roll.
        var s = new Player(false, weapon: "w1_tap").Idle().Tick(Hold(0, -1), 40);
        int from = s.Played.Count;
        s.Tick(Hold(0, -1, crouch: true), 1).Tick(Hold(0, -1), 80);
        var rest = s.Played.Skip(from).ToList();
        Assert.Equal(1, rest.Count(n => n.Contains("slide") || n.Contains("crouch_")));
        Assert.Contains(s.Fighter.Controller.State, new[] { AnimationState.SidestepLeftLeftDown, AnimationState.SidestepLeftRightDown });
    }

    [RealDataFact(RealData.AeVar)]
    public void Unarmed_crouch_from_the_strafe_and_the_back_run_is_as_before()
    {
        // Free movement (the default unarmed fight stance) turns her toward the direction: the roll that way, unchanged.
        foreach (var (what, forward, right, ticks, expected) in new (string, float, float, int, string)[]
        {
            ("L 2", 0, -1, 2, "KONCOMcrouch_lt"), ("L 40", 0, -1, 40, "KONCOMcrouch_fw"), ("B 60", -1, 0, 60, "KONCOMcrouch_fw"),
        })
        {
            var p = new Player(true).Idle().Tick(Hold(forward, right), ticks);
            int played = p.Played.Count;
            p.Tick(Hold(forward, right, crouch: true), 12);
            var after = p.Played.Skip(played).ToList();
            Assert.True(after.Contains(expected) && !after.Any(n => n.Contains("slide")), $"{what}: {string.Join(" ", after)}");
        }
    }

    [RealDataFact(RealData.AeVar)]
    public void Shots_fired_while_running_diagonally_leave_toward_the_screen_centre_as_running_straight()
    {
        // Fix round 1 (R-DiagonalRun, R-AimPoint): with the trigger held her body stays on the camera heading, so the
        // barrel's error from the screen centre while she runs W+A is that of running straight ahead.
        foreach (var name in new[] { "w1_tap", "w2_sap", "w3_phr", "w4_psm", "w6_vdg", "w9_scr" })
        {
            (float Mean, float Worst, int Shots, float Facing) Errors(float forward, float right, bool turnFirst)
            {
                var p = new Player(false, weapon: name);
                var k = p.Fighter;
                PlayerInput Input(bool fire)
                {
                    var eye = k.Position + new Vector3(0, 18, -25);
                    return Hold(forward, right) with { Fire = fire, Aim = new AimRay(eye, Vector3.UnitZ) };
                }
                for (int t = 0; t < 10; t++) p.Tick(Input(false));
                if (turnFirst) for (int t = 0; t < 60; t++) p.Tick(Input(false));   // running turned 45° before the trigger
                float sum = 0, worst = 0, facing = 0;
                int shots = 0;
                for (int t = 0; t < 90; t++)
                {
                    p.Tick(Input(true));
                    if (k.LastFire.Shots == 0 || k.Barrel() is not { } barrel) continue;
                    float error = MathF.Abs(Degrees(MathF.Atan2(barrel.Direction.X, barrel.Direction.Z)));
                    sum += error;
                    worst = MathF.Max(worst, error);
                    facing = MathF.Max(facing, MathF.Abs(Degrees(k.Facing)));
                    shots++;
                }
                return (shots == 0 ? float.NaN : sum / shots, worst, shots, facing);
            }
            var standing = Errors(0, 0, false);
            var straight = Errors(1, 0, false);
            var diagonal = Errors(1, -1, true);
            output.WriteLine($"{name}: standing {standing.Mean:0.0}° (worst {standing.Worst:0.0}°), running straight {straight.Mean:0.0}° " +
                             $"({straight.Worst:0.0}°), running W+A {diagonal.Mean:0.0}° ({diagonal.Worst:0.0}°), {diagonal.Shots} shots, body at most {diagonal.Facing:0.0}° off");
            Assert.True(diagonal.Shots > 0, name);
            Assert.True(diagonal.Facing < 0.5f, $"{name}: a shot left with her body {diagonal.Facing}° off the camera");
            Assert.True(diagonal.Mean <= straight.Mean + 1.5f && diagonal.Worst <= straight.Worst + 2f,
                $"{name}: W+A {diagonal.Mean}° / {diagonal.Worst}°, straight {straight.Mean}° / {straight.Worst}°");
        }
    }

    [RealDataFact(RealData.AeVar)]
    public void With_the_setting_off_the_stance_moves_as_measured_before_the_ruling()
    {
        Run Off(string gait, bool moving, float forward, float right, bool diagonalRun = false)
        {
            var p = new Player(true);
            p.Brain.MoveFreelyInFight = false;
            p.Brain.DiagonalRun = diagonalRun;   // R-DiagonalRun (playtest d8) came later: measured without it
            return Measure(p, gait, moving, forward, right);
        }
        // Sprinting, A: a 22-tick atomic run_ss, then the sidestep's 0.83 units per tick; W+A runs straight ahead, 45° off.
        var left = Off("sprint", true, 0, -1);
        Assert.Equal((9, 24), (left.MovedOneUnitAt, left.AlignedAt));
        Assert.Equal(0.83f, left.Speed, 2);
        var diagonal = Off("sprint", true, 1, -1);
        Assert.Equal(-1, diagonal.AlignedAt);
        Assert.Equal(0.88f, diagonal.Speed, 2);
        Assert.Equal(-0.88f, diagonal.Across, 2);
        Assert.Equal(0f, diagonal.FacingDegrees, 2);
        // R-DiagonalRun: W+A turns her 45° toward the move and she sprints that way.
        var turned = Off("sprint", true, 1, -1, diagonalRun: true);
        Assert.True(turned.AlignedAt is >= 0 and <= 10, $"aligned at {turned.AlignedAt}");
        Assert.True(turned.Speed > 1.2f, $"speed {turned.Speed}");
        Assert.Equal(45f, MathF.Abs(turned.FacingDegrees), 0);
        // Sprinting, S: down to the back run's 0.80 after a 26-tick turnaround of first step and back start.
        var back = Off("sprint", true, -1, 0);
        Assert.Equal(26, back.MovedOneUnitAt);
        Assert.Equal(0.80f, back.Speed, 2);
        // Walking: the walk key only walks forward, and once walking a side key does nothing at all.
        var walking = Off("walk", true, 0, -1);
        Assert.Equal(-1, walking.MovedOneUnitAt);
        Assert.Equal(-0.225f, walking.Across, 3);
        Assert.Equal(0.83f, Off("walk", false, 0, -1).Speed, 2);
    }

    /// <summary>A striker placed from where she is now, once her approach has run; every thrower's situation by its name.</summary>
    private static SortedDictionary<string, string> ThrowMoves(Action<PlayerBrain>? setUp)
    {
        var moves = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var kick in new[] { false, true })
        foreach (var away in new[] { false, true })
        {
            string key = $"{(kick ? "K" : "P")} {(away ? "behind" : "front")}";
            PlayerInput Button(PlayerInput i) => i with { Punch = !kick, Kick = kick };
            float victimFacing = away ? 0 : MathF.PI;
            Player New(Vector3 at)
            {
                var p = new Player(true, at, victimFacing);
                setUp?.Invoke(p.Brain);
                return p;
            }
            moves[$"standing {key}"] = Press(New(new Vector3(0, 0, 9)).Idle(), Button(Hold(1, 0)));
            moves[$"step {key}"] = Press(New(new Vector3(0, 0, 9)).Idle().Tick(Hold(1, 0), 1), Button(Hold(1, 0)));
            moves[$"running {key}"] = Press(New(new Vector3(0, 0, 34)).Idle().Tick(Hold(1, 0), 40), Button(Hold(1, 0)));
        }
        return moves;
    }

    [RealDataFact(RealData.AeVar)]
    public void Every_throw_comes_out_as_before_the_ruling_and_also_after_running_elsewhere()
    {
        var now = ThrowMoves(null);
        Assert.Equal(ThrowMoves(b => b.MoveFreelyInFight = false), now);
        Assert.Equal("KONCOMthrow_fw_p", now["standing P front"]);
        Assert.Equal("KONCOMthrow_fw_k", now["standing K front"]);
        Assert.Equal("KONCOMthrow_bk", now["standing P behind"]);
        Assert.Equal("KONCOMthrow_bk_k", now["standing K behind"]);

        // Run sideways, then W + punch at someone ahead of the camera: she turns to him and throws.
        var p = new Player(true).Idle().Tick(Hold(0, -1), 60);
        p.World.Spawn(FighterSetup.From(Level1.Value.Striker), new Vector3(p.Fighter.Position.X, 0, 12), MathF.PI, IdleBrain.Instance, team: Teams.Syndicate);
        string thrown = Press(p, Hold(1, 0, punch: true));
        Assert.Contains("thw", thrown.Replace("throw", "thw"));
        Assert.Equal(0f, p.Fighter.Facing, 3);
    }

    /// <summary>Plays the presses (P or K, one tick each, <paramref name="gap"/> ticks apart) and names the attacks in order.</summary>
    private static List<string> Combo(Player p, string presses, int gap)
    {
        var seen = new List<string>();
        void Watch()
        {
            var a = p.Fighter.Controller.Animation;
            if (a.Attacks.Count > 0 && (seen.Count == 0 || seen[^1] != a.ShortName)) seen.Add(a.ShortName);
        }
        foreach (char c in presses)
        {
            p.Tick(new PlayerInput(0, 0, LookNorth, Punch: c == 'P', Kick: c == 'K'));
            Watch();
            for (int i = 0; i < gap; i++)
            {
                p.Idle(1);
                Watch();
            }
        }
        for (int i = 0; i < 120; i++)
        {
            p.Idle(1);
            Watch();
        }
        return seen;
    }

    [RealDataFact(RealData.AeVar)]
    public void Combos_come_out_after_moving_as_they_do_standing()
    {
        foreach (var (presses, gap, last) in new[]
                 {
                     ("PPP", 8, "KONCOMcomb_p_p_p"), ("PPK", 8, "KONCOMcomb_p_p_k"), ("KKK", 20, "KONCOMcomb_k_k_k"),
                 })
        {
            var off = new Player(true);
            off.Brain.MoveFreelyInFight = false;
            var expected = Combo(off.Idle(), presses, gap);
            Assert.True(expected.Contains(last), $"{presses}: {string.Join(" ", expected)}");
            Assert.Equal(expected, Combo(new Player(true).Idle(), presses, gap));

            // Run off, stop, and throw the same combo: moving between attacks takes nothing from it.
            var moved = new Player(true).Idle().Tick(Hold(0, 1), 60).Idle(60);
            Assert.Equal(expected, Combo(moved, presses, gap));
        }
    }

    [RealDataFact(RealData.AeVar)]
    public void Attacks_commit_her_as_before()
    {
        // Holding a direction through a jab does not move her out of it: the attack plays to its end first.
        var p = new Player(true).Idle();
        Press(p, new PlayerInput(0, 0, LookNorth, Punch: true));
        Assert.Equal("KONCOMcomb_p", p.Fighter.Controller.Animation.ShortName);
        p.Tick(Hold(0, 1), 5);
        Assert.Equal("KONCOMcomb_p", p.Fighter.Controller.Animation.ShortName);
        Assert.Equal(0f, p.Fighter.Facing, 3);
    }
}
