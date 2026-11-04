using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using T = OniNextgen.Formats.Templates.AnimationType;
using W = OniNextgen.Formats.Templates.WeaponFlags;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>
/// The gun body (weapons.md §7 R-AIWeapon, moved from the sparring brain in 5b-4 Task 1; ai.md §4.1 gun handling):
/// on Konoko's synthetic armed set.
/// </summary>
public class GunAiTests
{
    /// <summary>striker_easy_1's w1 skill without recoil compensation: error 0.4, decay 0.4, ×3, 30–45 ticks.</summary>
    internal static readonly OnccWeaponSkill Striker = new(0, 0, 0.4f, 0.4f, 3, 30, 45);

    /// <summary>A brain that is nothing but a gun body: the next-to pickup, then <see cref="GunAi.Hold"/> against the nearest hostile.</summary>
    internal sealed class BareGun(GunAi gun) : IBrain
    {
        public GunAi Gun { get; } = gun;

        public CombatIntent Think(CombatWorld world, Fighter self)
        {
            if (Gun.PickUpInReach(world, self) is { } pickUp) return pickUp;
            var target = world.Fighters.Where(f => f != self && f.Alive && Teams.Hostile(self.Team, f.Team))
                .OrderBy(f => Vector2.Distance(self.Ground, f.Ground)).ThenBy(f => f.Id).FirstOrDefault();
            if (target is null) return CombatIntent.None;
            return Gun.Hold(self, target, world.Tick) ?? CombatIntent.None;
        }
    }

    /// <summary>
    /// Konoko (unarmed, standing) at the origin facing +Z and a Syndicate shooter <paramref name="distance"/> ahead facing
    /// her with <paramref name="weapon"/> (infinite ammo), the class skill <paramref name="skill"/> for its skill index,
    /// driven by <paramref name="brain"/>.
    /// </summary>
    internal static (CombatDriver D, Fighter K, Fighter P) Range(WeaponClass weapon, float distance, IBrain brain,
        OnccWeaponSkill? skill = null, bool infinite = true)
    {
        var d = new CombatDriver(null, null, WeaponClasses.Library());
        var k = d.Add(Vector3.Zero, 0, setup: CombatDriver.KonokoArmed);
        var skills = ShooterStats.Default.WeaponSkills.ToArray();
        if (skill is not null) skills[weapon.Data.FiringModes[0].SkillIndex] = skill;
        var setup = new FighterSetup
        {
            Name = "shooter", Moves = CombatAnimations.KonokoArmed(), Shape = StickHitShape.Instance,
            Shooter = ShooterStats.Default with { WeaponSkills = skills },
        };
        var p = d.Add(new Vector3(0, 0, distance), MathF.PI, team: Teams.Syndicate, setup: setup);
        p.Arm(new Weapon(weapon, weapon.Data.MaxShots, infinite));
        p.Brain = brain;
        return (d, k, p);
    }

    [Fact]
    public void The_gun_body_pulls_on_the_same_ticks_with_the_same_aim_points_as_the_sparring_brain()
    {
        // The move is unchanged (ruling "R-AIWeapon moved into GunAi unchanged"): a sparring partner (seed 3) and a bare
        // gun body on a generator seeded 3 do the same thing tick for tick, a w2-like SMG in bursts at 100 units.
        var (d1, _, p1) = Range(WeaponClasses.Smg(), 100, new SparringBrain(new SparringSettings { Aggression = 1, Seed = 3 }), Striker);
        var (d2, _, p2) = Range(WeaponClasses.Smg(), 100, new BareGun(new GunAi(GunSettings.Normal, new Random(3))), Striker);
        int pulls = 0;
        for (int i = 0; i < 900; i++)
        {
            d1.Run(1);
            d2.Run(1);
            Assert.Equal(p1.Intent.Fire, p2.Intent.Fire);
            Assert.Equal(p1.Intent.AimPoint, p2.Intent.AimPoint);
            Assert.Equal(p1.Intent.Move, p2.Intent.Move);
            if (p1.Intent.Fire) pulls++;
        }
        Assert.True(pulls > 20, $"{pulls} firing ticks");
        Assert.Equal(p1.Weapon!.ShotsFired, p2.Weapon!.ShotsFired);
    }

    [Fact]
    public void Hold_is_null_where_the_sparring_brain_fought_hand_to_hand()
    {
        // Inside the minimum distance (pistol: 6) within an attack's reach; empty without a spare; the switcher's timer.
        var gun = new GunAi(GunSettings.Normal, new Random(1));
        var (d, k, p) = Range(WeaponClasses.Pistol(), 5, IdleBrain.Instance);   // not run: the bodies would push apart
        Assert.True(GunAi.InAttackReach(p, 5));
        Assert.Null(gun.Hold(p, k, d.World.Tick));
        (d, k, p) = Range(WeaponClasses.Pistol(), 100, IdleBrain.Instance, infinite: false);
        p.Arm(new Weapon(WeaponClasses.Pistol(), 0));
        Assert.Null(gun.Hold(p, k, d.World.Tick));
        p.Inventory.Clips = 1;
        Assert.True(gun.Hold(p, k, d.World.Tick) is { Reload: true });
        Assert.Equal("reload", gun.Activity);
        Assert.False(GunAi.InAttackReach(p, 100));
    }

    [Fact]
    public void Aim_point_forwards_unchanged()
    {
        var (d, k, p) = Range(WeaponClasses.Pistol(), 100, IdleBrain.Instance);
        d.Run(5);
        var skill = new OnccWeaponSkill(0, 0.02f, 0.4f, 0.4f, 1, 10, 20);
        Assert.Equal(SparringBrain.AimPoint(p, k, p.Weapon!, skill, 0.05f, new Random(9)),
            GunAi.AimPoint(p, k, p.Weapon!, skill, 0.05f, new Random(9)));
        Assert.Equal(15, GunAi.BurstShotDelay);
        Assert.Equal(3, GunAi.MaxBurst);
    }

    [Fact]
    public void A_friend_in_the_line_holds_a_scripted_gun_and_it_fires_once_clear()
    {
        // A real class's skill and a friend exactly mid-line at 200 units: the miss disc at the friend is wider than its
        // 4 units, so a gate asked only about each tick's drawn point would pass within a few ticks (review I1).
        var gun = new GunAi(GunSettings.Normal, new Random(5)) { LineOfFire = GunSafety.ClearShot };
        var (d, k, p) = Range(WeaponClasses.Pistol(), 200, new BareGun(gun), Striker);
        gun.World = d.World;
        var friend = d.Add(new Vector3(0, 0, 100), 0, team: Teams.Syndicate, setup: CombatDriver.KonokoArmed);
        d.Run(300);
        Assert.Equal(0, p.Weapon!.ShotsFired);
        Assert.True(gun.Blocked > 200, $"blocked {gun.Blocked}");
        Assert.Equal("aim", gun.Activity);
        friend.Controller.Teleport(new Vector3(60, 0, 100));
        d.Run(120);
        Assert.True(p.Weapon.ShotsFired > 0);
    }

    [Fact]
    public void The_wild_first_shot_misses_by_the_startle_distance_and_only_once()
    {
        // StartleMissAngle 0.5 × distance, at most StartleMissDistance 25 (Konoko's targeting, ShooterStats.Default).
        var quiet = WeaponClasses.Make("pistol", 10, W.Automatic,
            new[] { WeaponClasses.Slot("pistol_e01", 3.37f, usedAmmo: 1, shotDelay: 12, triggeredBy: 0) },
            mode: WeaponClasses.Mode(spreadWidth: 0, maxInaccuracy: 0));
        var gun = new GunAi(GunSettings.Normal, new Random(5)) { WildShotDue = true };
        var (d, k, p) = Range(quiet, 30, new BareGun(gun), ShooterStats.NeutralSkill);
        var misses = new List<float>();
        bool held = false;
        d.Run(400, _ =>
        {
            if (p.Intent.Fire && !held) misses.Add(Vector3.Distance(p.Intent.AimPoint!.Value, GunAi.Predicted(p, k, p.Weapon!)));
            held = p.Intent.Fire;
        });
        Assert.True(misses.Count >= 3);
        Assert.InRange(misses[0], 0.5f * 30 - 1, 0.5f * 30 + 1);   // min(0.5 × 30, 25) = 15
        Assert.All(misses.Skip(1), m => Assert.True(m < 0.01f, $"miss {m}"));
        Assert.False(gun.WildShotDue);
        // Far away the miss is capped at 25; a NoWildShots mode never misses wide.
        var far = GunAi.WildPoint(p, Vector3.Zero + new Vector3(0, 0, -200), ShooterStats.Default.Targeting, new Random(1));
        Assert.InRange(Vector3.Distance(far, new Vector3(0, 0, -200)), 24.9f, 25.1f);
    }

    [Fact]
    public void The_difficulty_scales_the_miss_cone()
    {
        // Easy 1.2, Normal 1, Hard 0.6 (ONGS, ai.md §4.5): the same draws miss 1.2× / 0.6× as far, angle for angle.
        var (d, k, p) = Range(WeaponClasses.Pistol(), 200, IdleBrain.Instance);
        d.Run(1);
        var skill = new OnccWeaponSkill(0, 0.05f, 0, 0, 1, 10, 20);
        var quiet = WeaponClasses.Make("q", 10, W.Automatic,
            new[] { WeaponClasses.Slot("q_e01", 3.37f, usedAmmo: 1, shotDelay: 12, triggeredBy: 0) }, mode: WeaponClasses.Mode(spreadWidth: 0));
        p.Arm(new Weapon(quiet, 10));
        var centre = GunAi.Predicted(p, k, p.Weapon!);
        float Miss(float f) => Vector3.Distance(centre, GunAi.AimPoint(p, k, p.Weapon!, skill, 0, new Random(4), f));
        float normal = Miss(1);
        Assert.True(normal > 1);
        Assert.InRange(Miss(1.2f) / normal, 1.19f, 1.21f);
        Assert.InRange(Miss(0.6f) / normal, 0.59f, 0.61f);
        Assert.Equal(normal, Vector3.Distance(centre, SparringBrain.AimPoint(p, k, p.Weapon!, skill, 0, new Random(4))), 4);
    }

    [Fact]
    public void A_charge_stops_between_20_and_80_units_and_never_inside_the_weapon_minimum()
    {
        var (d, k, p) = Range(WeaponClasses.Pistol(), 200, IdleBrain.Instance);
        var gun = new GunAi(GunSettings.Normal, new Random(11));
        var stops = Enumerable.Range(0, 400).Select(_ => gun.BeginCharge(p)).ToList();
        Assert.All(stops, s => Assert.InRange(s, GunAi.ChargeMin, GunAi.ChargeMax));
        Assert.True(stops.Min() < 25 && stops.Max() > 75, $"{stops.Min()}–{stops.Max()}");
        Assert.Equal(stops[^1], gun.ChargeStop);
        // A weapon whose minimum (half its MinShootingDistance) is beyond the draw: the stop is the minimum.
        var w9 = WeaponClasses.Make("cannon", 6, W.TwoHanded | W.Automatic,
            new[] { WeaponClasses.Slot("cannon_e01", 3.37f, usedAmmo: 1, shotDelay: 60, triggeredBy: 0) },
            mode: WeaponClasses.Mode(minDistance: 180));
        p.Arm(new Weapon(w9, 6));
        Assert.All(Enumerable.Range(0, 50).Select(_ => gun.BeginCharge(p)), s => Assert.InRange(s, 90, 90));
    }

    [Fact]
    public void Stare_aims_and_never_pulls_and_fire_pulls_without_keeping_distance()
    {
        var gun = new GunAi(GunSettings.Normal, new Random(2));
        var (d, k, p) = Range(WeaponClasses.Pistol(), 1000, IdleBrain.Instance);   // beyond w1's 900: Hold closes in
        d.Run(1);
        var stare = gun.Stare(p, k);
        Assert.False(stare.Fire);
        Assert.NotNull(stare.AimPoint);
        Assert.Equal(Vector2.Zero, stare.Move.Direction);
        Assert.Equal("stare", gun.Activity);
        Assert.True(gun.Hold(p, k, d.World.Tick)!.Value.Move.Moving);   // R-AIWeapon: close in
        var fire = gun.Fire(p, k, d.World.Tick)!.Value;                   // Fire: no movement, a pull
        Assert.False(fire.Move.Moving);
        Assert.True(fire.Fire);
    }

    /// <summary>A gate the test opens and closes.</summary>
    private sealed class Gate
    {
        public bool Open = true;
        public bool Ask(CombatWorld world, Fighter self, Fighter target, Vector3 to) => Open;
    }

    [Fact]
    public void A_burst_released_by_the_line_of_fire_still_waits_the_class_delay()
    {
        // Review M3: a held shot blocked ends the pull as any burst's end does: the wait runs and the error shrinks.
        for (int seed = 1; seed <= 12; seed++)
        {
            var gate = new Gate();
            var gun = new GunAi(GunSettings.Normal, new Random(seed)) { LineOfFire = gate.Ask };
            var (d, _, p) = Range(WeaponClasses.Smg(), 100, new BareGun(gun), Striker);
            gun.World = d.World;
            d.RunUntil(() => p.Intent.Fire, 300);
            gate.Open = false;
            d.Run(1);
            gate.Open = true;
            int released = d.World.Tick;
            d.RunUntil(() => p.Intent.Fire, 300);
            Assert.True(d.World.Tick - released >= Striker.MinShotDelay, $"seed {seed}: next pull after {d.World.Tick - released} ticks");
        }
    }

    [Fact]
    public void A_no_wild_shots_mode_never_misses_wide()
    {
        // Review M6.
        var quiet = WeaponClasses.Make("pistol", 10, W.Automatic,
            new[] { WeaponClasses.Slot("pistol_e01", 3.37f, usedAmmo: 1, shotDelay: 12, triggeredBy: 0) },
            mode: WeaponClasses.Mode(spreadWidth: 0, maxInaccuracy: 0, flags: 1));
        var gun = new GunAi(GunSettings.Normal, new Random(5)) { WildShotDue = true };
        var (d, k, p) = Range(quiet, 30, new BareGun(gun), ShooterStats.NeutralSkill);
        d.RunUntil(() => p.Intent.Fire, 200);
        Assert.True(Vector3.Distance(p.Intent.AimPoint!.Value, GunAi.Predicted(p, k, p.Weapon!)) < 0.01f);
        Assert.False(gun.WildShotDue);
    }
}
