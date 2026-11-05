using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Saves.State;

internal static partial class StateManifest
{
    private static void Systems()
    {
        foreach (var t in new[] { typeof(CharacterLifecycle), typeof(CharacterOverrides), typeof(TriggerVolumes), typeof(LaserTriggers), typeof(Turrets), typeof(Consoles), typeof(NeutralTalk), typeof(UseAction), typeof(Scenery), typeof(EnvironmentParticles), typeof(TextState), typeof(Cutscene), typeof(CameraDirector), typeof(LevelFlow), typeof(SoundState), typeof(GameSounds) })
            PendingTypes[t] = "Task 8";
    }
}
