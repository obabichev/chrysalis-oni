using System.Globalization;
using System.Numerics;
using System.Xml;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>Streams the parts of OniSplit's AKEV*.xml export that milestone 1 parses (the file is ~60 MB).</summary>
public sealed class OniSplitEnvironmentXml
{
    public List<Vector3> Points { get; } = new();
    public List<Vector2> TexCoords { get; } = new();
    public List<Quad> Quads { get; } = new();
    public List<int> QuadTextures { get; } = new();
    public List<string> TextureNames { get; } = new();

    public sealed class Quad
    {
        public List<int> Points { get; } = new();
        public List<int> TexCoords { get; } = new();
        public List<string> Colors { get; } = new();
        public string[] Flags { get; set; } = Array.Empty<string>();
    }

    public static OniSplitEnvironmentXml Read(string path)
    {
        var result = new OniSplitEnvironmentXml();
        using var reader = XmlReader.Create(path, new XmlReaderSettings { IgnoreWhitespace = true });
        string section = "", list = "";
        Quad? quad = null;
        while (!reader.EOF)
        {
            if (reader.NodeType != XmlNodeType.Element)
            {
                reader.Read();
                continue;
            }

            string name = reader.Name;
            if (reader.Depth == 1)
            {
                section = name;
                reader.Read();
                continue;
            }

            switch (section, name)
            {
                case ("PNTA", "Vector3"):
                    var p = Floats(reader.ReadElementContentAsString());
                    result.Points.Add(new Vector3(p[0], p[1], p[2]));
                    continue;
                case ("TXCA", "Vector2"):
                    var t = Floats(reader.ReadElementContentAsString());
                    result.TexCoords.Add(new Vector2(t[0], t[1]));
                    continue;
                case ("AGQG", "AGQGQuad"):
                    quad = new Quad();
                    result.Quads.Add(quad);
                    break;
                case ("AGQG", "Points" or "TextureCoordinates"):
                    list = name;
                    break;
                case ("AGQG", "Int32"):
                    (list == "Points" ? quad!.Points : quad!.TexCoords)
                        .Add(int.Parse(reader.ReadElementContentAsString(), CultureInfo.InvariantCulture));
                    continue;
                case ("AGQG", "Color"):
                    {
                        // OniSplit omits the alpha component when it is 255.
                        var color = reader.ReadElementContentAsString().Trim();
                        quad!.Colors.Add(color.Split(' ').Length == 3 ? color + " 255" : color);
                    }
                    continue;
                case ("AGQG", "Flags"):
                    quad!.Flags = reader.ReadElementContentAsString().Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    continue;
                case ("AGQR", "Texture"):
                    result.QuadTextures.Add(int.Parse(reader.ReadElementContentAsString(), CultureInfo.InvariantCulture));
                    continue;
                case ("TXMA", "Link"):
                    result.TextureNames.Add(reader.ReadElementContentAsString().Trim());
                    continue;
            }
            reader.Read();
        }
        return result;
    }

    private static float[] Floats(string text) =>
        text.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(s => float.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture)).ToArray();
}
