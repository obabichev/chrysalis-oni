using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;
using OniNextgen.Formats.Domain;

namespace OniNextgen.Simulation;

/// <summary>A challenge level file that does not read, with the file and line it failed at.</summary>
public sealed class ChallengeFormatException(string file, int line, string message) : FormatException($"{file} line {line}: {message}")
{
    public string File { get; } = file;
    public int Line { get; } = line;
}

/// <summary>
/// Reads a challenge level file (docs/formats/challenge-levels.md). It is our own text: one statement per line, <c>#</c>
/// starts a comment, attributes are <c>key=value</c>, vectors <c>x,y,z</c> in metres (stored in Oni units, ×
/// <see cref="UnitsPerMetre"/>), angles in degrees, pauses in seconds (stored in ticks). Every error names the file and
/// the line.
/// </summary>
public static partial class ChallengeParser
{
    public static readonly float UnitsPerMetre = 1 / OniSpace.Scale;

    private static readonly Dictionary<string, ChallengeShapeKind> ShapeWords = new(StringComparer.Ordinal)
    {
        ["floor"] = ChallengeShapeKind.Floor, ["wall"] = ChallengeShapeKind.Wall, ["box"] = ChallengeShapeKind.Box,
        ["pillar"] = ChallengeShapeKind.Pillar, ["low_cover"] = ChallengeShapeKind.LowCover, ["platform"] = ChallengeShapeKind.Platform,
    };

    private static readonly Dictionary<string, ChallengeItemKind> ItemWords = new(StringComparer.Ordinal)
    {
        ["weapon"] = ChallengeItemKind.Weapon, ["ammo"] = ChallengeItemKind.Ammo, ["cell"] = ChallengeItemKind.Cell,
        ["hypo"] = ChallengeItemKind.Hypo, ["shield"] = ChallengeItemKind.Shield,
    };

    [GeneratedRegex("^[A-Za-z0-9_]+$", RegexOptions.CultureInvariant)]
    private static partial Regex NamePattern();

    public static ChallengeLevel Parse(string text, string file)
    {
        string? name = null;
        int? number = null;
        int host = 1, waveLine = 0, pause = ChallengeLevel.DefaultPauseTicks, last = 1;
        var sky = new Vector3(0.05f, 0.06f, 0.08f);
        Vector3? fog = null;
        ChallengePoint? start = null;
        var shapes = new List<ChallengeShape>();
        var lights = new List<ChallengeLight>();
        var points = new List<ChallengePoint>();
        var items = new List<ChallengeItem>();
        var restock = new List<ChallengeItem>();
        var waves = new List<ChallengeWave>();
        List<ChallengeEnemy>? enemies = null;

        void CloseWave()
        {
            if (enemies is null) return;
            if (enemies.Count == 0) throw new ChallengeFormatException(file, waveLine, $"wave {waves.Count + 1} has no enemies");
            var carriers = enemies.Where(e => e.Hypo).ToList();
            if (carriers.Count > 1)
                throw new ChallengeFormatException(file, carriers[1].Line, $"wave {waves.Count + 1} has a second hypo carrier ({carriers[0].Name} carries it)");
            if (carriers.Count == 0) enemies[0] = enemies[0] with { Hypo = true };
            waves.Add(new ChallengeWave(waves.Count + 1, enemies, pause, waveLine));
            enemies = null;
        }

        string[] rows = text.Split('\n');
        for (int i = 0; i < rows.Length; i++)
        {
            string row = rows[i];
            int hash = row.IndexOf('#');
            if (hash >= 0) row = row[..hash];
            string[] words = row.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0) continue;
            last = i + 1;
            var s = new Statement(file, i + 1, words);
            if (enemies is not null && words[0] is not ("wave" or "spawn" or "pause"))
                throw s.Error($"'{words[0]}' after the waves began: only wave, spawn and pause lines may follow");
            switch (words[0])
            {
                case "name":
                    s.Only();
                    name = s.Word(s.Single());
                    break;
                case "number":
                    s.Only();
                    number = s.Int(s.Single(), "number");
                    if (number < ChallengeLevel.FirstNumber)
                        throw s.Error($"number {number} is in the story levels' range: challenges are {ChallengeLevel.FirstNumber} and up");
                    break;
                case "host":
                    s.Only();
                    host = s.Int(s.Single(), "host");
                    if (host < 1) throw s.Error("host must be a level number (1 and up)");
                    break;
                case "sky":
                    s.Only();
                    sky = s.Colour(s.Single());
                    break;
                case "fog":
                    s.Only();
                    fog = s.Colour(s.Single());
                    break;
                case var word when ShapeWords.TryGetValue(word, out var kind):
                {
                    s.Positionals(0);
                    s.Only("at", "size", "tex", "uv");
                    var size = s.Vector("size");
                    if (size.X <= 0 || size.Y <= 0 || size.Z <= 0) throw s.Error("size must be positive on every axis");
                    float uv = s.Float("uv", 0.5f);
                    if (uv <= 0) throw s.Error("uv must be positive");
                    shapes.Add(new ChallengeShape(kind, s.Vector("at"), size, s.Name("tex"), uv, s.Line));
                    break;
                }
                case "light":
                    lights.Add(Light(s));
                    break;
                case "spawn" when enemies is null:
                {
                    string point = s.Word(s.Single());
                    s.Only("at", "facing");
                    if (points.Any(p => p.Name == point)) throw s.Error($"spawn point {point} is defined twice");
                    points.Add(new ChallengePoint(point, s.Vector("at"), s.Float("facing", 0), s.Line));
                    break;
                }
                case "spawn":
                    enemies!.Add(Enemy(s, points, enemies));
                    break;
                case "player_start":
                    s.Positionals(0);
                    s.Only("at", "facing");
                    if (start is not null) throw s.Error("a second player_start");
                    start = new ChallengePoint("player_start", s.Vector("at"), s.Float("facing", 0), s.Line);
                    break;
                case "item":
                    items.Add(Item(s, allowWeapon: true));
                    break;
                case "restock":
                    restock.Add(Item(s, allowWeapon: false));
                    break;
                case "wave":
                {
                    s.Only();
                    CloseWave();
                    int n = s.Int(s.Single(), "wave");
                    if (n != waves.Count + 1) throw s.Error($"wave {n} out of order: expected wave {waves.Count + 1}");
                    enemies = new List<ChallengeEnemy>();
                    waveLine = s.Line;
                    pause = ChallengeLevel.DefaultPauseTicks;
                    break;
                }
                case "pause":
                {
                    s.Only();
                    if (enemies is null) throw s.Error("pause outside a wave");
                    float seconds = s.FloatValue(s.Single(), "pause");
                    if (seconds < 0) throw s.Error("pause must not be negative");
                    pause = (int)MathF.Round(seconds * 60);
                    break;
                }
                default:
                    throw s.Error($"unknown statement '{words[0]}'");
            }
        }
        CloseWave();
        if (name is null) throw new ChallengeFormatException(file, 1, "no name line");
        if (number is null) throw new ChallengeFormatException(file, 1, "no number line");
        if (start is null) throw new ChallengeFormatException(file, last, "no player_start line");
        if (shapes.All(sh => sh.Kind != ChallengeShapeKind.Floor)) throw new ChallengeFormatException(file, last, "no floor");
        if (waves.Count == 0) throw new ChallengeFormatException(file, last, "no wave");
        return new ChallengeLevel(name, number.Value, host, sky, fog, shapes, lights, points, start, items, restock, waves);
    }

    private static ChallengeLight Light(Statement s)
    {
        string kind = s.Single();
        switch (kind)
        {
            case "ambient":
                s.Only("color");
                return new ChallengeLight(ChallengeLightKind.Ambient, s.ColourAttribute("color"), Vector3.Zero, Vector3.Zero, 0, s.Line);
            case "point":
            {
                s.Only("at", "color", "range");
                float range = s.Float("range") * UnitsPerMetre;
                if (range <= 0) throw s.Error("range must be positive");
                return new ChallengeLight(ChallengeLightKind.Point, s.ColourAttribute("color"), s.Vector("at"), Vector3.Zero, range, s.Line);
            }
            case "sun":
            {
                s.Only("dir", "color");
                var direction = s.Vector("dir", metres: false);
                if (direction == Vector3.Zero) throw s.Error("dir must not be zero");
                return new ChallengeLight(ChallengeLightKind.Sun, s.ColourAttribute("color"), Vector3.Zero, Vector3.Normalize(direction), 0, s.Line);
            }
            default:
                throw s.Error($"unknown light '{kind}' (ambient, point or sun)");
        }
    }

    private static ChallengeEnemy Enemy(Statement s, List<ChallengePoint> points, List<ChallengeEnemy> wave)
    {
        string name = s.Word(s.Single());
        s.Only("class", "at", "weapon", "hypo", "combat", "melee", "health");
        if (wave.Any(e => e.Name == name)) throw s.Error($"enemy {name} twice in this wave");
        string at = s.Name("at");
        if (points.All(p => p.Name != at))
            throw s.Error($"no spawn point '{at}' (defined: {string.Join(", ", points.Select(p => p.Name))})");
        string? weapon = s.Optional("weapon") is { } w && w != "none" ? s.Word(w) : null;
        bool hypo = s.Optional("hypo") switch
        {
            null or "no" => false,
            "yes" => true,
            var v => throw s.Error($"hypo={v}: yes or no"),
        };
        int? combat = s.Optional("combat") is { } c ? s.Int(c, "combat") : null;
        int? melee = s.Optional("melee") is { } m ? s.Int(m, "melee") : null;
        int health = s.Optional("health") is { } h ? s.Int(h, "health") : 0;
        return new ChallengeEnemy(name, s.Name("class"), at, weapon, hypo, combat, melee, health, s.Line);
    }

    private static ChallengeItem Item(Statement s, bool allowWeapon)
    {
        var words = s.PositionalWords;
        string first = words.Count == 0 ? "" : words[0];
        if (!ItemWords.TryGetValue(first, out var kind) || (kind == ChallengeItemKind.Weapon && !allowWeapon))
            throw s.Error($"'{first}': expected {(allowWeapon ? "weapon NAME, ammo, cell, hypo or shield" : "ammo, cell, hypo or shield")}");
        string? weapon = null;
        if (kind == ChallengeItemKind.Weapon)
        {
            if (words.Count != 2) throw s.Error("item weapon needs the weapon's name");
            weapon = s.Word(words[1]);
        }
        else if (words.Count != 1) throw s.Error($"{first} takes no name");
        s.Only("at", "facing");
        return new ChallengeItem(kind, weapon, s.Vector("at"), s.Float("facing", 0), s.Line);
    }

    /// <summary>One line: its words before the attributes and its <c>key=value</c> attributes.</summary>
    private sealed class Statement
    {
        private readonly string _file;
        private readonly Dictionary<string, string> _attributes = new(StringComparer.Ordinal);

        public Statement(string file, int line, string[] words)
        {
            _file = file;
            Line = line;
            var positional = new List<string>();
            foreach (string w in words.Skip(1))
            {
                int eq = w.IndexOf('=');
                if (eq < 0)
                {
                    positional.Add(w);
                    continue;
                }
                if (!_attributes.TryAdd(w[..eq], w[(eq + 1)..])) throw Error($"{w[..eq]}= given twice");
            }
            PositionalWords = positional;
        }

        public int Line { get; }

        public IReadOnlyList<string> PositionalWords { get; }

        public ChallengeFormatException Error(string message) => new(_file, Line, message);

        public void Positionals(int count)
        {
            if (PositionalWords.Count != count) throw Error($"expected {count} word(s) before the attributes, got {PositionalWords.Count}");
        }

        public string Single()
        {
            Positionals(1);
            return PositionalWords[0];
        }

        public void Only(params string[] keys)
        {
            foreach (string key in _attributes.Keys)
                if (Array.IndexOf(keys, key) < 0)
                    throw Error(keys.Length == 0 ? $"unknown attribute {key}= (this line takes none)" : $"unknown attribute {key}= (known: {string.Join(", ", keys)})");
        }

        public string? Optional(string key) => _attributes.GetValueOrDefault(key);

        public string Required(string key) => _attributes.TryGetValue(key, out var value) ? value : throw Error($"missing {key}=");

        public string Word(string text) => NamePattern().IsMatch(text) ? text : throw Error($"'{text}' is not a name (letters, digits and _)");

        public string Name(string key) => Word(Required(key));

        public int Int(string text, string what) =>
            int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int v) ? v : throw Error($"{what} '{text}' is not a whole number");

        public float FloatValue(string text, string what) =>
            float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) && float.IsFinite(v) ? v : throw Error($"{what} '{text}' is not a number");

        public float Float(string key, float? fallback = null) =>
            Optional(key) is { } text ? FloatValue(text, key + "=") : fallback ?? throw Error($"missing {key}=");

        public Vector3 Vector(string key, bool metres = true) => Triple(Required(key), key + "=") * (metres ? UnitsPerMetre : 1);

        public Vector3 Colour(string text)
        {
            var c = Triple(text, "colour");
            if (c.X < 0 || c.Y < 0 || c.Z < 0) throw Error("a colour is three numbers from 0 up (1 = full)");
            return c;
        }

        public Vector3 ColourAttribute(string key) => Colour(Required(key));

        private Vector3 Triple(string text, string what)
        {
            string[] parts = text.Split(',');
            if (parts.Length != 3) throw Error($"{what} '{text}' is not x,y,z");
            return new Vector3(FloatValue(parts[0], what), FloatValue(parts[1], what), FloatValue(parts[2], what));
        }
    }
}
