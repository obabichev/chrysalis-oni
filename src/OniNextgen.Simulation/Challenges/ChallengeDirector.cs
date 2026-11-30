using OniNextgen.Scripting;

namespace OniNextgen.Simulation;

/// <summary>The wave director of a challenge level (challenge spec §2): our own code where a story level runs BSL. Task 6 gives it its rules.</summary>
public sealed class ChallengeDirector(LevelWorld world, ChallengeLevel level) : ILevelSystem
{
    public LevelWorld World { get; } = world;
    public ChallengeLevel Level { get; } = level;

    public void Register(CommandRegistry commands)
    {
    }

    public void Step(LevelPhase phase)
    {
    }

    public void Hash(StateHasher hasher) => hasher.Add(Level.Number);
}
