namespace OniNextgen.Simulation;

/// <summary>
/// A story choice the scripts make in one level and read in a later one (<c>killed_griffen</c> in level 18,
/// <c>did_kill_griffen</c> in level 19; spec issue 8): it outlives the level, so it is kept with the game (a story game's
/// save slot), not with a level's world; 0 when never set.
/// </summary>
public interface IStoryFlags
{
    int StoryFlag(string name);

    void SetStoryFlag(string name, int value);
}
