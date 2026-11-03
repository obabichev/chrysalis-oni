using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>Dodging fire (ai.md §4.3, R-Dodge; ruling "Dodging fire").</summary>
public class FireDodgeTests
{
    private static readonly OnccAi Striker = OnccAi.Default;   // RunAwayDodge | EnableMeleeFireDodge, react 20, time scale 1
    private static readonly OnccAi Comguy = OnccAi.Default with { Flags = OnccAiFlags.ShootDodge, DodgeReactFrames = 15 };

    /// <summary>A bolt that flies straight for 2 s and carries its owner, with the given AI dodge and alert radii.</summary>
    private static ParticleClassRecord Bolt(string name, float dodge, float alert) => ParticleClasses.New(name)
        .Life(2)
        .Flags(ParticleFlags1.HasDamageOwner)
        .On(ParticleEvent.Update, ParticleActionType.MoveLine)
        .Build() with { AIDodgeRadius = dodge, AIAlertRadius = alert };

    /// <summary>The bolts' library: <c>dodge</c> (dodge radius 5) and <c>alert</c> (alert radius 50, no dodge radius).</summary>
    private static ParticleLibrary Bolts() => ParticleClasses.Library(Bolt("dodge", 5, 0), Bolt("alert", 0, 50));

    /// <summary>Konoko (the shooter) at the origin facing +Z, the AI 100 units ahead facing her (a flat floor unless given).</summary>
    private static (CombatDriver D, Fighter K, Fighter Ai) Line(ICollisionWorld? level = null, ParticleLibrary? particles = null)
    {
        var d = new CombatDriver(level, null, particles ?? Bolts());
        var k = d.Add(Vector3.Zero, 0, team: Teams.Konoko, setup: CombatDriver.KonokoArmed);
        var ai = d.Add(new Vector3(0, 0, 100), MathF.PI, team: Teams.Syndicate, setup: CombatDriver.KonokoArmed);
        d.Run(1);
        return (d, k, ai);
    }

    /// <summary>A bolt of <paramref name="cls"/> flying at 3 units per tick along +Z from <paramref name="at"/>, owned by <paramref name="owner"/>.</summary>
    private static Particle Shot(CombatDriver d, Fighter owner, Vector3 at, string cls = "dodge") =>
        d.World.Spawn(cls, at, new Vector3(0, 0, 3), owner: owner);

    private static bool Hostile(Fighter self, Fighter other) => Teams.Hostile(self.Team, other.Team) || Teams.Hostile(other.Team, self.Team);

    [Fact]
    public void Only_hostile_threats_through_its_body_start_a_dodge_after_the_react_frames()
    {
        var (d, k, ai) = Line();
        var dodge = new FireDodge(Striker, new Random(1));
        var ground = new MeleeGround(d.World.Level, null);
        Shot(d, k, new Vector3(0, 12, 40));                       // straight at it, 60 units away: 20 ticks out
        int started = -1;
        for (int t = 0; t < 40 && started < 0; t++)
        {
            if (dodge.Think(d.World, ai, f => Hostile(ai, f), false, false, ground, d.World.Tick) is not null) started = t;
            d.Run(1);
        }
        Assert.InRange(started, Striker.DodgeReactFrames, Striker.DodgeReactFrames + 1);
        Assert.Equal(1, dodge.Dodges);
        Assert.StartsWith("dodge ", dodge.Activity);

        // 10 units off the line (radius 5 + body 3 < 10): no threat. A friend's shot through it: none either.
        (d, k, ai) = Line();
        Shot(d, k, new Vector3(10, 12, 40));
        Assert.Null(FireDodge.Threat(d.World, ai, f => Hostile(ai, f)));
        (d, k, ai) = Line();
        var pal = d.Add(new Vector3(0, 0, -10), 0, team: Teams.Syndicate, setup: CombatDriver.KonokoArmed);
        Shot(d, pal, new Vector3(0, 12, 40));
        Assert.Null(FireDodge.Threat(d.World, ai, f => Hostile(ai, f)));
    }

    [Fact]
    public void A_threat_that_ends_before_the_react_frames_draws_no_dodge_and_one_threat_draws_one_dodge()
    {
        var (d, k, ai) = Line();
        var dodge = new FireDodge(Striker, new Random(1));
        var ground = new MeleeGround(d.World.Level, null);
        var p = Shot(d, k, new Vector3(0, 12, 40));
        for (int t = 0; t < Striker.DodgeReactFrames - 5; t++)
        {
            Assert.Null(dodge.Think(d.World, ai, f => Hostile(ai, f), false, false, ground, d.World.Tick));
            d.Run(1);
        }
        d.World.Particles.Kill(p, raiseDie: false);
        d.Run(30);
        Assert.Null(dodge.Think(d.World, ai, f => Hostile(ai, f), false, false, ground, d.World.Tick));
        Assert.Equal(0, dodge.Dodges);
    }

    [Fact]
    public void A_dodge_never_goes_into_a_wall_or_off_a_ledge()
    {
        // A wall on the AI's left (from facing her): it rolls right; walls on both sides: no dodge.
        var leftWall = BoxCollisionWorld.Flat().Add(new Vector3(8, 0, 80), new Vector3(10, 60, 120));
        var (d, k, ai) = Line(leftWall);
        var dodge = new FireDodge(Striker, new Random(1));
        var ground = new MeleeGround(d.World.Level, null);
        Shot(d, k, new Vector3(0, 12, 40));
        CombatIntent? intent = null;
        for (int t = 0; t < 30 && intent is null; t++)
        {
            intent = dodge.Think(d.World, ai, f => Hostile(ai, f), false, false, ground, d.World.Tick);
            d.Run(1);
        }
        Assert.NotNull(intent);
        Assert.True(intent!.Value.Move.Direction.X < -0.9f, $"move {intent.Value.Move.Direction}");   // away from the wall at +X
        Assert.False(intent.Value.Move.Crouch);                                                      // the synthetic set has no side roll: a sideways run

        var both = BoxCollisionWorld.Flat().Add(new Vector3(8, 0, 80), new Vector3(10, 60, 120)).Add(new Vector3(-10, 0, 80), new Vector3(-8, 60, 120));
        (d, k, ai) = Line(both);
        dodge = new FireDodge(Striker, new Random(1));
        ground = new MeleeGround(d.World.Level, null);
        Shot(d, k, new Vector3(0, 12, 40));
        for (int t = 0; t < 40; t++)
        {
            Assert.Null(dodge.Think(d.World, ai, f => Hostile(ai, f), false, false, ground, d.World.Tick));
            d.Run(1);
        }
    }

    [Fact]
    public void A_shoot_dodger_with_a_gun_turns_on_the_shooter_and_a_hand_to_hand_one_dodges_only_with_the_flag()
    {
        var (d, k, ai) = Line();
        var dodge = new FireDodge(Comguy, new Random(1));
        var ground = new MeleeGround(d.World.Level, null);
        Shot(d, k, new Vector3(0, 12, 40));
        for (int t = 0; t < 30; t++)
        {
            Assert.Null(dodge.Think(d.World, ai, f => Hostile(ai, f), false, usableGun: true, ground, d.World.Tick));
            d.Run(1);
        }
        Assert.Same(k, dodge.ShootBackAt(d.World.Tick));
        Assert.Null(dodge.ShootBackAt(d.World.Tick + FireDodge.ShootBackTicks));
        // Hand to hand: a class without EnableMeleeFireDodge does not dodge.
        (d, k, ai) = Line();
        var noMelee = new FireDodge(OnccAi.Default with { Flags = OnccAiFlags.RunAwayDodge }, new Random(1));
        Shot(d, k, new Vector3(0, 12, 40));
        for (int t = 0; t < 40; t++)
        {
            Assert.Null(noMelee.Think(d.World, ai, f => Hostile(ai, f), handToHand: true, false, new MeleeGround(d.World.Level, null), d.World.Tick));
            d.Run(1);
        }
    }

    [Fact]
    public void A_firing_spread_covers_who_stands_in_it()
    {
        // w1's spread: length 180, width 3, skew 0.105 (weapons.md §6.2); Konoko fires at the AI 100 units ahead.
        var (d, k, ai) = Line(particles: WeaponClasses.Library());
        k.Arm(new Weapon(WeaponClasses.Pistol(), 10, true));   // WeaponClasses.Mode's defaults are w1's spread
        d.Hold(k, new CombatIntent(MovementIntent.None, Fire: true, AimPoint: LineOfSight.Pelvis(ai)));
        d.RunUntil(() => k.Weapon!.Phase == WeaponPhase.Firing, 60);
        Assert.Equal(k, FireDodge.Threat(d.World, ai, f => Hostile(ai, f))!.Value.Shooter);
        ai.Controller.Teleport(new Vector3(40, 0, 100));   // 40 across at 100 along: outside 1.5 + 100 × 0.105 + 3
        d.Run(1);
        Assert.Null(FireDodge.Threat(d.World, ai, f => Hostile(ai, f)));
    }

    [Fact]
    public void A_projectile_passing_within_its_alert_radius_alerts_once()
    {
        var (d, k, ai) = Line();
        var dodge = new FireDodge(Striker, new Random(1));
        Shot(d, k, new Vector3(40, 12, 100), "alert");   // 40 across: within its alert radius 50
        Assert.Single(dodge.NewAlerts(d.World, ai, f => Hostile(ai, f)));
        d.Run(1);
        Assert.Empty(dodge.NewAlerts(d.World, ai, f => Hostile(ai, f)));
    }

    /// <summary>Konoko with a pistol pulling for one tick every <paramref name="every"/> ticks at the AI 100 units ahead; ticks until the AI dodges (−1: none in the limit).</summary>
    private static int UnderFire(int every, OnccAi ai, int limit = 200)
    {
        var (d, k, target) = Line(particles: WeaponClasses.Library());
        k.Arm(new Weapon(WeaponClasses.Pistol(), 10, true));
        var dodge = new FireDodge(ai, new Random(1));
        var ground = new MeleeGround(d.World.Level, null);
        for (int t = 0; t < limit; t++)
        {
            d.Hold(k, t % every == 0 ? new CombatIntent(MovementIntent.None, Fire: true, AimPoint: LineOfSight.Pelvis(target))
                : new CombatIntent(MovementIntent.None, AimPoint: LineOfSight.Pelvis(target)));
            d.Run(1);
            if (dodge.Think(d.World, target, f => Hostile(target, f), false, false, ground, d.World.Tick) is not null) return t;
        }
        return -1;
    }

    [Fact]
    public void Shots_a_moment_apart_are_one_threat_and_a_lone_shot_draws_no_dodge()
    {
        // Measured on real data (Task 9): w1 and w2 are in Firing for a tick per shot, and their shots have no dodge
        // radius, so a spread judged only in Firing never lasted the react frames: nobody dodged the usual guns.
        Assert.InRange(UnderFire(30, Striker), Striker.DodgeReactFrames, 40);       // the second shot, 30 ticks on
        Assert.Equal(-1, UnderFire(1000, Striker));                                  // one shot alone
        Assert.Equal(-1, UnderFire(FireDodge.SpreadMemoryTicks + 30, Striker));     // far apart: each is a threat alone
    }

    [Fact]
    public void A_second_burst_after_a_pause_draws_a_second_dodge_and_one_burst_one()
    {
        // Review I2: "once per threat", not once per shooter for life.
        var (d, k, target) = Line(particles: WeaponClasses.Library());
        k.Arm(new Weapon(WeaponClasses.Smg(), 30, true));
        var dodge = new FireDodge(Striker, new Random(1));
        var ground = new MeleeGround(d.World.Level, null);
        void Burst(int ticks, bool fire)
        {
            for (int t = 0; t < ticks; t++)
            {
                d.Hold(k, new CombatIntent(MovementIntent.None, Fire: fire, AimPoint: LineOfSight.Pelvis(target)));
                d.Run(1);
                target.Controller.Teleport(new Vector3(0, 0, 100));   // it stays in the line for the test
                dodge.Think(d.World, target, f => Hostile(target, f), false, false, ground, d.World.Tick);
            }
        }
        Burst(120, true);
        Assert.Equal(1, dodge.Dodges);
        Burst(FireDodge.SpreadMemoryTicks + 30, false);
        Assert.Equal(1, dodge.Dodges);
        Burst(120, true);
        Assert.Equal(2, dodge.Dodges);
    }

    [Fact]
    public void A_shot_without_a_damage_owner_is_still_a_threat_from_its_shooter()
    {
        // Review M3: w11's shots have no Owner but a Shooter.
        var (d, k, ai) = Line();
        var p = Shot(d, k, new Vector3(0, 12, 40));
        p.Owner = null;
        p.Shooter = k;
        Assert.Equal(k, FireDodge.Threat(d.World, ai, f => Hostile(ai, f))!.Value.Shooter);
    }

    [Fact]
    public void A_particle_at_rest_is_no_threat()
    {
        // Review M9: it has no line to step out of (a zero direction would be NaN).
        var (d, k, ai) = Line();
        d.World.Spawn("dodge", LineOfSight.Pelvis(ai), Vector3.Zero, owner: k);
        Assert.Null(FireDodge.Threat(d.World, ai, f => Hostile(ai, f)));
    }

    [Fact]
    public void A_running_ai_does_not_dodge_off_a_ledge_it_would_reach()
    {
        // Review M2: a narrow bridge along Z, 44 wide: a standing AI's 15 units stay on it; running it covers more.
        var bridge = new BoxCollisionWorld().Add(new Vector3(-22, -10, -1000), new Vector3(22, 0, 1000));
        var (d, k, ai) = Line(bridge);
        var ground = new MeleeGround(d.World.Level, null);
        var standing = new FireDodge(Striker, new Random(1));
        Shot(d, k, new Vector3(0, 12, 40));
        CombatIntent? intent = null;
        for (int t = 0; t < 40 && intent is null; t++)
        {
            intent = standing.Think(d.World, ai, f => Hostile(ai, f), false, false, ground, d.World.Tick);
            d.Run(1);
        }
        Assert.NotNull(intent);
        (d, k, ai) = Line(bridge);
        ground = new MeleeGround(d.World.Level, null);
        d.Hold(ai, new CombatIntent(new MovementIntent(new Vector2(0, 1))));
        d.Run(60);
        Assert.True(ai.Controller.Velocity.Length() > 0.8f, $"speed {ai.Controller.Velocity.Length()}");
        var running = new FireDodge(Striker, new Random(1));
        Shot(d, k, ai.Position + new Vector3(0, 12, -60));
        for (int t = 0; t < 40; t++)
        {
            Assert.Null(running.Think(d.World, ai, f => Hostile(ai, f), false, false, ground, d.World.Tick));
            d.Run(1);
        }
    }
}
