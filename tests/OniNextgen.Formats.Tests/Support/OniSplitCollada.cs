using System.Numerics;
using System.Xml.Linq;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>Reads the parts of OniSplit's Collada (.dae) exports that the differential tests compare.</summary>
public sealed class OniSplitCollada
{
    private static readonly XNamespace Ns = "http://www.collada.org/2005/11/COLLADASchema";
    private readonly XDocument _doc;
    private readonly Dictionary<string, float[]> _arrays;

    private OniSplitCollada(XDocument doc)
    {
        _doc = doc;
        _arrays = doc.Descendants(Ns + "float_array")
            .ToDictionary(e => (string)e.Attribute("id")!, e => OniSplitXml.Floats(e.Value));
    }

    public static OniSplitCollada Load(string path) => new(XDocument.Load(path));

    /// <summary>A float_array by id, or null.</summary>
    public float[]? Array(string id) => _arrays.GetValueOrDefault(id);

    /// <summary>Each node id with its translate and the id of the node it is nested in (null at the top).</summary>
    public IReadOnlyDictionary<string, (Vector3 Translate, string? Parent)> Nodes() =>
        _doc.Descendants(Ns + "node").ToDictionary(n => (string)n.Attribute("id")!, n =>
        {
            var t = OniSplitXml.Floats(n.Element(Ns + "translate")!.Value);
            return (new Vector3(t[0], t[1], t[2]), (string?)n.Parent!.Attribute("id") is { } p && n.Parent.Name == Ns + "node" ? p : null);
        });

    /// <summary>
    /// The triangles of geometry "&lt;node&gt;_geometry" as corner values (position, normal, texcoord), in file order.
    /// Texcoords are as written by OniSplit, i.e. (u, 1 − v) of the data.
    /// </summary>
    public List<(Vector3 Position, Vector3 Normal, Vector2 TexCoord)> Corners(string node)
    {
        float[] p = Array($"{node}_position_array")!, n = Array($"{node}_normal_array")!, t = Array($"{node}_texcoord_array")!;
        var triangles = _doc.Descendants(Ns + "geometry").Single(g => (string)g.Attribute("id")! == $"{node}_geometry")
            .Descendants(Ns + "triangles").Single();
        var inputs = triangles.Elements(Ns + "input").ToDictionary(i => (string)i.Attribute("semantic")!, i => (int)i.Attribute("offset")!);
        int stride = inputs.Values.Max() + 1;
        var indices = triangles.Element(Ns + "p")!.Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToArray();
        var result = new List<(Vector3, Vector3, Vector2)>();
        for (int c = 0; c < indices.Length; c += stride)
        {
            int vi = indices[c + inputs["VERTEX"]], ni = indices[c + inputs["NORMAL"]], ti = indices[c + inputs["TEXCOORD"]];
            result.Add((new Vector3(p[3 * vi], p[3 * vi + 1], p[3 * vi + 2]), new Vector3(n[3 * ni], n[3 * ni + 1], n[3 * ni + 2]),
                new Vector2(t[2 * ti], t[2 * ti + 1])));
        }
        return result;
    }
}
