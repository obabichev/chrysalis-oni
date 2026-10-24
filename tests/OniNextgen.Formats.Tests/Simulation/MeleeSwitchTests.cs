using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>The CMBT melee switch (ai.md §4.1, ruling "Melee switch"): <see cref="MeleeSwitch"/> on Konoko's synthetic sets.</summary>
public class MeleeSwitchTests
{
    /// <summary>Hold and fire in every band, short 40, medium 120, the given switch and no-gun behaviour.</summary>
    private static CombatProfile Combat(MeleeOverride when = MeleeOverride.None, NoGunBehavior noGun = NoGunBehavior.Melee) =>
        CombatProfile.BuiltIn with { ShortRange = 40, MediumRange = 120, MeleeOverride = when, NoGun = noGun };

    /// <summary>Konoko at the origin and an AI <paramref name="distance"/> ahead of her, with a full pistol unless <paramref name="armed"/> is false.</summary>
    private static (Fighter Self, Fighter Target) Pair(float distance, bool armed = true, int magazine = -1, int spares = 0)
    {
        var d = new CombatDriver(null, null, WeaponClasses.Library());
        var target = d.Add(Vector3.Zero, 0, setup: CombatDriver.KonokoArmed);
        var self = d.Add(new Vector3(0, 0, distance), MathF.PI, team: Teams.Syndicate, setup: CombatDriver.KonokoArmed);
        if (armed)
        {
            var pistol = WeaponClasses.Pistol();
            self.Arm(new Weapon(pistol, magazine < 0 ? pistol.Data.MaxShots : magazine));
        }
        self.Inventory.Clips = spares;
        return (self, target);
    }

    private static bool Melee(CombatProfile combat, (Fighter Self, Fighter Target) pair, int sincePunched = int.MaxValue) =>
        MeleeSwitch.Melee(combat, pair.Self, pair.Target, sincePunched, out _);

    private static bool Melee(CombatProfile combat, (Fighter Self, Fighter Target) pair, out string? interim) =>
        MeleeSwitch.Melee(combat, pair.Self, pair.Target, int.MaxValue, out interim);

    [Fact]
    public void Unarmed_with_no_gun_melee_fights_hand_to_hand()
    {
        Assert.True(Melee(Combat(), Pair(500, armed: false), out var interim));
        Assert.Null(interim);
        Assert.False(Melee(Combat(), Pair(500)));                          // a loaded gun: it shoots
        Assert.True(Melee(Combat(), Pair(500, magazine: 0)));              // empty without a spare: no usable gun
        Assert.False(Melee(Combat(), Pair(500, magazine: 0, spares: 1)));  // it can reload
        Assert.False(MeleeSwitch.UsableGun(Pair(500, armed: false).Self));
        Assert.Equal(MeleeSwitch.PunchedTicks, 240);
        Assert.Equal(MeleeSwitch.RouteBeyond, 40f);
    }

    [Fact]
    public void If_punched_lasts_240_ticks_after_a_melee_hit_by_the_target()
    {
        var combat = Combat(MeleeOverride.IfPunched);
        var pair = Pair(100);
        Assert.False(Melee(combat, pair));
        Assert.True(Melee(combat, pair, 0));
        Assert.True(Melee(combat, pair, 239));
        Assert.False(Melee(combat, pair, 240));

        // The brain's clock of the last melee hit by its combat target: melee hits by it, not shots, not others.
        var (brain, _, konoko, d) = AiBrainTests.Setup();
        var other = d.Add(new Vector3(50, 0, 0), 0, team: Teams.Konoko);
        Assert.Equal(int.MaxValue, brain.SincePunched);
        brain.Force(konoko);
        brain.Tick();
        brain.Hurt(konoko, melee: false);
        brain.Hurt(other, melee: true);
        Assert.Equal(int.MinValue, brain.PunchedAt);
        brain.Hurt(konoko, melee: true);
        Assert.Equal(brain.Clock, brain.PunchedAt);
        for (int i = 0; i < 10; i++) brain.Tick();
        Assert.Equal(10, brain.SincePunched);
    }

    [Fact]
    public void Short_and_medium_range_switch_by_the_profile_s_ranges()
    {
        var shortRange = Combat(MeleeOverride.ShortRange);
        var mediumRange = Combat(MeleeOverride.MediumRange);
        Assert.True(Melee(shortRange, Pair(39)));
        Assert.False(Melee(shortRange, Pair(41)));
        Assert.True(Melee(mediumRange, Pair(41)));
        Assert.True(Melee(mediumRange, Pair(119)));
        Assert.False(Melee(mediumRange, Pair(121)));
        Assert.True(Melee(Combat(MeleeOverride.AlwaysMelee), Pair(1000)));
        Assert.False(Melee(Combat(MeleeOverride.IfAttackOpportunity), Pair(10)));   // unused by the data: never [L]
    }

    [Fact]
    public void The_melee_band_of_cmbt_14_switches_at_short_range()
    {
        // CMBT 14 Alarm Guard: firing charge, hold and fire, melee at short range (< 40), hold, charge; never switches.
        var alarmGuard = Combat() with
        {
            Behaviors = new[] { CombatBehavior.FiringCharge, CombatBehavior.HoldAndFire, CombatBehavior.Melee, CombatBehavior.HoldAndFire,
                CombatBehavior.FiringCharge },
        };
        Assert.True(Melee(alarmGuard, Pair(30)));
        Assert.False(Melee(alarmGuard, Pair(60)));
        Assert.False(Melee(alarmGuard, Pair(200)));
    }

    [Fact]
    public void Retreat_and_alarm_no_gun_behaviours_fight_hand_to_hand_until_5b4_and_say_so_once()
    {
        foreach (var behaviour in new[] { NoGunBehavior.Retreat, NoGunBehavior.RunForAlarm })
        {
            Assert.True(Melee(Combat(noGun: behaviour), Pair(100, armed: false), out var interim));
            Assert.Equal(behaviour.ToString(), interim);
            // A switch that already says melee is no interim; a loaded gun neither.
            Assert.True(Melee(Combat(MeleeOverride.AlwaysMelee, behaviour), Pair(100, armed: false), out interim));
            Assert.Null(interim);
            Assert.False(Melee(Combat(noGun: behaviour), Pair(100), out interim));
            Assert.Null(interim);
        }

        // In a level: an unarmed guard with CMBT 0 = no-gun Retreat fights hand to hand and logs it once.
        var guard = SpawnTests.Placement(2, "guard") with { Position = new Vector3(0, 0, 20), CombatId = 0, Scripts = CharacterScripts.None };
        var data = LevelWorlds.Data(new[] { "func void main(void)\n{\nai2_spawn guard\nchr_invincible 0 1\nai2_attack guard 0\n}" },
            placements: new[] { LevelWorlds.Player(), guard },
            combatProfiles: new Dictionary<int, CombatProfile> { [0] = Combat(noGun: NoGunBehavior.Retreat) });
        var world = LevelWorlds.World(data);
        var lines = new List<string>();
        world.Log.Output = lines.Add;
        world.Start();
        for (int i = 0; i < 100; i++) world.Step();
        var brain = (ScriptedBrain)world.Characters.Find(OniNextgen.Scripting.BslValue.Of("guard"))!.Brain;
        Assert.True(brain.HandToHand);
        Assert.Equal(new[] { "melee-interim guard Retreat" }, world.Brains.MeleeInterims);
        Assert.Equal(new[] { "melee-interim guard Retreat" }, lines.Where(l => l.StartsWith("melee-interim", StringComparison.Ordinal)));
    }
}
