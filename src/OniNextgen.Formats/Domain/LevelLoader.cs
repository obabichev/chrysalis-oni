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
        return new EnvironmentSource(onlv.Name, akevRef, akev, data, txmaRef, Txma.Read(txmaRef));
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

        var geometry = LevelGeometryBuilder.Build(env.Data, files.Level.FileName,
            options.Strict ? null : message => issues.Add(new LoadIssue(message)));
        var collision = LevelCollisionBuilder.Build(env.Data);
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
        };
    }

    public static string ReadName(GameData gameData, int number)
    {
        using var files = gameData.OpenLevel(number);
        return Onlv.Read(FindSingle(files.Level, Onlv.Id)).Name;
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
