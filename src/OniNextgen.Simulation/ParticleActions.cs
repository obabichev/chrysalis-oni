using System.Numerics;
using OniNextgen.Formats.Templates;
using A = OniNextgen.Formats.Templates.ParticleActionType;

namespace OniNextgen.Simulation;

/// <summary>
/// The action interpreter (docs/formats/particles.md §3). Parameters arrive in engine units (ticks, radians, units per
/// tick, R-Units); random parameters are drawn at each read (R-Draw). The sound actions cue the world's
/// <see cref="ParticleWorld.Sounds"/> at the particle (an ambient stays where it started; milestone 5a).
/// DamageEnvironment, a DamageBlast with its DamageEnvironment input set, GlassCharge and StopIfBreakable go to the
/// world's <see cref="ParticleWorld.Environment"/> (R-Glass); without one nothing breaks. An action the library marked
/// <see cref="CompiledAction.Skip"/> (an environment-only class's unimplemented action) does nothing.
/// </summary>
internal static class ParticleActions
{
    public static void Run(ParticleWorld w, Particle p, CompiledAction a)
    {
        if (a.Skip) return;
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
            case A.SuperParticle:
                // R-SuperParticle: the variable follows the Daodan amount of the character it comes from.
                if (a.Out(0) >= 0)
                    SetFloat(p, a.Out(0), Math.Clamp(Read(w, p, a, 0) + Read(w, p, a, 1) * ((p.Shooter ?? p.Owner)?.SuperAmount ?? 0),
                        Read(w, p, a, 2), Read(w, p, a, 3)));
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

            case A.AmbientSound:
                // One ambient per particle: a new one replaces the old; it stops with EndAmbientSound or the particle [L].
                w.StopAmbient(p);
                if (w.Sounds is not { } sink || a.In(0).Name is not { Length: > 0 } ambient) break;
                p.Ambient = ambient;
                sink.Cue(SoundCue.AmbientStart(ambient, p.Position + p.Offset, SoundCue.ParticleSlotBase + p.Id));
                break;
            case A.EndAmbientSound:
                w.StopAmbient(p);
                break;
            case A.ImpulseSound:
                if (a.In(0).Name is { Length: > 0 } impulse) w.Sounds?.Cue(SoundCue.Impulse(impulse, p.Position + p.Offset));
                break;
            case A.DamageEnvironment:
                // R-Glass: any damage breaks the hit pane (the amount does not matter).
                if (w.Environment is { } environment && p.LastHit is { Victim: null, Piece: { } hitPiece } wallHit)
                    environment.Damage(hitPiece, wallHit.Point, p.Velocity);
                break;
            case A.GlassCharge:
                // Every breakable pane within Radius shatters: blown away from the particle at BlastVelocity, as if shot at 0.
                if (w.Environment is { } charged)
                {
                    float blastVelocity = Read(w, p, a, 0);
                    charged.Blast(p.Position + p.Offset, Read(w, p, a, 1), blastVelocity);
                }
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
            case A.MoveDrift:
            {
                // R-Drift: Acceleration along (DirX, DirY, DirZ) (Space 0 local, 1 world) up to MaxSpeed (0: no limit);
                // SidewaysDecay damps the motion across it like MoveResistance.
                var drift = new Vector3(Read(w, p, a, 3), Read(w, p, a, 4), Read(w, p, a, 5));
                if (p.Stopped || drift.LengthSquared() < 1e-12f) break;
                float acceleration = Read(w, p, a, 0), maximum = Read(w, p, a, 1), decay = Read(w, p, a, 2);
                drift = Vector3.Normalize(drift);
                if (Read(w, p, a, 6) == 0) drift = Vector3.Transform(drift, p.Orientation);
                float along = Vector3.Dot(p.Velocity, drift);
                var across = p.Velocity - along * drift;
                along = maximum > 0 ? MathF.Max(along, MathF.Min(along + acceleration, maximum)) : along + acceleration;
                p.Velocity = along * drift + across * MathF.Max(0, 1 - decay);
                break;
            }
            case A.SpiralTangent:
            {
                // R-SpiralTangent: Theta (degrees, a variable given as an input) advances by RotateSpeed; the particle is pushed
                // sideways Radius units per second along that point of the circle around its travel (it really moves, unlike
                // MoveSpiral's offset).
                float theta = Read(w, p, a, 0) + Read(w, p, a, 2), push = Read(w, p, a, 1);
                a.In(0).WriteFloat(p, theta);
                if (p.Stopped) break;
                float t = theta * MathF.PI / 180f;
                p.Position += push * (MathF.Cos(t) * Vector3.Transform(Vector3.UnitX, p.Orientation) + MathF.Sin(t) * p.Up);
                break;
            }
            case A.KillBeyondPoint:
            {
                // Direction 0 +X, 1 -X, 2 +Y, 3 -Y, 4 +Z, 5 -Z: dies once its coordinate passes Value that way (env_snow_p01).
                int direction = Index(w, p, a, 0);
                float value = Read(w, p, a, 1), at = p.Position.X;
                if (direction / 2 == 1) at = p.Position.Y;
                else if (direction / 2 == 2) at = p.Position.Z;
                if (direction % 2 == 0 ? at > value : at < value) w.Kill(p, raiseDie: true);
                break;
            }
            case A.SetTextureTick:
                // As if the texture had been running for this long (R-TextureFrame); only drawing reads it.
                p.TextureTick = Read(w, p, a, 0);
                p.TextureTickAge = p.Age;
                break;
            case A.AttractGravity:
                ParticleAttractors.Gravity(p, Read(w, p, a, 0), Read(w, p, a, 1), Read(w, p, a, 2) != 0);
                break;

            case A.RotateX or A.RotateY or A.RotateZ:
            {
                // Spin about the local (Space 0) or world (Space 1) axis by Rate per tick; RotateVelocity turns the velocity too.
                bool world = Read(w, p, a, 0) != 0, turnVelocity = Read(w, p, a, 2) != 0;
                float rate = Read(w, p, a, 1);
                var axis = a.Type == A.RotateX ? Vector3.UnitX : a.Type == A.RotateY ? Vector3.UnitY : Vector3.UnitZ;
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
                // On a breakable surface (glass, broken or not) the rest of the list is skipped: the particle flies on.
                if (p.LastHit is { Victim: null, Piece: { } piece } && w.Environment?.IsBreakable(piece) == true) w.StopList();
                break;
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

            case A.FindAttractor:
                // Look again every DelayTime ticks (the first run looks at once).
                if (--p.AttractorCheckIn > 0) break;
                p.AttractorCheckIn = Math.Max(1, (int)MathF.Round(Read(w, p, a, 0)));
                p.Attractor = ParticleAttractors.Best(w, p);
                break;
            case A.AttractHoming:
                ParticleAttractors.Home(p, Read(w, p, a, 0), Read(w, p, a, 1) != 0, Read(w, p, a, 2) != 0);
                break;
            case A.AttractSpring:
                ParticleAttractors.Spring(p, Read(w, p, a, 0), Read(w, p, a, 1), Read(w, p, a, 2));
                break;
            case A.AvoidWalls:
                ParticleAttractors.AvoidWalls(w, p, a, Read(w, p, a, 1), Read(w, p, a, 2), Read(w, p, a, 3));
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

/// <summary>
/// Attractors and steering (docs/formats/particles.md §3.1, §5.2). R-AttractSelect: the candidates of a class's
/// attractor block are the living characters it names (Characters: everyone but its shooter; Hostiles: everyone on
/// another team than the shooter's, everyone without a shooter; AllCharacters: everyone; EmittedTowards: the one an
/// Attractor-direction emitter aimed it at; ParentAttractor: its parent's; Link, Class and Tag are not reached and find
/// nothing) whose chest is within MaxDistance and MaxAngle of the particle's forward and, with DontAttractThroughWalls,
/// in sight. The Distance selector prefers the nearest; the Angle selector the smallest angle, angles under
/// AngleSelectMin counting as equal, then the nearest (AngleSelectMax and AngleSelectWeight are not used: approximate).
/// </summary>
internal static class ParticleAttractors
{
    /// <summary>The point homing particles aim at: the centre of the chest's bone sphere.</summary>
    public static Vector3 AimPoint(Fighter f) => f.HitSpheres()[(int)Bone.Chest].Center;

    /// <summary>The best candidate of the particle's attractor block (null when none qualifies).</summary>
    public static Fighter? Best(ParticleWorld w, Particle p)
    {
        var all = Candidates(w, p);
        return all.Count > 0 ? all[0] : null;
    }

    /// <summary>Every candidate of the particle's attractor block, best first (R-AttractSelect).</summary>
    public static List<Fighter> Candidates(ParticleWorld w, Particle p)
    {
        var block = p.Class.Data.Attractor;
        var found = new List<(Fighter Fighter, float Angle, float Distance)>();
        if (block.Target == AttractorTarget.None) return new List<Fighter>();
        float maxDistance = p.Class.AttractorDistance.Read(p, w.Random), maxAngle = p.Class.AttractorAngle.Read(p, w.Random);
        float angleFloor = p.Class.AttractorAngleSelectMin.Read(p, w.Random);
        bool sight = (p.Class.Data.Flags2 & ParticleFlags2.DontAttractThroughWalls) != 0;
        var position = p.Position + p.Offset;
        var forward = p.Forward;
        foreach (var f in Named(w, p, block.Target))
        {
            if (!f.Alive) continue;
            var to = AimPoint(f) - position;
            float distance = to.Length();
            if (distance > maxDistance) continue;
            float angle = distance > 1e-6f ? MathF.Acos(Math.Clamp(Vector3.Dot(to / distance, forward), -1, 1)) : 0;
            if (angle > maxAngle) continue;
            if (sight && w.Level.Cast(position, position + to) is not null) continue;
            found.Add((f, block.Selector == AttractorSelector.Angle ? MathF.Max(angle, angleFloor) : 0, distance));
        }
        return found.OrderBy(c => c.Angle).ThenBy(c => c.Distance).Select(c => c.Fighter).ToList();
    }

    private static IEnumerable<Fighter> Named(ParticleWorld w, Particle p, AttractorTarget target)
    {
        switch (target)
        {
            case AttractorTarget.Characters:
                return w.Fighters.Where(f => f != p.Shooter);
            case AttractorTarget.Hostiles:
                // R-Teams: every character the shooter is not friendly towards [L]
                return w.Fighters.Where(f => p.Shooter is not { } shooter || !Teams.Friendly(shooter.Team, f.Team));
            case AttractorTarget.AllCharacters:
                return w.Fighters;
            case AttractorTarget.EmittedTowards:
                return p.EmittedTowards is { } towards ? new[] { towards } : Array.Empty<Fighter>();
            case AttractorTarget.ParentAttractor:
                return p.Parent?.Attractor is { } inherited ? new[] { inherited } : Array.Empty<Fighter>();
            default:
                return Array.Empty<Fighter>();
        }
    }

    /// <summary>
    /// R-Homing (AttractHoming): the velocity (and the particle's frame) turns toward the attractor's chest by at most
    /// <paramref name="turn"/> radians this tick, its speed kept; with <paramref name="predict"/> it aims where the
    /// target will be when the particle gets there at its speed; <paramref name="horizontal"/> turns about world up only.
    /// </summary>
    public static void Home(Particle p, float turn, bool predict, bool horizontal)
    {
        if (p.Attractor is not { Alive: true } target || p.Stopped) return;
        var position = p.Position + p.Offset;
        var aim = AimPoint(target);
        float speed = p.Velocity.Length();
        if (predict && speed > 1e-6f)
            aim += (target.Position - target.Controller.PreviousPosition) * (Vector3.Distance(position, aim) / speed);
        var heading = speed > 1e-6f ? p.Velocity / speed : p.Forward;
        var want = aim - position;
        if (horizontal)
        {
            want.Y = 0;
            heading = new Vector3(heading.X, 0, heading.Z);
        }
        if (want.LengthSquared() < 1e-10f || heading.LengthSquared() < 1e-10f) return;
        want = Vector3.Normalize(want);
        heading = Vector3.Normalize(heading);
        float angle = MathF.Acos(Math.Clamp(Vector3.Dot(heading, want), -1, 1));
        if (angle < 1e-6f) return;
        var axis = horizontal ? Vector3.UnitY * MathF.Sign(Vector3.Cross(heading, want).Y) : Vector3.Cross(heading, want);
        if (axis.LengthSquared() < 1e-12f) axis = p.Up;
        Turn(p, Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), MathF.Min(angle, turn)));
    }

    /// <summary>
    /// R-Spring (AttractSpring, approximate): the velocity gains AccelRate × (distance − DesiredDistance) toward the
    /// attractor's chest this tick (away when nearer than DesiredDistance), at most MaxAccel.
    /// </summary>
    public static void Spring(Particle p, float rate, float max, float desired)
    {
        if (p.Attractor is not { Alive: true } target || p.Stopped) return;
        var to = AimPoint(target) - (p.Position + p.Offset);
        float distance = to.Length();
        if (distance < 1e-6f) return;
        p.Velocity += to / distance * Math.Clamp(rate * (distance - desired), -max, max);
    }

    /// <summary>
    /// R-AttractGravity (approximate): the velocity gains <paramref name="gravity"/> / distance² per tick toward the
    /// attractor's chest (a negative gravity repels: <c>env_rat_p02</c> scatters from characters), the amount at most
    /// |<paramref name="max"/>| when that is not 0; <paramref name="horizontal"/> ignores the difference in height.
    /// </summary>
    public static void Gravity(Particle p, float gravity, float max, bool horizontal)
    {
        if (p.Attractor is not { Alive: true } target || p.Stopped) return;
        var to = AimPoint(target) - (p.Position + p.Offset);
        if (horizontal) to.Y = 0;
        float squared = to.LengthSquared();
        if (squared < 1e-6f) return;
        float pull = gravity / squared;
        if (max != 0) pull = Math.Clamp(pull, -MathF.Abs(max), MathF.Abs(max));
        p.Velocity += to / MathF.Sqrt(squared) * pull;
    }

    /// <summary>
    /// R-AvoidWalls (approximate, judged by eye): every tick a ray SenseDistance ahead along the velocity; when it hits a
    /// wall the particle turns away from it (about velocity × normal, the axis kept in AxisX/Y/Z) at TurningSpeed,
    /// kept in CurrentAngle; with nothing ahead the turning rate falls by TurningDecay per tick (at once without one).
    /// TimeUntilCheck is not used.
    /// </summary>
    public static void AvoidWalls(ParticleWorld w, Particle p, CompiledAction a, float sense, float speed, float decay)
    {
        if (p.Stopped || p.Velocity.LengthSquared() < 1e-12f) return;
        var heading = Vector3.Normalize(p.Velocity);
        var position = p.Position + p.Offset;
        var axis = new Vector3(Get(p, a.Out(0)), Get(p, a.Out(1)), Get(p, a.Out(2)));
        float rate = Get(p, a.Out(3));
        if (sense > 0 && w.Level.Cast(position, position + heading * sense) is { } wall)
        {
            var away = Vector3.Cross(heading, wall.Normal);
            axis = away.LengthSquared() > 1e-8f ? Vector3.Normalize(away) : Vector3.Transform(Vector3.UnitX, p.Orientation);
            rate = speed;
        }
        else rate = decay > 0 ? MathF.Max(0, rate - decay) : 0;
        Set(p, a.Out(0), axis.X);
        Set(p, a.Out(1), axis.Y);
        Set(p, a.Out(2), axis.Z);
        Set(p, a.Out(3), rate);
        if (rate > 0 && axis.LengthSquared() > 1e-8f) Turn(p, Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), rate));
    }

    /// <summary>Turns the velocity and the particle's frame together.</summary>
    private static void Turn(Particle p, Quaternion turn)
    {
        p.Velocity = Vector3.Transform(p.Velocity, turn);
        p.Orientation = Quaternion.Normalize(turn * p.Orientation);
    }

    private static float Get(Particle p, int variable) => variable >= 0 ? p.Floats[variable] : 0;

    private static void Set(Particle p, int variable, float value)
    {
        if (variable >= 0) p.Floats[variable] = value;
    }
}
