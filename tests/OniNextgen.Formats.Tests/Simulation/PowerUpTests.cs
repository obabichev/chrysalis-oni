using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using OniNextgen.Simulation.Presentation;
using static OniNextgen.Formats.Tests.Support.ParticleClasses;
using A = OniNextgen.Formats.Templates.ParticleActionType;
using E = OniNextgen.Formats.Templates.ParticleEvent;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>
/// The power states on the damage path: force shield (R-Shield), phase cloak (R-Cloak), hypo overdose and Daodan mode
/// (R-Hypo, R-Daodan, R-SuperParticle), boss shield (R-BossShield).
/// </summary>
public class PowerUpTests
{
    private static ShotDamage Shot(Fighter? owner, float damage) =>
        new(owner, "test", damage, 0, 0, ParticleDamageType.Normal, Vector3.UnitZ, FromWeapon: true);

    private static TramAttack Blow(int damage) => CombatAnimations.Part(0, 5, damage, T.HitHead);

    // --- Force shield ---

    [Fact]
    public void A_taken_shield_is_full_and_a_new_one_ends_the_one_before()
    {
        var inventory = new Inventory();
        Assert.True(inventory.CanCarry(PowerUpKind.Shield));
        Assert.True(inventory.TryAdd(PowerUpKind.Shield));
        Assert.Equal(100, inventory.Shields);
        inventory.Shields = 30;
        Assert.True(inventory.TryAdd(PowerUpKind.Shield));
        Assert.Equal(100, inventory.Shields);
    }

    [Fact]
    public void Give_counts_one_as_full_and_more_as_percent_or_ticks()
    {
        var inventory = new Inventory();
        inventory.Give(PowerUpKind.Shield, 1);
        inventory.Give(PowerUpKind.Invisibility, 1);
        Assert.Equal((100, 1800), (inventory.Shields, inventory.Cloaks));
        inventory.Give(PowerUpKind.Shield, 40);
        inventory.Give(PowerUpKind.Invisibility, 600);
        Assert.Equal((40, 600), (inventory.Shields, inventory.Cloaks));
        inventory.Give(PowerUpKind.Shield, 500);
        inventory.Give(PowerUpKind.Invisibility, 9000);
        Assert.Equal((100, 9000), (inventory.Shields, inventory.Cloaks));   // level 13's ghosts have 9999
    }

    [Fact]
    public void The_shield_absorbs_shots_point_for_point_and_what_passes_hurts()
    {
        var (_, attacker, victim) = CombatDriver.Duel(100);
        victim.Inventory.Shields = 30;
        int health = victim.Health;
        Assert.Equal(0, victim.TakeShot(Shot(attacker, 12))!.Damage);
        Assert.Equal((18, health), (victim.Inventory.Shields, victim.Health));
        Assert.Equal(0, victim.TakeShot(Shot(attacker, 10))!.Damage);
        Assert.Equal((8, health), (victim.Inventory.Shields, victim.Health));
        Assert.Equal(12, victim.TakeShot(Shot(attacker, 20))!.Damage);
        Assert.Equal((0, health - 12), (victim.Inventory.Shields, victim.Health));
    }

    /// <summary>The user's rule (R-Shield): the shield stops weapons only; blows go straight to health and leave it as it was.</summary>
    [Fact]
    public void A_blow_goes_straight_to_health_and_does_not_wear_the_shield()
    {
        var (d, attacker, victim) = CombatDriver.Duel(100);
        victim.Inventory.Shields = 100;
        int health = victim.Health, flash = victim.ShieldHitAt;
        var (damage, reaction) = victim.TakeHit(attacker, Blow(10));
        Assert.Equal(10, damage);
        Assert.NotNull(reaction);
        Assert.Equal((100, health - 10), (victim.Inventory.Shields, victim.Health));
        Assert.Equal(flash, victim.ShieldHitAt);   // no shield flash either
        d.Run(1);
        Assert.Contains(d.World.CharacterEvents, e => e.Kind == CharacterEventKind.Hurt);
    }

    [Fact]
    public void A_blocked_blows_half_damage_goes_straight_to_health_too()
    {
        var (_, attacker, victim) = CombatDriver.Duel(100);
        victim.Inventory.Shields = 100;
        int health = victim.Health;
        var (damage, _) = victim.BlockHit(attacker, Blow(10) with { Flags = AttackFlags.HalfDamage });
        Assert.Equal(5, damage);
        Assert.Equal((100, health - 5), (victim.Inventory.Shields, victim.Health));
    }

    [Fact]
    public void The_boss_shield_still_cuts_a_blow_and_a_force_shield_under_it_stays_whole()
    {
        var (_, attacker, victim) = CombatDriver.Duel(100);
        victim.Inventory.Shields = 100;
        victim.BossShield = true;
        int health = victim.Health;
        int cut = (int)MathF.Round(10 * (1 - victim.Setup.Shooter.BossShieldProtect));
        Assert.Equal(cut, victim.TakeHit(attacker, Blow(10)).Damage);
        Assert.Equal((100, health - cut), (victim.Inventory.Shields, victim.Health));
    }

    [Fact]
    public void Falls_and_scripted_damage_pass_the_shield_and_an_invincible_shield_does_not_wear_off()
    {
        var (_, attacker, victim) = CombatDriver.Duel(100);
        victim.Inventory.Shields = 50;
        int health = victim.Health;
        victim.TakeScriptDamage(5);
        Assert.Equal((50, health - 5), (victim.Inventory.Shields, victim.Health));
        victim.Invincible = true;
        victim.TakeShot(Shot(attacker, 10));
        Assert.Equal(50, victim.Inventory.Shields);
    }

    [Fact]
    public void Shots_on_a_shield_meet_the_shield_material_also_on_the_shot_that_ends_it_and_blows_never_do()
    {
        var (_, attacker, victim) = CombatDriver.Duel(100);
        Assert.Equal("Flesh", victim.ImpactMaterial("Flesh"));
        victim.Inventory.Shields = 5;
        Assert.Equal(ImpactData.ShieldMaterial, victim.ImpactMaterial("Flesh"));
        Assert.Equal("Flesh", victim.ImpactMaterial("Flesh", weapon: false));
        victim.TakeShot(Shot(attacker, 10));
        Assert.Equal(0, victim.Inventory.Shields);
        Assert.Equal(ImpactData.ShieldMaterial, victim.ImpactMaterial("Flesh"));
        Assert.Equal("Flesh", victim.ImpactMaterial("Flesh", weapon: false));   // a blow in the very tick a shot ended the shield
    }

    [Fact]
    public void The_hud_arcs_follow_the_amounts()
    {
        Assert.Equal(new ArcSpan(2, 89), HudDial.ShieldArc(1));
        Assert.Equal(new ArcSpan(2, 45.5f), HudDial.ShieldArc(0.5f));
        Assert.True(HudDial.ShieldArc(0).Empty);
        Assert.Equal(new ArcSpan(-2, -89), HudDial.InvisibilityArc(1));
        Assert.Equal(new ArcSpan(-2, -45.5f), HudDial.InvisibilityArc(0.5f));
    }

    // --- Phase cloak ---

    [Fact]
    public void The_cloak_runs_30_seconds_from_the_moment_it_is_taken_and_hides_her_after_90_ticks()
    {
        var (d, _, victim) = CombatDriver.Duel(100);
        Assert.True(victim.Inventory.TryAdd(PowerUpKind.Invisibility));
        Assert.Equal(1800, victim.Inventory.Cloaks);
        d.Run(Fighter.CloakHideTicks - 1);
        Assert.False(victim.Unseen);
        d.Run(1);
        Assert.True(victim.Unseen);
        Assert.Equal(1800 - Fighter.CloakHideTicks, victim.Inventory.Cloaks);
        d.Run(1800 - Fighter.CloakHideTicks - 1);
        Assert.True(victim.Unseen);
        d.Run(1);
        Assert.Equal(0, victim.Inventory.Cloaks);
        Assert.False(victim.Unseen);
    }

    [Fact]
    public void Touching_anyone_shows_her_for_a_moment()
    {
        var (d, attacker, victim) = CombatDriver.Duel(100);
        attacker.Inventory.Cloaks = victim.Inventory.Cloaks = 1800;
        d.Run(Fighter.CloakHideTicks);
        Assert.True(attacker.Unseen && victim.Unseen);
        victim.TakeHit(attacker, Blow(1));   // both touched
        Assert.False(attacker.Unseen || victim.Unseen);
        d.Run(Fighter.CloakHideTicks);
        Assert.True(attacker.Unseen && victim.Unseen);
        victim.TakeShot(Shot(attacker, 1));   // a shot touches only her
        Assert.False(victim.Unseen);
        Assert.True(attacker.Unseen);
    }

    [Fact]
    public void A_bump_shows_her_too()
    {
        var (d, first, _) = CombatDriver.Duel(0.5f);
        first.Inventory.Cloaks = 1800;
        d.Run(1);
        Assert.Equal(0, first.CloakedFor);
        var (far, alone, _) = CombatDriver.Duel(100);
        alone.Inventory.Cloaks = 1800;
        far.Run(1);
        Assert.Equal(1, alone.CloakedFor);
    }

    [Fact]
    public void A_look_does_not_find_her_and_a_target_in_combat_is_lost_at_once()
    {
        var (brain, guard, konoko, d) = AiBrainTests.Setup();
        brain.See(konoko, Sighting.Sight, true);
        Assert.Equal(ContactStrength.Definite, brain.Knowledge.Find(konoko)!.Strength);
        konoko.Inventory.Cloaks = 1800;
        d.Run(Fighter.CloakHideTicks);
        Assert.True(konoko.Unseen);
        brain.Tick();
        Assert.Equal(ContactStrength.Strong, brain.Knowledge.Find(konoko)!.Strength);
        // It hears a fight, or she touches it: the contact stands again.
        brain.Hurt(konoko, melee: true);
        Assert.Equal(ContactStrength.Definite, brain.Knowledge.Find(konoko)!.Strength);
        _ = guard;
    }

    /// <summary>A started level with Konoko at the origin and a Syndicate guard 50 units ahead.</summary>
    private static (LevelWorld World, ScriptedBrain Guard) GuardLevel()
    {
        var guard = SpawnTests.Placement(2, "guard") with { Scripts = CharacterScripts.None };
        var world = LevelWorlds.World(LevelWorlds.Data(new[] { "func void main(void)\n{\nai2_spawn guard\n}" },
            placements: new[] { LevelWorlds.Player(), guard }));
        world.Start();
        world.Scripts.Execute("chr_invincible 0 1");
        return (world, (ScriptedBrain)world.Characters.Find(BslValue.Of("guard"))!.Brain);
    }

    [Fact]
    public void A_guard_facing_her_sees_her_only_while_the_cloak_has_not_hidden_her()
    {
        // Facing her from the start: seen.
        var (seen, seenGuard) = GuardLevel();
        var seenBody = seen.Characters.Find(BslValue.Of("guard"))!.Fighter;
        seenBody.Controller.SetFacing(MathF.PI);
        for (int i = 0; i < 90; i++) seen.Step();
        Assert.NotNull(seenGuard.Ai.Knowledge.Find(seen.Player!));
        // Cloaked 90 ticks before it turns: nothing, for all the cloak's length.
        var (hidden, guard) = GuardLevel();
        var body = hidden.Characters.Find(BslValue.Of("guard"))!.Fighter;
        body.Controller.SetFacing(0);   // away from her
        hidden.Player!.Inventory.Cloaks = 1800;
        for (int i = 0; i < Fighter.CloakHideTicks; i++) hidden.Step();
        Assert.True(hidden.Player.Unseen);
        body.Controller.SetFacing(MathF.PI);
        for (int i = 0; i < 300; i++) hidden.Step();
        Assert.Null(guard.Ai.Knowledge.Find(hidden.Player));
    }

    [Fact]
    public void A_cutscene_ends_the_cloak_unless_it_says_invis()
    {
        var world = LevelWorlds.World(LevelWorlds.Data(new[] { "func void main(void)\n{\n}" }, placements: new[] { LevelWorlds.Player() }));
        world.Start();
        var her = world.Player!;
        her.Inventory.Cloaks = 500;
        world.Scripts.Execute("begin_cutscene invis");
        world.Scripts.Execute("end_cutscene");
        Assert.Equal(500, her.Inventory.Cloaks);
        world.Scripts.Execute("begin_cutscene");
        Assert.Equal(0, her.Inventory.Cloaks);
    }

    [Fact]
    public void The_scripts_turn_the_boss_shield_and_daodan_mode_on_and_off()
    {
        var world = LevelWorlds.World(LevelWorlds.Data(new[] { "func void main(void)\n{\n}" }, placements: new[] { LevelWorlds.Player() }));
        world.Start();
        var her = world.Player!;
        world.Scripts.Execute("chr_boss_shield 0");
        Assert.True(her.BossShield);
        world.Scripts.Execute("chr_boss_shield 0 0");
        Assert.False(her.BossShield);
        world.Scripts.Execute("chr_super 0 1");
        Assert.Equal(1, her.SuperAmount);
        world.Scripts.Execute("chr_super 0 0");
        Assert.Equal(0, her.SuperAmount);
        Assert.Equal(0, world.Log.Errors);
    }

    // --- Hypo overdose and Daodan mode ---

    [Fact]
    public void A_hypo_at_full_health_doubles_it_and_no_hypo_goes_in_above_the_maximum()
    {
        var (d, _, f) = CombatDriver.Duel(100);
        f.Inventory.Hypos = 2;
        Assert.True(f.UseHypo());
        Assert.Equal(1, f.Inventory.Hypos);
        Assert.False(f.UseHypo());   // the limit: refused, nothing lost, nothing else happens
        Assert.Equal(1, f.Inventory.Hypos);
        d.RunUntil(() => f.PendingHypo == 0);
        Assert.Equal(f.MaxHealth * 2, f.Health);
        Assert.False(f.UseHypo());
        d.Run(Fighter.OverhealthDecayTicks + 1);
        Assert.Equal(f.MaxHealth * 2 - 1, f.Health);
        Assert.True(f.Alive);
    }

    private static FighterSetup Daodan => CombatDriver.Konoko with { Stats = CombatStats.Konoko with { Daodan = true } };

    [Fact]
    public void Over_health_is_daodan_mode_for_a_class_with_the_powers_only()
    {
        var d = new CombatDriver();
        var konoko = d.Add(Vector3.Zero, 0, setup: Daodan);
        var thug = d.Add(new Vector3(0, 0, 100), 0);
        Assert.Equal(0, konoko.SuperAmount);
        Assert.Equal(1, konoko.MeleeDamageScale);
        konoko.SetHealth(konoko.MaxHealth + konoko.MaxHealth / 2);
        Assert.Equal(0.5f, konoko.SuperAmount);
        Assert.Equal(1.9f, konoko.MeleeDamageScale, 3);
        konoko.SetHealth(konoko.MaxHealth * 2);
        Assert.Equal(1, konoko.SuperAmount);
        Assert.Equal(Fighter.OverhealthMaxDamage, konoko.MeleeDamageScale, 3);
        thug.SetHealth(thug.MaxHealth * 2);
        Assert.Equal(0, thug.SuperAmount);
    }

    [Fact]
    public void Daodan_strength_multiplies_blows_not_shots()
    {
        var (_, attacker, victim) = CombatDriver.Duel(100, b: Daodan);
        attacker.ScriptedSuper = 1;
        int health = victim.Health;
        Assert.Equal(23, victim.TakeHit(attacker, Blow(10)).Damage);
        Assert.Equal(10, victim.TakeShot(Shot(attacker, 10))!.Damage);
        Assert.Equal(health - 33, victim.Health);
        attacker.ScriptedSuper = 0;
        Assert.Equal(0, attacker.SuperAmount);
    }

    [Fact]
    public void Super_particle_variables_follow_the_amount_of_the_character_they_come_from()
    {
        var glow = New("glow").Life(30).Flags(ParticleFlags1.HasDamageOwner).Var("v", F(-1))
            .On(E.Update, A.SuperParticle, new[] { "v" }, F(0.25f), F(0.5f), F(0), F(0.5f)).Build();
        var d = new CombatDriver(null, null, Library(glow));
        var konoko = d.Add(Vector3.Zero, 0);
        var p = d.World.Particles.Create(d.World.Particles.Library.Find("glow")!, Vector3.Zero, Quaternion.Identity, Vector3.Zero, konoko)!;
        d.Run(1);
        Assert.Equal(0.25f, p.Floats[0]);
        konoko.ScriptedSuper = 0.2f;
        d.Run(1);
        Assert.Equal(0.35f, p.Floats[0], 3);
        konoko.ScriptedSuper = 1;
        d.Run(1);
        Assert.Equal(0.5f, p.Floats[0], 3);   // clamped to the maximum
    }

    [Fact]
    public void Daodan_mode_attaches_the_body_particles_while_it_lasts()
    {
        var glow = New("glow_cls").Life(0).Flags(ParticleFlags1.HasDamageOwner).Build();
        var setup = CombatDriver.Konoko with
        {
            Effects = new CharacterEffects(BodyImpacts.None, new Dictionary<string, NamedImpact>(),
                new Dictionary<string, CharacterParticle>
                {
                    ["super_glow"] = new("super_glow", "glow_cls", 0),
                    ["snap"] = new("snap", "glow_cls", Oncp.KillImpact),
                    ["dust"] = new("dust", "glow_cls", -1),
                }),
        };
        var d = new CombatDriver(null, null, Library(glow));
        var f = d.Add(Vector3.Zero, 0, setup: setup);
        d.Run(2);
        Assert.Equal(0, d.World.DaodanParticles.Attached);
        f.ScriptedSuper = 1;
        d.Run(2);
        Assert.Equal(1, d.World.DaodanParticles.Attached);
        f.ScriptedSuper = 0;
        d.Run(2);
        Assert.Equal(0, d.World.DaodanParticles.Attached);
    }

    // --- Boss shield ---

    private static FighterSetup Boss(float protect, bool superShield = false) => CombatDriver.Konoko with
    {
        Shooter = ShooterStats.Default with { BossShieldProtect = protect },
        Stats = CombatStats.Konoko with { SuperShield = superShield },
    };

    [Fact]
    public void The_boss_shield_takes_the_class_share_of_blows_and_shots_and_leaves_at_least_one()
    {
        var (_, attacker, boss) = CombatDriver.Duel(100, b: Boss(0.85f));
        int health = boss.Health;
        Assert.Equal(20, boss.TakeShot(Shot(attacker, 20))!.Damage);   // off: all of it
        boss.BossShield = true;
        Assert.True(boss.BossShieldUp);
        Assert.Equal(3, boss.TakeShot(Shot(attacker, 20))!.Damage);
        Assert.Equal(3, boss.TakeHit(attacker, Blow(20)).Damage);
        Assert.Equal(1, boss.TakeShot(Shot(attacker, 1))!.Damage);
        Assert.Equal(health - 27, boss.Health);
        Assert.Equal(0, boss.TakeShot(Shot(attacker, 0))!.Damage);
    }

    [Fact]
    public void A_super_shield_class_glows_while_its_boss_shield_is_on()
    {
        var glow = New("glow_cls").Life(0).Flags(ParticleFlags1.HasDamageOwner).Build();
        var setup = Boss(0.85f, superShield: true) with
        {
            Effects = new CharacterEffects(BodyImpacts.None, new Dictionary<string, NamedImpact>(),
                new Dictionary<string, CharacterParticle> { ["super_glow"] = new("super_glow", "glow_cls", 0) }),
        };
        var d = new CombatDriver(null, null, Library(glow));
        var f = d.Add(Vector3.Zero, 0, setup: setup);
        d.Run(2);
        Assert.Equal(0, d.World.DaodanParticles.Attached);
        f.BossShield = true;
        d.Run(2);
        Assert.Equal(1, d.World.DaodanParticles.Attached);
    }

    [Fact]
    public void Hits_on_a_boss_shield_meet_the_shield_or_the_super_shield_material()
    {
        var (_, _, boss) = CombatDriver.Duel(100, b: Boss(0.5f));
        var (_, _, mutant) = CombatDriver.Duel(100, b: Boss(0.85f, superShield: true));
        boss.BossShield = mutant.BossShield = true;
        Assert.Equal("Shield", boss.ImpactMaterial("Flesh"));
        Assert.Equal("Super_Shield", mutant.ImpactMaterial("Flesh"));
    }

    [Fact]
    public void An_animation_flagged_DisableShield_takes_the_boss_shield_down()
    {
        var heavy = MoveAnimations.Move("heavy", T.Punch, AnimationState.Standing, AnimationState.Standing, 30, flags: AnimationFlags.DisableShield);
        var (_, attacker, boss) = CombatDriver.Duel(100, b: Boss(0.85f));
        boss.BossShield = true;
        boss.Controller.Play(heavy, 0);
        Assert.False(boss.BossShieldUp);
        Assert.Equal(20, boss.TakeShot(Shot(attacker, 20))!.Damage);
    }

    [Fact]
    public void A_boss_with_a_shield_dies_of_enough_shots_and_raises_its_die_event()
    {
        var (d, attacker, boss) = CombatDriver.Duel(100, b: Boss(0.85f));
        boss.BossShield = true;
        int shots = 0;
        while (boss.Alive && shots < 1000)
        {
            boss.TakeShot(Shot(attacker, boss.Health + 1));
            shots++;
        }
        Assert.False(boss.Alive);
        Assert.True(shots > 10);
        d.Run(1);
        Assert.Contains(d.World.CharacterEvents, e => e.Kind == CharacterEventKind.Died && e.Fighter == boss);
    }
}
