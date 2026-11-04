using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>
/// The particle classes a set of weapons can reach, compiled (docs/formats/particles.md §9): the roots (weapon slot
/// classes) and every class they name through emitters, CollisionEffect, the impact table of every ImpactType they use
/// (all materials, impact parents included), the attractor class and any other action parameter that names a class.
/// A named class that exists nowhere is null, inert, with one warning (R-MissingClass); an action type in a reached
/// class that the engine does not run is a load-time error (spec §7.6). A level adds its environment particle classes
/// as environment roots (ruling "Environment particle classes"): a class only they reach that uses such an action loads
/// with a warning and the action skipped (a decorative light must not stop a level from loading).
/// </summary>
public sealed class ParticleLibrary
{
    private readonly Dictionary<string, ParticleClass> _classes;
    private readonly Dictionary<(string, string, ImpactModifier), IReadOnlyList<ImpactEffectParticle>> _impactParticles = new();

    /// <summary>
    /// The action types the engine runs: the 49 the weapons reach (particles.md §9; sounds are accepted and do nothing)
    /// and the ones only environment and effect classes use. The rest are used by no class of either set.
    /// </summary>
    public static IReadOnlySet<ParticleActionType> Implemented { get; } = new HashSet<ParticleActionType>
    {
        ParticleActionType.AnimateLinear, ParticleActionType.AnimateToValue, ParticleActionType.AnimateRandom,
        ParticleActionType.AnimatePingPong, ParticleActionType.AnimateLoop, ParticleActionType.ColorInterpolate,
        ParticleActionType.SetVariable, ParticleActionType.RecalculateAll, ParticleActionType.FadeOut,
        ParticleActionType.Die, ParticleActionType.Chop, ParticleActionType.Explode, ParticleActionType.Stop,
        ParticleActionType.SetLifetime, ParticleActionType.Show, ParticleActionType.Hide,
        ParticleActionType.EnableAtTime, ParticleActionType.DisableAtTime, ParticleActionType.EnableNow,
        ParticleActionType.DisableNow, ParticleActionType.AmbientSound, ParticleActionType.EndAmbientSound,
        ParticleActionType.ImpulseSound, ParticleActionType.DamageEnvironment,
        ParticleActionType.MoveLine, ParticleActionType.MoveGravity, ParticleActionType.MoveResistance,
        ParticleActionType.SetVelocity, ParticleActionType.MoveSpiral, ParticleActionType.RotateX,
        ParticleActionType.RotateY, ParticleActionType.StopIfSlow, ParticleActionType.RandomSwirl,
        ParticleActionType.EmitParticles, ParticleActionType.EmitActivate, ParticleActionType.EmitDeactivate,
        ParticleActionType.KillLastEmitted, ParticleActionType.SuperBallTrigger,
        ParticleActionType.Bounce, ParticleActionType.StickToWall, ParticleActionType.StopIfBreakable,
        ParticleActionType.CollisionEffect, ParticleActionType.ImpactEffect,
        ParticleActionType.DamageChar, ParticleActionType.DamageBlast,
        ParticleActionType.FindAttractor, ParticleActionType.AttractHoming, ParticleActionType.AttractSpring,
        ParticleActionType.AvoidWalls, ParticleActionType.GlassCharge, ParticleActionType.SuperParticle,
        ParticleActionType.RotateZ, ParticleActionType.MoveDrift, ParticleActionType.SetTextureTick,
        ParticleActionType.AttractGravity, ParticleActionType.SpiralTangent, ParticleActionType.KillBeyondPoint,
    };

    private ParticleLibrary(Dictionary<string, ParticleClass> classes, IReadOnlyList<string> warnings, ImpactData impacts,
        IReadOnlyDictionary<string, ParticleClassRecord> records, IReadOnlyList<string> roots)
    {
        _classes = classes;
        Warnings = warnings;
        Impacts = impacts;
        Records = records;
        Roots = roots;
    }

    public static readonly ParticleLibrary Empty = new(new Dictionary<string, ParticleClass>(), Array.Empty<string>(), ImpactData.Empty,
        new Dictionary<string, ParticleClassRecord>(), Array.Empty<string>());

    /// <summary>Every class record the library was loaded from (the data set's catalog), for a level's own library.</summary>
    public IReadOnlyDictionary<string, ParticleClassRecord> Records { get; }

    /// <summary>The strict roots it was loaded with (the weapons' slot classes).</summary>
    public IReadOnlyList<string> Roots { get; }

    public IReadOnlyCollection<ParticleClass> Classes => _classes.Values;

    /// <summary>One line per missing class, then one per action type skipped in environment-only classes.</summary>
    public IReadOnlyList<string> Warnings { get; }

    public ImpactData Impacts { get; }

    /// <summary>The compiled class of that name, null when it is not in the reachable set or missing.</summary>
    public ParticleClass? Find(string name) => _classes.GetValueOrDefault(name);

    /// <summary><see cref="ImpactData.Particles"/>, remembered per (impact, material, modifier).</summary>
    internal IReadOnlyList<ImpactEffectParticle> ImpactParticles(string impact, string material, ImpactModifier modifier)
    {
        if (!_impactParticles.TryGetValue((impact, material, modifier), out var list))
            _impactParticles[(impact, material, modifier)] = list = Impacts.Particles(impact, material, modifier);
        return list;
    }

    /// <summary>
    /// Compiles the classes reachable from <paramref name="roots"/> and <paramref name="environmentRoots"/>. Throws
    /// <see cref="NotSupportedException"/> naming the class and the action when a class the strict roots reach uses an
    /// action type outside <see cref="Implemented"/>; in a class only the environment roots reach, that action is
    /// skipped with a warning.
    /// </summary>
    public static ParticleLibrary Load(IReadOnlyDictionary<string, ParticleClassRecord> records, IEnumerable<string> roots,
        ImpactData? impacts = null, IEnumerable<string>? environmentRoots = null)
    {
        impacts ??= ImpactData.Empty;
        var strictRoots = roots.ToList();
        var strict = Reachable(records, strictRoots, impacts);
        var (found, missing) = environmentRoots is null ? strict : Reachable(records, strictRoots.Concat(environmentRoots), impacts);
        var skipped = new SortedDictionary<ParticleActionType, List<string>>();
        foreach (var name in found.OrderBy(n => n, StringComparer.Ordinal))
            foreach (var action in records[name].Actions)
            {
                if (Implemented.Contains(action.Type)) continue;
                if (strict.Found.Contains(name)) throw new NotSupportedException($"particle class {name}: action {action.Type} is not implemented");
                if (!skipped.TryGetValue(action.Type, out var users)) skipped[action.Type] = users = new List<string>();
                if (!users.Contains(name)) users.Add(name);
            }

        var classes = found.ToDictionary(n => n, n => new ParticleClass(records[n]), StringComparer.Ordinal);
        foreach (var c in classes.Values)
        {
            foreach (var a in c.Actions)
                if (!Implemented.Contains(a.Type)) a.Skip = true;
            for (int i = 0; i < c.Data.Emitters.Count; i++)
                c.SetEmitterClass(i, classes.GetValueOrDefault(c.Data.Emitters[i].ClassName));
            foreach (var a in c.Actions)
                if (a.Type == ParticleActionType.CollisionEffect && a.In(0).Name is { } effect)
                    a.Target = classes.GetValueOrDefault(effect);
        }
        var warnings = missing.Select(m => $"particle class {m} does not exist: what emits it is inert")
            .Concat(skipped.Select(s => $"particle action {s.Key} is not implemented; skipped in {string.Join(", ", s.Value)}")).ToList();
        return new ParticleLibrary(classes, warnings, impacts, records, strictRoots);
    }

    /// <summary>The reachable class names that exist, and the names referenced that exist nowhere (sorted).</summary>
    public static (IReadOnlySet<string> Found, IReadOnlyList<string> Missing) Reachable(
        IReadOnlyDictionary<string, ParticleClassRecord> records, IEnumerable<string> roots, ImpactData? impacts)
    {
        impacts ??= ImpactData.Empty;
        var found = new HashSet<string>(StringComparer.Ordinal);
        var missing = new SortedSet<string>(StringComparer.Ordinal);
        var queue = new Queue<string>();
        void Visit(string name)
        {
            if (string.IsNullOrEmpty(name)) return;
            if (!records.ContainsKey(name)) missing.Add(name);
            else if (found.Add(name)) queue.Enqueue(name);
        }

        foreach (var root in roots) Visit(root);
        while (queue.Count > 0)
        {
            var r = records[queue.Dequeue()];
            foreach (var e in r.Emitters) Visit(e.ClassName);
            if (r.Attractor.ClassName is { Length: > 0 } attractor && records.ContainsKey(attractor)) Visit(attractor);
            foreach (var a in r.Actions)
            {
                if (a.Type == ParticleActionType.CollisionEffect && a.Inputs.Count > 0 && a.Inputs[0].Name is { } effect)
                    Visit(effect);
                else if (a.Type == ParticleActionType.ImpactEffect && a.Inputs.Count > 0 && a.Inputs[0].Name is { } impact)
                    foreach (var p in ImpactParticles(impacts, impact)) Visit(p);
                else
                    foreach (var v in a.Inputs)
                        if (v.Kind == ParticleValueKind.InstanceName && v.Name is { } n && records.ContainsKey(n)) Visit(n);
            }
        }
        return (found, missing.ToList());
    }

    /// <summary>Every particle class the effect table lists for an impact type or its parents, any material, any modifier.</summary>
    private static IEnumerable<string> ImpactParticles(ImpactData impacts, string impact)
    {
        var chain = new HashSet<string>(StringComparer.Ordinal);
        for (string? n = impact; n is not null && chain.Add(n); n = impacts.ImpactParents.GetValueOrDefault(n)) { }
        foreach (var e in impacts.Table.Effects)
            if (chain.Contains(impacts.Table.Impacts[e.Impact]))
                foreach (var p in e.Particles) yield return p.ClassName;
    }
}
