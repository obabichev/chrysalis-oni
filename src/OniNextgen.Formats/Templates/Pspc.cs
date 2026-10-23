using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Templates;

/// <summary>One cell of a part specification: its top-left texel and its bottom-right corner (exclusive).</summary>
public readonly record struct PartCell(int Left, int Top, int Right, int Bottom);

/// <summary>
/// A nine-slice of a texture: the region (texels, top-left and size) and how many texels of it the left, top, right and
/// bottom borders take; the rest stretches.
/// </summary>
public readonly record struct NineSlice(int X, int Y, int Width, int Height, int Left, int Top, int Right, int Bottom);

/// <summary>
/// A part specification (<c>PSpc</c>, docs/formats/hud.md §3.3): nine cells of a texture, indexed [column × 3 + row]
/// (column 0 left, row 0 top), and the texture's instance name.
/// </summary>
public sealed record PartSpec(string Name, string? Texture, IReadOnlyList<PartCell> Cells)
{
    public PartCell Cell(int column, int row) => Cells[column * 3 + row];

    /// <summary>
    /// The nine-slice of a full part (all nine cells set), reading each cell's bottom-right as exclusive: the borders are
    /// the top-left and bottom-right cells' sizes, and the centre is the one texel column and row between them (the
    /// data's centre cell is that single texel, e.g. (46, 52) in <c>ps_oniUI_outline</c>), stretched. Null for a part
    /// with a single cell.
    /// </summary>
    public NineSlice? Slice()
    {
        PartCell topLeft = Cell(0, 0), centre = Cell(1, 1), bottomRight = Cell(2, 2);
        if (topLeft == default || centre == default || bottomRight == default) return null;
        return new NineSlice(topLeft.Left, topLeft.Top, bottomRight.Right - topLeft.Left, bottomRight.Bottom - topLeft.Top,
            topLeft.Right - topLeft.Left, topLeft.Bottom - topLeft.Top, bottomRight.Right - bottomRight.Left, bottomRight.Bottom - bottomRight.Top);
    }
}

/// <summary>
/// <c>PSpc</c>: 0x08 nine int16 (x, y) top-left points, 0x2C nine bottom-right points, both [column][row]; 0x50 the
/// TXMP link. <c>PSUI</c> (<c>PSUIpsui_oniUI</c>): PSpc links from 0x08 to the end (slots that are no link are skipped).
/// </summary>
public static class Pspc
{
    public static readonly Tag Id = Tag.Parse("PSpc"), SkinId = Tag.Parse("PSUI");

    public const string Skin = "PSUIpsui_oniUI", Outline = "PSpcps_oniUI_outline", ButtonOff = "PSpcps_oniUI_button_off",
        ButtonOn = "PSpcps_oniUI_button_on", Background = "PSpcps_oniUI_background";

    public static PartSpec Read(InstanceRef pspc, LevelFiles files)
    {
        var r = new InstanceReader(pspc, Id);
        var cells = new PartCell[9];
        for (int i = 0; i < 9; i++)
            cells[i] = new PartCell((short)r.ReadUInt16(0x08 + 4 * i), (short)r.ReadUInt16(0x0A + 4 * i),
                (short)r.ReadUInt16(0x2C + 4 * i), (short)r.ReadUInt16(0x2E + 4 * i));
        return new PartSpec(pspc.Descriptor.Name ?? "", files.LinkedDescriptor(pspc, r.ReadInt32(0x50))?.Name, cells);
    }

    /// <summary>The part specifications a UI skin (PSUI) links, by instance name (the first of a repeated name).</summary>
    public static IReadOnlyDictionary<string, PartSpec> ReadSkin(InstanceRef psui, LevelFiles files)
    {
        var r = new InstanceReader(psui, SkinId);
        var parts = new Dictionary<string, PartSpec>(StringComparer.Ordinal);
        for (int at = 0x08; at + 4 <= r.Size; at += 4)
            if (Link(psui, files, r.ReadInt32(at)) is { } pspc && pspc.Tag == Id)
                parts.TryAdd(pspc.Descriptor.Name ?? "", Read(pspc, files));
        return parts;
    }

    /// <summary>A skin slot's part; null for an empty or malformed slot (the vanilla skin has filler such as 0xDEADDEAD).</summary>
    private static InstanceRef? Link(InstanceRef psui, LevelFiles files, int raw)
    {
        try
        {
            return files.Resolve(psui, raw);
        }
        catch (OniFormatException)
        {
            return null;
        }
    }
}
