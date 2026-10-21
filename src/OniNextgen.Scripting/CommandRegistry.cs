using System.Globalization;

namespace OniNextgen.Scripting;

/// <summary>
/// A command's parameter specification in the engine's <c>dump_docs</c> form (docs/formats/bsl.md §4.2):
/// <c>name:type</c> parameters (<c>int float bool string</c>), groups <c>[a:int | b:string]</c> of alternatives where
/// an empty alternative (<c>[x:int | ]</c>, or a one-option group <c>[x:int]</c>) makes the group optional, legal
/// values <c>on_off:int{0 | 1}</c> or <c>type:string{"all" | "entry"}</c>, and <c>name:type+</c> for a parameter
/// that takes every remaining argument. <c>*</c> (or <see cref="Raw"/>) is a command that reads its arguments itself.
/// The groups expand into flat alternatives; <see cref="Match"/> picks one by the original's rules.
/// </summary>
public sealed class CommandSignature
{
    public sealed record Param(string Name, BslType Type, IReadOnlyList<BslValue>? Legal, bool Rest);

    private readonly List<IReadOnlyList<Param>> _alternatives;

    private CommandSignature(string spec, List<IReadOnlyList<Param>> alternatives, bool raw)
    {
        Spec = spec;
        _alternatives = alternatives;
        IsRaw = raw;
    }

    /// <summary>A command without a specification: every argument is passed as given.</summary>
    public static CommandSignature Raw { get; } = new("*", new List<IReadOnlyList<Param>>(), raw: true);

    public string Spec { get; }
    public bool IsRaw { get; }

    /// <summary>The flat parameter lists the groups expand into, in specification order.</summary>
    public IReadOnlyList<IReadOnlyList<Param>> Alternatives => _alternatives;

    /// <exception cref="FormatException">A malformed specification (a programming error in a command's registration).</exception>
    public static CommandSignature Parse(string spec)
    {
        if (spec.Trim() == "*") return Raw;
        var reader = new SpecReader(spec);
        // Each item is a list of options; each option is a (possibly empty) parameter sequence.
        var items = new List<List<List<Param>>>();
        while (!reader.AtEnd)
        {
            if (reader.TryTake('['))
            {
                var options = new List<List<Param>> { new() };
                while (!reader.TryTake(']'))
                {
                    if (reader.AtEnd) throw new FormatException($"unclosed '[' in '{spec}'");
                    if (reader.TryTake('|')) options.Add(new List<Param>());
                    else options[^1].Add(reader.Parameter());
                }
                if (options.Count == 1) options.Add(new List<Param>());
                items.Add(options);
            }
            else
            {
                items.Add(new List<List<Param>> { new() { reader.Parameter() } });
            }
        }
        var alternatives = new List<IReadOnlyList<Param>> { Array.Empty<Param>() };
        foreach (var options in items)
            alternatives = alternatives.SelectMany(prefix => options.Select(o => (IReadOnlyList<Param>)prefix.Concat(o).ToArray())).ToList();
        return new CommandSignature(spec, alternatives, raw: false);
    }

    /// <summary>
    /// The best alternative for these arguments (bsl.md §4.2): every alternative is tried; missing trailing arguments
    /// are filled with the type's default, surplus ones discarded; only bool→int, int→float and int→bool promotions are
    /// allowed and given values must be legal. Fewest discarded, then fewest filled, then fewest promoted wins (the
    /// earlier alternative on a tie). Null when nothing matches.
    /// </summary>
    public CommandMatch? Match(IReadOnlyList<BslValue> args)
    {
        if (IsRaw) return new CommandMatch(0, args, 0, 0, 0);
        CommandMatch? best = null;
        for (int a = 0; a < _alternatives.Count; a++)
        {
            var match = TryMatch(a, _alternatives[a], args);
            if (match is null) continue;
            if (best is null || (match.Discarded, match.Filled, match.Promoted).CompareTo((best.Discarded, best.Filled, best.Promoted)) < 0)
                best = match;
        }
        return best;
    }

    private static CommandMatch? TryMatch(int index, IReadOnlyList<Param> parameters, IReadOnlyList<BslValue> args)
    {
        var values = new List<BslValue>();
        int promoted = 0, filled = 0, used = 0;
        foreach (var p in parameters)
        {
            int take = p.Rest ? Math.Max(1, args.Count - used) : 1;
            for (int k = 0; k < take; k++)
            {
                if (used >= args.Count)
                {
                    values.Add(BslValue.Default(p.Type));
                    filled++;
                    continue;
                }
                var given = args[used++];
                if (!TryPromote(given, p.Type, out var value, out bool wasPromoted)) return null;
                if (p.Legal is { } legal && !legal.Contains(value)) return null;
                if (wasPromoted) promoted++;
                values.Add(value);
            }
        }
        return new CommandMatch(index, values, args.Count - used, filled, promoted);
    }

    private static bool TryPromote(BslValue given, BslType type, out BslValue value, out bool promoted)
    {
        promoted = given.Type != type;
        value = (given.Type, type) switch
        {
            var (g, t) when g == t => given,
            (BslType.Bool, BslType.Int) => BslValue.Of(given.Int),
            (BslType.Int, BslType.Float) => BslValue.Of((float)given.Int),
            (BslType.Int, BslType.Bool) => BslValue.Of(given.Int != 0),
            _ => BslValue.Void,
        };
        return value.Type == type;
    }

    public override string ToString() => Spec;

    private sealed class SpecReader(string spec)
    {
        private int _i;

        public bool AtEnd
        {
            get
            {
                SkipSpace();
                return _i >= spec.Length;
            }
        }

        private void SkipSpace()
        {
            while (_i < spec.Length && char.IsWhiteSpace(spec[_i])) _i++;
        }

        public bool TryTake(char c)
        {
            SkipSpace();
            if (_i >= spec.Length || spec[_i] != c) return false;
            _i++;
            return true;
        }

        private string Word()
        {
            SkipSpace();
            int start = _i;
            while (_i < spec.Length && (char.IsLetterOrDigit(spec[_i]) || spec[_i] is '_' or '.' or '-')) _i++;
            if (_i == start) throw new FormatException($"expected a name at {start} in '{spec}'");
            return spec[start.._i];
        }

        public Param Parameter()
        {
            string name = Word();
            if (!TryTake(':')) throw new FormatException($"expected ':' after '{name}' in '{spec}'");
            var type = Word() switch
            {
                "int" => BslType.Int,
                "float" => BslType.Float,
                "bool" => BslType.Bool,
                "string" => BslType.String,
                var other => throw new FormatException($"unknown type '{other}' in '{spec}'"),
            };
            List<BslValue>? legal = null;
            if (TryTake('{'))
            {
                legal = new List<BslValue>();
                do legal.Add(LegalValue(type)); while (TryTake('|'));
                if (!TryTake('}')) throw new FormatException($"unclosed '{{' in '{spec}'");
            }
            bool rest = TryTake('+');
            return new Param(name, type, legal, rest);
        }

        private BslValue LegalValue(BslType type)
        {
            SkipSpace();
            string text;
            if (TryTake('"'))
            {
                int start = _i;
                while (_i < spec.Length && spec[_i] != '"') _i++;
                text = spec[start.._i];
                _i++;
            }
            else
            {
                text = Word();
            }
            return type switch
            {
                BslType.Int => BslValue.Of(int.Parse(text, CultureInfo.InvariantCulture)),
                BslType.Float => BslValue.Of(float.Parse(text, CultureInfo.InvariantCulture)),
                BslType.Bool => BslValue.Of(text is "1" or "true"),
                _ => BslValue.Of(text),
            };
        }
    }
}

/// <summary>The chosen alternative of a <see cref="CommandSignature"/> and the values after filling and promotion.</summary>
public sealed record CommandMatch(int Alternative, IReadOnlyList<BslValue> Values, int Discarded, int Filled, int Promoted);

public enum CommandOutcome { Done, Stall, Delay }

/// <summary>
/// What a command handler asks of its task (R-BslStall): <see cref="Done(BslValue?)"/> continues with the next statement,
/// <see cref="Stall"/> keeps the task on this command and calls it again with the same arguments every scheduler phase,
/// <see cref="Delay(int)"/> continues after that many ticks (<c>playback_block</c>).
/// </summary>
public readonly record struct CommandResult(CommandOutcome Outcome, BslValue Value, int Ticks)
{
    public static CommandResult Done(BslValue? value = null) => new(CommandOutcome.Done, value ?? BslValue.Void, 0);
    public static CommandResult Stall => new(CommandOutcome.Stall, BslValue.Void, 0);
    public static CommandResult Delay(int ticks) => new(CommandOutcome.Delay, BslValue.Void, ticks);
}

/// <summary>One call of a command: its matched arguments and the ways a handler reports problems.</summary>
public sealed class CommandContext
{
    internal CommandContext(string name, CommandMatch match, SourcePos pos, ScriptEngine engine, string? function, ScriptTask? task, bool isRetry)
    {
        Task = task;
        Name = name;
        Args = match.Values;
        Alternative = match.Alternative;
        Pos = pos;
        Engine = engine;
        Function = function;
        IsRetry = isRetry;
    }

    public string Name { get; }
    public IReadOnlyList<BslValue> Args { get; }

    /// <summary>The index of the matched alternative in <see cref="CommandSignature.Alternatives"/>.</summary>
    public int Alternative { get; }

    public SourcePos Pos { get; }
    public ScriptEngine Engine { get; }

    /// <summary>The script function the call is in (<c>console</c> for a console line; null in a global's initialiser).</summary>
    public string? Function { get; }

    /// <summary>The task making the call (a transient one for <see cref="ScriptEngine.CallNow"/> and global initialisers).</summary>
    public ScriptTask? Task { get; }

    /// <summary>True when a stalled task calls the command again (R-BslStall).</summary>
    public bool IsRetry { get; }

    public bool Has(int i) => i < Args.Count;

    public BslValue Arg(int i) => Has(i) ? Args[i] : BslValue.Void;

    /// <summary>The argument as text (numbers in their display form; "" when absent).</summary>
    public string Str(int i) => Arg(i).Text;

    /// <summary>The argument as an int: numbers truncated, bools 0/1, strings read like C's <c>%d</c> (0 if not a number).</summary>
    public int Int(int i)
    {
        var v = Arg(i);
        return v.Type switch
        {
            BslType.Int or BslType.Bool => v.Int,
            BslType.Float => (int)v.Float,
            BslType.String => ReadInt(v.String ?? ""),
            _ => 0,
        };
    }

    public float Float(int i)
    {
        var v = Arg(i);
        return v.Type switch
        {
            BslType.Int or BslType.Bool => v.Int,
            BslType.Float => v.Float,
            BslType.String => ReadFloat(v.String ?? ""),
            _ => 0,
        };
    }

    public bool Bool(int i) => Arg(i).AsBool;

    /// <summary>A warning, logged once per command and message.</summary>
    public void Warn(string message) => Engine.WarnOnce(this, message);

    /// <summary>A reference to an object the level lacks (R-MissingIds): an allow-listed warning, not an error.</summary>
    public void Missing(string kind, string name) => Engine.Log.Missing(kind, name, Pos);

    /// <summary>The command failed: an error with file, function and line; the script continues with the next statement.</summary>
    public void Error(string message) =>
        Engine.Log.Report(new BslDiagnostic(BslSeverity.Error, Pos, $"{Name}: {message}", Function));

    /// <summary>Reads a leading optional sign and digits, like C's <c>%d</c>; 0 when there are none.</summary>
    public static int ReadInt(string text)
    {
        var s = text.TrimStart();
        int end = s.Length > 0 && s[0] is '-' or '+' ? 1 : 0;
        int digits = end;
        while (end < s.Length && char.IsAsciiDigit(s[end])) end++;
        return end > digits && int.TryParse(s[..end], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int v) ? v : 0;
    }

    /// <summary>Reads a leading optional sign, digits and fraction, like C's <c>%f</c>; 0 when there are none.</summary>
    public static float ReadFloat(string text)
    {
        var s = text.TrimStart();
        int end = s.Length > 0 && s[0] is '-' or '+' ? 1 : 0;
        while (end < s.Length && char.IsAsciiDigit(s[end])) end++;
        if (end < s.Length && s[end] == '.')
        {
            end++;
            while (end < s.Length && char.IsAsciiDigit(s[end])) end++;
        }
        return float.TryParse(s[..end], NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : 0;
    }
}

public delegate CommandResult CommandHandler(CommandContext call);

public enum CommandKind { Implemented, Stub }

public sealed record CommandInfo(string Name, CommandSignature Signature, CommandHandler Handler, BslType Returns, CommandKind Kind);

/// <summary>
/// The engine commands scripts can call (bsl.md §4.2). Game systems register their handlers here; names the data uses
/// that no system implements are registered as stubs, which warn once per name and return their type's default
/// (spec §7.7). Names are case-sensitive.
/// </summary>
public sealed class CommandRegistry
{
    private readonly Dictionary<string, CommandInfo> _commands = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _aliases = new(StringComparer.Ordinal);

    /// <summary>Adds an implemented command; replaces a stub of that name.</summary>
    /// <exception cref="InvalidOperationException">The name is already implemented or is an alias.</exception>
    public void Register(string name, string signature, CommandHandler handler, BslType returns = BslType.Void)
    {
        if (_aliases.ContainsKey(name)) throw new InvalidOperationException($"'{name}' is an alias");
        if (_commands.TryGetValue(name, out var existing) && existing.Kind == CommandKind.Implemented)
            throw new InvalidOperationException($"command '{name}' is already registered");
        _commands[name] = new CommandInfo(name, CommandSignature.Parse(signature), handler, returns, CommandKind.Implemented);
    }

    /// <summary>Makes <paramref name="alias"/> call <paramref name="target"/> (e.g. <c>playback</c> → <c>chr_playback</c>).</summary>
    public void Alias(string alias, string target)
    {
        if (_commands.ContainsKey(alias)) throw new InvalidOperationException($"'{alias}' is already a command");
        _aliases[alias] = target;
    }

    /// <summary>Adds a stub unless the name is already registered.</summary>
    public void Stub(string name, string signature = "", BslType returns = BslType.Void)
    {
        if (_commands.ContainsKey(name) || _aliases.ContainsKey(name)) return;
        var value = BslValue.Default(returns);
        _commands[name] = new CommandInfo(name, CommandSignature.Parse(signature), _ => CommandResult.Done(value), returns, CommandKind.Stub);
    }

    public CommandInfo? Find(string name)
    {
        if (_aliases.TryGetValue(name, out var target)) name = target;
        return _commands.GetValueOrDefault(name);
    }

    public bool Contains(string name) => Find(name) is not null;

    /// <summary>Every command and alias name.</summary>
    public IReadOnlyCollection<string> Names => _commands.Keys.Concat(_aliases.Keys).ToArray();
}
