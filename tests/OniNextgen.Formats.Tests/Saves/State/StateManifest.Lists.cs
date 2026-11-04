using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Saves.State;

internal static partial class StateManifest
{
    static StateManifest() => PendingTypes[typeof(LevelWorld)] = "the slice: everything hangs off the world";
}
