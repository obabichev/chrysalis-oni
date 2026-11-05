using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using F = OniNextgen.Formats.Templates.CharacterFlags;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>R-Spawn, R-SpawnState, R-Create, R-Name, R-Delete (scripted-characters.md §7.1, §9.3, §13, §16, §17).</summary>
public class SpawnTests
{
    /// <summary>A not-initially-present placement of Konoko's class at (x, 0, 50) facing 90°, team Syndicate, spawn script <c>spawned</c>, die <c>died</c>.</summary>
    internal static CharacterPlacement Placement(uint id, string name, F flags = F.NotInitiallyPresent, float x = 0, int extraHealth = 0,
        CharacterTeam team = CharacterTeam.Syndicate) =>
        new(id, LevelWorlds.PlayerClass, name, "", new Vector3(x, 0, 50), 90, flags, team)
        {
            AdditionalHealth = extraHealth,
            Scripts = CharacterScripts.None with { Spawn = "spawned", Die = "died" },
        };

    /// <summary>
    /// The scripts log their calls: <c>spawned</c> and <c>died</c> write their kind and the name; <c>main</c> runs
    /// <paramref name="main"/>. Started.
    /// </summary>
    private static (LevelWorld World, List<string> Log) World(string main, IReadOnlyList<CharacterPlacement> placements,
        LevelCharacterData? characters = null, IReadOnlyList<FlagObject>? flags = null)
    {
        var world = LevelWorlds.World(LevelWorlds.Data(new[]
        {
            $"func void main(void)\n{{\n{main}\n}}",
            "func void spawned(string who) { dprint(\"spawned\"); dprint(who); }",
            "func void died(string who) { dprint(\"died\"); dprint(who); }",
        }, placements: new[] { LevelWorlds.Player() }.Concat(placements).ToList(), characters: characters,
            objects: LevelWorlds.Objects(flags: flags)));
        var log = new List<string>();
        world.DebugPrinted += log.Add;
        world.Start();
        return (world, log);
    }

    [Fact]
    public void Level_1_style_start_has_only_the_player_as_character_0()
    {
        var (world, _) = World("", new[] { Placement(2, "thug") });
        var konoko = Assert.Single(world.Characters.All);
        Assert.Equal((0, 0, "konoko", (Fighter?)world.Player), (konoko.Index, konoko.ScriptId, konoko.Name, konoko.Fighter));
        Assert.Same(world.PlayerBrain, konoko.Brain);
        Assert.Same(konoko, world.Characters.Player);
    }

    [Fact]
    public void Ai2_spawn_creates_a_placement_once_unless_it_can_spawn_multiple()
    {
        var (world, log) = World("ai2_spawn thug\nai2_spawn thug\nai2_spawn multi\nai2_spawn multi\ndprint(\"after\")",
            new[] { Placement(2, "thug"), Placement(3, "multi", F.NotInitiallyPresent | F.CanSpawnMultiple, x: 20) });
        Assert.Equal(new[] { "konoko", "thug", "multi", "multi" }, world.Characters.All.Select(c => c.Name));
        Assert.Equal(new[] { 0, 1, 2, 3 }, world.Characters.All.Select(c => c.Index));
        // R-SpawnState: the spawn script runs inside ai2_spawn, before main goes on.
        Assert.Equal(new[] { "spawned", "thug", "spawned", "multi", "spawned", "multi", "after" }, log);
        Assert.Equal(4, world.Combat.Fighters.Count);
        Assert.Equal(0, world.Log.Errors);
    }

    [Fact]
    public void After_death_ai2_spawn_does_nothing_and_force_creates_it_again()
    {
        var (world, _) = World("ai2_spawn thug", new[] { Placement(2, "thug") });
        var first = world.Characters.Find(BslValue.Of("thug"))!;
        first.Fighter.SetHealth(0);
        world.Scripts.Execute("ai2_spawn thug");
        Assert.Equal(2, world.Characters.All.Count);
        Assert.Null(world.Characters.Find(BslValue.Of("thug")));   // the living only
        Assert.Same(first, world.Characters.Find(BslValue.Of("thug"), includeDead: true));

        world.Scripts.Execute("ai2_spawn thug force");
        var second = world.Characters.Find(BslValue.Of("thug"))!;
        Assert.NotSame(first, second);
        Assert.True(second.Fighter.Alive);
        Assert.Equal(2, second.Index);
    }

    [Fact]
    public void A_missing_name_is_a_warning_not_an_error()
    {
        var (world, _) = World("ai2_spawn backup_thug_1\nai2_spawn backup_thug_1", Array.Empty<CharacterPlacement>());
        Assert.Equal((0, 2), (world.Log.Errors, world.Log.MissingObjects["character backup_thug_1"]));
        Assert.Single(world.Characters.All);
    }

    [Fact]
    public void An_unkillable_enemy_nothing_can_end_is_an_ordinary_mortal_and_a_friend_keeps_the_flag()
    {
        var enemy = Placement(2, "enemy", F.NotInitiallyPresent | F.Unkillable);
        var friend = Placement(3, "friend", F.NotInitiallyPresent | F.Unkillable, team: CharacterTeam.Konoko);
        var (world, _) = World("ai2_spawn enemy\nai2_spawn friend", new[] { enemy, friend });
        Assert.False(world.Characters.Find(BslValue.Of("enemy"))!.Fighter.Unkillable);   // R-NoEndlessFight
        Assert.True(world.Characters.Find(BslValue.Of("friend"))!.Fighter.Unkillable);
    }

    [Fact]
    public void A_spawned_character_gets_its_class_health_plus_extra_its_team_inventory_and_flags()
    {
        var thug = Placement(2, "thug", F.NotInitiallyPresent | F.HasLSI | F.Unkillable, extraHealth: 10) with { SpareHypos = 2, SpareClips = 30, Scripts = CharacterScripts.None with { Defeated = "beaten" } };
        var weak = Placement(3, "weak", extraHealth: -500, team: CharacterTeam.TCTF);
        var (world, _) = World("ai2_spawn thug\nai2_spawn weak", new[] { thug, weak });
        var t = world.Characters.Find(BslValue.Of("thug"))!.Fighter;
        Assert.Equal((CombatDriver.Konoko.Stats.Health + 10, Teams.Syndicate), (t.Health, t.Team));
        Assert.Equal((2, 30, true, true), (t.Inventory.Hypos, t.Inventory.Clips, t.Inventory.Lsi, t.Unkillable));
        Assert.Equal(new Vector3(0, 0, 50), t.Position);
        Assert.Equal(MathF.PI / 2, t.Facing, 4);
        var w = world.Characters.Find(BslValue.Of("weak"))!.Fighter;
        Assert.Equal((1, Teams.TCTF), (w.Health, w.Team));   // at least 1
        Assert.IsType<ScriptedBrain>(w.Brain);   // the level world's brain factory: the scripted brain
    }

    [Fact]
    public void The_brain_factory_makes_every_created_ais_brain()
    {
        var world = LevelWorlds.World(LevelWorlds.Data(new[] { "func void main(void) { }" },
            placements: new[] { LevelWorlds.Player(), Placement(2, "thug") }));
        var brain = new DelegateBrain((_, _) => CombatIntent.None);
        var seen = new List<string>();
        world.Characters.BrainFactory = c =>
        {
            seen.Add(c.Name);
            return brain;
        };
        world.Start();
        world.Scripts.Execute("ai2_spawn thug");
        Assert.Equal(new[] { "thug" }, seen);
        Assert.Same(brain, world.Characters.All[1].Fighter.Brain);
    }

    [Fact]
    public void Initially_present_characters_are_created_at_the_start_and_their_spawn_scripts_run_on_the_first_tick()
    {
        var (world, log) = World("dprint(\"main\")", new[] { Placement(2, "guard", F.None), Placement(3, "later") });
        Assert.Equal(new[] { "konoko", "guard" }, world.Characters.All.Select(c => c.Name));
        Assert.Equal(new[] { "main" }, log);
        world.Step();
        Assert.Equal(new[] { "main", "spawned", "guard" }, log);
        world.Step();
        Assert.Equal(3, log.Count);

        var off = LevelWorlds.World(LevelWorlds.Data(new[] { "func void main(void) { }" },
            placements: new[] { LevelWorlds.Player(), Placement(2, "guard", F.None) }), new LevelWorldOptions { Scripts = false });
        off.Start();
        Assert.Single(off.Characters.All);   // ruling "--no-scripts": nobody is spawned
    }

    [Fact]
    public void Chr_create_makes_a_legacy_setup_at_its_flag_named_by_its_script_id()
    {
        var muro = new LegacySetup("", 1050, 0, 0, CharacterTeam.TCTF, LevelWorlds.PlayerClass, CharacterScripts.None with { Spawn = "spawned" }, "", 0);
        var characters = new LevelCharacterData
        {
            PathsByName = new Dictionary<string, PatrolPath>(), PathsById = new Dictionary<int, PatrolPath>(),
            Neutrals = new Dictionary<int, NeutralBehavior>(), LegacySetups = new Dictionary<int, LegacySetup> { [1050] = muro },
            Corpses = CorpseArray.Empty, Issues = Array.Empty<LoadIssue>(),
        };
        var flag = new FlagObject(9000, new Vector3(30, 0, -20), new Vector3(0, 180, 0), 0xFF00FF00, 0, "");
        var (world, log) = World("chr_create 1050 start\nchr_create 1003", Array.Empty<CharacterPlacement>(), characters, new[] { flag });
        var created = world.Characters.Find(BslValue.Of(1050))!;
        Assert.Same(created, world.Characters.Find(BslValue.Of("1050")));
        Assert.Equal(("1050", 1050, 1, Teams.TCTF), (created.Name, created.ScriptId, created.Index, created.Fighter.Team));
        Assert.Equal(new Vector3(30, 0, -20), created.Fighter.Position);
        Assert.Equal(flag.Facing, created.Fighter.Facing, 4);
        Assert.Equal(CombatDriver.Konoko.Stats.Health, created.Fighter.Health);
        Assert.Equal(new[] { "spawned", "1050" }, log);
        Assert.Equal((0, 1), (world.Log.Errors, world.Log.MissingObjects["legacy setup 1003"]));
    }

    [Fact]
    public void Names_resolve_by_script_id_numeric_string_or_exact_name()
    {
        var (world, _) = World("ai2_spawn Thug", new[] { Placement(2, "Thug") });
        var konoko = world.Characters.Player;
        Assert.Same(konoko, world.Characters.Find(BslValue.Of(0)));
        Assert.Same(konoko, world.Characters.Find(BslValue.Of("0")));
        Assert.Same(konoko, world.Characters.Find(BslValue.Of("konoko")));
        Assert.Equal("Thug", world.Characters.Find(BslValue.Of("Thug"))!.Name);
        Assert.Null(world.Characters.Find(BslValue.Of("thug")));   // case-sensitive
        Assert.Null(world.Characters.Find(BslValue.Of(7)));         // no such script id
        Assert.Same(konoko, world.Characters.Of(world.Player!));
    }

    [Fact]
    public void Chr_delete_removes_a_character_without_scripts_or_body_and_never_the_player()
    {
        var (world, log) = World("ai2_spawn thug", new[] { Placement(2, "thug") });
        var thug = world.Characters.Find(BslValue.Of("thug"))!;
        var removed = new List<string>();
        world.Characters.Removed += c => removed.Add(c.Name);
        log.Clear();
        world.Scripts.Execute("chr_delete thug");
        world.Scripts.Execute("chr_delete 0");
        world.Step();
        Assert.DoesNotContain(thug.Fighter, world.Combat.Fighters);
        Assert.Single(world.Characters.All);
        Assert.Equal(new[] { "thug" }, removed);
        Assert.Empty(log);   // no die script
        Assert.Contains(world.Player!, world.Combat.Fighters);
        Assert.NotEqual("thug", world.NameOf(thug.Fighter));   // its name is forgotten

        world.Scripts.Execute("chr_delete thug");
        Assert.Equal(1, world.Log.MissingObjects["character thug"]);
    }

    [Fact]
    public void A_recycled_body_leaves_the_characters()
    {
        var corpses = new CorpseArray(1, Array.Empty<CorpseSlot>());
        var characters = new LevelCharacterData
        {
            PathsByName = new Dictionary<string, PatrolPath>(), PathsById = new Dictionary<int, PatrolPath>(),
            Neutrals = new Dictionary<int, NeutralBehavior>(), LegacySetups = new Dictionary<int, LegacySetup>(),
            Corpses = corpses, Issues = Array.Empty<LoadIssue>(),
        };
        var (world, _) = World("ai2_spawn a\nai2_spawn b\nsleep 1\nchr_set_health a 0\nsleep 1\nchr_set_health b 0",
            new[] { Placement(2, "a"), Placement(3, "b", x: 20) }, characters);
        var removed = new List<string>();
        world.Characters.Removed += c => removed.Add(c.Name);
        for (int i = 0; i < 4; i++) world.Step();
        Assert.Equal(new[] { "a" }, removed);   // one body fits: a's goes when b dies
        Assert.Equal(new[] { "konoko", "b" }, world.Characters.All.Select(c => c.Name));
    }
}
