using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using F = OniNextgen.Formats.Templates.CharacterFlags;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>
/// The difficulty of a level world (milestone 6 Task 5, R-Difficulty): the chosen ONGS column, and the two factors that
/// need no AI — the player's health when she is created and the health of characters hostile to her when they are.
/// </summary>
public class DifficultyTests
{
    /// <summary>The three columns as ai.md §4.5 gives them (synthetic copies of the data's values).</summary>
    internal static readonly IReadOnlyDictionary<Difficulty, DifficultyFactors> Columns = new Dictionary<Difficulty, DifficultyFactors>
    {
        [Difficulty.Easy] = new(0.7f, 0.6f, 0.8f, 1.2f, 1, 1.3f),
        [Difficulty.Normal] = DifficultyFactors.Normal,
        [Difficulty.Hard] = new(1.4f, 1.3f, 1.5f, 0.6f, 1.25f, 1),
    };

    private static CharacterPlacement Npc(uint id, string name, CharacterTeam team, float x, int extraHealth = 0) =>
        SpawnTests.Placement(id, name, F.None, x, extraHealth, team) with { Scripts = CharacterScripts.None };

    /// <summary>Konoko, a Syndicate guard, a TCTF officer, a neutral and a Syndicate guard placed with 40 extra health, all present at the start.</summary>
    private static LevelData Crowd(IReadOnlyDictionary<Difficulty, DifficultyFactors>? columns = null) =>
        LevelWorlds.Data(new[] { "func void main(void)\n{\n}" },
            placements: new[]
            {
                LevelWorlds.Player(), Npc(2, "guard", CharacterTeam.Syndicate, -40), Npc(3, "officer", CharacterTeam.TCTF, 0),
                Npc(4, "civilian", CharacterTeam.Neutral, 40), Npc(5, "elite", CharacterTeam.Syndicate, 80, extraHealth: 40),
            },
            difficultyColumns: columns ?? Columns);

    private static LevelWorld Started(LevelData data, LevelWorldOptions options)
    {
        var world = LevelWorlds.World(data, options);
        world.Start();
        return world;
    }

    private static Fighter Named(LevelWorld world, string name) => world.Combat.Fighters.Single(f => world.NameOf(f) == name);

    /// <summary>
    /// <see cref="CheckpointTests"/>' retry level with a difficulty: Konoko and four Syndicate guards; main saves point 1
    /// at tick 30 (from point 0) or restores it, then sets the second guard on her and trips an alarm.
    /// </summary>
    private static LevelData RetryLevel()
    {
        var guards = new[] { -60f, -20f, 20f, 60f }.Select((x, i) => Npc((uint)(2 + i), $"guard{i}", CharacterTeam.Syndicate, x) with
        {
            Flags = F.NotInitiallyPresent, FacingDegrees = 0, AlarmGroups = i == 3 ? 2u : 0u,
        }).ToList();
        string spawns = string.Concat(guards.Select(g => $"ai2_spawn {g.Name}\n"));
        string bsl = "func void main(void)\n{\n" + spawns +
                     "if (save_point eq 1)\n{\nrestore_game\n}\nif (save_point eq 0)\n{\nsleep 30\nsave_game 1 autosave\n}\n" +
                     "sleep 5\nai2_attack guard1 0\nai2_tripalarm 1\n}";
        return LevelWorlds.Data(new[] { bsl }, placements: new[] { LevelWorlds.Player() }.Concat(guards).ToList(),
            armory: CheckpointTests.Pistols, sounds: CheckpointTests.Sounds(), gameSounds: CheckpointTests.GameSounds(),
            difficultyColumns: Columns);
    }

    [Fact]
    public void Normal_changes_nothing_and_keeps_the_state_hash()
    {
        var plain = Started(RetryLevel(), new LevelWorldOptions());
        var normal = Started(RetryLevel(), new LevelWorldOptions { Difficulty = Difficulty.Normal });
        Assert.Equal(DifficultyFactors.Normal, normal.Difficulty);
        Assert.Equal(Difficulty.Normal, new LevelWorldOptions().Difficulty);
        for (int i = 0; i < 600; i++)
        {
            plain.Step();
            normal.Step();
            Assert.Equal(plain.StateHash(), normal.StateHash());
        }
        Assert.Equal(plain.Combat.Fighters.Select(f => f.MaxHealth), normal.Combat.Fighters.Select(f => f.MaxHealth));
        Assert.Equal(5, normal.Combat.Fighters.Count);
    }

    [Fact]
    public void Easy_scales_the_players_health_by_its_factor()
    {
        var normal = Started(Crowd(), new LevelWorldOptions());
        var easy = Started(Crowd(), new LevelWorldOptions { Difficulty = Difficulty.Easy });
        Assert.Equal(200, normal.Player!.MaxHealth);
        Assert.Equal(260, easy.Player!.MaxHealth);
        Assert.Equal(260, easy.Player.Health);
        Assert.Equal(Columns[Difficulty.Easy], easy.Difficulty);
        // Easy's enemy factor is 1: the others keep their health.
        Assert.Equal(Named(normal, "guard").MaxHealth, Named(easy, "guard").MaxHealth);
        // F5's respawn makes her again at the scaled health.
        Assert.Equal(260, easy.RespawnPlayer()!.MaxHealth);
    }

    [Fact]
    public void Hard_scales_hostile_characters_health_not_friends_or_neutrals()
    {
        var normal = Started(Crowd(), new LevelWorldOptions());
        var hard = Started(Crowd(), new LevelWorldOptions { Difficulty = Difficulty.Hard });
        Assert.Equal(200, Named(normal, "guard").MaxHealth);
        Assert.Equal(250, Named(hard, "guard").MaxHealth);
        Assert.Equal(250, Named(hard, "guard").Health);
        Assert.Equal(300, Named(hard, "elite").MaxHealth);   // (200 + 40) × 1.25: the placement's extra health is scaled too
        Assert.Equal(Named(normal, "officer").MaxHealth, Named(hard, "officer").MaxHealth);
        Assert.Equal(Named(normal, "civilian").MaxHealth, Named(hard, "civilian").MaxHealth);
        Assert.Equal(200, hard.Player!.MaxHealth);   // Hard's player factor is 1
        // A character the scripts spawn later is scaled when it is created.
        var later = LevelWorlds.Data(new[] { "func void main(void)\n{\nsleep 2\nai2_spawn late\n}" },
            placements: new[] { LevelWorlds.Player(), Npc(6, "late", CharacterTeam.Syndicate, 0) with { Flags = F.NotInitiallyPresent } },
            difficultyColumns: Columns);
        var world = Started(later, new LevelWorldOptions { Difficulty = Difficulty.Hard });
        for (int i = 0; i < 5; i++) world.Step();
        Assert.Equal(250, Named(world, "late").MaxHealth);
    }

    [Fact]
    public void A_player_placed_as_RogueKonoko_plays_on_that_team_and_her_enemies_are_hers()
    {
        // B1 (level-completion.md): levels 11, 13 and 14 place her on team RogueKonoko; TCTF is then her enemy.
        var data = LevelWorlds.Data(new[] { "func void main(void)\n{\n}" },
            placements: new[]
            {
                LevelWorlds.Player() with { Team = CharacterTeam.RogueKonoko }, Npc(2, "guard", CharacterTeam.Syndicate, -40),
                Npc(3, "officer", CharacterTeam.TCTF, 0), Npc(4, "civilian", CharacterTeam.Neutral, 40),
            },
            difficultyColumns: Columns);
        var hard = Started(data, new LevelWorldOptions { Difficulty = Difficulty.Hard });
        Assert.Equal(Teams.RogueKonoko, hard.Player!.Team);
        Assert.Equal(250, Named(hard, "officer").MaxHealth);   // TCTF is hostile to RogueKonoko
        Assert.Equal(250, Named(hard, "guard").MaxHealth);
        Assert.Equal(200, Named(hard, "civilian").MaxHealth);
        Assert.Equal(Teams.RogueKonoko, hard.RespawnPlayer()!.Team);   // F5 keeps her placement's team
    }

    [Fact]
    public void Restore_game_on_easy_restores_the_saved_health_against_the_scaled_maximum()
    {
        // The continue was saved on Normal at 150 of 200: on Easy (maximum 260) restore_game's existing scaling gives 195.
        var store = new MemoryCheckpointStore();
        store.Put(new Checkpoint(1, 2, new Vector3(30, 0, 40), 0, 150, 200, 0, 0, 0, 0, 0, 0, false, 0, Array.Empty<WeaponSlot>(), false));
        var data = LevelWorlds.Data(new[] { "func void main(void)\n{\nrestore_game\n}" }, difficultyColumns: Columns);
        var world = Started(data, new LevelWorldOptions { SavePoint = 2, ScriptSavePoints = true, Checkpoints = store, Difficulty = Difficulty.Easy });
        Assert.Equal(260, world.Player!.MaxHealth);
        Assert.Equal(195, world.Player.Health);
        // A continue saved on Easy at full health comes back at full health.
        store.Put(store.Get(1, 2)! with { Health = 260, MaxHealth = 260 });
        var again = Started(LevelWorlds.Data(new[] { "func void main(void)\n{\nrestore_game\n}" }, difficultyColumns: Columns),
            new LevelWorldOptions { SavePoint = 2, ScriptSavePoints = true, Checkpoints = store, Difficulty = Difficulty.Easy });
        Assert.Equal(260, again.Player!.Health);
    }

    [Fact]
    public void Missing_column_falls_back_to_normal_with_one_warning()
    {
        var onlyNormal = new Dictionary<Difficulty, DifficultyFactors> { [Difficulty.Normal] = DifficultyFactors.Normal };
        var world = Started(Crowd(onlyNormal), new LevelWorldOptions { Difficulty = Difficulty.Hard });
        Assert.Equal(DifficultyFactors.Normal, world.Difficulty);
        Assert.Equal(200, Named(world, "guard").MaxHealth);
        for (int i = 0; i < 10; i++) world.Step();
        var warnings = world.Log.Diagnostics.Where(d => d.Severity == BslSeverity.Warning && d.Message.Contains("difficulty")).ToList();
        Assert.Single(warnings);
        Assert.Contains("Hard", warnings[0].Message);
        // The default data (no columns read) holds Normal only.
        Assert.Equal(new[] { Difficulty.Normal }, LevelWorlds.Data().DifficultyColumns.Keys);
    }

    [Fact]
    public void Retry_on_hard_equals_a_fresh_hard_load()
    {
        // The 5a retry contract with a difficulty: a retry from save point 1 and a fresh load from a copy of the store,
        // both on Hard, stay hash-equal tick for tick.
        var store = new MemoryCheckpointStore();
        var first = Started(RetryLevel(), new LevelWorldOptions { ScriptSavePoints = true, Checkpoints = store, Difficulty = Difficulty.Hard });
        first.Scripts.Execute("chr_invincible 0 1");
        for (int i = 0; i < 40; i++) first.Step();
        Assert.Equal(1, store.Latest(1));
        Assert.All(first.Combat.Fighters.Where(f => f != first.Player), f => Assert.Equal(250, f.MaxHealth));
        var retry = Started(RetryLevel(), new LevelWorldOptions { SavePoint = 1, ScriptSavePoints = true, Checkpoints = store, Difficulty = Difficulty.Hard });
        var fresh = Started(RetryLevel(), new LevelWorldOptions
        {
            SavePoint = 1, ScriptSavePoints = true, Checkpoints = CheckpointTests.Copy(store), Difficulty = Difficulty.Hard,
        });
        Assert.Equal(fresh.StateHash(), retry.StateHash());
        for (int i = 0; i < 400; i++)
        {
            first.Step();
            retry.Step();
            fresh.Step();
            Assert.Equal(fresh.StateHash(), retry.StateHash());
        }
        Assert.Equal(0, retry.Log.Errors);
        // Normal from the same store is another world (the guards' health differs).
        var onNormal = Started(RetryLevel(), new LevelWorldOptions { SavePoint = 1, ScriptSavePoints = true, Checkpoints = store });
        onNormal.Step();
        retry.Step();
        Assert.NotEqual(onNormal.Combat.Fighters.Select(f => f.MaxHealth), retry.Combat.Fighters.Select(f => f.MaxHealth));
    }

    [Fact]
    public void Melee_ais_play_at_the_world_s_difficulty()
    {
        // 5b-3 Task 9 (ruling "Difficulty"): every melee body takes the world's factors — notice, dodge and block chances
        // scale by them (capped at 100) — while the health factors stay milestone 6's (applied at creation).
        foreach (var (difficulty, notice, dodge, block, health) in new[]
                 {
                     (Difficulty.Easy, 70f, 28f, 15f, 200), (Difficulty.Normal, 100f, 35f, 25f, 200), (Difficulty.Hard, 100f, 52.5f, 32.5f, 250),
                 })
        {
            var world = Started(MeleeSamples.Gang(1, difficultyColumns: Columns), new LevelWorldOptions { Difficulty = difficulty });
            var guard = world.Characters.Find(BslValue.Of("g0"))!;
            var melee = ((ScriptedBrain)guard.Brain).Melee;
            Assert.Equal(Columns[difficulty], melee.Settings.Difficulty);
            var profile = melee.Kit!.Profile;
            Assert.Equal(notice, MeleeAi.NoticeChance(profile, melee.Settings.Difficulty), 3);
            Assert.Equal(dodge, MeleeAi.DodgeChance(profile, 30, melee.Settings.Difficulty), 3);
            Assert.Equal(block, MeleeAi.BlockChance(profile, 1, melee.Settings.Difficulty), 3);
            Assert.Equal(health, guard.Fighter.MaxHealth);
        }
    }

    [Theory]
    [InlineData(200, 1.3f, 260)]
    [InlineData(200, 1.25f, 250)]
    [InlineData(3, 0.5f, 2)]      // 1.5 rounds away from zero
    [InlineData(5, 0.5f, 3)]      // 2.5 rounds away from zero
    [InlineData(1, 0.1f, 1)]      // never 0
    [InlineData(2, 0f, 1)]
    [InlineData(137, 1f, 137)]
    public void Scale_health_rounds_and_never_reaches_zero(int health, float factor, int expected)
    {
        Assert.Equal(expected, DifficultyRules.ScaleHealth(health, factor));
    }
}
