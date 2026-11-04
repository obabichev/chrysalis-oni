using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using S = OniNextgen.Formats.Templates.AnimationState;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>R-Hurt, R-Death (scripted-characters.md §7.2, §10): hurt and defeated once, invincible, unkillable, death lock, revive, the corpse ring.</summary>
public class CharacterLifecycleTests
{
    private static readonly IBrain Idle = new DelegateBrain((_, _) => CombatIntent.None);

    /// <summary>Runs an action once in the next tick's Scripts phase (where a script command would run it).</summary>
    private sealed class ScriptPhase : ILevelSystem
    {
        public Action? Next { get; set; }
        public void Register(CommandRegistry commands) { }

        public void Step(LevelPhase phase)
        {
            if (phase != LevelPhase.Scripts || Next is not { } action) return;
            Next = null;
            action();
        }

        public void Hash(StateHasher hasher) { }
    }

    private static int Count(CombatDriver d, CharacterEventKind kind, int ticks)
    {
        int n = 0;
        d.Run(ticks, w => n += w.CharacterEvents.Count(e => e.Kind == kind));
        return n;
    }

    /// <summary>
    /// Konoko jabs the dummy (put back 12 units in front of her, its back to her so it cannot block) and the fight runs
    /// 40 ticks; returns the events of that kind.
    /// </summary>
    private static int Jab(CombatDriver d, Fighter konoko, Fighter dummy, CharacterEventKind kind)
    {
        dummy.Controller.Push(new Vector2(0, 12 - dummy.Position.Z), d.World.Level);
        dummy.Controller.SetFacing(0);
        d.Press(konoko, punch: true);
        return Count(d, kind, 40);
    }

    private static LevelCharacterData Corpses(int slots, int placed) => new()
    {
        PathsByName = new Dictionary<string, PatrolPath>(), PathsById = new Dictionary<int, PatrolPath>(),
        Neutrals = new Dictionary<int, NeutralBehavior>(), LegacySetups = new Dictionary<int, LegacySetup>(),
        Corpses = new CorpseArray(slots, Enumerable.Range(0, placed).Select(i => new CorpseSlot("dead", $"c{i}", Vector3.Zero, null)).ToList()),
        Issues = Array.Empty<LoadIssue>(),
    };

    [Fact]
    public void Hurt_is_raised_once_for_two_hits()
    {
        var (d, konoko, dummy) = CombatDriver.Duel(12);
        int hurts = Jab(d, konoko, dummy, CharacterEventKind.Hurt) + Jab(d, konoko, dummy, CharacterEventKind.Hurt);
        Assert.Equal((1, true, 192), (hurts, dummy.HurtFired, dummy.Health));
    }

    [Fact]
    public void An_invincible_character_takes_the_knockback_and_the_reaction_but_no_damage_and_no_hurt()
    {
        var (d, konoko, dummy) = CombatDriver.Duel(12);
        dummy.Invincible = true;
        float z = dummy.Position.Z;
        d.Press(konoko, punch: true);
        Assert.Equal(0, Count(d, CharacterEventKind.Hurt, 12));
        var hit = dummy.LastHit!;
        Assert.Equal((HitOutcome.Hit, 0, 200, false), (hit.Outcome, hit.Damage, dummy.Health, dummy.HurtFired));
        Assert.NotNull(hit.Reaction);
        Assert.True(dummy.Position.Z > z + 0.5f);   // pushed back
    }

    [Fact]
    public void An_unkillable_character_stops_at_1_health_and_is_defeated_once()
    {
        var (d, konoko, dummy) = CombatDriver.Duel(12);
        dummy.Unkillable = true;
        dummy.SetHealth(6);
        int defeated = Enumerable.Range(0, 3).Sum(_ => Jab(d, konoko, dummy, CharacterEventKind.Defeated));
        Assert.Equal((1, true, 1, true), (defeated, dummy.DefeatedFired, dummy.Health, dummy.Alive));
    }

    [Fact]
    public void A_death_locked_character_dies_drops_its_weapon_and_its_body_stays()
    {
        var world = LevelWorlds.World(LevelWorlds.Data(new[] { "func void died(string who) { dprint(who); }" },
            characters: Corpses(2, 1)));
        var hook = new ScriptPhase();
        world.Add(hook);
        world.Start();
        var dummy = world.Combat.Spawn(CombatDriver.KonokoArmed, new Vector3(50, 0, 0), 0, Idle, Teams.Syndicate);
        dummy.Arm(new Weapon(WeaponClasses.Pistol(), 7));
        dummy.DeathLocked = true;
        world.Register(dummy, "dum_hit_flash", CharacterScripts.None with { Die = "died" });

        hook.Next = () => dummy.SetHealth(0);
        world.Step();
        Assert.Equal(("dum_hit_flash", false, (Weapon?)null), (world.DebugLine, dummy.Alive, dummy.Weapon));
        Assert.Single(world.Combat.Items);
        Assert.True(Reactions.IsKnockdown(dummy.Controller.Animation.Type));
        Assert.Equal(1, world.Lifecycle.Ring.Slots);

        // Two more deaths fill and overflow the one dynamic slot; the locked body is never in the ring.
        for (int i = 0; i < 2; i++)
        {
            var other = world.Combat.Spawn(CombatDriver.Konoko, new Vector3(-50 - 20 * i, 0, 0), 0, Idle, Teams.Syndicate);
            hook.Next = () => other.SetHealth(0);
            world.Step();
        }
        Assert.Contains(dummy, world.Combat.Fighters);
        Assert.DoesNotContain(dummy, world.Lifecycle.Ring.Bodies);
        Assert.Equal(3, world.Combat.Fighters.Count);   // the player, the locked dummy and the newest body

        hook.Next = () => dummy.SetHealth(0);   // already dead: nothing
        world.Step();
        Assert.Equal(3, world.Combat.Fighters.Count);
    }

    [Fact]
    public void The_players_body_never_enters_the_corpse_ring_so_it_is_never_recycled()
    {
        var world = LevelWorlds.World(LevelWorlds.Data(new[] { "func void main(void) { }" }, characters: Corpses(2, 1)));
        var hook = new ScriptPhase();
        world.Add(hook);
        world.Start();
        var player = world.Player!;
        hook.Next = () => player.SetHealth(0);
        world.Step();
        Assert.False(player.Alive);
        Assert.DoesNotContain(player, world.Lifecycle.Ring.Bodies);

        // Two more deaths overflow the one dynamic slot: her body stays in the world.
        for (int i = 0; i < 2; i++)
        {
            var other = world.Combat.Spawn(CombatDriver.Konoko, new Vector3(-50 - 20 * i, 0, 0), 0, Idle, Teams.Syndicate);
            hook.Next = () => other.SetHealth(0);
            world.Step();
        }
        Assert.Contains(player, world.Combat.Fighters);
        Assert.DoesNotContain(player, world.Lifecycle.Ring.Bodies);
    }

    [Fact]
    public void A_revived_character_gets_up_with_its_new_health_and_collides_again()
    {
        var (d, konoko, dummy) = CombatDriver.Duel(12);
        dummy.SetHealth(0);
        d.Run(120);
        Assert.Equal((false, false, S.FallenBack), (dummy.Alive, dummy.Collides, dummy.Controller.State));

        dummy.Revive(50);
        Assert.Equal((true, 50, true), (dummy.Alive, dummy.Health, dummy.Collides));
        Assert.Equal((T.Run, S.FallenBack), (dummy.Controller.Animation.Type, dummy.Controller.Animation.FromState));   // R-Getup's first way
        d.Run(60);
        Assert.Equal(S.Standing, dummy.Controller.State);

        // It can be hit and die again; chr_set_health on the dead revives too.
        Jab(d, konoko, dummy, CharacterEventKind.Hurt);
        Assert.Equal(46, dummy.Health);
        dummy.SetHealth(0);
        Assert.False(dummy.Alive);
        dummy.SetHealth(30);
        Assert.Equal((true, 30), (dummy.Alive, dummy.Health));
        dummy.Revive(10);   // alive: nothing
        Assert.Equal(30, dummy.Health);
    }

    [Fact]
    public void A_scripted_kill_runs_the_die_script_once_and_a_revived_character_dies_again()
    {
        var world = LevelWorlds.World(LevelWorlds.Data(new[] { "func void died(string who) { dprint(who); }" }));
        var hook = new ScriptPhase();
        world.Add(hook);
        var deaths = new List<string>();
        world.DebugPrinted += deaths.Add;
        world.Start();
        var dummy = world.Combat.Spawn(CombatDriver.Konoko, new Vector3(50, 0, 0), 0, Idle, Teams.Syndicate);
        world.Register(dummy, "dummy", CharacterScripts.None with { Die = "died" });
        hook.Next = () => dummy.SetHealth(0);
        world.Step();
        world.Step();
        hook.Next = () => dummy.SetHealth(50);
        world.Step();
        hook.Next = () => dummy.SetHealth(-5);
        world.Step();
        Assert.Equal(new[] { "dummy", "dummy" }, deaths);
    }

    [Fact]
    public void The_ring_keeps_19_bodies_and_recycles_the_oldest_on_the_20th_death()
    {
        var d = new CombatDriver();
        var ring = new CorpseRing(19);
        var dead = Enumerable.Range(0, 20).Select(i => d.Add(new Vector3(20 * i, 0, 0), 0, health: 0)).ToList();
        for (int i = 0; i < 19; i++)
        {
            ring.Died(dead[i]);
            Assert.Null(ring.LastRecycled);
        }
        ring.Died(dead[19]);
        Assert.Same(dead[0], ring.LastRecycled);
        Assert.Equal(dead.Skip(1), ring.Bodies);

        // Level 1's ring: 20 slots, 1 pre-placed corpse → 19; the 20th death takes the oldest body out of the world.
        var world = LevelWorlds.World(LevelWorlds.Data(characters: Corpses(20, 1)));
        var hook = new ScriptPhase();
        world.Add(hook);
        world.Start();
        var bodies = Enumerable.Range(0, 20)
            .Select(i => world.Combat.Spawn(CombatDriver.Konoko, new Vector3(20 * i + 40, 0, 0), 0, Idle, Teams.Syndicate)).ToList();
        foreach (var body in bodies)
        {
            hook.Next = () => body.SetHealth(0);
            world.Step();
        }
        Assert.DoesNotContain(bodies[0], world.Combat.Fighters);
        Assert.Equal(19, world.Lifecycle.Ring.Bodies.Count);
        Assert.Equal(21 - 1, world.Combat.Fighters.Count);   // the player and 19 bodies
    }

    [Fact]
    public void A_level_without_a_corpse_array_keeps_every_body()
    {
        var world = LevelWorlds.World(LevelWorlds.Data());
        var hook = new ScriptPhase();
        world.Add(hook);
        world.Start();
        for (int i = 0; i < 25; i++)
        {
            var body = world.Combat.Spawn(CombatDriver.Konoko, new Vector3(20 * i + 40, 0, 0), 0, Idle, Teams.Syndicate);
            hook.Next = () => body.SetHealth(0);
            world.Step();
        }
        Assert.Equal(26, world.Combat.Fighters.Count);
    }

    [Fact]
    public void Damage_eats_two_and_a_half_times_itself_of_a_pending_hypo_and_death_clears_it()
    {
        var (d, konoko, dummy) = CombatDriver.Duel(12);
        dummy.SetHealth(20);
        dummy.Inventory.Hypos = 1;
        Assert.True(dummy.UseHypo());
        Assert.Equal(50, dummy.PendingHypo);
        dummy.Controller.Push(new Vector2(0, 12 - dummy.Position.Z), d.World.Level);
        dummy.Controller.SetFacing(0);
        d.Press(konoko, punch: true);
        int before = dummy.Health + dummy.PendingHypo;
        for (int i = 0; i < 40 && dummy.LastHit is null; i++)
        {
            before = dummy.Health + dummy.PendingHypo;   // healing only moves points from pending to health
            d.Run(1);
        }
        int damage = dummy.LastHit!.Damage;
        Assert.InRange(damage, 1, 20);
        Assert.Equal(before - damage - (int)MathF.Round(Fighter.HurtHypoScale * damage), dummy.Health + dummy.PendingHypo);

        dummy.SetHealth(1);
        dummy.Inventory.Hypos = 1;
        Assert.True(dummy.UseHypo());
        dummy.SetHealth(0);
        Assert.Equal(0, dummy.PendingHypo);
    }

    [Fact]
    public void A_dying_character_drops_its_death_candy_and_what_it_carries_but_the_player_drops_nothing()
    {
        var thug = SpawnTests.Placement(2, "thug") with { Drops = new CharacterDrops(2, 0, 1, 1, 0) };
        var keeper = SpawnTests.Placement(3, "keeper", CharacterFlags.NotInitiallyPresent | CharacterFlags.NoAutoDrop, x: 40) with { Drops = new CharacterDrops(0, 1, 0, 0, 0) };
        var world = LevelWorlds.World(LevelWorlds.Data(new[]
        {
            "func void main(void)\n{\nai2_spawn thug\nai2_spawn keeper\nsleep 2\nchr_set_health thug 0\nchr_set_health keeper 0\nchr_set_health konoko 0\n}",
        }, placements: new[] { LevelWorlds.Player(), thug, keeper }));
        world.Start();
        var t = world.Characters.Find(BslValue.Of("thug"))!.Fighter;
        var k = world.Characters.Find(BslValue.Of("keeper"))!.Fighter;
        (t.Inventory.Lsi, t.Inventory.Cloaks) = (true, Inventory.FullCloak);
        k.Inventory.Lsi = true;
        world.Player!.Inventory.Hypos = 3;
        for (int i = 0; i < 3; i++) world.Step();
        Assert.False(t.Alive);
        var items = world.Combat.Items;
        List<PowerUpKind?> Near(Fighter f) => items.Where(i => Vector2.Distance(new(i.Position.X, i.Position.Z), new(f.Position.X, f.Position.Z)) < 1.01f)
            .Select(i => i.PowerUp).Order().ToList();
        Assert.Equal(new PowerUpKind?[] { PowerUpKind.Ammo, PowerUpKind.Ammo, PowerUpKind.Hypo, PowerUpKind.Shield, PowerUpKind.Invisibility, PowerUpKind.Lsi }
            .Order(), Near(t));
        Assert.Equal(new PowerUpKind?[] { PowerUpKind.EnergyCell }, Near(k));   // NoAutoDrop: it keeps its LSI
        Assert.True(k.Inventory.Lsi);
        Assert.False(t.Inventory.Lsi);
        Assert.Equal(7, items.Count);   // the player drops nothing
        Assert.All(items, i => Assert.True(i.Position.Y > 1, "they appear at the pelvis"));
        for (int i = 0; i < 120; i++) world.Step();
        Assert.All(items, i => Assert.True(i.Landed && i.Position.Y < 0.5f, $"{i} at {i.Position}"));
    }

    /// <summary>A class like the Mad Bomber: a death particle, its body deleted 10 ticks after the death.</summary>
    private static (LevelWorld World, Fighter Bomber) Bomber()
    {
        var world = LevelWorlds.World(LevelWorlds.Data(new[] { "func void main(void) { }" }, characters: Corpses(2, 0),
            particles: ParticleClasses.Library(ParticleClasses.New("boom").Life(5).Build())));
        world.Start();
        var setup = CombatDriver.Konoko with { Death = new OnccDeath("boom", 10) };
        return (world, world.Combat.Spawn(setup, new Vector3(50, 0, 0), 0, Idle, Teams.Syndicate));
    }

    [Fact]
    public void A_class_death_particle_appears_at_the_body_and_a_delete_delay_takes_the_body_without_a_corpse()
    {
        var (world, bomber) = Bomber();
        world.Step();
        Assert.Empty(world.Combat.Particles.Particles);
        bomber.SetHealth(0);
        world.Step();
        var boom = Assert.Single(world.Combat.Particles.Particles);
        Assert.Equal("boom", boom.Class.Name);
        Assert.Equal(50, boom.Position.X, 1);
        Assert.True(boom.Position.Y > 1, "at the pelvis");
        Assert.Null(boom.Owner);
        Assert.DoesNotContain(bomber, world.Lifecycle.Ring.Bodies);
        for (int i = 0; i < 9; i++) world.Step();
        Assert.Contains(bomber, world.Combat.Fighters);
        world.Step();
        Assert.DoesNotContain(bomber, world.Combat.Fighters);
    }

    [Fact]
    public void A_revived_character_keeps_its_body_past_the_delete_delay()
    {
        var (world, bomber) = Bomber();
        bomber.SetHealth(0);
        world.Step();
        bomber.SetHealth(50);
        for (int i = 0; i < 12; i++) world.Step();
        Assert.Contains(bomber, world.Combat.Fighters);
    }

    [Fact]
    public void A_class_without_a_death_particle_makes_none_and_goes_in_the_corpse_ring()
    {
        var world = LevelWorlds.World(LevelWorlds.Data(new[] { "func void main(void) { }" }, characters: Corpses(2, 0),
            particles: ParticleClasses.Library(ParticleClasses.New("boom").Life(5).Build())));
        world.Start();
        var body = world.Combat.Spawn(CombatDriver.Konoko, new Vector3(50, 0, 0), 0, Idle, Teams.Syndicate);
        body.SetHealth(0);
        world.Step();
        Assert.Empty(world.Combat.Particles.Particles);
        Assert.Contains(body, world.Lifecycle.Ring.Bodies);
    }
}
