namespace OniNextgen.Scripting;

/// <summary>
/// The BSL parser (docs/formats/bsl.md §3, R-BslParse). A statement ends at <c>;</c>, which is optional when the token
/// before it ends its line (the END rule). <c>name(</c> is a new-style call; a name followed by a line end, a name or a
/// constant is an old-style call whose arguments are the single tokens up to the line end, bare names becoming string
/// constants. Old-style calls are classified here without knowing the commands; the interpreter decides at run time
/// whether an argument-less one is a call or a plain name (R-BslLoneName). The first syntax error fails the file.
/// </summary>
public static class BslParser
{
    /// <summary>Binary operators and their precedence (bsl.md §3.5); <c>=</c> is handled separately (lowest, right-associative).</summary>
    private static readonly Dictionary<string, int> Precedence = new(StringComparer.Ordinal)
    {
        ["or"] = 5, ["and"] = 5,
        ["eq"] = 10, ["ne"] = 10, ["<"] = 10, [">"] = 10, ["<="] = 10, [">="] = 10,
        ["+"] = 20, ["-"] = 20,
    };

    /// <summary>
    /// The deepest nesting of statements and expressions the parser accepts. The parser and the interpreter recurse on
    /// it, so a crafted or corrupt file nested far deeper would overflow the stack and kill the process; real scripts
    /// stay far below this.
    /// </summary>
    public const int MaxNesting = 256;

    public static ParseResult Parse(string text, string file) => Parse(BslLexer.Lex(text, file), file);

    public static ParseResult Parse(LexResult lexed, string file)
    {
        var diagnostics = new List<BslDiagnostic>(lexed.Diagnostics);
        if (lexed.Failed) return new ParseResult(null, diagnostics);
        try
        {
            var parsed = new Parser(lexed.Tokens, file).File();
            return new ParseResult(parsed, diagnostics);
        }
        catch (SyntaxError e)
        {
            diagnostics.Add(new BslDiagnostic(BslSeverity.Error, e.Pos, e.Message, e.Function));
            return new ParseResult(null, diagnostics);
        }
    }

    private sealed class SyntaxError(SourcePos pos, string message, string? function) : Exception(message)
    {
        public SourcePos Pos { get; } = pos;
        public string? Function { get; } = function;
    }

    private sealed class Parser(IReadOnlyList<Token> tokens, string file)
    {
        private int _p;
        private string? _function;
        private int _depth;

        /// <summary>Enters one nesting level (<see cref="MaxNesting"/>); pair with <see cref="Leave"/>.</summary>
        private void Enter()
        {
            if (++_depth > MaxNesting) throw Error($"nested too deeply (over {MaxNesting} levels)");
        }

        private void Leave() => _depth--;

        private Token Peek(int ahead = 0) => tokens[Math.Min(_p + ahead, tokens.Count - 1)];
        private Token Previous => tokens[_p - 1];
        private Token Next() => tokens[_p++];

        private SyntaxError Error(string message) => new(Peek().Pos, $"{message} (found {Peek()})", _function);

        private bool IsPunct(string text) => Peek().Is(TokenKind.Punct, text);
        private bool IsKeyword(string text) => Peek().Is(TokenKind.Keyword, text);

        private Token Expect(TokenKind kind, string? text, string what)
        {
            var t = Peek();
            if (t.Kind != kind || (text is not null && t.Text != text)) throw Error($"expected {what}");
            _p++;
            return t;
        }

        private void ExpectPunct(string text) => Expect(TokenKind.Punct, text, $"'{text}'");

        /// <summary>The END rule: <c>;</c>, optional when the previous token ends its line.</summary>
        private void End()
        {
            if (IsPunct(";")) _p++;
            else if (!Previous.NewlineAfter) throw Error("expected ';' or a line end");
        }

        public ScriptFile File()
        {
            var globals = new List<VarDecl>();
            var functions = new List<FunctionDef>();
            while (Peek().Kind != TokenKind.End)
            {
                if (IsKeyword("var")) globals.Add(VarDeclaration());
                else if (IsKeyword("func")) functions.Add(Function());
                else throw Error("expected a variable or function definition");
            }
            return new ScriptFile(file, globals, functions, tokens.Count - 1);
        }

        private static BslType? TypeOf(Token t) => t.Kind != TokenKind.Keyword ? null : t.Text switch
        {
            "int" => BslType.Int,
            "float" => BslType.Float,
            "bool" => BslType.Bool,
            "string" => BslType.String,
            "void" => BslType.Void,
            _ => null,
        };

        private BslType Type()
        {
            var type = TypeOf(Peek()) ?? throw Error("expected a type");
            _p++;
            return type;
        }

        private VarDecl VarDeclaration()
        {
            var pos = Next().Pos;
            var type = Type();
            if (type == BslType.Void) throw Error("a variable cannot be void");
            string name = Expect(TokenKind.Name, null, "a variable name").Text;
            Expr? init = null;
            if (IsPunct("="))
            {
                _p++;
                init = Expression();
            }
            ExpectPunct(";");
            return new VarDecl(pos, type, name, init);
        }

        private FunctionDef Function()
        {
            var pos = Next().Pos;
            var returnType = TypeOf(Peek()) is not null ? Type() : BslType.Void;
            var nameToken = Expect(TokenKind.Name, null, "a function name");
            _function = nameToken.Text;
            var parameters = new List<Parameter>();
            if (IsPunct("("))
            {
                _p++;
                if (IsKeyword("void"))
                    _p++;
                else if (!IsPunct(")"))
                {
                    while (true)
                    {
                        var type = Type();
                        if (type == BslType.Void) throw Error("a parameter cannot be void");
                        parameters.Add(new Parameter(type, Expect(TokenKind.Name, null, "a parameter name").Text));
                        if (!IsPunct(",")) break;
                        _p++;
                    }
                }
                ExpectPunct(")");
            }
            var body = Block();
            _function = null;
            return new FunctionDef(nameToken.Text, returnType, parameters, body, pos);
        }

        private BlockStmt Block()
        {
            var pos = Peek().Pos;
            ExpectPunct("{");
            var body = new List<Stmt>();
            while (!IsPunct("}"))
            {
                if (Peek().Kind == TokenKind.End) throw Error("expected '}'");
                if (Statement() is { } s) body.Add(s);
            }
            _p++;
            return new BlockStmt(pos, body);
        }

        /// <summary>One statement; null for an empty one (a lone <c>;</c>).</summary>
        private Stmt? Statement()
        {
            Enter();
            try
            {
                return StatementBody();
            }
            finally
            {
                Leave();
            }
        }

        private Stmt? StatementBody()
        {
            var t = Peek();
            var pos = t.Pos;
            if (t.Is(TokenKind.Punct, "{")) return Block();
            if (t.Is(TokenKind.Punct, ";"))
            {
                _p++;
                return null;
            }
            if (t.Kind == TokenKind.Keyword)
            {
                switch (t.Text)
                {
                    case "var":
                        return VarDeclaration();
                    case "sleep":
                    {
                        _p++;
                        var ticks = Expression();
                        End();
                        return new SleepStmt(pos, ticks);
                    }
                    case "fork":
                    {
                        _p++;
                        var call = CallExpression();
                        End();
                        return new ForkStmt(pos, call);
                    }
                    case "return":
                    {
                        _p++;
                        Expr? value = null;
                        if (!IsPunct(";") && !Previous.NewlineAfter) value = Expression();
                        End();
                        return new ReturnStmt(pos, value);
                    }
                    case "if":
                    {
                        _p++;
                        ExpectPunct("(");
                        var condition = Expression();
                        ExpectPunct(")");
                        var then = Statement() ?? new BlockStmt(pos, Array.Empty<Stmt>());
                        Stmt? otherwise = null;
                        if (IsKeyword("else"))
                        {
                            _p++;
                            otherwise = Statement() ?? new BlockStmt(pos, Array.Empty<Stmt>());
                        }
                        return new IfStmt(pos, condition, then, otherwise);
                    }
                    case "schedule":
                    {
                        _p++;
                        var call = CallExpression();
                        Expr? at = null, repeat = null, every = null;
                        if (IsKeyword("at"))
                        {
                            _p++;
                            at = Expression();
                        }
                        else if (IsKeyword("repeat"))
                        {
                            _p++;
                            repeat = Expression();
                            Expect(TokenKind.Keyword, "every", "'every'");
                            every = Expression();
                        }
                        End();
                        return new ScheduleStmt(pos, call, at, repeat, every);
                    }
                    case "iterate":
                    {
                        _p++;
                        Expect(TokenKind.Keyword, "over", "'over'");
                        string over = Expect(TokenKind.Name, null, "a name").Text;
                        Expect(TokenKind.Keyword, "using", "'using'");
                        string usingName = Expect(TokenKind.Name, null, "a name").Text;
                        var body = Statement() ?? new BlockStmt(pos, Array.Empty<Stmt>());
                        return new IterateStmt(pos, over, usingName, body);
                    }
                }
            }
            var expr = Expression();
            End();
            return new ExprStmt(pos, expr);
        }

        // ---- Expressions: precedence climbing, left-associative (R-BslPrecedence); '=' lowest, right-associative. ----

        private Expr Expression()
        {
            Enter();
            try
            {
                return ExpressionBody();
            }
            finally
            {
                Leave();
            }
        }

        private Expr ExpressionBody()
        {
            var left = Binary(0);
            if (!IsPunct("=")) return left;
            var pos = Next().Pos;
            if (left is not NameRef target) throw new SyntaxError(pos, "the left side of '=' must be a variable name", _function);
            return new Assign(left.Pos, target.Name, Expression());
        }

        private string? BinaryOperator()
        {
            var t = Peek();
            return t.Kind is TokenKind.Punct or TokenKind.Keyword && Precedence.ContainsKey(t.Text) ? t.Text : null;
        }

        private Expr Binary(int minPrecedence)
        {
            var left = Operand();
            while (BinaryOperator() is { } op && Precedence[op] >= minPrecedence)
            {
                var pos = Next().Pos;
                var right = Binary(Precedence[op] + 1);
                left = new Binary(pos, op, left, right);
            }
            return left;
        }

        private Expr Operand()
        {
            var t = Peek();
            if (t.Is(TokenKind.Punct, "("))
            {
                _p++;
                var inner = Expression();
                ExpectPunct(")");
                return inner;
            }
            if (t.Is(TokenKind.Punct, "!"))
            {
                _p++;
                Enter();
                try
                {
                    return new Unary(t.Pos, "!", Operand());
                }
                finally
                {
                    Leave();
                }
            }
            if (t.Kind == TokenKind.Name)
                return IsCallAhead() ? CallExpression() : new NameRef(Next().Pos, t.Text);
            if (t.IsConstant)
            {
                _p++;
                return new Literal(t.Pos, t.Value);
            }
            throw Error("expected an expression");
        }

        /// <summary>A name followed by <c>(</c> (new style), or by a line end, a name or a constant (old style).</summary>
        private bool IsCallAhead()
        {
            var name = Peek();
            var next = Peek(1);
            return next.Is(TokenKind.Punct, "(") || name.NewlineAfter || next.Kind == TokenKind.Name || next.IsConstant;
        }

        private Call CallExpression()
        {
            var nameToken = Expect(TokenKind.Name, null, "a function name");
            var args = new List<Expr>();
            if (IsPunct("("))
            {
                _p++;
                while (!IsPunct(")"))
                {
                    args.Add(Expression());
                    if (!IsPunct(",")) break;
                    _p++;
                }
                ExpectPunct(")");
                return new Call(nameToken.Pos, nameToken.Text, args, OldStyle: false);
            }
            if (!nameToken.NewlineAfter)
            {
                while (true)
                {
                    var a = Peek();
                    if (a.Kind == TokenKind.Name) args.Add(new Literal(a.Pos, BslValue.Of(a.Text)));
                    else if (a.IsConstant) args.Add(new Literal(a.Pos, a.Value));
                    else throw Error("illegal token in an old-style call");
                    _p++;
                    if (a.NewlineAfter) break;
                }
            }
            return new Call(nameToken.Pos, nameToken.Text, args, OldStyle: true);
        }
    }
}
