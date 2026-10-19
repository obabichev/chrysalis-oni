using System.Numerics;
using OniNextgen.Formats.Templates;
using A = OniNextgen.Formats.Templates.ParticleActionType;

namespace OniNextgen.Simulation;

/// <summary>
/// The action interpreter (docs/formats/particles.md §3). Parameters arrive in engine units (ticks, radians, units per
/// tick, R-Units); random parameters are drawn at each read (R-Draw). Sounds are kept as names and never played, and
/// DamageEnvironment does nothing until level objects can break (milestone 5).
/// </summary>
internal static class ParticleActions
{
    public static void Run(ParticleWorld w, Particle p, CompiledAction a)
    {
        switch (a.Type)
        {
            case A.AnimateLinear:
                SetFloat(p, a.Out(0), Float(p, a.Out(0)) + Read(w, p, a, 0));
                break;
            case A.AnimateToValue:
            {
                float v = Float(p, a.Out(0)), rate = MathF.Abs(Read(w, p, a, 0)), target = Read(w, p, a, 1);
                SetFloat(p, a.Out(0), v < target ? MathF.Min(v + rate, target) : MathF.Max(v - rate, target));
                break;
            }
            case A.AnimateRandom:
            {
                float min = Read(w, p, a, 0), max = Read(w, p, a, 1), rate = Read(w, p, a, 2);
                // R-AnimateRandom: a jump with probability Rate per tick (every tick from 60 per second up).
                if (w.Random.NextSingle() < rate) SetFloat(p, a.Out(0), min + (max - min) * w.Random.NextSingle());
                break;
            }
            case A.AnimatePingPong:
            {
                float min = Read(w, p, a, 0), max = Read(w, p, a, 1), rate = MathF.Abs(Read(w, p, a, 2));
                bool down = Float(p, a.Out(1)) != 0;
                float v = Float(p, a.Out(0)) + (down ? -rate : rate);
                if (v >= max) (v, down) = (max - (v - max), true);
                if (v <= min) (v, down) = (min + (min - v), false);
                SetFloat(p, a.Out(0), Math.Clamp(v, min, max));
                SetFloat(p, a.Out(1), down ? 1 : 0);
                break;
            }
            case A.AnimateLoop:
            {
                float min = Read(w, p, a, 0), max = Read(w, p, a, 1), rate = Read(w, p, a, 2), span = max - min;
                float v = Float(p, a.Out(0)) + rate;
                if (span > 0 && (v > max || v < min)) v = min + (((v - min) % span) + span) % span;
                SetFloat(p, a.Out(0), v);
                break;
            }
            case A.ColorInterpolate:
            {
                uint c0 = a.In(0).ReadColor(p, w.Random), c1 = a.In(1).ReadColor(p, w.Random);
                if (a.Out(0) >= 0) p.Colors[a.Out(0)] = ParticleInput.Lerp(c0, c1, Math.Clamp(Read(w, p, a, 2), 0, 1));
                break;
            }
            case A.SetVariable:
                if (a.Out(0) < 0) break;
                if (p.Class.Data.Variables[a.Out(0)].Type == ParticleVariableType.Color) p.Colors[a.Out(0)] = a.In(0).ReadColor(p, w.Random);
                else p.Floats[a.Out(0)] = Read(w, p, a, 0);
                break;
            case A.RecalculateAll:
                w.InitialiseVariables(p);
                break;

            case A.FadeOut:
                // Fade alpha to 0 over TimeToDie, then die (a second FadeOut while fading changes nothing).
                if (p.Fading) break;
                p.Fading = true;
                p.FadeTicks = MathF.Max(Read(w, p, a, 0), 0);
                p.LifeLeft = p.FadeTicks;
                p.LifeSet = true;
                break;
            case A.SetLifetime:
            {
                // Remaining lifetime := Time; 0 = immortal again, like a class lifetime of 0 (w8_mbo_e03 cancels its timer so).
                float time = Read(w, p, a, 0);
                p.LifeLeft = time > 0 ? time : float.PositiveInfinity;
                p.Fading = false;
                p.LifeSet = true;
                break;
            }
            case A.Die:
                w.Kill(p, raiseDie: true);
                break;
            case A.Chop:
                w.Kill(p, raiseDie: false);
                break;
            case A.Explode:
                w.Send(p, ParticleEvent.Explode);
                break;
            case A.Stop:
                w.Send(p, ParticleEvent.Stop);
                break;
            case A.Show:
                p.Hidden = false;
                break;
            case A.Hide:
                p.Hidden = true;
                break;

            case A.EnableNow or A.DisableNow:
                if (ActionIndex(w, p, a) is not { } index) break;
                p.Off[index] = a.Type == A.DisableNow;
                p.EnableBelow[index] = p.DisableBelow[index] = float.NaN;
                break;
            case A.EnableAtTime:
                if (ActionIndex(w, p, a) is { } held) (p.Off[held], p.EnableBelow[held], p.DisableBelow[held]) = (false, Read(w, p, a, 1), float.NaN);
                break;
            case A.DisableAtTime:
                if (ActionIndex(w, p, a) is { } kept) (p.Off[kept], p.DisableBelow[kept], p.EnableBelow[kept]) = (false, Read(w, p, a, 1), float.NaN);
                break;

            case A.AmbientSound or A.EndAmbientSound or A.ImpulseSound or A.DamageEnvironment:
                break;

            case A.MoveLine:
                // R-MoveLine: the only action that moves a particle along its velocity.
                if (!p.Stopped) p.Position += p.Velocity;
                break;
            case A.MoveGravity:
                if (!p.Stopped) p.Velocity -= new Vector3(0, Read(w, p, a, 0) * w.Settings.ParticleGravity, 0);
                break;
            case A.MoveResistance:
            {
                // R-Drag: speed −= speed × Resistance per tick, never below MinimumVelocity.
                float resistance = Read(w, p, a, 0), minimum = Read(w, p, a, 1), speed = p.Velocity.Length();
                if (p.Stopped || speed <= minimum || speed < 1e-6f) break;
                p.Velocity *= MathF.Max(minimum, speed - speed * resistance) / speed;
                break;
            }
            case A.SetVelocity:
            {
                // Speed along the particle's forward (Space 0) or its current direction (Space 1); NoSideways drops the rest.
                if (p.Stopped) break;
                float speed = Read(w, p, a, 0);
                bool world = Read(w, p, a, 1) != 0, noSideways = Read(w, p, a, 2) != 0;
                var along = world && p.Velocity.LengthSquared() > 1e-12f ? Vector3.Normalize(p.Velocity) : p.Forward;
                var sideways = noSideways ? Vector3.Zero : p.Velocity - Vector3.Dot(p.Velocity, along) * along;
                p.Velocity = along * speed + sideways;
                break;
            }
            case A.MoveSpiral:
            {
                // R-Spiral: Theta (degrees) advances by RotateSpeed; the offset circles the flight line at Radius in the local XZ plane.
                float theta = Float(p, a.Out(0)) + Read(w, p, a, 1), radius = Read(w, p, a, 0);
                SetFloat(p, a.Out(0), theta);
                float t = theta * MathF.PI / 180f;
                p.Offset += radius * (MathF.Cos(t) * Vector3.Transform(Vector3.UnitX, p.Orientation) + MathF.Sin(t) * p.Up);
                break;
            }
            case A.RandomSwirl:
            {
                // R-Swirl (approximate, judged by eye): a sideways drift at SwirlSpeed whose direction turns by
                // BaseRate + DeltaRate per tick; it decays ×0.9 per tick, so it stays within 10 × SwirlSpeed of the line.
                float angle = Float(p, a.Out(0)) + Read(w, p, a, 0) + Read(w, p, a, 1), speed = Read(w, p, a, 2);
                SetFloat(p, a.Out(0), angle);
                var side = MathF.Cos(angle) * Vector3.Transform(Vector3.UnitX, p.Orientation) + MathF.Sin(angle) * p.Up;
                p.Swirl = p.Swirl * SwirlDecay + side * speed;
                p.Offset += p.Swirl;
                break;
            }
            case A.RotateX or A.RotateY:
            {
                // Spin about the local (Space 0) or world (Space 1) axis by Rate per tick; RotateVelocity turns the velocity too.
                bool world = Read(w, p, a, 0) != 0, turnVelocity = Read(w, p, a, 2) != 0;
                float rate = Read(w, p, a, 1);
                var axis = a.Type == A.RotateX ? Vector3.UnitX : Vector3.UnitY;
                var worldAxis = world ? axis : Vector3.Transform(axis, p.Orientation);
                var turn = Quaternion.CreateFromAxisAngle(worldAxis, rate);
                p.Orientation = Quaternion.Normalize(turn * p.Orientation);
                if (turnVelocity) p.Velocity = Vector3.Transform(p.Velocity, turn);
                break;
            }
            case A.EmitParticles:
                w.Emit(p, Index(w, p, a, 0), (int)MathF.Round(Read(w, p, a, 1)));
                break;
            case A.EmitActivate:
                if (Emitter(w, p, a) is { } on) on.Restart(p.Position);
                break;
            case A.EmitDeactivate:
                if (Emitter(w, p, a) is { } off) off.On = false;
                break;
            case A.KillLastEmitted:
                // The previous flash goes when the next shot comes (Chop: no Die event).
                if (Emitter(w, p, a)?.LastEmitted is { Alive: true } last) w.Kill(last, raiseDie: false);
                break;
            case A.SuperBallTrigger:
                // R-Prime: on release, the emitter's last particle explodes on its next hit if it is younger than FuseTime.
                if (Emitter(w, p, a)?.LastEmitted is { Alive: true } ball && ball.Age < Read(w, p, a, 1)) ball.Primed = true;
                break;

            case A.Bounce:
                ParticleCollision.Bounce(p, Read(w, p, a, 0), Read(w, p, a, 1));
                break;
            case A.StickToWall:
                p.Velocity = Vector3.Zero;
                p.Stopped = true;
                break;
            case A.StopIfBreakable:
                break;   // nothing breaks in 4b (milestone 5): never breakable, the list goes on
            case A.CollisionEffect:
                ParticleCollision.CollisionEffect(w, p, a.Target, Read(w, p, a, 1), Index(w, p, a, 2));
                break;
            case A.ImpactEffect:
                if (a.In(0).Name is { } impact) ParticleCollision.ImpactEffect(w, p, impact, (ImpactModifier)Index(w, p, a, 1));
                break;

            case A.DamageChar:
                ParticleDamage.Char(w, p, a);
                break;
            case A.DamageBlast:
                ParticleDamage.Blast(w, p, a);
                break;

            case A.StopIfSlow:
                if (p.Velocity.Length() < Read(w, p, a, 0))
                {
                    p.Velocity = Vector3.Zero;
                    p.Stopped = true;
                }
                break;

            default:
                throw new NotSupportedException($"particle class {p.Class.Name}: action {a.Type} is not implemented");
        }
    }

    private const float SwirlDecay = 0.9f;

    private static float Read(ParticleWorld w, Particle p, CompiledAction a, int input) => a.In(input).Read(p, w.Random);

    private static float Float(Particle p, int variable) => variable >= 0 ? p.Floats[variable] : 0;

    private static void SetFloat(Particle p, int variable, float value)
    {
        if (variable >= 0) p.Floats[variable] = value;
    }

    private static int Index(ParticleWorld w, Particle p, CompiledAction a, int input) => (int)MathF.Round(Read(w, p, a, input));

    /// <summary>The emitter an action names by its first input, null when out of range.</summary>
    private static EmitterState? Emitter(ParticleWorld w, Particle p, CompiledAction a) =>
        Index(w, p, a, 0) is var i && i >= 0 && i < p.Emitters.Count ? p.Emitters[i] : null;

    /// <summary>The action index an Enable/Disable action names (an index into the class's action array), null when out of range.</summary>
    private static int? ActionIndex(ParticleWorld w, Particle p, CompiledAction a)
    {
        int index = (int)MathF.Round(Read(w, p, a, 0));
        return index >= 0 && index < p.Class.Actions.Length ? index : null;
    }
}
