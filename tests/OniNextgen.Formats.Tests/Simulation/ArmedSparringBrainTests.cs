using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Support.ControllerDriver;
using S = OniNextgen.Formats.Templates.AnimationState;
using T = OniNextgen.Formats.Templates.AnimationType;
using W = OniNextgen.Formats.Templates.WeaponFlags;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>
/// The sparring partner's armed mode (docs/formats/weapons.md §6.2, R-AIWeapon) on Konoko's synthetic armed set: the
/// shooting band, the lead, the shot-group error, the delays between pulls, reloads, melee up close and for the
/// switchers' fight timer, picking its gun back up, and the passive mode.
/// </summary>
public class ArmedSparringBrainTests
{
    /// <summary>striker_easy_1's w1 skill (weapons.md §6.2) without recoil compensation: error 0.4, decay 0.4, ×3, 30–45 ticks.</summary>
    private static readonly OnccWeaponSkill Striker = new(0, 0, 0.4f, 0.4f, 3, 30, 45);

    /// <summary>
    /// Konoko (unarmed, standing still) at the origin facing +Z and a partner <paramref name="distance"/> ahead facing her,
    /// armed with <paramref name="weapon"/> (full unless <paramref name="magazine"/>), with <paramref name="spares"/> clips
    /// and cells and the class skill <paramref name="skill"/> for the weapon's skill index (neutral otherwise).
    /// </summary>
    private static (CombatDriver D, Fighter K, Fighter P, SparringBrain Brain) Spar(WeaponClass? weapon, float distance,
        SparringSettings? settings = null, OnccWeaponSkill? skill = null, int? magazine = null, int spares = 0, bool infinite = false)
    {
        var d = new CombatDriver(null, null, WeaponClasses.Library());
        var k = d.Add(Vector3.Zero, 0, setup: CombatDriver.KonokoArmed);
        var skills = ShooterStats.Default.WeaponSkills.ToArray();
        if (weapon is not null && skill is not null) skills[weapon.Data.FiringModes[0].SkillIndex] = skill;
        var setup = new FighterSetup
        {
            Name = "partner", Moves = CombatAnimations.KonokoArmed(), Shape = StickHitShape.Instance,
            Shooter = ShooterStats.Default with { WeaponSkills = skills },
        };
        var p = d.Add(new Vector3(0, 0, distance), MathF.PI, team: Teams.Syndicate, setup: setup);
        if (weapon is not null) p.Arm(new Weapon(weapon, magazine ?? weapon.Data.MaxShots, infinite));
        p.Inventory.Clips = p.Inventory.Cells = spares;
        var brain = new SparringBrain(settings ?? new SparringSettings { Aggression = 1, Seed = 3 });
        p.Brain = brain;
        return (d, k, p, brain);
    }

    private static float Distance(Fighter a, Fighter b) => Vector2.Distance(a.Ground, b.Ground);

    /// <summary>The centre of a fighter's chest sphere (what the AI aims at).</summary>
    private static Vector3 Chest(Fighter f)
    {
        Span<Sphere> spheres = stackalloc Sphere[Bones.Count];
        f.Shape.Spheres(f.Controller, spheres);
        return spheres[(int)Bone.Chest].Center;
    }

    /// <summary>A w1-like pistol without fire spread, so the aim error is the skill's alone.</summary>
    private static WeaponClass QuietPistol() => WeaponClasses.Make("pistol", 10, W.Automatic,
        new[] { WeaponClasses.Slot("pistol_e01", 3.37f, usedAmmo: 1, shotDelay: 12, triggeredBy: 0) },
        mode: WeaponClasses.Mode(spreadWidth: 0));

    [Fact]
    public void Keeps_inside_the_shooting_band()
    {
        // w1: from 6 (half the minimum diameter 12) to 900 units.
        var (d, k, p, brain) = Spar(WeaponClasses.Pistol(), 1000, new SparringSettings { SightRange = 2000, Seed = 3 }, infinite: true);
        d.Run(1);
        Assert.Equal("close in", brain.Activity);
        Assert.False(p.Intent.Fire);
        Assert.True(p.Intent.Move.Direction.Y < -0.99f, $"move {p.Intent.Move.Direction}");   // toward her (−Z)
        Assert.NotNull(p.Intent.AimPoint);
        d.RunUntil(() => Distance(k, p) <= 900, 600);
        d.Run(30);
        var activities = new HashSet<string>();
        float nearest = float.MaxValue, farthest = 0;
        d.Run(300, _ =>
        {
            activities.Add(brain.Activity);
            nearest = MathF.Min(nearest, Distance(k, p));
            farthest = MathF.Max(farthest, Distance(k, p));
            Assert.Equal(Vector2.Zero, p.Intent.Move.Direction);   // inside the band it stands and shoots
        });
        Assert.InRange(nearest, 6, 900);
        Assert.InRange(farthest, 6, 900);
        Assert.Equal(new[] { "aim", "fire" }, activities.OrderBy(a => a));
        Assert.True(p.Weapon!.ShotsFired > 0);
    }

    [Fact]
    public void Leads_a_moving_target_for_slow_shots()
    {
        // w5: 150 u/s balls with gravity 0.5: the aim point is where she will be when the ball arrives, raised by the drop.
        var (d, k, p, _) = Spar(WeaponClasses.Superball(), 150);
        p.Brain = IdleBrain.Instance;
        d.Hold(k, new CombatIntent(Move(new Vector2(1, 0))));
        d.Run(60);
        var v = k.Controller.Velocity;
        Assert.True(v.Length() > 0.5f, $"velocity {v}");
        var from = p.Grip().Translation;
        var chest = Chest(k);
        float ticks = Vector3.Distance(from, chest) / (150f / 60);
        var expected = chest + new Vector3(v.X, 0, v.Y) * ticks + new Vector3(0, 0.5f * 0.06f * 0.5f * ticks * ticks, 0);
        var aim = SparringBrain.AimPoint(p, k, p.Weapon!, ShooterStats.NeutralSkill, 0, new Random(1));
        Assert.Equal(expected, aim, new Vector3Comparer(1e-3f));

        // A standing target needs only the drop; a fast shot (the pistol, 900 u/s, no gravity) aims at the chest.
        d.Hold(k, CombatIntent.None).Run(30);
        Assert.Equal(Vector2.Zero, k.Controller.Velocity);
        chest = Chest(k);
        ticks = Vector3.Distance(from, chest) / (150f / 60);
        Assert.Equal(chest + new Vector3(0, 0.5f * 0.06f * 0.5f * ticks * ticks, 0),
            SparringBrain.AimPoint(p, k, p.Weapon!, ShooterStats.NeutralSkill, 0, new Random(1)), new Vector3Comparer(1e-3f));
        p.Arm(new Weapon(QuietPistol(), 10));
        Assert.Equal(chest, SparringBrain.AimPoint(p, k, p.Weapon!, ShooterStats.NeutralSkill, 0, new Random(1)), new Vector3Comparer(1e-3f));
    }

    [Fact]
    public void Error_shrinks_over_a_shot_group()
    {
        // The group starts at ShotGroupError × MaxInaccuracyAngle (0.4 × 10°) and shrinks by (1 − 0.4) per pull.
        var (d, k, p, _) = Spar(QuietPistol(), 100, skill: Striker, infinite: true);
        var misses = new List<(float Miss, float Range)>();
        bool held = false;
        d.Run(800, _ =>
        {
            if (p.Intent.Fire && !held) misses.Add((Vector3.Distance(p.Intent.AimPoint!.Value, Chest(k)), Vector3.Distance(p.Grip().Translation, Chest(k))));
            held = p.Intent.Fire;
        });
        Assert.True(misses.Count >= 12, $"{misses.Count} pulls");
        float start = 0.4f * 10 * MathF.PI / 180;
        for (int i = 0; i < misses.Count; i++)
        {
            float bound = misses[i].Range * MathF.Tan(start * MathF.Pow(0.6f, i)) * 1.02f + 0.01f;
            Assert.True(misses[i].Miss <= bound, $"pull {i}: miss {misses[i].Miss:0.000} > {bound:0.000}");
        }
        Assert.True(misses.Take(3).Max(m => m.Miss) > 10 * misses.TakeLast(3).Max(m => m.Miss),
            string.Join(", ", misses.Select(m => m.Miss.ToString("0.00"))));
        Assert.Equal(3f, p.Inaccuracy);   // the skill's multiplier widens the weapon's own Inaccurate emitters
    }

    [Fact]
    public void Waits_min_to_max_shot_delay_between_pulls()
    {
        var (d, k, p, _) = Spar(QuietPistol(), 100, skill: Striker, infinite: true);
        var gaps = new List<int>();
        var bursts = new List<int>();
        int released = -1, pressedShots = 0;
        bool held = false;
        d.Run(900, w =>
        {
            if (p.Intent.Fire && !held)
            {
                if (released >= 0) gaps.Add(w.Tick - released);
                pressedShots = p.Weapon!.ShotsFired - p.LastFire.Shots;
            }
            if (!p.Intent.Fire && held)
            {
                released = w.Tick;
                bursts.Add(p.Weapon!.ShotsFired - pressedShots);
            }
            held = p.Intent.Fire;
        });
        Assert.True(gaps.Count >= 10, $"{gaps.Count} gaps");
        Assert.All(gaps, g => Assert.InRange(g, 30, 45));
        Assert.True(gaps.Distinct().Count() > 3, string.Join(", ", gaps));
        Assert.All(bursts, b => Assert.InRange(b, 1, 3));   // bursts of 1–3 shots from a fast automatic
        Assert.Contains(bursts, b => b > 1);
    }

    [Fact]
    public void Reloads_when_empty_and_goes_melee_without_spares()
    {
        var (d, k, p, brain) = Spar(WeaponClasses.Pistol(), 60, magazine: 0, spares: 1);
        d.Run(1);
        Assert.Equal("reload", brain.Activity);
        Assert.True(p.Intent.Reload);
        Assert.False(p.Intent.Fire);
        d.RunUntil(() => p.Weapon!.Magazine == 10, 200);
        Assert.Equal(0, p.Inventory.Clips);
        d.RunUntil(() => p.Weapon!.ShotsFired > 0, 200);

        var (e, _, q, b2) = Spar(WeaponClasses.Pistol(), 60, magazine: 0);
        var gun = q.Weapon;
        var activities = new HashSet<string>();
        bool pulled = false, attacked = false;
        e.Run(400, _ =>
        {
            activities.Add(b2.Activity);
            pulled |= q.Intent.Fire || q.Intent.Reload;
            attacked |= q.Controller.Animation.IsAttack;
        });
        Assert.False(pulled);
        Assert.Contains("approaching", activities);
        Assert.True(attacked);
        Assert.Same(gun, q.Weapon);   // it keeps the empty gun and fights with it drawn
    }

    [Fact]
    public void Melee_inside_the_minimum_distance()
    {
        // w5 keeps 35 units (minimum diameter 70): at 12 it fights hand to hand, at 28 (out of its attacks' reach) it backs off.
        var (d, _, p, brain) = Spar(WeaponClasses.Superball(), 12);
        bool attacked = false, pulled = false;
        d.Run(60, _ =>
        {
            attacked |= p.Controller.Animation.IsAttack;
            pulled |= p.Intent.Fire;
        });
        Assert.True(attacked);
        Assert.False(pulled);

        var (e, k, q, b2) = Spar(WeaponClasses.Superball(), 28);
        e.Run(1);
        Assert.Equal("keep distance", b2.Activity);
        Assert.False(q.Intent.Fire);
        Assert.True(q.Intent.Move.Direction.Y > 0.99f, $"move {q.Intent.Move.Direction}");   // away from her (+Z)
        e.RunUntil(() => q.Intent.Fire, 300);
        Assert.True(Distance(k, q) >= 35, $"fired at {Distance(k, q)}");
    }

    [Fact]
    public void Stun_switcher_melees_a_stunned_target_for_the_fight_timer()
    {
        // w6: StunSwitcher, fight timer 200. At 40 units (inside its band 8…50) it would shoot; Konoko is stunned for 60 ticks.
        var (d, k, p, brain) = Spar(WeaponClasses.VanDeGraaff(), 40);
        d.Run(2);
        Assert.Contains(brain.Activity, new[] { "aim", "fire" });
        Assert.NotNull(k.Controller.TryStart(T.Stun, force: true));
        k.Controller.Hold(60, T.Stun);
        int start = d.World.Tick + 1;
        bool pulled = false;
        d.Run(1);
        Assert.Equal(S.Stunned, k.Controller.State);
        d.Run(199, w =>
        {
            Assert.Equal("melee (switcher)", brain.Activity);
            pulled |= p.Intent.Fire;
        });
        Assert.Equal(start + 199, d.World.Tick);
        Assert.False(pulled);
        Assert.NotEqual(S.Stunned, k.Controller.State);
        d.RunUntil(() => brain.Activity is "aim" or "fire" or "keep distance" or "close in", 200);
        Assert.True(d.World.Tick >= start + 200);
    }

    [Fact]
    public void Picks_its_dropped_gun_back_up_when_next_to_it()
    {
        var (d, _, p, brain) = Spar(null, 40);
        p.Brain = IdleBrain.Instance;
        var gun = new Weapon(WeaponClasses.Pistol(), 6);
        var item = d.World.AddItem(gun, p.Position + new Vector3(0, 5, 2));
        d.RunUntil(() => item.Landed, 100);
        p.Brain = brain;
        d.Run(1);
        Assert.Equal("get gun", brain.Activity);
        Assert.True(p.Intent.PickUp);
        d.RunUntil(() => p.Weapon is not null, 60);
        Assert.Same(gun, p.Weapon);
        Assert.Equal(6, gun.Magazine);

        // A gun out of reach stays where it is: the partner goes for its opponent instead (it does not fetch guns).
        var (e, _, q, b2) = Spar(null, 40);
        q.Brain = IdleBrain.Instance;
        var far = e.World.AddItem(new Weapon(WeaponClasses.Pistol(), 10), q.Position + new Vector3(0, 5, 30));
        e.RunUntil(() => far.Landed, 100);
        q.Brain = b2;
        var activities = new HashSet<string>();
        e.Run(60, _ => activities.Add(b2.Activity));
        Assert.DoesNotContain("get gun", activities);
        Assert.Null(q.Weapon);
        Assert.Contains(far, e.World.Items);
    }

    [Fact]
    public void Passive_partner_never_fires()
    {
        var (d, _, p, brain) = Spar(WeaponClasses.Pistol(), 60, new SparringSettings { Passive = true });
        bool pulled = false;
        d.Run(300, _ => pulled |= p.Intent.Fire);
        Assert.False(pulled);
        Assert.Equal(0, p.Weapon!.ShotsFired);
        Assert.Equal("guarding (passive)", brain.Activity);
    }

    [Fact]
    public void Think_armed_is_null_exactly_where_think_fights_hand_to_hand()
    {
        // The same partner in two identical worlds, one asked Think, the other ThinkArmed: where Think shoots, reloads
        // or keeps its distance ThinkArmed does the same; where it would fight hand to hand ThinkArmed is null.
        var armed = new[] { "aim", "fire", "reload", "keep distance", "close in", "guarding (passive)", "idle" };
        var cases = new (string Name, WeaponClass? Weapon, float Distance, int? Magazine, int Spares, SparringSettings? Settings, bool Down)[]
        {
            ("in the band", WeaponClasses.Pistol(), 100, null, 0, null, false),
            ("far", WeaponClasses.Pistol(), 1000, null, 0, new SparringSettings { SightRange = 2000, Seed = 3 }, false),
            ("empty with a spare", WeaponClasses.Pistol(), 100, 0, 1, null, false),
            ("empty without one", WeaponClasses.Pistol(), 100, 0, 0, null, false),
            ("inside the minimum distance", WeaponClasses.Pistol(), 4, null, 0, null, false),
            ("passive", WeaponClasses.Pistol(), 100, null, 0, new SparringSettings { Passive = true, Seed = 3 }, false),
            ("lying down", WeaponClasses.Pistol(), 100, null, 0, null, true),
            ("unarmed", null, 100, null, 0, null, false),
        };
        foreach (var c in cases)
        {
            CombatIntent? Ask(bool armedOnly, out string activity)
            {
                var (d, _, p, brain) = Spar(c.Weapon, c.Distance, c.Settings, magazine: c.Magazine, spares: c.Spares);
                if (c.Down)
                {
                    p.Controller.TryStart(AnimationType.KnockdownHead, force: true);
                    d.RunUntil(() => Reactions.StanceOf(p.Controller) == Stance.Fallen, 120);
                }
                var intent = armedOnly ? brain.ThinkArmed(d.World, p) : brain.Think(d.World, p);
                activity = brain.Activity;
                return intent;
            }
            var full = Ask(false, out string thought);
            var shooting = Ask(true, out string shot);
            bool handToHand = !armed.Contains(thought) || c.Down || c.Weapon is null;
            Assert.True(handToHand == shooting is null, $"{c.Name}: Think '{thought}', ThinkArmed {(shooting is null ? "null" : $"'{shot}'")}");
            // The same intent (each world has its own Konoko: compared without the target).
            if (shooting is not null) Assert.Equal((full!.Value with { Target = null }, thought), (shooting.Value with { Target = null }, shot));
        }
    }
}
