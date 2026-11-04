using System.Text;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Domain;

/// <summary>A page of the pause screen with its picture decoded (null: none, or it does not load).</summary>
public sealed record PauseBookPage(TextPage Page, Texture? Picture);

/// <summary>A diary page: the level it belongs to, its number there and whether it teaches a move (hud.md §3.4).</summary>
public sealed record DiaryPage(int Level, int Number, bool LearnedMove, PauseBookPage Content);

/// <summary>
/// The pause screen's pages in level0 (hud.md §3.4), read from the player's own data at runtime: the item pages (IPge) by
/// the name after the tag, the weapon pages (WPge) by weapon class name, the diary (DPge).
/// Everything here stays in memory; none of it is ever written out.
/// </summary>
public sealed class PauseBook
{
    public static readonly Tag ItemPage = Tag.Parse("IPge"), WeaponPage = Tag.Parse("WPge"), Diary = Tag.Parse("DPge");

    /// <summary>The item page names: spare clips, energy cells, hypos, phase cloaks and force shields. The LSI has no page.</summary>
    public const string Ballistic = "ammo_ballistic", Energy = "ammo_energy", Hypo = "hypo", Invisibility = "invisibility", Shield = "shield";

    public static readonly PauseBook Empty = new(new Dictionary<string, PauseBookPage>(), new Dictionary<string, PauseBookPage>(), Array.Empty<DiaryPage>());

    private readonly IReadOnlyList<DiaryPage> _diary;

    public PauseBook(IReadOnlyDictionary<string, PauseBookPage> items, IReadOnlyDictionary<string, PauseBookPage> weapons, IReadOnlyList<DiaryPage> diary)
    {
        Items = items;
        Weapons = weapons;
        _diary = diary;
    }

    public IReadOnlyDictionary<string, PauseBookPage> Items { get; }
    public IReadOnlyDictionary<string, PauseBookPage> Weapons { get; }

    /// <summary>
    /// The diary as far as <paramref name="level"/> (R-DiaryReach): that level's pages first, then the earlier levels' going
    /// back, each in page order; no later story shows.
    /// </summary>
    public IReadOnlyList<DiaryPage> DiaryUpTo(int level) => _diary.Where(d => d.Level <= level).OrderByDescending(d => d.Level).ThenBy(d => d.Number).ToList();

    /// <summary>
    /// The diary's page with <paramref name="picture"/> at any level, or null: each page teaching a move has its own picture,
    /// the same in both sets, while the level a page is filed under differs (hud.md §3.4). The info screen's list of moves uses this.
    /// </summary>
    public PauseBookPage? MovePage(string picture) => _diary.FirstOrDefault(d => d.Content.Page.Picture == picture)?.Content;

    /// <summary>Reads the pages; a record that fails to read is left out (the pause screen then shows less).</summary>
    public static PauseBook Load(GameData data, Encoding encoding)
    {
        using var files = data.OpenFiles(0);
        var items = new Dictionary<string, PauseBookPage>(StringComparer.Ordinal);
        var weapons = new Dictionary<string, PauseBookPage>(StringComparer.Ordinal);
        var diary = new List<DiaryPage>();
        foreach (var d in files.Globals.Instances.Where(d => !d.IsPlaceholder))
        {
            if (d.Tag != ItemPage && d.Tag != WeaponPage && d.Tag != Diary) continue;
            var instance = new InstanceRef(files.Globals, d.Index);
            try
            {
                if (d.Tag == ItemPage && Content(files, instance, ItemPage, 0x0C, encoding) is { } item && d.Name is { Length: > 4 } name)
                    items[name[4..]] = item;
                else if (d.Tag == WeaponPage && Content(files, instance, WeaponPage, 0x0C, encoding) is { } weapon)
                {
                    int link = new InstanceReader(instance, WeaponPage).ReadInt32(0x08);
                    if (files.LinkedDescriptor(instance, link)?.Name is { Length: > 4 } cls) weapons[cls[4..]] = weapon;
                }
                else if (d.Tag == Diary && Content(files, instance, Diary, 0x40, encoding) is { } page)
                {
                    var r = new InstanceReader(instance, Diary);
                    diary.Add(new DiaryPage((short)r.ReadUInt16(0x08), (short)r.ReadUInt16(0x0A), r.ReadByte(0x0C) != 0, page));
                }
            }
            catch (OniFormatException)
            {
                // Left out: the page is not worth stopping the game for.
            }
        }
        return new PauseBook(items, weapons, diary);
    }

    private static PauseBookPage? Content(LevelFiles files, InstanceRef instance, Tag tag, int pageOffset, Encoding encoding)
    {
        int link = new InstanceReader(instance, tag).ReadInt32(pageOffset);
        if (files.Resolve(instance, link) is not { } igpg) return null;
        var page = TextRecords.ReadPage(igpg, files, encoding);
        Texture? picture = null;
        if (page.Picture is { } name && files.Globals.TryFind("TXMP" + name, out int index))
            try
            {
                picture = TextureLoader.Load(new InstanceRef(files.Globals, index));
            }
            catch (OniFormatException)
            {
                // The page shows without its picture.
            }
        return new PauseBookPage(page, picture);
    }
}
