using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Domain;

public static class LevelLoader
{
    public static EnvironmentSource ReadEnvironment(LevelFiles files, ICollection<string>? unresolved = null)
    {
        var onlvRef = FindSingle(files.Level, Onlv.Id);
        var onlv = Onlv.Read(onlvRef);
        var akevRef = Require(files.Resolve(onlvRef, onlv.Environment, unresolved), onlvRef, "environment (AKEV)");
        var akev = Akev.Read(akevRef);
        var data = new EnvironmentData(
            Pnta.Read(Require(files.Resolve(akevRef, akev.Points, unresolved), akevRef, "points (PNTA)")),
            Txca.Read(Require(files.Resolve(akevRef, akev.TexCoords, unresolved), akevRef, "texture coordinates (TXCA)")),
            Agqg.Read(Require(files.Resolve(akevRef, akev.Quads, unresolved), akevRef, "quads (AGQG)")),
            Agqr.Read(Require(files.Resolve(akevRef, akev.QuadTextures, unresolved), akevRef, "quad textures (AGQR)")));
        var txmaRef = Require(files.Resolve(akevRef, akev.Textures, unresolved), akevRef, "texture list (TXMA)");
        return new EnvironmentSource(onlv.Name, akevRef, akev, data, txmaRef, Txma.Read(txmaRef),
            ReadQuadGroups(files, akevRef, akev, unresolved));
    }

    public static Level Load(GameData gameData, int number, LoadOptions? options = null)
    {
        options ??= new LoadOptions();
        var issues = new List<LoadIssue>();
        var unresolved = new List<string>();
        using var files = gameData.OpenLevel(number);

        var env = ReadEnvironment(files, unresolved);
        options.Progress?.Invoke(0.05f);

        int count = env.TextureLinks.Length;
        var textures = new Texture?[count];
        var names = new string?[count];
        for (int i = 0; i < count; i++)
        {
            names[i] = files.LinkedDescriptor(env.TextureList, env.TextureLinks[i])?.Name;
            if (files.Resolve(env.TextureList, env.TextureLinks[i], unresolved) is { } texture)
            {
                try
                {
                    textures[i] = TextureLoader.Load(texture);
                }
                catch (OniFormatException ex) when (!options.Strict)
                {
                    issues.Add(new LoadIssue(ex.Message));
                }
            }
            options.Progress?.Invoke(0.05f + 0.85f * (i + 1) / count);
        }

        foreach (int index in env.Data.QuadTextures.Where(t => t >= count).Select(t => (int)t).Distinct())
        {
            var error = new OniFormatException(files.Level.FileName, $"quad texture index {index} out of range ({count} textures)");
            if (options.Strict) throw error;
            issues.Add(new LoadIssue(error.Message));
        }

        // The texture → material table decides which glass breaks (R-Glass); without it there are no glass pieces.
        var impacts = ImpactData.Empty;
        if (files.Globals.TryFind(ImpactDataLoader.EffectsName, out _) && files.Globals.TryFind(ImpactDataLoader.TextureMaterialsName, out _))
        {
            try
            {
                impacts = ImpactDataLoader.Load(files.Globals);
            }
            catch (OniFormatException ex) when (!options.Strict)
            {
                issues.Add(new LoadIssue(ex.Message));
            }
        }
        var pieces = LevelPiecesBuilder.Build(env.Data, env.QuadGroups, names, impacts);
        var geometry = LevelGeometryBuilder.Build(env.Data, files.Level.FileName,
            options.Strict ? null : message => issues.Add(new LoadIssue(message)), pieces);
        var startScript = LevelStartScript.Find(gameData.Folder, env.Name);
        var hidden = env.QuadGroups.Where(kv => startScript.HiddenGroups.Contains(kv.Value)).Select(kv => kv.Key).ToHashSet();
        var collision = LevelCollisionBuilder.Build(env.Data, hidden, pieces);
        var shots = LevelCollisionBuilder.BuildShots(env.Data, names, pieces);
        var sight = LevelCollisionBuilder.BuildSight(env.Data, pieces);
        var navigation = LevelNavigation.Empty;
        try
        {
            navigation = NavigationLoader.Read(files, env, unresolved);
        }
        catch (OniFormatException ex) when (!options.Strict)
        {
            issues.Add(new LoadIssue(ex.Message));
        }
        // The sky (environment.md, ONSK). Its placeholders stay out of the unresolved list: AE level 4's ONSKsky13 exists
        // nowhere and means no sky, not a broken level.
        SkyBox? sky = null;
        try
        {
            var onlvRef = FindSingle(files.Level, Onlv.Id);
            sky = SkyBoxLoader.Load(files, onlvRef, Onlv.Read(onlvRef).SkyBox);
        }
        catch (OniFormatException ex) when (!options.Strict)
        {
            issues.Add(new LoadIssue(ex.Message));
        }
        options.Progress?.Invoke(1f);

        return new Level
        {
            Number = number,
            Name = env.Name,
            Geometry = geometry,
            Textures = textures,
            TextureNames = names,
            Issues = issues,
            UnresolvedPlaceholders = unresolved.Distinct().ToList(),
            Collision = collision,
            ShotCollision = shots,
            SightCollision = sight,
            StartScript = startScript,
            Pieces = pieces,
            Navigation = navigation,
            Environment = env.Data,
            BoundsMin = env.Akev.BoundsMin,
            BoundsMax = env.Akev.BoundsMax,
            Sky = sky,
        };
    }

    public static string ReadName(GameData gameData, int number)
    {
        using var files = gameData.OpenLevel(number);
        return Onlv.Read(FindSingle(files.Level, Onlv.Id)).Name;
    }

    /// <summary>AKEV 0x30/0x34: two parallel IDXA, quad indices and their script group ids (docs/formats/collision.md §3).</summary>
    private static IReadOnlyDictionary<int, int> ReadQuadGroups(LevelFiles files, InstanceRef akevRef, AkevRecord akev,
        ICollection<string>? unresolved)
    {
        if (akev.QuadGroupList == 0 && akev.QuadGroupIds == 0) return new Dictionary<int, int>();
        var quads = Idxa.Read(Require(files.Resolve(akevRef, akev.QuadGroupList, unresolved), akevRef, "quad group list (IDXA)"));
        var ids = Idxa.Read(Require(files.Resolve(akevRef, akev.QuadGroupIds, unresolved), akevRef, "quad group ids (IDXA)"));
        if (quads.Length != ids.Length)
            throw new OniFormatException(akevRef.File.FileName,
                $"quad group list has {quads.Length} entries but group ids {ids.Length}", akevRef.Index, akevRef.Tag);
        var groups = new Dictionary<int, int>(quads.Length);
        for (int i = 0; i < quads.Length; i++) groups[(int)quads[i]] = (int)ids[i];
        return groups;
    }

    private static InstanceRef FindSingle(InstanceFile file, Tag tag)
    {
        var matches = file.Instances.Where(d => d.Tag == tag && !d.IsPlaceholder).ToList();
        if (matches.Count != 1)
            throw new OniFormatException(file.FileName, $"expected exactly one {tag}, found {matches.Count}");
        return new InstanceRef(file, matches[0].Index);
    }

    private static InstanceRef Require(InstanceRef? target, InstanceRef from, string what) =>
        target ?? throw new OniFormatException(from.File.FileName, $"{what} link is missing or unresolved",
            from.Index, from.Tag);
}
