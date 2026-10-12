using System.Globalization;
using System.Xml.Linq;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>Reads OniSplit XML exports (outside the repo) as flat path → values lists for comparison.</summary>
public static class OniSplitXml
{
    /// <summary>The XML file OniSplit writes for an instance name ('/' is percent-encoded).</summary>
    public static string FileFor(string folder, string instanceName) =>
        Path.Combine(folder, instanceName.Replace("/", "%2F") + ".xml");

    /// <summary>The first element under &lt;Oni&gt; (e.g. &lt;Animation&gt;, &lt;TRAC&gt;, &lt;ONCC&gt;).</summary>
    public static XElement Root(string path) => XDocument.Load(path).Root!.Elements().First();

    /// <summary>
    /// Every leaf element under <paramref name="root"/>, as "/Parent/Child" paths mapped to their trimmed texts in document
    /// order. Empty leaves whose path is in <paramref name="containers"/> (empty lists such as &lt;Sounds /&gt;) are skipped.
    /// </summary>
    public static Dictionary<string, List<string>> Flatten(XElement root, ISet<string> containers)
    {
        var result = new Dictionary<string, List<string>>();
        Walk(root, "");
        return result;

        void Walk(XElement element, string path)
        {
            foreach (var child in element.Elements())
            {
                string p = path + "/" + child.Name.LocalName;
                if (child.HasElements)
                {
                    Walk(child, p);
                    continue;
                }
                string text = child.Value.Trim();
                if (text.Length == 0 && containers.Contains(p)) continue;
                if (!result.TryGetValue(p, out var list)) result[p] = list = new List<string>();
                list.Add(text);
            }
        }
    }

    public static float[] Floats(string text) =>
        text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Select(s => float.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture)).ToArray();

    /// <summary>Formats a float the way the comparison reads it back (round-trip, invariant culture).</summary>
    public static string Text(float value) => value.ToString("R", CultureInfo.InvariantCulture);

    /// <summary>
    /// Space-separated single-flag names (OniSplit style) of a [Flags] enum value, lowest bit first; empty for 0. Combined
    /// members such as BoneMask.All are expanded to their single flags.
    /// </summary>
    public static string Names<T>(T value) where T : struct, Enum
    {
        ulong bits = Convert.ToUInt64(value);
        return string.Join(" ", Enum.GetValues<T>().Select(v => (Name: v.ToString(), Bits: Convert.ToUInt64(v)))
            .Where(v => v.Bits != 0 && (v.Bits & (v.Bits - 1)) == 0 && (bits & v.Bits) != 0)
            .OrderBy(v => v.Bits).Select(v => v.Name));
    }
}
