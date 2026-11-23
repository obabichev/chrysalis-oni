using Godot;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Simulation;
using OniNextgen.Simulation.Presentation;
using OniVector3 = System.Numerics.Vector3;

namespace OniNextgen.Game;

/// <summary>
/// The blob under a character (ONCC 0x28–0x43, characters.md "Shadow"): the class's texture, sized and faded by the height
/// above the floor (<see cref="CharacterShadow"/>). A Godot decal: a box around the floor point that paints the level's
/// geometry only (<see cref="ReceiverLayer"/>), so it has no mesh of its own to z-fight, lies on every step it covers and is cut at a
/// ledge deeper than the box; its normal fade keeps it off walls and stair risers. It costs one clustered decal per character
/// near the camera and, in the air only, one downward ray per tick. Hidden with the body, gone under a phase cloak and by <c>chr_shadow</c>.
/// </summary>
public sealed class FighterShadow
{
    /// <summary>The render layer the shadow paints: the level's meshes and objects are on it too, characters and items are not.</summary>
    public const uint ReceiverLayer = 2;

    /// <summary>Half the height of the decal's box in units: enough for a step's height either side of the feet.</summary>
    private const float BoxHalfHeight = 3;

    /// <summary>
    /// Surface tilt the decal's normal fade allows, on Godot's scale (dot(normal, up) × 0.5 + 0.5): nothing up to a
    /// slope of about 66°, walls included; full strength on flat floors, about 90 % on a 30° ramp.
    /// </summary>
    private const float NormalFade = 0.7f;

    /// <summary>Beyond this many metres from the camera the shadow fades out over the next <see cref="FadeLength"/>.</summary>
    private const float FadeBegin = 60, FadeLength = 15;

    /// <summary>
    /// The data's alpha is a blend in display space (the original had no other); a decal blends in linear space, so its alpha
    /// is (1 − a)^gamma's complement, or the blob would darken the floor about half as much as the data says.
    /// </summary>
    private const float DisplayGamma = 2.2f;

    private readonly Fighter _fighter;
    private readonly Decal _decal;
    private readonly OnccShadow _data;
    private float _floorY, _height;
    private bool _overFloor = true;
    private float _size = -1;

    private FighterShadow(Fighter fighter, Decal decal, OnccShadow data)
    {
        _fighter = fighter;
        _decal = decal;
        _data = data;
    }

    /// <summary>The fighter's shadow under <paramref name="parent"/>; null for a class with no shadow texture.</summary>
    public static FighterShadow? Create(Fighter fighter, CharacterAssets assets, Node parent)
    {
        var character = assets.Character;
        if (character.ShadowTexture is null || CharacterShadow.At(character.Shadow, 0) is null) return null;
        var decal = new Decal
        {
            Name = GodotNames.Of("Shadow"), TextureAlbedo = assets.ShadowTexture, CullMask = ReceiverLayer, NormalFade = NormalFade,
            DistanceFadeEnabled = true, DistanceFadeBegin = FadeBegin, DistanceFadeLength = FadeLength, Visible = false,
        };
        parent.AddChild(decal);
        return new FighterShadow(fighter, decal, character.Shadow);
    }

    /// <summary>Finds the floor once per tick: under a character on the floor it is at the feet; in the air, by a ray.</summary>
    public void AfterTick(ICollisionWorld level)
    {
        var c = _fighter.Controller;
        if (c.OnFloor)
        {
            _overFloor = true;
            _height = 0;
            return;
        }
        var feet = c.Position;
        var hit = level.Cast(feet + new OniVector3(0, 1, 0), feet - new OniVector3(0, _data.MaxHeight, 0));
        _overFloor = hit is { Normal.Y: >= GodotCollisionWorld.FloorNormalY };
        if (hit is not { } floor) return;
        _floorY = floor.Point.Y * OniSpace.Scale;
        _height = feet.Y - floor.Point.Y;
    }

    /// <param name="x">The feet this frame, in metres (also <paramref name="y"/>, <paramref name="z"/>).</param>
    /// <param name="seen">How much of the body shows, 0–1: the alpha's multiplier.</param>
    public void Render(float x, float y, float z, float seen)
    {
        var shadow = _overFloor && seen > 0 && !_fighter.ShadowOff ? CharacterShadow.At(_data, _height) : null;
        _decal.Visible = shadow is not null;
        if (shadow is not { } s) return;
        _decal.Position = new Vector3(x, _fighter.Controller.OnFloor ? y : _floorY, z);
        if (s.Size != _size)
        {
            _size = s.Size;
            float side = 2 * s.Size * OniSpace.Scale;
            _decal.Size = new Vector3(side, 2 * BoxHalfHeight * OniSpace.Scale, side);
        }
        _decal.Modulate = new Color(1, 1, 1, 1 - Mathf.Pow(1 - s.Alpha * seen, DisplayGamma));
    }

    public void Free() => _decal.QueueFree();
}
