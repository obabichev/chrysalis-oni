using System.Numerics;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>The immutable records of the state, field by field. Each reads every field of its type (the field guard checks) and returns a new one in the reader.</summary>
public static partial class StateCodecs
{
    public static FogState Fog(IStateVisitor v, FogState f)
    {
        var color = v.Vec3(f.Color);
        float start = v.Float(f.Start), end = v.Float(f.End);
        return new FogState(color, start, end, v.Float(f.FarClip));
    }

    public static CharacterScripts Scripts(IStateVisitor v, CharacterScripts? s)
    {
        string S(string? x) => v.Str(x) ?? "";
        return new CharacterScripts(S(s?.Spawn), S(s?.Die), S(s?.Combat), S(s?.Alarm), S(s?.Hurt), S(s?.Defeated), S(s?.OutOfAmmo), S(s?.NoPath));
    }

    public static MovementIntent Move(IStateVisitor v, MovementIntent m)
    {
        var direction = v.Vec2(m.Direction);
        bool walk = v.Bool(m.Walk), sprint = v.Bool(m.Sprint), jump = v.Bool(m.Jump), crouch = v.Bool(m.Crouch);
        var face = v.OptVec2(m.Face);
        bool mouse = v.Bool(m.MouseTurn), free = v.Bool(m.FreeMove), anySide = v.Bool(m.AnySideStart);
        return new MovementIntent(direction, walk, sprint, jump, crouch, face, mouse, free, anySide);
    }

    public static CombatIntent Intent(IStateVisitor v, CombatIntent i)
    {
        var move = Move(v, i.Move);
        bool punch = v.Bool(i.Punch), kick = v.Bool(i.Kick);
        var target = v.Fighter(i.Target);
        bool guard = v.Bool(i.Guard), fire = v.Bool(i.Fire), alt = v.Bool(i.AltFire), reload = v.Bool(i.Reload), pickUp = v.Bool(i.PickUp),
            holster = v.Bool(i.Holster), drop = v.Bool(i.Drop);
        var aim = v.OptVec3(i.AimPoint);
        bool use = v.Bool(i.Use), hypo = v.Bool(i.Hypo), taunt = v.Bool(i.Taunt);
        return new CombatIntent(move, punch, kick, target, guard, fire, alt, reload, pickUp, holster, drop, aim, use, hypo, taunt);
    }

    public static AimRay Ray(IStateVisitor v, AimRay r)
    {
        var origin = v.Vec3(r.Origin);
        return new AimRay(origin, v.Vec3(r.Direction));
    }

    public static PlayerInput Input(IStateVisitor v, PlayerInput i)
    {
        float forward = v.Float(i.Forward), right = v.Float(i.Right), yaw = v.Float(i.CameraYaw);
        bool walk = v.Bool(i.Walk), sprint = v.Bool(i.Sprint), jump = v.Bool(i.Jump), crouch = v.Bool(i.Crouch), punch = v.Bool(i.Punch), kick = v.Bool(i.Kick),
            fire = v.Bool(i.Fire), alt = v.Bool(i.AltFire), reload = v.Bool(i.Reload), swap = v.Bool(i.Swap), drop = v.Bool(i.DropWeapon);
        var aim = v.Opt(i.Aim, Ray);
        bool use = v.Bool(i.Use), hypo = v.Bool(i.Hypo), face = v.Bool(i.FaceCamera), block = v.Bool(i.Block), look = v.Bool(i.LookMode), mouse = v.Bool(i.MouseTurn);
        return new PlayerInput(forward, right, yaw, walk, sprint, jump, crouch, punch, kick, fire, alt, reload, swap, drop, aim, use, hypo, face, block, look, mouse);
    }

    public static CollisionMove Moved(IStateVisitor v, CollisionMove m)
    {
        var at = v.Vec3(m.Position);
        bool wall = v.Bool(m.HitWall), ceiling = v.Bool(m.HitCeiling), floor = v.Bool(m.HitFloor);
        return new CollisionMove(at, wall, ceiling, floor);
    }

    public static CharacterShape Shape(IStateVisitor v, CharacterShape s)
    {
        float radius = v.Float(s.Radius), bottom = v.Float(s.Bottom);
        return new CharacterShape(radius, bottom, v.Float(s.Top));
    }

    public static AttackPress Press(IStateVisitor v, AttackPress p)
    {
        bool kick = v.Bool(p.Kick);
        var direction = v.Enum(p.Direction);
        bool crouch = v.Bool(p.Crouch);
        return new AttackPress(kick, direction, crouch, v.Int(p.Tick));
    }

    public static WeaponTick Fired(IStateVisitor v, WeaponTick t)
    {
        int shots = v.Int(t.Shots), ammo = v.Int(t.AmmoUsed);
        bool started = v.Bool(t.StartedFiring), stopped = v.Bool(t.StoppedFiring), dry = v.Bool(t.Dry);
        return new WeaponTick(shots, ammo, started, stopped, dry, v.Int(t.Mode));
    }

    public static AimAngles Aim(IStateVisitor v, AimAngles a)
    {
        float yaw = v.Float(a.Yaw);
        return new AimAngles(yaw, v.Float(a.Pitch));
    }

    public static AiNoise Noise(IStateVisitor v, AiNoise n)
    {
        var type = v.Enum(n.Type);
        var at = v.Vec3(n.Position);
        float radius = v.Float(n.Radius);
        var cause = v.Fighter(n.Cause);
        var victim = v.Fighter(n.Victim);
        int tick = v.Int(n.Tick);
        return new AiNoise(type, at, radius, cause, victim, tick, v.Enum(n.Source));
    }

    public static Sphere Ball(IStateVisitor v, Sphere s)
    {
        var center = v.Vec3(s.Center);
        return new Sphere(center, v.Float(s.Radius));
    }
}
