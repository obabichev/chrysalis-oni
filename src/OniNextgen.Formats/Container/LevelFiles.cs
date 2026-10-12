namespace OniNextgen.Formats.Container;

/// <summary>
/// A level file together with level0_Final (shared data). Links are file-local; placeholders are
/// resolved by full name, first in the level, then in level0.
/// </summary>
public sealed class LevelFiles : IDisposable
{
    public LevelFiles(InstanceFile level, InstanceFile globals)
    {
        Level = level;
        Globals = globals;
    }

    public InstanceFile Level { get; }
    public InstanceFile Globals { get; }

    /// <summary>The descriptor a link points at in <paramref name="from"/>'s file (placeholders not followed).</summary>
    public InstanceDescriptor? LinkedDescriptor(InstanceRef from, int rawLink)
    {
        if (rawLink == 0) return null;
        if ((rawLink & 0xFF) != 1)
            throw new OniFormatException(from.File.FileName, $"malformed link 0x{rawLink:X8}", from.Index, from.Tag);
        int index = (int)((uint)rawLink >> 8);
        if (index >= from.File.Instances.Count)
            throw new OniFormatException(from.File.FileName,
                $"link to #{index} out of range ({from.File.Instances.Count} instances)", from.Index, from.Tag);
        return from.File.Instances[index];
    }

    /// <summary>Follows a link; returns null for "no link" and for unresolved placeholders (whose names go into <paramref name="unresolved"/>).</summary>
    public InstanceRef? Resolve(InstanceRef from, int rawLink, ICollection<string>? unresolved = null)
    {
        var target = LinkedDescriptor(from, rawLink);
        return target is null ? null : ResolvePlaceholder(new InstanceRef(from.File, target.Index), unresolved);
    }

    public InstanceRef? ResolvePlaceholder(InstanceRef instance, ICollection<string>? unresolved = null)
    {
        if (!instance.Descriptor.IsPlaceholder) return instance;
        var name = instance.Descriptor.Name;
        if (name is not null)
        {
            if (Level.TryFind(name, out int i)) return new InstanceRef(Level, i);
            if (Globals.TryFind(name, out int g)) return new InstanceRef(Globals, g);
        }
        unresolved?.Add(name ?? $"{instance.File.FileName} #{instance.Index}");
        return null;
    }

    /// <summary>Closes the level file. Level0 (<see cref="Globals"/>) belongs to <see cref="GameData"/> and stays open.</summary>
    public void Dispose()
    {
        if (!ReferenceEquals(Level, Globals)) Level.Dispose();
    }
}
