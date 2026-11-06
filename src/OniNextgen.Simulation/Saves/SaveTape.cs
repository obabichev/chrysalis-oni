using OniNextgen.Formats.Domain;

namespace OniNextgen.Simulation;

/// <summary>
/// Spec §8.5: what a stretch of a check's run fed the world, so a restored world can be given the same. Each world tick's
/// input as <see cref="LevelWorld.Step"/> found it (with the host's physics frame it ran in: a skip runs many ticks in one
/// frame, and the replay keeps them so), the host camera's follow pose the tick found (the host reports it every rendered frame,
/// <see cref="CameraDirector.ReportFollowPose"/>: an input too, and saved), and every change the harness made to the world
/// directly (<see cref="HarnessActions"/>).
/// Only a check sets <see cref="LevelWorld.Tape"/>; no save holds a tape.
/// </summary>
public sealed class SaveTape
{
    private readonly List<(int Tick, int Frame, PlayerInput Input)> _inputs = new();
    private readonly List<CameraPose> _follows = new();
    private readonly List<HarnessAction> _actions = new();

    /// <summary>The host's physics frame now: set by the host before each frame's ticks.</summary>
    public int Frame { get; set; }

    /// <summary>Her input for the tick about to run (the first line of <see cref="LevelWorld.Step"/>).</summary>
    public void Record(int tick, PlayerInput input, CameraPose follow = default)
    {
        _inputs.Add((tick, Frame, input));
        _follows.Add(follow);
    }

    /// <summary>A change the harness made to the world, in the order it made them.</summary>
    public void Log(HarnessAction action) => _actions.Add(action);

    public IReadOnlyList<(int Tick, int Frame, PlayerInput Input)> Inputs => _inputs;
    public IReadOnlyList<HarnessAction> Actions => _actions;

    /// <summary>The follow pose each of <see cref="Inputs"/>' ticks found, in the same order.</summary>
    public IReadOnlyList<CameraPose> Follows => _follows;
}
