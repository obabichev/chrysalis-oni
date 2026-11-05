using System.Reflection;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Saves.State;

internal static partial class StateManifest
{
    private static Type Nested(Type outer, string name) => outer.GetNestedType(name, BindingFlags.NonPublic | BindingFlags.Public) ?? throw new InvalidOperationException($"{outer.Name} has no {name}");

    private static void Systems()
    {
        Ignore("wiring the constructors make", "CameraDirector._world", "CharacterLifecycle.world", "CharacterOverrides._world", "Consoles._world", "Cutscene._world",
            "EnvironmentParticles._world", "LaserTriggers._world", "LevelFlow._world", "Scenery._world", "Scenery._pieces", "SoundState._world", "TriggerVolumes._world",
            "Turrets._world", "UseAction._world");
        Ignore("level data: the constructors make the same", "CorpseRing.Slots", "LaserTriggerState.Trigger", "LaserTriggerState.Transform", "TriggerVolumeState.Object",
            "TurretState.Turret", "Scenery._glass", "GameSounds._assigned", "ConsoleState.Console");
        Ignore("derived from the volume's record by the constructor", "TriggerVolumeState._toLocal", "TriggerVolumeState.BoxToWorld");
        Ignore("the constructor links it from the record's parent id", "TriggerVolumeState.Parent");
        Ignore("empty between ticks: every volume's pass ends with RunCalls, and trigvolume_trigger runs them before it returns", "TriggerVolumes._calls");
        Ignore("per tick: Step copies the saved _cut into it in the Camera phase, only the host reads it, and it blends to nothing after a restore",
            "CameraDirector.CutThisTick");
        Elsewhere("made by the constructor from the level's data, or for an object's particle by EnvironmentParticles.VisitOwned (a copy of Add's expression): compared, so a drift in Add fails a test",
            "EnvironmentParticle.Tag", "EnvironmentParticle.ClassName", "EnvironmentParticle.DecalScale", "EnvironmentParticle.CreatedAtStart", "EnvironmentParticle.Local",
            "EnvironmentParticle.Owner");
        Ignore("a change counter the host compares with the version it applied last: the reader moves it so every shade is applied again (spec §3)", "Scenery.ShadeVersion");
        Ignore("the host's output for the tick just stepped: a restored world starts with none (SoundState.VisitState clears what its constructors cued)", "SoundState._cues");
        Ignore("the sound player's: Task 9 links the neutral's and the player's drivers (LINK section)", "NeutralTalk.Session.NeutralDriver", "NeutralTalk.Session.PlayerDriver");

        Elsewhere("a constructor argument: made by CharacterOverride.Item from the character the map's value codec reads", "CharacterOverride.Character");
        Elsewhere("constructor arguments: made by FilmPlayer.Item from the film's name, the mode and the glide's length", "FilmPlayer.Film", "FilmPlayer.Mode", "FilmPlayer.InterpTicks");
        Elsewhere("a constructor argument: made by ObjectAnimationPlayer.Item from the animation's name", "ObjectAnimationPlayer.Animation");
        Elsewhere("a constructor argument: made by SceneryInstance.Item from the object's place in the level's list", "SceneryInstance.Object");

        InlinedIn[typeof(ConsoleState)] = typeof(Consoles);
        InlinedIn[Nested(typeof(Consoles), "ConsoleUse")] = typeof(Consoles);
        InlinedIn[Nested(typeof(NeutralTalk), "Memory")] = typeof(NeutralTalk);
        InlinedIn[Nested(typeof(NeutralTalk), "Session")] = typeof(NeutralTalk);
        InlinedIn[Nested(typeof(Cutscene), "Insert")] = typeof(Cutscene);

        Values[typeof(Checkpoint)] = (typeof(StateCodecs), nameof(StateCodecs.Checkpoint));
        Values[typeof(WeaponSlot)] = (typeof(StateCodecs), nameof(StateCodecs.Slot));
        Values[typeof(ModalScreen)] = (typeof(StateCodecs), nameof(StateCodecs.Modal));
        Values[typeof(ShownText)] = (typeof(StateCodecs), nameof(StateCodecs.Shown));
        Values[typeof(ScriptAmbient)] = (typeof(StateCodecs), nameof(StateCodecs.Ambient));
        Values[typeof(SoundEvent)] = (typeof(StateCodecs), nameof(StateCodecs.SoundEvent));
        Values[typeof(SoundCue)] = (typeof(StateCodecs), nameof(StateCodecs.Cue));
        Values[typeof(UsePrompt)] = (typeof(StateCodecs), nameof(StateCodecs.UsePrompt));

        LookupOnly["GameSounds._tracks"] = "looked up by fighter; the stale ones are removed in an order-independent loop";
        LookupOnly["GameSounds._humming"] = "looked up by laser; Resync walks the laser list";
        LookupOnly["GameSounds._turretHum"] = "looked up by turret; Resync walks the turret list";
        LookupOnly["NeutralTalk._memory"] = "looked up by character; the hash sorts it by index";
        LookupOnly["NeutralTalk._assigned"] = "looked up by character; the hash sorts it by index";
        LookupOnly["Scenery._hiddenGroups"] = "asked Contains, Add and Remove; the hash sorts it";
        LookupOnly["Scenery._groupShades"] = "looked up by group; the host applies every shade, in any order";
        LookupOnly["TextState._shown"] = "looked up by name; the hash sorts it";
        LookupOnly["TextState._flashing"] = "looked up by name; the hash sorts it";
        LookupOnly["TriggerVolumes._inside"] = "looked up by fighter; ForgetVolume removes from every list in any order; the hash sorts it";
    }
}
