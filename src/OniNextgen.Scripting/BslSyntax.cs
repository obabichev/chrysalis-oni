using System.Globalization;

namespace OniNextgen.Scripting;

/// <summary>A place in a script: the file (as given to the lexer) and the 1-based line.</summary>
public readonly record struct SourcePos(string File, int Line)
{
    public override string ToString() => $"{File}:{Line}";
}

public enum BslSeverity { Debug, Warning, Error }

/// <summary>One message about a script: lexing, parsing, loading or running it (R-BslErrors).</summary>
public sealed record BslDiagnostic(BslSeverity Severity, SourcePos Pos, string Message, string? Function = null)
{
    public override string ToString() =>
        $"{Severity.ToString().ToLowerInvariant()} {Pos}{(Function is null ? "" : $" ({Function})")}: {Message}";
}

/// <summary>BSL's value types (docs/formats/bsl.md §3.4).</summary>
public enum BslType { Void, Int, Float, Bool, String }

/// <summary>
/// A BSL value. Only the field of its <see cref="Type"/> is meaningful; a bool keeps 0 or 1 in <see cref="Int"/>.
/// Defaults (R-BslTypes): 0, 0.0, false, "".
/// </summary>
public readonly record struct BslValue(BslType Type, int Int, float Float, string? String)
{
    public static readonly BslValue Void = new(BslType.Void, 0, 0, null);

    public static BslValue Of(int value) => new(BslType.Int, value, 0, null);
    public static BslValue Of(float value) => new(BslType.Float, 0, value, null);
    public static BslValue Of(bool value) => new(BslType.Bool, value ? 1 : 0, 0, null);
    public static BslValue Of(string value) => new(BslType.String, 0, 0, value);

    public static BslValue Default(BslType type) => type switch
    {
        BslType.Int => Of(0),
        BslType.Float => Of(0f),
        BslType.Bool => Of(false),
        BslType.String => Of(""),
        _ => Void,
    };

    /// <summary>Truth for conditions: non-zero numbers and true; a string is true when it is not empty.</summary>
    public bool AsBool => Type switch
    {
        BslType.Int or BslType.Bool => Int != 0,
        BslType.Float => Float != 0,
        BslType.String => !string.IsNullOrEmpty(String),
        _ => false,
    };

    /// <summary>The value as the debug output shows it.</summary>
    public string Text => Type switch
    {
        BslType.Int => Int.ToString(CultureInfo.InvariantCulture),
        BslType.Float => Float.ToString(CultureInfo.InvariantCulture),
        BslType.Bool => Int != 0 ? "true" : "false",
        BslType.String => String ?? "",
        _ => "",
    };

    public override string ToString() => Type == BslType.String ? $"\"{String}\"" : Text;
}

public enum TokenKind { Name, Int, Float, String, Keyword, Punct, End }

/// <summary>
/// One token. <see cref="NewlineAfter"/> is the line-end flag the parser uses as a statement end (R-BslLex): a line end
/// sets it on the token before it, a <c>#</c> comment swallows its line end without setting it, the end of the file
/// sets it. Numbers, strings and <c>true</c>/<c>false</c> carry their <see cref="Value"/>.
/// </summary>
public readonly record struct Token(TokenKind Kind, string Text, BslValue Value, bool NewlineAfter, SourcePos Pos)
{
    public bool IsConstant => Kind is TokenKind.Int or TokenKind.Float or TokenKind.String
        || Kind == TokenKind.Keyword && Text is "true" or "false";

    public bool Is(TokenKind kind, string text) => Kind == kind && Text == text;

    public override string ToString() => Kind == TokenKind.End ? "end of file" : $"'{Text}'";
}

public sealed record LexResult(IReadOnlyList<Token> Tokens, IReadOnlyList<BslDiagnostic> Diagnostics)
{
    public bool Failed => Diagnostics.Any(d => d.Severity == BslSeverity.Error);
}

// ---- Syntax tree (R-BslParse). Every node keeps the file and line it starts on. ----

public abstract record Expr(SourcePos Pos);

/// <summary>A constant; old-style call arguments are literals too (a bare name becomes its spelling as a string).</summary>
public sealed record Literal(SourcePos Pos, BslValue Value) : Expr(Pos);

/// <summary>A name read as a value (R-BslNames: local, parameter, global, engine variable, else its spelling).</summary>
public sealed record NameRef(SourcePos Pos, string Name) : Expr(Pos);

/// <summary>
/// A call. New style: <c>name(args)</c>. Old style: <c>name arg arg⏎</c>, arguments single tokens up to the line end
/// (R-BslParse); an old-style call without arguments may turn out to be a plain name at run time (R-BslLoneName).
/// </summary>
public sealed record Call(SourcePos Pos, string Name, IReadOnlyList<Expr> Args, bool OldStyle) : Expr(Pos);

/// <summary><c>!operand</c>.</summary>
public sealed record Unary(SourcePos Pos, string Op, Expr Operand) : Expr(Pos);

/// <summary><c>+ - eq ne &lt; &gt; &lt;= &gt;= and or</c>.</summary>
public sealed record Binary(SourcePos Pos, string Op, Expr Left, Expr Right) : Expr(Pos);

/// <summary><c>name = value</c>; its value is the assigned value.</summary>
public sealed record Assign(SourcePos Pos, string Name, Expr Value) : Expr(Pos);

public abstract record Stmt(SourcePos Pos);

public sealed record BlockStmt(SourcePos Pos, IReadOnlyList<Stmt> Body) : Stmt(Pos);

public sealed record VarDecl(SourcePos Pos, BslType Type, string Name, Expr? Init) : Stmt(Pos);

public sealed record ExprStmt(SourcePos Pos, Expr Expr) : Stmt(Pos);

public sealed record SleepStmt(SourcePos Pos, Expr Ticks) : Stmt(Pos);

public sealed record ForkStmt(SourcePos Pos, Call Call) : Stmt(Pos);

public sealed record ReturnStmt(SourcePos Pos, Expr? Value) : Stmt(Pos);

public sealed record IfStmt(SourcePos Pos, Expr Condition, Stmt Then, Stmt? Else) : Stmt(Pos);

/// <summary><c>schedule f(args) at N</c>, <c>… repeat K every N</c> or plain <c>schedule f(args)</c>.</summary>
public sealed record ScheduleStmt(SourcePos Pos, Call Call, Expr? At, Expr? Repeat, Expr? Every) : Stmt(Pos);

/// <summary><c>iterate over X using Y stmt</c>: parsed only, it fails at run time (bsl.md §5.5).</summary>
public sealed record IterateStmt(SourcePos Pos, string Over, string Using, Stmt Body) : Stmt(Pos);

public sealed record Parameter(BslType Type, string Name);

public sealed record FunctionDef(string Name, BslType ReturnType, IReadOnlyList<Parameter> Parameters, BlockStmt Body, SourcePos Pos);

/// <summary>One parsed <c>.bsl</c> file; <see cref="TokenCount"/> excludes the end-of-file token.</summary>
public sealed record ScriptFile(string Path, IReadOnlyList<VarDecl> Globals, IReadOnlyList<FunctionDef> Functions, int TokenCount);

public sealed record ParseResult(ScriptFile? File, IReadOnlyList<BslDiagnostic> Diagnostics);
