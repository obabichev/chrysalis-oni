using OniNextgen.Formats.Templates;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Saves.State;

internal static partial class StateManifest
{
    private static void Ai()
    {
        foreach (var t in new[] { typeof(MeleeBrain), typeof(GunBrain) })
            Static[t] = "never in a story world: StateTables.BrainKind refuses it";
        foreach (var t in new[]
                 {
                     typeof(AiCallouts), typeof(AiTimers), typeof(AiProfile), typeof(MeleeKit), typeof(CompiledMove), typeof(MeleeSettings), typeof(GunSettings),
                     typeof(SparringSettings), Nested(typeof(SparringBrain), "Plan"), typeof(NavGraph), typeof(NavLocator), typeof(NavPlanner), typeof(RoomGridSearch), typeof(NavSoundField),
                     typeof(MeleeGround), typeof(StaticNavOverlay),
                 })
            Static[t] = "data or scratch made by constructors, unchanged by a load";
        StaticKeys[typeof(CompiledTechnique)] = o => ((CompiledTechnique)o) is var t ? $"{t.List} {t.Index} {t.Name}" : "";

        Ignore("a debug note for the fight sweep's triage: only the sweep reads it, the simulation asks ContainsKey before adding a note", "ScriptedBrains._pathErrorWhy");
        Ignore("wiring the constructors make", "ScriptedBrains._world", "ScriptedBrain._world", "AiSystem._world", "NavSystem._world", "NavMover._world", "NavMover._self", "NavMover._ground",
            "GunAi.World", "MeleeAi.Ground", "MeleeAi.Tokens", "PathFollower._flags");
        Ignore("set where the mover is made (init only): AIs' movers open Manual doors and wait at any linked door, the walk harness's player's do neither", "NavMover.OpensManualDoors", "NavMover.IgnoresOtherFloorDoors");
        Ignore("the constructor derives it from the class's moves, which do not change", "ScriptedBrain._panicAnimations");
        Ignore("the constructor makes it from the placement and the class; the same in any world of this level", "AiBrain.Profile", "AiBrain.Callouts", "AiBrain._timers", "AiKnowledge._timers",
            "AiKnowledge._omniscient", "AiAlert._minimum", "AiAlert._timers", "MeleeAi.Kit", "MeleeAi.Settings", "GunAi.Settings", "SparringBrain.Settings", "FireDodge.ai");
        Ignore("a cache by moves: Options fills it again with the same plans", "SparringBrain._options");
        Ignore("derived from the level's data by the constructor", "NavSystem.Graph", "NavSystem.Locator", "NavSystem.Planner", "NavSystem.Search", "NavSystem.Available",
            "NavSystem.PieceFootprint.Piece", "NavSystem.PieceFootprint.Room", "NavSystem.PieceFootprint.Cells", "NavSystem._seals");
        Ignore("a warn-once flag: a repeated warning goes to the debug log, never to the simulation", "NavSystem._warned");
        // AiSystem.SoundField's first line: _fieldsTick != Tick clears the cache and recomputes _acuity, and no save is inside a tick.
        Ignore("per tick: valid only within the tick it was filled in, recomputed from noises and doors at the first use in the next", "AiSystem._fields", "AiSystem._fieldsTick", "AiSystem._acuity");

        Elsewhere("shared: ScriptedBrain._gunRandom, or SparringBrain._random", "GunAi._random", "GunSearch.random", "FireDodge.random");
        Elsewhere("its own generator, filled in place by v.Rng; a primary-constructor capture, so the guard cannot see an assignment. Compared", "BossMoves.random");
        Elsewhere("the constructor: ScriptedBrain's character", "ScriptedBrain.Character");
        Elsewhere("a constructor argument: made by PathFollower.Item from StateCodecs.Path", "PathFollower.Path");
        Elsewhere("constructor arguments: made by AiContact.Item", "AiContact.Character", "AiContact.FirstPostedAt");

        InlinedIn[Nested(typeof(MeleeTokens), "Fight")] = typeof(MeleeTokens);
        InlinedIn[Nested(typeof(MeleeTokens), "Entry")] = typeof(MeleeTokens);
        InlinedIn[Nested(typeof(NavSystem), "PieceFootprint")] = typeof(NavSystem);
        Values[Nested(typeof(NavSystem), "Request")] = (typeof(NavSystem), "RequestState");
        Values[Nested(typeof(NavSystem), "CellStamp")] = (typeof(NavSystem), "StampState");
        Values[typeof(NavRoute)] = (typeof(StateCodecs), nameof(StateCodecs.Route));
        Values[typeof(NavLeg)] = (typeof(StateCodecs), nameof(StateCodecs.Leg));
        Values[typeof(PatrolPath)] = (typeof(StateCodecs), nameof(StateCodecs.Path));
        Values[typeof(PathPoint)] = (typeof(StateCodecs), nameof(StateCodecs.Point));
        // Job and Current.Path are one object until a Retarget; by value they come back as copies, and nothing asks whether they are the same.
        CopiedByValue.Add(typeof(PatrolPath));
        // A path's points with it: a level's path is shared by every character on it in the original, and read-only (PathFollower.Retarget makes a new list).
        CopiedByValue.Add(typeof(List<PathPoint>));
        CopiedByValue.Add(typeof(PathPoint[]));
        // An immutable record every character without scripts of its own shares (CharacterScripts.None): LevelWorld._characters holds it by value.
        CopiedByValue.Add(typeof(OniNextgen.Formats.Templates.CharacterScripts));
        // An attack part of level data: two hits by one part in a tick share it, and StateCodecs.Part brings each back as its own copy. Only its values are read.
        CopiedByValue.Add(typeof(TramAttack));

        LookupOnly["ScriptedBrains._claims"] = "looked up; its loops only remove, and the hash sorts it";
        LookupOnly["ScriptedBrains._onPlayer"] = "looked up by shooter";
        LookupOnly["UnimportantCounter._runs"] = "looked up by cause; the hash sorts it";
        LookupOnly["MeleeTokens._entries"] = "looked up by attacker; Step walks the sorted fights";
        LookupOnly["GunSearch._runRolled"] = "asked Add only; the hash sorts it";
        LookupOnly["FireDodge._alerted"] = "asked Add and IntersectWith, neither by order; the hash sorts it";
        LookupOnly["NavSystem._hints"] = "looked up by fighter; the hash sorts it";
        LookupOnly["NavSystem._shunned"] = "looked up by fighter; the hash sorts it";
        LookupOnly["NavSystem._targets"] = "looked up by fighter; the hash sorts it";
        LookupOnly["NavSystem._plans"] = "looked up by fighter";
        LookupOnly["NavSystem._patched"] = "looked up by room; Patch adds and removes; rebuilt by NavSystem.VisitState";
    }
}
