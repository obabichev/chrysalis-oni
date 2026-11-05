using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Saves.State;

internal static partial class StateManifest
{
    private static void Fighters()
    {
        foreach (var t in new[] { typeof(Weapon), typeof(WorldItem), typeof(HitTest), typeof(HitEvent), typeof(ShotEvent), typeof(ItemEvent), typeof(CharacterEvent) })
            PendingTypes[t] = "Task 5";
    }
}
