using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Domain;

/// <param name="Parent">Index of the parent part; -1 for the pelvis.</param>
/// <param name="Offset">Rest offset from the parent, in the parent's frame (Oni units). The rest pose has no rotations.</param>
public sealed record BodyPart(int Index, string Name, int Parent, Vector3 Offset, PartMesh Mesh);

/// <summary>A character body: 19 rigid parts in bone order (docs/formats/bodies.md). Every parent comes before its children.</summary>
public sealed class Body
{
    public Body(string name, IReadOnlyList<BodyPart> parts)
    {
        if (parts.Count != Bones.Count)
            throw new ArgumentException($"a body has {Bones.Count} parts, got {parts.Count}", nameof(parts));
        for (int i = 0; i < parts.Count; i++)
            if (parts[i].Index != i || (i == 0 ? parts[i].Parent != -1 : parts[i].Parent < 0 || parts[i].Parent >= i))
                throw new ArgumentException($"part {i} must have index {i} and a parent before it (pelvis: -1)", nameof(parts));
        Name = name;
        Parts = parts;
    }

    /// <summary>The TRBS instance name, e.g. TRBSkonoko_body_high.</summary>
    public string Name { get; }
    public IReadOnlyList<BodyPart> Parts { get; }

    public int TriangleCount => Parts.Sum(p => p.Mesh.TriangleCount);

    /// <summary>Where each part's origin sits in the rest pose (pelvis at the origin): the sum of offsets along the chain.</summary>
    public Vector3[] RestPositions()
    {
        var result = new Vector3[Parts.Count];
        for (int i = 0; i < Parts.Count; i++)
            result[i] = (Parts[i].Parent < 0 ? Vector3.Zero : result[Parts[i].Parent]) + Parts[i].Offset;
        return result;
    }
}

public static class BodyLoader
{
    /// <summary>The TRBS slot with the highest detail (docs/formats/bodies.md, spec §8.3).</summary>
    public const int DetailSlot = 4;

    /// <summary>Loads the highest-detail body of a TRBS. TRGA, TRTA and TRIA all come from the same TRCM.</summary>
    public static Body Load(LevelFiles files, InstanceRef bodySet)
    {
        var slots = Trbs.Read(bodySet);
        var trcmRef = Required.Link(files, bodySet, slots[DetailSlot], $"detail level {DetailSlot} (TRCM)");
        var trcm = Trcm.Read(trcmRef);
        if (trcm.PartCount != Bones.Count)
            throw new OniFormatException(trcmRef.File.FileName, $"{trcm.PartCount} parts, expected {Bones.Count}",
                trcmRef.Index, trcmRef.Tag, 0x0C);

        var trgaRef = Required.Link(files, trcmRef, trcm.Geometries, "geometries (TRGA)");
        var geometries = Trga.Read(trgaRef);
        var offsets = Trta.Read(Required.Link(files, trcmRef, trcm.Translations, "translations (TRTA)"));
        var hierarchy = Tria.Read(Required.Link(files, trcmRef, trcm.Hierarchy, "hierarchy (TRIA)"));
        string context = $"{trcmRef.File.FileName} #{trcmRef.Index} {trcmRef.Tag}";
        if (geometries.Length != Bones.Count || offsets.Length != Bones.Count || hierarchy.Length != Bones.Count)
            throw new OniFormatException(context,
                $"per-part arrays have {geometries.Length}/{offsets.Length}/{hierarchy.Length} entries, expected {Bones.Count}");

        var parents = ParentsFromLinks(hierarchy, context);
        var parts = new BodyPart[Bones.Count];
        for (int i = 0; i < Bones.Count; i++)
        {
            var mesh = PartMeshLoader.Load(files, Required.Link(files, trgaRef, geometries[i], $"part {i} geometry (M3GM)"));
            parts[i] = new BodyPart(i, Bones.NodeNames[i], parents[i], offsets[i], mesh);
        }
        return new Body(bodySet.Descriptor.Name ?? context, parts);
    }

    /// <summary>
    /// Parents from the first-child/next-sibling links (the parent byte is not trusted, see docs/formats/bodies.md).
    /// The pelvis (0) gets -1. Every other part must be reached exactly once, and after its parent.
    /// </summary>
    public static int[] ParentsFromLinks(IReadOnlyList<TriaEntry> links, string context)
    {
        var parents = Enumerable.Repeat(-2, links.Count).ToArray();
        parents[0] = -1;
        var pending = new Queue<int>();
        pending.Enqueue(0);
        while (pending.Count > 0)
        {
            int p = pending.Dequeue();
            for (int c = links[p].FirstChild; c != 0; c = links[c].Sibling)
            {
                if (c >= links.Count)
                    throw new OniFormatException(context, $"part {p}: link to part {c} out of range ({links.Count} parts)");
                if (parents[c] != -2)
                    throw new OniFormatException(context, $"part {c} is linked more than once");
                if (c < p)
                    throw new OniFormatException(context, $"part {c} comes before its parent {p}");
                parents[c] = p;
                pending.Enqueue(c);
            }
        }
        int orphan = Array.IndexOf(parents, -2);
        if (orphan >= 0)
            throw new OniFormatException(context, $"part {orphan} is not reachable from the pelvis");
        return parents;
    }
}
