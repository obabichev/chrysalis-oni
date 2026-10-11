namespace OniNextgen.Formats.Export;

public static class FileNames
{
    private static readonly HashSet<char> Invalid =
        Path.GetInvalidFileNameChars().Concat(new[] { '/', '\\', ':', '*', '?', '"', '<', '>', '|' }).ToHashSet();

    /// <summary>Replaces characters that are invalid in file names on any supported OS with '_'.</summary>
    public static string Safe(string name) => new(name.Select(c => Invalid.Contains(c) ? '_' : c).ToArray());
}
