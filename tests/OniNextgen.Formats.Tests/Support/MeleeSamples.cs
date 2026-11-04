using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>
/// Synthetic MELE profiles, techniques and moves for the melee AI tests (ai.md §4.2). Moves are named as the OniSplit
/// export names them; parameters as stored (positions min run-in, max run-in, tolerance; maneuvers their duration in
/// seconds first). Compile them against <see cref="CombatAnimations.Konoko"/> or a set made from it.
/// </summary>
public static class MeleeSamples
{
    public static MeleeMove Move(MeleeMoveKind kind, string name, float p0 = 0, float p1 = 0, float p2 = 0) =>
        MeleeMoveNames.TryParse(kind, name, out int type) ? new MeleeMove(kind, type, p0, p1, p2)
            : throw new ArgumentException($"no {kind} move named {name}");

    /// <summary>Position Close<paramref name="side"/>: walks or runs in until the run-in band.</summary>
    public static MeleeMove Close(float min = 0, float max = 15, float tolerance = 5, string side = "Forward") =>
        Move(MeleeMoveKind.Position, "Close" + side, min, max, tolerance);

    /// <summary>Position Run<paramref name="side"/>: runs in until the run-in band (running attacks).</summary>
    public static MeleeMove Run(float min, float max, float tolerance, string side = "Forward") =>
        Move(MeleeMoveKind.Position, "Run" + side, min, max, tolerance);

    /// <summary>A position without parameters: Crouch, Stand, StartToCrouch, JumpUp, JumpForward.</summary>
    public static MeleeMove Position(string name) => Move(MeleeMoveKind.Position, name);

    public static MeleeMove Attack(string name) => Move(MeleeMoveKind.Attack, name);

    public static MeleeMove Throw(string name) => Move(MeleeMoveKind.Throw, name);

    public static MeleeMove Evade(string name) => Move(MeleeMoveKind.Evade, name);

    public static MeleeMove Pause(float seconds) => Move(MeleeMoveKind.Maneuver, "Pause", seconds);

    public static MeleeMove RandomStop(float chance) => Move(MeleeMoveKind.Maneuver, "RandomStop", chance);

    public static MeleeMove Taunt(float seconds) => Move(MeleeMoveKind.Maneuver, "Taunt", seconds);

    public static MeleeMove Circle(bool left, float seconds, float minAngle, float maxAngle) =>
        Move(MeleeMoveKind.Maneuver, left ? "CircleLeft" : "CircleRight", seconds, minAngle, maxAngle);

    public static MeleeMove Retreat(float seconds, float maxRange, float threshold) => Move(MeleeMoveKind.Maneuver, "Retreat", seconds, maxRange, threshold);

    public static MeleeMove Advance(float seconds, float minRange, float threshold) => Move(MeleeMoveKind.Maneuver, "Advance", seconds, minRange, threshold);

    /// <summary>A technique of importance 10 without flags or repeat delay.</summary>
    public static MeleeTechnique Technique(string name, int weight, params MeleeMove[] moves) =>
        new(name, MeleeTechniqueFlags.None, weight, 10, 0, moves);

    /// <summary>A profile with MELE 39's numbers (THUG_Wh: notice 100, dodge 10 + 25 up to 30, block 25 / 10, its guard multipliers, dazed 60–100), the given actions and no reactions or spacing.</summary>
    public static MeleeProfile Profile(params MeleeTechnique[] actions) => new(39, "THUG_Wh", "thug_wh_1", 100, 10, 25, 30, 25, 10,
        new MeleeWeights(2, 0.5f, 1.5f, 1.2f, 0.7f, 0.5f, 2), 60, 100, actions, Array.Empty<MeleeTechnique>(), Array.Empty<MeleeTechnique>());

    /// <summary>MELE 39's numbers with a punch combo and a kick (Task 9).</summary>
    public static readonly MeleeProfile Brawl = Profile(
        Technique("Punch_Cmbo", 80, Close(), Attack("P"), Attack("PP"), Attack("PPP"), Pause(0.7f)),
        Technique("Kick", 60, Close(), Attack("K"), Pause(0.5f)));

    /// <summary>Pistols whose shots fly, for armed guards (5b-4).</summary>
    public static readonly Armory ArmedPistols = new(new Dictionary<string, WeaponClass> { ["pistol"] = WeaponClasses.Pistol() }, WeaponClasses.Library());

    /// <summary>
    /// A level (Konoko's synthetic set) with Konoko at the origin facing +Z and <paramref name="count"/> Syndicate guards
    /// <c>g0</c>, <c>g1</c>, … 40 units ahead (x −30, −10, 10, 30) facing her, each with <paramref name="profile"/> (default
    /// <see cref="Brawl"/>) as MELE 39 and the built-in CMBT 0. Its main spawns them, runs <paramref name="before"/>, makes
    /// Konoko invincible, sets every guard on her (<c>ai2_attack</c>) and runs <paramref name="after"/>.
    /// <paramref name="difficultyColumns"/> and the sound and text sources go to <see cref="LevelWorlds.Data"/> as given;
    /// the guards hold <paramref name="weapon"/>, full, with 3 spare clips, when one is named.
    /// </summary>
    public static LevelData Gang(int count, string before = "", string after = "",
        IReadOnlyDictionary<Difficulty, DifficultyFactors>? difficultyColumns = null, Armory? armory = null, SoundLibrary? sounds = null,
        GameSoundSources? gameSounds = null, GameText? text = null, MeleeProfile? profile = null, string weapon = "",
        IReadOnlyDictionary<string, FighterSetup>? setups = null)
    {
        var guards = Enumerable.Range(0, count).Select(i => new CharacterPlacement((uint)(2 + i), LevelWorlds.PlayerClass, $"g{i}", weapon,
            new Vector3(-30 + 20 * i, 0, 40), 180, CharacterFlags.NotInitiallyPresent, CharacterTeam.Syndicate)
        {
            MeleeId = 39, CombatId = 0, Scripts = CharacterScripts.None,
            AmmoPercentage = weapon.Length > 0 ? 100u : 0u, SpareClips = weapon.Length > 0 ? 3 : 0,
        }).ToList();
        string main = string.Concat(guards.Select(g => $"ai2_spawn {g.Name}\n")) + before + "chr_invincible 0 1\n" +
                      string.Concat(guards.Select(g => $"ai2_attack {g.Name} 0\n")) + after;
        return LevelWorlds.Data(new[] { $"func void main(void)\n{{\n{main}}}" },
            placements: new[] { LevelWorlds.Player() }.Concat(guards).ToList(), armory: armory, sounds: sounds, gameSounds: gameSounds,
            text: text, combatProfiles: new Dictionary<int, CombatProfile> { [0] = CombatProfile.BuiltIn },
            meleeProfiles: new Dictionary<int, MeleeProfile> { [39] = profile ?? Brawl }, difficultyColumns: difficultyColumns, setups: setups);
    }
}
