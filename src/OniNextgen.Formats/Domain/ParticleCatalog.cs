using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Domain;

/// <summary>Every particle class of level0 (all 921 live there in both data sets, particles.md "Where the classes live").</summary>
public static class ParticleCatalog
{
    /// <summary>Instance-name prefix of a particle class: BINA plus the on-disk data tag.</summary>
    public const string Prefix = "BINA3RAP";

    /// <summary>Classes by name (the instance name without <see cref="Prefix"/>). A bad class is a format error.</summary>
    public static IReadOnlyDictionary<string, ParticleClassRecord> Load(InstanceFile level0)
    {
        var result = new Dictionary<string, ParticleClassRecord>(StringComparer.Ordinal);
        foreach (var d in level0.Instances)
        {
            if (d.Tag != Bina.Id || d.IsPlaceholder || d.Name is not { } instanceName ||
                !instanceName.StartsWith(Prefix, StringComparison.Ordinal)) continue;
            var instance = new InstanceRef(level0, d.Index);
            string name = instanceName[Prefix.Length..];
            result[name] = Par3.Read(Bina.ReadData(instance), name, instance.ToString());
        }
        return result;
    }
}
