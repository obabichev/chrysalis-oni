using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Saves.State;

internal static partial class StateManifest
{
    private static void Ai()
    {
        foreach (var t in new[] { typeof(MeleeTokens), typeof(ScriptedBrain), typeof(ScriptedBrains), typeof(SparringBrain), typeof(AiBrain), typeof(MeleeBrain), typeof(GunBrain), typeof(DelegateBrain), typeof(IdleBrain), typeof(PathFollower), typeof(NavMover), typeof(NavSystem), typeof(AiSystem) })
            PendingTypes[t] = "Task 7";
    }
}
