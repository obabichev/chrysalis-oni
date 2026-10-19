using Godot;
using OniNextgen.Simulation;

namespace OniNextgen.Game;

/// <summary>
/// A fighter's drawn weapon (milestone 4b spec §3.4, R-Grip): its mesh is a child of the character's weapon-hand fist
/// node with the identity grip, so it follows the pose the view shows (interpolated, with the body scale). Holstered
/// weapons are not drawn (spec §7.3); a weapon without a mesh draws nothing. The mesh is freed with the character.
/// </summary>
public sealed class WeaponView
{
    private readonly WeaponAssets _assets;
    private readonly BuiltCharacter _character;
    private readonly MeshInstance3D _mesh = new() { Name = "Weapon", CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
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

    /// <summary>Shows the weapon in her hand while it is drawn: the mesh follows the weapon and the hand it is held in.</summary>
    public void Render()
    {
        if (Fighter.Weapon is not { } weapon || Fighter.Holstered)
        {
            _mesh.Visible = false;
            return;
        }
        if (weapon != _shown)
        {
            _shown = weapon;
            _mesh.Mesh = _assets.MeshOf(weapon.Class);
        }
        var hand = _character.Parts[Fighter.HandBone];
        if (_mesh.GetParent() != hand) _mesh.Reparent(hand, keepGlobalTransform: false);
        _mesh.Transform = Transform3D.Identity;
        _mesh.Visible = _mesh.Mesh is not null;
    }
}
