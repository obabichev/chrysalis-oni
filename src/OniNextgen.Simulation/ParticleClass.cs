using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>The unit class of a parameter (docs/formats/particles.md §2.1) and so its load-time factor (R-Units).</summary>
internal enum ParticleUnit
{
    /// <summary>Distances, fractions, counts, enums: unchanged.</summary>
    None,
    /// <summary>Seconds → ticks (× 60).</summary>
    Time,
    /// <summary>Per second → per tick (÷ 60).</summary>
    Rate,
    /// <summary>Degrees → radians.</summary>
    Angle,
    /// <summary>Degrees per second → radians per tick.</summary>
    AngularRate,
    /// <summary>Units per second → units per tick (÷ 60).</summary>
    Speed,
    /// <summary>Degrees per second per second → radians per tick per tick (AvoidWalls' TurningDecay).</summary>
    AngularAcceleration,
}

/// <summary>
/// A parameter of a compiled class: a constant, a uniform random range, a bell curve or a variable reference, already
/// in ticks, radians and units per tick (R-Units). Random and bell-curve values are drawn at every read from the
/// world's generator (R-Draw); a variable reference reads the particle's variable and applies the parameter's factor at
/// the read. Colours are 0xAARRGGBB.
/// </summary>
public readonly struct ParticleInput
{
    private readonly ParticleValueKind _kind;
    private readonly float _a, _b, _scale;
    private readonly uint _colorA, _colorB;
    private readonly int _variable;

    private ParticleInput(ParticleValueKind kind, float a, float b, uint colorA, uint colorB, string? name, int variable, float scale)
    {
        _kind = kind;
        _a = a;
        _b = b;
        _colorA = colorA;
        _colorB = colorB;
        Name = name;
        _variable = variable;
        _scale = scale;
    }

    /// <summary>No value: reads 0 (an absent trailing input such as CanHitMultiple).</summary>
    public static ParticleInput None => new(ParticleValueKind.Float, 0, 0, 0, 0, null, -1, 1);

    /// <summary>A constant already in engine units.</summary>
    public static ParticleInput Constant(float value) => new(ParticleValueKind.Float, value, 0, 0, 0, null, -1, 1);

    /// <summary>The instance name of an InstanceName value (a class, an impact type, a sound), else the variable's name.</summary>
    public string? Name { get; }

    public bool IsVariable => _kind == ParticleValueKind.Variable && _variable >= 0;

    internal static ParticleInput From(ParticleValue value, float factor, ParticleClass owner)
    {
        if (value.IsNone) return None;
        return value.Kind switch
        {
            ParticleValueKind.Variable => new(value.Kind, 0, 0, 0, 0, value.Name, owner.VariableIndex(value.Name!), factor),
            ParticleValueKind.FloatBellCurve => new(value.Kind, value.A * factor, value.B * MathF.Abs(factor), 0, 0, null, -1, 1),
            ParticleValueKind.Float or ParticleValueKind.FloatRandom or ParticleValueKind.Int32 or ParticleValueKind.TimeCycle =>
                new(value.Kind, value.A * factor, value.B * factor, 0, 0, null, -1, 1),
            _ => new(value.Kind, 0, 0, value.ColorA, value.ColorB, value.Name, -1, 1),
        };
    }

    /// <summary>The value now: a constant, a fresh draw (R-Draw) or the variable × the parameter's factor.</summary>
    public float Read(Particle particle, Random random) => _kind switch
    {
        ParticleValueKind.FloatRandom => _a + (_b - _a) * random.NextSingle(),
        ParticleValueKind.FloatBellCurve => _a + _b * Normal(random),
        ParticleValueKind.Variable => _variable >= 0 ? particle.Floats[_variable] * _scale : 0,
        ParticleValueKind.Float or ParticleValueKind.Int32 or ParticleValueKind.TimeCycle => _a,
        _ => 0,
    };

    /// <summary>The colour now: a constant, a draw between the two colours, or a colour variable.</summary>
    public uint ReadColor(Particle particle, Random random) => _kind switch
    {
        ParticleValueKind.Color => _colorA,
        ParticleValueKind.ColorRandom => Lerp(_colorA, _colorB, random.NextSingle()),
        ParticleValueKind.ColorBellCurve => Spread(_colorA, _colorB, Normal(random)),
        ParticleValueKind.Variable => _variable >= 0 ? particle.Colors[_variable] : 0xFFFFFFFF,
        _ => 0xFFFFFFFF,
    };

    /// <summary>The value at <paramref name="t"/> (0..1) of a uniform range, else <see cref="Peek"/>: one fixed look per particle, without a draw.</summary>
    public float At(Particle particle, float t) => _kind == ParticleValueKind.FloatRandom ? _a + (_b - _a) * t : Peek(particle);

    /// <summary>The value for drawing: like <see cref="Read"/> but random kinds give their mean (drawing never draws numbers).</summary>
    public float Peek(Particle particle) => _kind switch
    {
        ParticleValueKind.FloatRandom => (_a + _b) / 2,
        ParticleValueKind.Variable => _variable >= 0 ? particle.Floats[_variable] * _scale : 0,
        ParticleValueKind.Float or ParticleValueKind.Int32 or ParticleValueKind.TimeCycle or ParticleValueKind.FloatBellCurve => _a,
        _ => 0,
    };

    /// <summary>Sets the float variable this value reads (SpiralTangent's Theta); a constant value keeps its value.</summary>
    internal void WriteFloat(Particle particle, float value)
    {
        if (_kind == ParticleValueKind.Variable && _variable >= 0) particle.Floats[_variable] = value;
    }

    /// <summary>Sets the colour variable this value reads (R-HealthFlash, InheritTint); a constant value keeps its colour.</summary>
    internal void WriteColor(Particle particle, uint colour)
    {
        if (_kind == ParticleValueKind.Variable && _variable >= 0
            && particle.Class.Data.Variables[_variable].Type == ParticleVariableType.Color) particle.Colors[_variable] = colour;
    }

    public uint PeekColor(Particle particle) => _kind switch
    {
        ParticleValueKind.Color or ParticleValueKind.ColorBellCurve => _colorA,
        ParticleValueKind.ColorRandom => Lerp(_colorA, _colorB, 0.5f),
        ParticleValueKind.Variable => _variable >= 0 ? particle.Colors[_variable] : 0xFFFFFFFF,
        _ => 0xFFFFFFFF,
    };

    /// <summary>A standard normal draw (Box–Muller, two uniform draws).</summary>
    private static float Normal(Random random)
    {
        double u1 = 1.0 - random.NextDouble(), u2 = random.NextDouble();
        return (float)(Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2));
    }

    internal static uint Lerp(uint a, uint b, float t)
    {
        uint result = 0;
        for (int shift = 0; shift < 32; shift += 8)
        {
            float ca = (a >> shift) & 0xFF, cb = (b >> shift) & 0xFF;
            result |= (uint)Math.Clamp(MathF.Round(ca + (cb - ca) * t), 0, 255) << shift;
        }
        return result;
    }

    private static uint Spread(uint mean, uint deviation, float n)
    {
        uint result = 0;
        for (int shift = 0; shift < 32; shift += 8)
        {
            float m = (mean >> shift) & 0xFF, d = (deviation >> shift) & 0xFF;
            result |= (uint)Math.Clamp(MathF.Round(m + d * n), 0, 255) << shift;
        }
        return result;
    }
}

/// <summary>An action of a compiled class: its output variables (indices, −1 = unknown) and its inputs in engine units.</summary>
internal sealed class CompiledAction
{
    public required ParticleActionType Type { get; init; }

    /// <summary>The index in the class's action array (EnableNow/DisableNow address actions by it).</summary>
    public required int Index { get; init; }

    public required int[] Outputs { get; init; }
    public required ParticleInput[] Inputs { get; init; }

    /// <summary>The class an action names (CollisionEffect's Effect), resolved by the library; null when missing.</summary>
    public ParticleClass? Target { get; set; }

    /// <summary>An action the engine does not implement in an environment-only class: it is skipped (the library warned).</summary>
    public bool Skip { get; set; }

    public ParticleInput In(int i) => i < Inputs.Length ? Inputs[i] : ParticleInput.None;
    public int Out(int i) => i < Outputs.Length ? Outputs[i] : -1;
}

/// <summary>
/// A particle class compiled for the engine (R-Units): every time, rate, angle and speed of the record converted once to
/// ticks, radians and units per tick, variables and event ranges indexed, the classes it names resolved by
/// <see cref="ParticleLibrary"/> (null = missing, R-MissingClass).
/// </summary>
public sealed class ParticleClass
{
    private readonly (int First, int End)[] _events = new (int, int)[Par3.EventCount];
    private readonly Dictionary<string, int> _variables = new(StringComparer.Ordinal);

    /// <summary>Unit classes of each action type's inputs, in input order (outputs are variables and are not scaled).</summary>
    internal static readonly IReadOnlyDictionary<ParticleActionType, ParticleUnit[]> InputUnits =
        new Dictionary<ParticleActionType, ParticleUnit[]>
        {
            [ParticleActionType.AnimateLinear] = new[] { ParticleUnit.Rate },
            [ParticleActionType.AnimateRandom] = new[] { ParticleUnit.None, ParticleUnit.None, ParticleUnit.Rate },
            [ParticleActionType.AnimatePingPong] = new[] { ParticleUnit.None, ParticleUnit.None, ParticleUnit.Rate },
            [ParticleActionType.AnimateLoop] = new[] { ParticleUnit.None, ParticleUnit.None, ParticleUnit.Rate },
            [ParticleActionType.AnimateToValue] = new[] { ParticleUnit.Rate, ParticleUnit.None },
            [ParticleActionType.FadeOut] = new[] { ParticleUnit.Time },
            [ParticleActionType.EnableAtTime] = new[] { ParticleUnit.None, ParticleUnit.Time },
            [ParticleActionType.DisableAtTime] = new[] { ParticleUnit.None, ParticleUnit.Time },
            [ParticleActionType.SetLifetime] = new[] { ParticleUnit.Time },
            [ParticleActionType.RotateX] = new[] { ParticleUnit.None, ParticleUnit.AngularRate, ParticleUnit.None },
            [ParticleActionType.RotateY] = new[] { ParticleUnit.None, ParticleUnit.AngularRate, ParticleUnit.None },
            [ParticleActionType.RotateZ] = new[] { ParticleUnit.None, ParticleUnit.AngularRate, ParticleUnit.None },
            [ParticleActionType.FindAttractor] = new[] { ParticleUnit.Time },
            [ParticleActionType.AttractHoming] = new[] { ParticleUnit.AngularRate, ParticleUnit.None, ParticleUnit.None },
            // R-Spring: AccelRate per second of distance beyond DesiredDistance, capped at MaxAccel u/s, per tick.
            [ParticleActionType.AttractSpring] = new[] { ParticleUnit.Rate, ParticleUnit.Speed, ParticleUnit.None },
            // TimeUntilCheck (a state variable or a constant; we sense every tick), SenseDistance, TurningSpeed, TurningDecay.
            [ParticleActionType.AvoidWalls] = new[] { ParticleUnit.None, ParticleUnit.None, ParticleUnit.AngularRate, ParticleUnit.AngularAcceleration },
            // Theta stays in degrees (a variable the class may animate itself); RotateSpeed advances it per tick.
            [ParticleActionType.MoveSpiral] = new[] { ParticleUnit.None, ParticleUnit.Rate },
            [ParticleActionType.MoveResistance] = new[] { ParticleUnit.Rate, ParticleUnit.Speed },
            [ParticleActionType.SetVelocity] = new[] { ParticleUnit.Speed, ParticleUnit.None, ParticleUnit.None },
            [ParticleActionType.StopIfSlow] = new[] { ParticleUnit.Speed },
            // SwirlAngle is a variable in radians (w7_scc_p01 draws it in 0–6.28); the rates are degrees per second.
            [ParticleActionType.RandomSwirl] = new[] { ParticleUnit.AngularRate, ParticleUnit.AngularRate, ParticleUnit.Speed },
            [ParticleActionType.SuperBallTrigger] = new[] { ParticleUnit.None, ParticleUnit.Time },
            [ParticleActionType.GlassCharge] = new[] { ParticleUnit.Speed, ParticleUnit.None },
            // R-Drift: Acceleration is what the speed gains per tick in u/s (steam: 0.6 to 12 u/s in a 1 s life), as R-Spring's rates.
            [ParticleActionType.MoveDrift] = new[] { ParticleUnit.Speed, ParticleUnit.Speed, ParticleUnit.Rate },
            // Theta stays in degrees like MoveSpiral's; Radius is pushed per second (R-SpiralTangent).
            [ParticleActionType.SpiralTangent] = new[] { ParticleUnit.None, ParticleUnit.Speed, ParticleUnit.Rate },
        };

    internal ParticleClass(ParticleClassRecord data)
    {
        Data = data;
        Display = data.DisplayType;
        for (int i = 0; i < data.Variables.Count; i++) _variables.TryAdd(data.Variables[i].Name, i);
        foreach (var range in data.Events) _events[(int)range.Event] = (range.First, range.End);

        Lifetime = Input(data.Lifetime, ParticleUnit.Time);
        CollisionRadius = Input(data.CollisionRadius, ParticleUnit.None);
        Scale = Input(data.Scale, ParticleUnit.None);
        YScale = Input(data.YScale, ParticleUnit.None);
        Rotation = Input(data.Rotation, ParticleUnit.Angle);
        Alpha = Input(data.Alpha, ParticleUnit.None);
        Tint = Input(data.Tint, ParticleUnit.None);
        XOffset = Input(data.XOffset, ParticleUnit.None);
        XShorten = Input(data.XShorten, ParticleUnit.None);
        LensFlareDistance = Input(data.LensFlareDistance, ParticleUnit.None);
        AttractorDistance = Input(data.Attractor.MaxDistance, ParticleUnit.None);
        AttractorAngle = Input(data.Attractor.MaxAngle, ParticleUnit.Angle);
        AttractorAngleSelectMin = Input(data.Attractor.AngleSelectMin, ParticleUnit.Angle);
        VariableInitials = data.Variables.Select(v => Input(v.Initial, ParticleUnit.None)).ToArray();
        Actions = data.Actions.Select((a, i) => new CompiledAction
        {
            Type = a.Type,
            Index = i,
            Outputs = a.Outputs.Select(VariableIndex).ToArray(),
            Inputs = a.Inputs.Select((v, k) => Input(v, UnitOf(a.Type, k))).ToArray(),
        }).ToArray();
        Emitters = data.Emitters.Select(e => new CompiledEmitter(e, this)).ToArray();
        EmitterClasses = new ParticleClass?[data.Emitters.Count];

        var hits = data.ActionsOf(ParticleEvent.HitCharacter).ToList();
        if (hits.Any(a => a.Type == ParticleActionType.Explode)) hits.AddRange(data.ActionsOf(ParticleEvent.Explode));
        SelfImmune = hits.Any(a => a.Type == ParticleActionType.DamageChar && Set(a, 4) || a.Type == ParticleActionType.DamageBlast && Set(a, 6));
        CanHitMultiple = data.Actions.Any(a => a.Type == ParticleActionType.DamageChar && Set(a, 5));
        Damages = data.Actions.Any(a => a.Type is ParticleActionType.DamageChar or ParticleActionType.DamageBlast);
    }

    /// <summary>The class has a character or blast damage action: a particle of it may hurt (an autosave waits while one with no shooter flies, Task 11).</summary>
    public bool Damages { get; }

    private bool? _mayHurt;

    /// <summary>
    /// A particle of the class may still hurt: it <see cref="Damages"/>, or a class its emitters create (and theirs, on down) does. A weapon's glow, a
    /// trail or a muzzle flash never does: level 19's snipers hold Mercury Bows whose charge glow (<c>w8_mbo_e03</c> → <c>w8_mbo_p03</c>, no damage, no
    /// emitter) keeps a hostile shooter's particle alive at every tick, which refused every autosave of the level while one of them lived (play-through 6).
    /// Read once the library has linked the emitters (<see cref="ParticleLibrary.Load"/>).
    /// </summary>
    public bool MayHurt => _mayHurt ??= Reaches(this, new HashSet<ParticleClass>());

    private static bool Reaches(ParticleClass c, HashSet<ParticleClass> seen)
    {
        if (c.Damages) return true;
        if (!seen.Add(c)) return false;
        foreach (var child in c.EmitterClasses)
            if (child is not null && Reaches(child, seen)) return true;
        return false;
    }

    /// <summary>A constant input that is set (SelfImmune, CanHitMultiple: an absent trailing input reads 0).</summary>
    private static bool Set(ParticleAction a, int input) =>
        input < a.Inputs.Count && a.Inputs[input].Kind is ParticleValueKind.Float or ParticleValueKind.Int32 && a.Inputs[input].A != 0;

    public string Name => Data.Name;
    public ParticleClassRecord Data { get; }
    public ParticleDisplayType Display { get; }

    /// <summary>Lifetime in ticks; 0 = immortal.</summary>
    public ParticleInput Lifetime { get; }

    public ParticleInput CollisionRadius { get; }

    /// <summary>The class each emitter creates (null: missing, the emitter is inert).</summary>
    public IReadOnlyList<ParticleClass?> EmitterClasses { get; }

    public bool CollidesWithWalls => (Data.Flags1 & ParticleFlags1.CollideWithWalls) != 0;
    public bool CollidesWithCharacters => (Data.Flags1 & ParticleFlags1.CollideWithChars) != 0;
    public bool HasDamageOwner => (Data.Flags1 & ParticleFlags1.HasDamageOwner) != 0;

    /// <summary>
    /// R-OwnerSkip: the class's character hit damages with SelfImmune (a DamageChar or DamageBlast of its HitCharacter
    /// list, or of the Explode list that one raises), so it never collides with its shooter.
    /// </summary>
    internal bool SelfImmune { get; }

    /// <summary>R-OncePerChar: a DamageChar of the class has CanHitMultiple (only w8_mbo_p01): it may hit a character again.</summary>
    internal bool CanHitMultiple { get; }

    /// <summary>Never drawn (emitter shells); it still runs.</summary>
    public bool Invisible => (Data.Flags2 & ParticleFlags2.Invisible) != 0;

    internal ParticleInput Scale { get; }
    internal ParticleInput YScale { get; }
    internal ParticleInput Rotation { get; }
    internal ParticleInput Alpha { get; }
    internal ParticleInput Tint { get; }
    internal ParticleInput XOffset { get; }
    internal ParticleInput XShorten { get; }
    internal ParticleInput LensFlareDistance { get; }

    /// <summary>Drawn only while it can be seen (flags2 LensFlare, R-Flare).</summary>
    public bool IsLensFlare => (Data.Flags2 & ParticleFlags2.LensFlare) != 0;

    /// <summary>The attractor block's MaxDistance (units), MaxAngle and AngleSelectMin (radians).</summary>
    internal ParticleInput AttractorDistance { get; }
    internal ParticleInput AttractorAngle { get; }
    internal ParticleInput AttractorAngleSelectMin { get; }
    internal ParticleInput[] VariableInitials { get; }
    internal CompiledAction[] Actions { get; }
    internal CompiledEmitter[] Emitters { get; }

    public bool HasEvent(ParticleEvent e) => _events[(int)e].End > _events[(int)e].First;

    /// <summary>The index of a variable, −1 when the class has none of that name.</summary>
    public int VariableIndex(string name) => _variables.TryGetValue(name, out int i) ? i : -1;

    internal (int First, int End) Range(ParticleEvent e) => _events[(int)e];

    internal void SetEmitterClass(int emitter, ParticleClass? target) => ((ParticleClass?[])EmitterClasses)[emitter] = target;

    internal ParticleInput Input(ParticleValue value, ParticleUnit unit) => ParticleInput.From(value, Factor(unit), this);

    internal static float Factor(ParticleUnit unit) => unit switch
    {
        ParticleUnit.Time => 60f,
        ParticleUnit.Rate or ParticleUnit.Speed => 1f / 60f,
        ParticleUnit.Angle => MathF.PI / 180f,
        ParticleUnit.AngularRate => MathF.PI / 180f / 60f,
        ParticleUnit.AngularAcceleration => MathF.PI / 180f / 3600f,
        _ => 1f,
    };

    private static ParticleUnit UnitOf(ParticleActionType type, int input) =>
        InputUnits.TryGetValue(type, out var units) && input < units.Length ? units[input] : ParticleUnit.None;

    public override string ToString() => Name;
}
