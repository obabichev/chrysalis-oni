using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Challenges;

/// <summary>
/// The wave director's rules (challenge spec §2, §4): wave order, the hypo carrier, the end of a wave, the pause in ticks,
/// victory, defeat by death and out of the play area, the restock. The enemies stand still (ai2_allpassive), so only the
/// director moves anything.
/// </summary>
public class ChallengeDirectorTests
{
    private static (LevelWorld World, ChallengeDirector Director) Start(string text = ChallengeWorlds.Room)
    {
        var world = ChallengeWorlds.World(ChallengeWorlds.Parse(text), WeaponClasses.Armory());
        world.AllPassive = true;
        return (world, world.Challenge!);
    }

    /// <summary>Steps until <paramref name="tick"/> is the next tick to run.</summary>
    private static void Advance(LevelWorld world, int tick)
    {
        while (world.Tick < tick) world.Step();
    }

    private static void KillWave(ChallengeDirector d)
    {
        foreach (var e in d.Enemies) e.Character?.Fighter.SetHealth(0);
    }

    [Fact]
    public void Wave_one_begins_after_the_start_delay_at_its_spawn_points()
    {
        var (world, d) = Start();
        Advance(world, ChallengeDirector.StartTicks);
        Assert.Equal((ChallengePhase.Starting, 0, 2), (d.Phase, d.Wave, d.Waves));
        Assert.Null(d.Banner);
        world.Step();
        Assert.Equal((ChallengePhase.Fighting, 1), (d.Phase, d.Wave));
        Assert.Equal(new[] { "a", "b" }, d.Enemies.Select(e => e.Character!.Name));
        Assert.True(Vector3.Distance(new Vector3(0, 0, -120), d.Enemies[0].Character!.Fighter.Position) < 0.01f);
        Assert.True(Vector3.Distance(new Vector3(120, 0, 0), d.Enemies[1].Character!.Fighter.Position) < 0.01f);
        Assert.Equal(2, d.Alive);
        Assert.Equal(new ChallengeBanner(ChallengeBannerKind.Wave, 1, 2), d.Banner);
        Advance(world, ChallengeDirector.StartTicks + ChallengeDirector.BannerTicks);
        Assert.Null(d.Banner);
    }

    [Fact]
    public void The_marked_enemy_drops_the_waves_hypo_and_the_other_none()
    {
        var (world, d) = Start();
        Advance(world, ChallengeDirector.StartTicks + 1);
        KillWave(d);
        world.Step();   // the deaths' events come in this tick: R-Death drops the death candy
        Assert.Equal(1, world.Combat.Items.Count(i => i.PowerUp == PowerUpKind.Hypo));
        var hypo = world.Combat.Items.Single(i => i.PowerUp == PowerUpKind.Hypo);
        Assert.True(Vector2.Distance(new Vector2(hypo.Position.X, hypo.Position.Z), new Vector2(0, -120)) < 10);
    }

    [Fact]
    public void A_wave_ends_when_its_last_enemy_dies_and_the_next_begins_after_its_pause_in_ticks()
    {
        var (world, d) = Start();
        Advance(world, ChallengeDirector.StartTicks + 1);
        d.Enemies[0].Character!.Fighter.SetHealth(0);
        world.Step();
        Assert.Equal((ChallengePhase.Fighting, 1, 1), (d.Phase, d.Kills, d.Alive));
        d.Enemies[1].Character!.Fighter.SetHealth(0);
        world.Step();
        int cleared = world.Tick - 1;
        Assert.Equal((ChallengePhase.Pause, 1, 2), (d.Phase, d.WavesCleared, d.Kills));
        Assert.Equal(new ChallengeBanner(ChallengeBannerKind.Cleared, 1, 2), d.Banner);
        // Pause is frames without ticks: nothing moves on until the world steps again.
        Assert.Equal(ChallengePhase.Pause, d.Phase);
        Advance(world, cleared + 120);   // the file's pause 2 = 120 ticks
        Assert.Equal(ChallengePhase.Pause, d.Phase);
        world.Step();
        Assert.Equal((ChallengePhase.Fighting, 2), (d.Phase, d.Wave));
        Assert.Equal("c", Assert.Single(d.Enemies).Character!.Name);
        Assert.Equal("pistol", d.Enemies[0].Character!.Fighter.Weapon?.Class.Name);
    }

    [Fact]
    public void Clearing_the_last_wave_wins_after_the_victory_delay()
    {
        var (world, d) = Start();
        Advance(world, ChallengeDirector.StartTicks + 1);
        KillWave(d);
        world.Step();
        Advance(world, world.Tick + 121);
        KillWave(d);
        world.Step();
        int won = world.Tick - 1;
        Assert.Equal((ChallengePhase.Won, ChallengeEnd.Victory), (d.Phase, d.Summary.End));
        Assert.Equal(new ChallengeBanner(ChallengeBannerKind.Victory, 2, 2), d.Banner);
        Advance(world, won + ChallengeDirector.VictoryDelayTicks);
        Assert.Equal(LevelOutcome.Playing, world.Outcome);
        world.Step();
        Assert.Equal(LevelOutcome.Won, world.Outcome);
        Assert.Equal(new ChallengeSummary(ChallengeEnd.Victory, 2, 2, won, 3, 0), d.Summary);
    }

    /// <summary>The outcome is frozen at the clear: dying during the victory delay still wins (Play then raises LevelWon, never the death fade).</summary>
    [Fact]
    public void Her_death_during_the_victory_delay_still_wins()
    {
        var (world, d) = Start();
        Advance(world, ChallengeDirector.StartTicks + 1);
        KillWave(d);
        world.Step();
        Advance(world, world.Tick + 121);
        KillWave(d);
        world.Step();
        int won = world.Tick - 1;
        world.Player!.SetHealth(0);
        Advance(world, won + ChallengeDirector.VictoryDelayTicks + 1);
        Assert.Equal(LevelOutcome.Won, world.Outcome);
        Assert.Equal((ChallengePhase.Won, ChallengeEnd.Victory, won), (d.Phase, d.Summary.End, d.Summary.Ticks));
    }

    [Fact]
    public void Her_death_loses_after_the_defeat_delay()
    {
        var (world, d) = Start();
        Advance(world, ChallengeDirector.StartTicks + 10);
        world.Player!.SetHealth(0);
        world.Step();
        int died = world.Tick - 1;
        Assert.Equal((ChallengePhase.Lost, ChallengeEnd.Died), (d.Phase, d.Summary.End));
        Advance(world, died + ChallengeDirector.DefeatDelayTicks);
        Assert.Equal(LevelOutcome.Playing, world.Outcome);
        world.Step();
        Assert.Equal(LevelOutcome.Lost, world.Outcome);
        Assert.Equal((0, died), (d.Summary.WavesCleared, d.Summary.Ticks));
    }

    [Theory]
    [InlineData(0, -80, 0)]     // under the floor
    [InlineData(400, 0, 0)]     // beyond the east wall
    public void Leaving_the_play_area_loses_at_once(float x, float y, float z)
    {
        var (world, d) = Start();
        Advance(world, ChallengeDirector.StartTicks + 10);
        world.Player!.Controller.Teleport(new Vector3(x, y, z));
        world.Player.Moved();
        world.Step();
        Assert.Equal((ChallengePhase.Lost, ChallengeEnd.OutOfBounds, LevelOutcome.Lost), (d.Phase, d.Summary.End, world.Outcome));
    }

    [Fact]
    public void After_a_wave_but_not_the_last_the_restock_spots_get_their_power_ups()
    {
        var (world, d) = Start();
        Advance(world, ChallengeDirector.StartTicks + 1);
        int ammo = world.Combat.Items.Count(i => i.PowerUp == PowerUpKind.Ammo);
        KillWave(d);
        world.Step();
        Assert.Equal(ammo + 1, world.Combat.Items.Count(i => i.PowerUp == PowerUpKind.Ammo));
        Assert.Equal(1, world.Combat.Items.Count(i => i.PowerUp == PowerUpKind.EnergyCell));
        Advance(world, world.Tick + 121);
        KillWave(d);
        world.Step();   // the last wave: victory, no restock
        Assert.Equal(ammo + 1, world.Combat.Items.Count(i => i.PowerUp == PowerUpKind.Ammo));
    }

    [Fact]
    public void A_wave_enemy_is_a_hostile_hunter_with_its_class_defaults_and_drops()
    {
        var setup = CombatDriver.Konoko;
        var enemy = new ChallengeEnemy("a", "konoko_generic", "north", "pistol", true, null, 7, 20, 3);
        var point = new ChallengePoint("north", new Vector3(1, 2, 3), 90, 2);
        var p = ChallengeDirector.Placement(enemy, point, setup, 1001);
        Assert.Equal((1001u, "a", "konoko_generic", "pistol", new Vector3(1, 2, 3), 90f, CharacterTeam.Syndicate),
            (p.Id, p.Name, p.ClassName, p.Weapon, p.Position, p.FacingDegrees, p.Team));
        Assert.Equal((setup.Ai.DefaultCombatId, 7, 20, 100u), (p.CombatId, p.MeleeId, p.AdditionalHealth, p.AmmoPercentage));
        Assert.Equal((ChallengeDirector.SpareMagazines, ChallengeDirector.SpareMagazines), (p.SpareClips, p.SpareCells));
        Assert.Equal(new CharacterDrops(0, 0, 1, 0, 0), p.Drops);
        Assert.True(p.Omniscient);
        Assert.All(p.Pursuit, m => Assert.Equal(CharacterPursuit.Hunt, m));
    }
}
