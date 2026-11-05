using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Saves.State;

internal static partial class StateManifest
{
    private static void Particles()
    {
        foreach (var t in new[] { typeof(ParticleWorld), typeof(Particle), typeof(EmitterState), typeof(AnimationParticles), typeof(DaodanParticles) })
            PendingTypes[t] = "Task 6";
    }
}
