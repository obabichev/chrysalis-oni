using Godot;
using OniNextgen.Formats.Domain;
using OniNextgen.Simulation;

namespace OniNextgen.Game;

/// <summary>
/// The level's fog and draw distance in Play (docs/formats/environment.md "Fog and draw distance"): every rendered frame
/// the world's <see cref="FogState"/> (what the scripts set: <c>gl_fog_*</c>, <c>gl_fog_start_changeto</c>,
/// <c>gs_farclipplane_set</c>) becomes the world environment's depth fog (<see cref="DepthFog.Look"/>) and the play
/// camera's far plane; nothing is recomputed while it stays the same. The sky is never fogged (the original draws it with
/// fog off), and where nothing is drawn and there is no sky the background is black, the original's clear colour
/// (<see cref="Background"/>). Presentation only: the fog itself is world state (<see cref="LevelWorld.Fog"/>).
/// <see cref="Detach"/> gives the environment and the camera back as they were (the viewer draws without fog).
/// </summary>
public sealed class FogView
{
    /// <summary>The background where there is no sky: the original clears the screen to black.</summary>
    public static readonly Color Background = Colors.Black;

    private readonly Godot.Environment _environment;
    private readonly Camera3D _camera;
    private readonly Color _savedBackground;
    private readonly float _savedFar;
    private FogState? _shown;
    private FogMode _shownMode;
    private float _shownDistance;

    public FogView(Godot.Environment environment, Camera3D camera)
    {
        _environment = environment;
        _camera = camera;
        _savedBackground = environment.BackgroundColor;
        _savedFar = camera.Far;
        environment.BackgroundColor = Background;
    }

    /// <summary>The fog mode (<c>[video] fog</c>, Page Up in Play).</summary>
    public FogMode Mode { get; set; }

    /// <summary>The draw distance × the level's far plane (<c>[video] draw_distance</c>, 1–4; Page Down in Play).</summary>
    public float DrawDistance { get; set; } = 1;

    /// <summary>The look last applied (for the overlay and the logs).</summary>
    public FogLook Look { get; private set; }

    /// <summary>
    /// Applies <paramref name="fog"/> if it, the mode or the draw distance changed since the last call. Play calls it from
    /// the first frame after the level's <c>main</c> has run (as the original, which runs <c>main</c> before drawing);
    /// <paramref name="scripted"/> false (<c>--no-scripts</c>: no script ever sets the level's fog) draws none.
    /// </summary>
    public void Apply(FogState fog, bool scripted = true)
    {
        var mode = scripted ? Mode : FogMode.Off;
        if (_shown == fog && _shownMode == mode && _shownDistance == DrawDistance) return;
        _shown = fog;
        _shownMode = mode;
        _shownDistance = DrawDistance;
        var look = Look = DepthFog.Look(fog, mode, DrawDistance);
        _camera.Far = look.Far * OniSpace.Scale;
        var env = _environment;
        env.FogEnabled = look.Enabled && look.Density > 0;
        if (!env.FogEnabled) return;
        env.FogMode = Godot.Environment.FogModeEnum.Depth;
        env.FogLightColor = new Color(look.Red, look.Green, look.Blue);
        env.FogLightEnergy = 1;
        env.FogSunScatter = 0;
        env.FogAerialPerspective = 0;
        env.FogSkyAffect = 0;
        env.FogHeightDensity = 0;
        env.FogDensity = look.Density;
        env.FogDepthBegin = look.Begin * OniSpace.Scale;
        env.FogDepthEnd = look.End * OniSpace.Scale;
        env.FogDepthCurve = look.Curve;
    }

    /// <summary>Fog off, the background colour and the camera's far plane as they were before.</summary>
    public void Detach()
    {
        _environment.FogEnabled = false;
        _environment.BackgroundColor = _savedBackground;
        _camera.Far = _savedFar;
    }
}
