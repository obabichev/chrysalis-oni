using Godot;
using OniNextgen.Formats.Domain;
using OniNextgen.Simulation;

namespace OniNextgen.Game;

/// <summary>
/// What a fighter looks like in Play (milestone 4 spec §3.2): its character, posed between the last two ticks (bent
/// toward its aim by its class's aiming screens, milestone 4b); its drawn weapon in the hand. Hits show as particles
/// at the hit point (R-MeleeImpact, R-HealthFlash), not on the mesh.
/// </summary>
public sealed class FighterView
{
    private readonly PowerEffects _powers;
    private readonly MotionBlurView _blur;
    private readonly FighterShadow? _shadow;

    public FighterView(Fighter fighter, CharacterAssets assets, WeaponAssets weapons, Node parent)
    {
        Fighter = fighter;
        Built = CharacterBuilder.Instantiate(assets);
        Built.Root.Name = GodotNames.Of($"{fighter.Name}_{fighter.Id}");
        Poser = new CharacterPoser(fighter.Controller, fighter.Setup.Screens);
        parent.AddChild(Built.Root);
        Weapon = new WeaponView(fighter, weapons, Built);
        _powers = new PowerEffects(fighter, Built, Weapon);
        _blur = new MotionBlurView(fighter, Built, parent);
        _shadow = FighterShadow.Create(fighter, assets, parent);
    }

    public Fighter Fighter { get; }
    public BuiltCharacter Built { get; }
    public CharacterPoser Poser { get; }
    public WeaponView Weapon { get; }

    /// <summary>Call after every world step: the pose of the new tick.</summary>
    public void AfterTick(ICollisionWorld level)
    {
        Poser.Update(Fighter.Controller, Fighter.Aim);
        _shadow?.AfterTick(level);
    }

    /// <summary>After a restore: the pose and the shadow of this tick, with nothing to blend from.</summary>
    public void Snap(ICollisionWorld level)
    {
        Poser.Update(Fighter.Controller, Fighter.Aim);
        Poser.Update(Fighter.Controller, Fighter.Aim);
        _shadow?.AfterTick(level);
    }

    /// <summary>
    /// Places, poses and decorates the character between the previous tick (0) and the last one (1). <paramref name="body"/>:
    /// the whole turn an environment animation gives the body (CharacterOverrides.BodyRotation), else the facing alone; its
    /// head drawn <paramref name="headScale"/> times its size (R-BigHead, <see cref="LevelWorld.HeadScale"/>).
    /// </summary>
    public void Render(float alpha, double delta, Camera3D? camera, bool visible = true, System.Numerics.Quaternion? body = null,
        float headScale = 1)
    {
        var c = Fighter.Controller;
        var feet = OniSpace.ToEngine(c.InterpolatedPosition(alpha));
        Built.Root.Position = new Vector3(feet.X, feet.Y, feet.Z);
        Built.Root.Quaternion = body is { } q ? new Quaternion(q.X, q.Y, q.Z, q.W) : new Quaternion(Vector3.Up, c.InterpolatedFacing(alpha));
        Built.Apply(Poser.Interpolated(alpha), headScale);
        Built.Root.Visible = visible;
        _blur.Render((float)(delta * 60));
        if (visible) _blur.AfterPose();
        Weapon.Render();
        _powers.Render(delta);
        _shadow?.Render(feet.X, feet.Y, feet.Z, visible ? _powers.BodySeen : 0);
    }

    public void Free()
    {
        _shadow?.Free();
        _blur.Free();
        Built.Root.QueueFree();
    }
}
