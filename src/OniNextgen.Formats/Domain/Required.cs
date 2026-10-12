using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Domain;

internal static class Required
{
    /// <summary>Follows a link that must exist; a null link or an unresolved placeholder is a format error.</summary>
    public static InstanceRef Link(LevelFiles files, InstanceRef from, int link, string what) =>
        files.Resolve(from, link) ?? throw new OniFormatException(from.File.FileName,
            $"{what} link is missing or unresolved", from.Index, from.Tag);
}
