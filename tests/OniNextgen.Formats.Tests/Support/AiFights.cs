using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Simulation;
using OniNextgen.Scripting;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>
/// Level worlds for the combat body's tests (5b-3, moved from the scripted brain's tests in 5b-4): a guard with a MELE
/// and CMBT profile fighting Konoko, unarmed (<see cref="Brawler"/>) or with a gun (<see cref="Gunman"/>).
/// </summary>
internal static class AiFights
{
    /// <summary>MELE 39's numbers with a punch combo and a kick (Konoko's synthetic set).</summary>
    internal static readonly MeleeProfile Brawl = MeleeSamples.Profile(
        MeleeSamples.Technique("Punch_Cmbo", 80, MeleeSamples.Close(), MeleeSamples.Attack("P"), MeleeSamples.Attack("PP"),
            MeleeSamples.Attack("PPP"), MeleeSamples.Pause(0.7f)),
        MeleeSamples.Technique("Kick", 60, MeleeSamples.Close(), MeleeSamples.Attack("K"), MeleeSamples.Pause(0.5f)));

    /// <summary>
    /// Konoko (invincible) at the origin facing +Z; a Syndicate guard at <paramref name="at"/> with <paramref name="profile"/>
    /// as MELE 39 (null: melee id −1) and CMBT 0 = <paramref name="combat"/> (default: the built-in settings), forced to
    /// attack her unless <paramref name="forced"/> is false (then it must see her itself), <paramref name="script"/> after
    /// <c>main</c> and the guard's CHAR scripts <paramref name="scripts"/>; a passive Konoko-team "pal" at
    /// (30, 0, 20) without a profile. Classes: <paramref name="setup"/> (default Konoko's set). Started, not stepped.
    /// </summary>
    internal static (LevelWorld World, Fighter Guard, ScriptedBrain Brain) Brawler(MeleeProfile? profile, Vector3 at,
        BoxCollisionWorld? collision = null, CombatProfile? combat = null, FighterSetup? setup = null, ParticleLibrary? particles = null,
        LevelNavigation? navigation = null, bool forced = true, string script = "", CharacterScripts? scripts = null, Armory? armory = null)
    {
        var guard = SpawnTests.Placement(2, "guard") with
        {
            Position = at, FacingDegrees = 180, MeleeId = profile is null ? -1 : 39, CombatId = 0, Scripts = scripts ?? CharacterScripts.None,
        };
        var pal = SpawnTests.Placement(3, "pal", team: CharacterTeam.Konoko) with { Position = new Vector3(30, 0, 20), Scripts = CharacterScripts.None };
        string attack = forced ? "ai2_attack guard 0\n" : "";
        var data = LevelWorlds.Data(
            new[] { $"func void main(void)\n{{\nai2_spawn guard\nai2_spawn pal\nai2_passive pal 1\nchr_invincible 0 1\n{attack}}}\n{script}" },
            placements: new[] { LevelWorlds.Player(), guard, pal },
            meleeProfiles: profile is null ? null : new Dictionary<int, MeleeProfile> { [39] = profile },
            combatProfiles: new Dictionary<int, CombatProfile> { [0] = combat ?? CombatProfile.BuiltIn },
            setups: setup is null ? null : new Dictionary<string, FighterSetup> { [LevelWorlds.PlayerClass] = setup },
            particles: particles, navigation: navigation, armory: armory);
        var world = LevelWorlds.World(data, collision: collision);
        world.Start();
        var c = world.Characters.Find(BslValue.Of("guard"))!;
        return (world, c.Fighter, (ScriptedBrain)c.Brain);
    }

    /// <summary>
    /// <see cref="Brawler"/> with an armed guard: CMBT 0 = <paramref name="combat"/>, Konoko's armed set, the weapon library,
    /// armed after the start with <paramref name="weapon"/> (default <see cref="WeaponClasses.Pistol"/>; full, infinite unless
    /// told) and <paramref name="spares"/> clips and cells.
    /// </summary>
    internal static (LevelWorld World, Fighter Guard, ScriptedBrain Brain) Gunman(CombatProfile combat, Vector3 at,
        WeaponClass? weapon = null, bool infinite = true, int spares = 0, MeleeProfile? melee = null,
        BoxCollisionWorld? collision = null, LevelNavigation? navigation = null, bool forced = true, FighterSetup? setup = null,
        string script = "", CharacterScripts? scripts = null, Armory? armory = null)
    {
        var (world, guard, brain) = Brawler(melee ?? Brawl, at, collision, combat with { Id = 0 }, setup ?? CombatDriver.KonokoArmed,
            WeaponClasses.Library(), navigation, forced, script, scripts, armory ?? WeaponClasses.Armory());
        var w = weapon ?? WeaponClasses.Pistol();
        guard.Arm(new Weapon(w, w.Data.MaxShots, infinite));
        guard.Inventory.Clips = guard.Inventory.Cells = spares;
        return (world, guard, brain);
    }

    /// <summary>Konoko <paramref name="distance"/> units in front of <paramref name="guard"/> facing it, starting a jab.</summary>
    internal static void Jab(LevelWorld world, Fighter guard, float distance = 8)
    {
        var her = world.Player!;
        her.Controller.Teleport(guard.Position + new Vector3(guard.Forward.X, 0, guard.Forward.Y) * distance);
        her.Controller.SetFacing(guard.Facing + MathF.PI);
        her.Controller.TryStart(AnimationType.Punch, force: true);
    }

    internal static void Run(LevelWorld world, int ticks)
    {
        for (int i = 0; i < ticks; i++) world.Step();
    }

    internal static void RunUntil(LevelWorld world, Func<bool> done, int limit = 3000)
    {
        for (int i = 0; i < limit && !done(); i++) world.Step();
        Assert.True(done(), $"condition not reached in {limit} ticks");
    }
}
