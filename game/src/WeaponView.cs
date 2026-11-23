using Godot;
using OniNextgen.Simulation;

namespace OniNextgen.Game;

/// <summary>
/// A fighter's drawn weapon (milestone 4b spec §3.4, R-Grip): its mesh is a child of the character's weapon-hand fist
/// node with the identity grip, so it follows the pose the view shows (interpolated, with the body scale). Holstered
/// weapons are not drawn (spec §7.3, the user's choice) unless <see cref="ShowHolstered"/> (R-HolsterView, setting
/// <c>[video] show_holstered_weapons</c>): then a pistol hangs at the right hip (pelvis), barrel down, and a rifle is
/// slung diagonally across the back (chest), at offsets chosen by eye (the data has none, weapons.md §2.2). A weapon
/// without a mesh draws nothing. The mesh is freed with the character.
/// </summary>
public sealed class WeaponView
{
    private readonly WeaponAssets _assets;
    private readonly BuiltCharacter _character;
    private readonly MeshInstance3D _mesh = new() { Name = GodotNames.Of("Weapon"), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
    private Weapon? _shown;

    public WeaponView(Fighter fighter, WeaponAssets assets, BuiltCharacter character)
    {
        Fighter = fighter;
        _assets = assets;
        _character = character;
        _mesh.Visible = false;
        character.Parts[0].AddChild(_mesh);
    }

    public Fighter Fighter { get; }

    /// <summary>How far the weapon fades with its character (R-Cloak; 0 solid, 1 gone).</summary>
    public float Fade { set => _mesh.Transparency = value; }

    /// <summary>R-HolsterView: draw holstered weapons on the body (off: hidden, as decided in milestone 4b).</summary>
    public static bool ShowHolstered { get; set; }

    /// <summary>Body parts the holstered weapons hang on (docs/formats/bodies.md: 0 pelvis, 8 chest).</summary>
    private const int PelvisPart = 0, ChestPart = 8;

    // Part frames: +X along the bone (up the spine), +Y forward, +Z to the character's left; weapon frames: +X the barrel,
    // +Z the top. Engine units (0.1 per Oni unit), chosen by eye on Konoko.
    private static readonly Transform3D PistolOnHip = new(
        new Basis(new Vector3(-1, 0, 0), new Vector3(0, 0, 1), new Vector3(0, 1, 0)).Rotated(new Vector3(0, 0, 1), 0.2f),
        new Vector3(0.08f, 0.03f, -0.24f));
    private static readonly Transform3D RifleOnBack = new(
        new Basis(new Vector3(1, 0, 0), new Vector3(0, 1, 0), new Vector3(0, 0, 1)).Rotated(new Vector3(0, 1, 0), 0.6f),
        new Vector3(-0.3f, -0.2f, -0.1f));

    /// <summary>The drawn weapon's global transform (engine space, weapon space scaled by 0.1), null when none is shown.</summary>
    public Transform3D? GunTransform => _mesh.Visible && !Fighter.Holstered && _mesh.IsVisibleInTree() ? _mesh.GlobalTransform : null;

    /// <summary>Shows the weapon in her hand while it is drawn: the mesh follows the weapon and the hand it is held in.</summary>
    public void Render()
    {
        if (Fighter.Weapon is not { } weapon || Fighter.Holstered && !ShowHolstered)
        {
            _mesh.Visible = false;
            return;
        }
        if (weapon != _shown)
        {
            _shown = weapon;
            _mesh.Mesh = _assets.MeshOf(weapon.Class);
        }
        bool rifle = weapon.Class.IsRifle;
        var part = _character.Parts[!Fighter.Holstered ? Fighter.HandBone : rifle ? ChestPart : PelvisPart];
        if (_mesh.GetParent() != part) _mesh.Reparent(part, keepGlobalTransform: false);
        _mesh.Transform = !Fighter.Holstered ? Transform3D.Identity : rifle ? RifleOnBack : PistolOnHip;
        _mesh.Visible = _mesh.Mesh is not null;
    }
}
