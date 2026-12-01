using OniNextgen.Scripting;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Saves.State;

// The slice's lines. Tasks 5, 6, 8 and 7, in that order, each edit their own file (StateManifest.Fighters.cs, .Particles.cs, .Systems.cs, .Ai.cs) and remove their own Pending lines here.
internal static partial class StateManifest
{
    static StateManifest()
    {
        Core();
        Fighters();
        Particles();
        Ai();
        Systems();
    }

    private static void Ignore(string reason, params string[] keys)
    {
        foreach (string key in keys) Ignored[key] = reason;
    }

    private static void Elsewhere(string reason, params string[] keys)
    {
        foreach (string key in keys) SavedElsewhere[key] = reason;
    }

    private static void Core()
    {
        Ignore("wiring the constructors make", "FightWatch.world");
        Ignore("the check's tape: only a check sets it, and no save holds it", "LevelWorld.Tape");
        Ignore("derived from the level's bounds and trigger volumes on first use (R-VoidFall), never changed in play", "CharacterLifecycle._voidY");
        foreach (var t in new[]
                 {
                     typeof(LevelData), typeof(LevelWorldOptions), typeof(CombatSettings), typeof(FighterSetup), typeof(MovementSet), typeof(MoveAnimation),
                     typeof(ParticleClass), typeof(ControllerSettings),
                 })
            Static[t] = "level data: made by the loader, never changed in play";
        Static[typeof(ChallengeDirector)] = "never in a story world: only a challenge level (LevelData.Challenge) adds it, and a challenge has no saves (challenge spec §4); its state is in StateHash through Hash";
        Ignore("null in every story world: the challenge director, which no save holds (challenge spec §4)", "LevelWorld._challenge");
        StaticKeys[typeof(FunctionDef)] = o => ((FunctionDef)o).Name;
        StaticKeys[typeof(CommandInfo)] = o => ((CommandInfo)o).Name;

        Ignore("level data or options: the constructors bring them", "LevelWorld.Data", "LevelWorld.Options", "LevelWorld.Difficulty", "CombatWorld.Settings", "CharacterController.Moves",
            "DoorState._blockingFrames", "DoorState.Door", "DoorState.Piece", "DoorState.BoundsMin", "DoorState.BoundsMax", "DoorState.Normal", "PieceSwitch._pieces");
        Ignore("wiring the constructors make", "LevelWorld._eventHandlers", "LevelWorld.Commands", "CombatWorld.Level", "Fighter.World", "AttackControl._fighter",
            "ScriptCharacters._world", "Doors._world", "AiNoiseChannel._world", "PieceSwitch._target", "ScriptEngine.Commands", "ScriptEngine.Variables", "ScriptEngine.Log", "ScriptEngine._functions");
        Ignore("a setting: the host's today, not the save's", "LevelWorld._autoReload", "PlayerBrain.MoveFreelyInFight",
            "Fighter.MeleeBuffer", "LevelWorld._originalMeleeBuffer");
        Ignore("wiring: the film brain is made with it off, the player's with it on", "PlayerBrain.DiagonalRun");
        Ignore("true in any world that exists between ticks", "LevelWorld._started", "ScriptEngine._stepping");
        Ignore("empty between ticks: Think fills and clears it, Act clears it", "CombatWorld._thinking", "CombatWorld._intents");
        Ignore("debug log: never read by the simulation", "LevelWorld.Log", "AiNoiseChannel._recent", "ScriptEngine._warned");
        Ignore("the host's drain queue: a restore fills it with every piece", "PieceSwitch._changed", "PieceSwitch._pending");
        Ignore("rebuilt from the frame's function and each parent's Next: ScriptEngine.ChildBody", "Cursor.Body");
        Ignore("parse results of console lines: written as text beside the function", "ScriptEngine._consoleLines");

        Ignore("the one closure, made by ErrandDriver(): DropPlayerErrand only compares a driver with it, and only a fighter it drives can match", "LevelWorld._errandDriver");
        Ignore("made again by the LINK section", "NeutralTalk.Session.NeutralDriver", "NeutralTalk.Session.PlayerDriver", "CharacterOverride.Driver");
        Elsewhere("the LINK section: LevelWorld.VisitDrivers", "Fighter.Driver");
        Elsewhere("saved in its own section: LevelWorld.Sections", "LevelWorld.Combat", "LevelWorld.Variables", "LevelWorld.Scripts");
        // Walked and compared, not ignored: TriggerVolumes, LaserTriggers and FightWatch have no LevelWorld property, so this list is the only way the guard and the compare reach them.
        Elsewhere("each system is a section of its own: LevelWorld.Sections", "LevelWorld._systems");
        Elsewhere("a system: LevelWorld.Sections visits _systems", "LevelWorld.Turrets", "LevelWorld.Lifecycle", "LevelWorld.Sound", "LevelWorld.GameSounds", "LevelWorld.Consoles", "LevelWorld.Neutrals",
            "LevelWorld.Use", "LevelWorld.Camera", "LevelWorld.Text", "LevelWorld.Cutscene", "LevelWorld.Flow", "LevelWorld.EnvironmentParticles", "LevelWorld.Scenery", "LevelWorld.Doors", "LevelWorld.Nav",
            "LevelWorld.Noise", "LevelWorld.Characters", "LevelWorld.Brains", "LevelWorld.Ai", "LevelWorld.Overrides");
        Ignore("copied from Fighter.NoCollision (saved) before every step", "CharacterController.PassThrough");
        Elsewhere("the rows: StateTables.FighterRow", "Fighter.Id", "Fighter.MaxHealth", "Fighter.Setup", "Fighter.Brain", "CharacterController.Settings");

        InlinedIn[typeof(ScriptTask)] = typeof(ScriptEngine);
        InlinedIn[typeof(Frame)] = typeof(ScriptEngine);
        InlinedIn[typeof(Cursor)] = typeof(ScriptEngine);
        InlinedIn[typeof(PendingCommand)] = typeof(ScriptEngine);
        InlinedIn[typeof(CommandMatch)] = typeof(ScriptEngine);
        InlinedIn[typeof(ScriptEngine.ScheduledCall)] = typeof(ScriptEngine);

        Values[typeof(BslValue)] = (typeof(ScriptStateVisit), nameof(ScriptStateVisit.Bsl));
        Values[typeof(SourcePos)] = (typeof(ScriptStateVisit), nameof(ScriptStateVisit.Pos));
        Values[typeof(ScriptCharacter)] = (typeof(StateTables), "CharacterRow");
        Values[typeof(FogState)] = (typeof(StateCodecs), nameof(StateCodecs.Fog));
        Values[typeof(MovementIntent)] = (typeof(StateCodecs), nameof(StateCodecs.Move));
        Values[typeof(CombatIntent)] = (typeof(StateCodecs), nameof(StateCodecs.Intent));
        Values[typeof(AimRay)] = (typeof(StateCodecs), nameof(StateCodecs.Ray));
        Values[typeof(PlayerInput)] = (typeof(StateCodecs), nameof(StateCodecs.Input));
        Values[typeof(CollisionMove)] = (typeof(StateCodecs), nameof(StateCodecs.Moved));
        Values[typeof(CharacterShape)] = (typeof(StateCodecs), nameof(StateCodecs.Shape));
        Values[typeof(AttackPress)] = (typeof(StateCodecs), nameof(StateCodecs.Press));
        Values[typeof(WeaponTick)] = (typeof(StateCodecs), nameof(StateCodecs.Fired));
        Values[typeof(AimAngles)] = (typeof(StateCodecs), nameof(StateCodecs.Aim));
        Values[typeof(Sphere)] = (typeof(StateCodecs), nameof(StateCodecs.Ball));
        Values[typeof(AiNoise)] = (typeof(StateCodecs), nameof(StateCodecs.Noise));

        LookupOnly["ScriptEngine._globals"] = "looked up by name; ordered when saved";
        LookupOnly["Frame.Locals"] = "looked up by name; ordered when saved";
        LookupOnly["EngineVariables._variables"] = "looked up by name; Names is sorted by its one enumerating reader, StateHash";
        LookupOnly["LevelWorld._characters"] = "looked up by fighter";
        LookupOnly["PieceSwitch._reasons"] = "looked up by key";
        LookupOnly["ScriptCharacters._created"] = "asked Contains only";
        LookupOnly["AiNoiseChannel._halfway"] = "removals and a sorted hash only";
        LookupOnly["AiNoiseChannel._thrown"] = "removals and a sorted hash only";

        GhostFields[typeof(Fighter)] = new[] { "Id", "Team", "Health", "MaxHealth" };
        GhostFields[typeof(WorldItem)] = new[] { "Id", "PowerUp", "Position", "Gone" };
        GhostFields[typeof(Particle)] = new[] { "Id", "Class", "Alive", "Position", "Offset", "Attractor", "DiedTick" };
    }
}
