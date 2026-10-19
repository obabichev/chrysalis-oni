using Godot;
using OniNextgen.Formats.Domain;
using OniNextgen.Simulation;

namespace OniNextgen.Game;

/// <summary>
/// What a fighter looks like in Play (milestone 4 spec §3.2): its character, posed between the last two ticks (bent
/// toward its aim by its class's aiming screens, milestone 4b); its drawn weapon in the hand; a health bar above its
/// head; a short flash when it is hit or shot (red), blocks (blue) or takes throw damage (white).
/// </summary>
public sealed class FighterView
{
    /// <summary>The health bar's width and height (metres) and how far above the feet it floats, times the body size.</summary>
    public const float BarWidth = 0.8f, BarHeight = 0.07f, BarAbove = 2.05f;

    /// <summary>How long a hit flash lasts (seconds).</summary>
    public const double FlashSeconds = 0.15;

    private static readonly StandardMaterial3D HitFlash = Flash(new Color(1, 0.15f, 0.1f, 0.55f));
    private static readonly StandardMaterial3D BlockFlash = Flash(new Color(0.3f, 0.5f, 1, 0.5f));
    private static readonly StandardMaterial3D ThrowFlash = Flash(new Color(1, 1, 1, 0.45f));

    private readonly Node3D _bar = new() { Name = "HealthBar" };
    private readonly MeshInstance3D _fill;
    private readonly StandardMaterial3D _fillMaterial;
    private HitEvent? _seen;
    private ShotEvent? _seenShot;
    private double _flash;

    public FighterView(Fighter fighter, CharacterAssets assets, WeaponAssets weapons, Node parent)
    {
        Fighter = fighter;
        Built = CharacterBuilder.Instantiate(assets);
        Built.Root.Name = $"{fighter.Name}_{fighter.Id}";
        Poser = new CharacterPoser(fighter.Controller, fighter.Setup.Screens);
        parent.AddChild(Built.Root);
        Weapon = new WeaponView(fighter, weapons, Built);
        _bar.AddChild(Quad(BarWidth + 0.04f, BarHeight + 0.04f, Bar(new Color(0, 0, 0, 1), 0), "Back"));
        _fillMaterial = Bar(Colors.Green, 1);
        _fill = Quad(BarWidth, BarHeight, _fillMaterial, "Fill");
        _bar.AddChild(_fill);
        parent.AddChild(_bar);
    }

    public Fighter Fighter { get; }
    public BuiltCharacter Built { get; }
    public CharacterPoser Poser { get; }
    public WeaponView Weapon { get; }

    /// <summary>Call after every world step: the pose of the new tick, and a flash when a new hit or shot landed on this fighter.</summary>
    public void AfterTick()
    {
        Poser.Update(Fighter.Controller, Fighter.Aim);
        if (Fighter.LastHit is { } hit && !ReferenceEquals(hit, _seen) && hit.Victim == Fighter)
        {
            _seen = hit;
            _flash = FlashSeconds;
            var flash = hit.Outcome switch { HitOutcome.Blocked => BlockFlash, HitOutcome.Thrown => ThrowFlash, _ => HitFlash };
            foreach (var mesh in Built.Instances) mesh.MaterialOverlay = flash;
        }
        // Being shot is not a melee hit event (plan ruling): the flash reads the shot too.
        if (Fighter.LastShot is { } shot && !ReferenceEquals(shot, _seenShot) && shot.Victim == Fighter)
        {
            _seenShot = shot;
            _flash = FlashSeconds;
            foreach (var mesh in Built.Instances) mesh.MaterialOverlay = HitFlash;
        }
    }

    /// <summary>Places, poses and decorates the character between the previous tick (0) and the last one (1).</summary>
    public void Render(float alpha, double delta, Camera3D? camera, bool visible = true)
    {
        var c = Fighter.Controller;
        var feet = OniSpace.ToEngine(c.InterpolatedPosition(alpha));
        Built.Root.Position = new Vector3(feet.X, feet.Y, feet.Z);
        Built.Root.Quaternion = new Quaternion(Vector3.Up, c.InterpolatedFacing(alpha));
        Built.Apply(Poser.Interpolated(alpha));
        Built.Root.Visible = visible;
        Weapon.Render();
        if (_flash > 0 && (_flash -= delta) <= 0)
            foreach (var mesh in Built.Instances) mesh.MaterialOverlay = null;

        float fraction = Fighter.MaxHealth > 0 ? Mathf.Clamp(Fighter.Health / (float)Fighter.MaxHealth, 0, 1) : 0;
        _bar.Visible = visible && Fighter.Alive && camera is not null;
        if (camera is null) return;
        // The bar faces the camera: its quads lie in the camera's plane, the fill shrinks toward the left end.
        _bar.GlobalTransform = new Transform3D(camera.GlobalBasis,
            Built.Root.Position + new Vector3(0, BarAbove * Fighter.Controller.Settings.BodyScale, 0));
        _fill.Scale = new Vector3(Mathf.Max(fraction, 0.001f), 1, 1);
        _fill.Position = new Vector3(-(1 - fraction) * BarWidth / 2, 0, 0.001f);
        _fillMaterial.AlbedoColor = new Color(1 - fraction, 0.2f + 0.6f * fraction, 0.15f);
    }

    public void Free()
    {
        Built.Root.QueueFree();
        _bar.QueueFree();
    }

    private static MeshInstance3D Quad(float width, float height, Material material, string name) => new()
    {
        Name = name,
        Mesh = new QuadMesh { Size = new Vector2(width, height) },
        MaterialOverride = material,
        CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
    };

    private static StandardMaterial3D Bar(Color color, int priority) => new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        AlbedoColor = color,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,   // so the render priority puts the fill over the back
        NoDepthTest = true,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        RenderPriority = priority,
    };

    private static StandardMaterial3D Flash(Color color) => new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        AlbedoColor = color,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        BlendMode = BaseMaterial3D.BlendModeEnum.Add,
    };
}
