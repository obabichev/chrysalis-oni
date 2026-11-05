using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Saves.State;

internal static partial class StateManifest
{
    private static void Particles()
    {
        Elsewhere("the rows: StateTables.ParticleRow", "Particle.Id", "Particle.Class", "Particle.IsSlot");
        Ignore("written by the host, read by nothing in the simulation (R-Flare)", "Particle.FlareVisibility", "Particle.FlareTested", "Particle.FlareNextTest", "Particle.FlareSeen");
        Ignore("wired by the constructors", "ParticleWorld.Library", "ParticleWorld.Level", "ParticleWorld.Fighters", "ParticleWorld.Settings", "ParticleWorld.Environment", "ParticleWorld.Sounds", "ParticleWorld.Noise");
        Ignore("false between ticks", "ParticleWorld._stepping");
        Ignore("a log for developers", "ParticleWorld._warnings");
        LookupOnly["AnimationParticles.Track.Tried"] = "asked Add and Contains only";
        Values[typeof(ParticleHit)] = (typeof(StateCodecs), nameof(StateCodecs.ParticleHit));
    }
}
