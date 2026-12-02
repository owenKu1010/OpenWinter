namespace OpenWinter.Game.Scripting.Compiler;

// ---- syntax tree ----

/// <summary>A type as written: a builtin (int, float, ...), an engine structure, or "struct Name".</summary>
public sealed record TypeRef(string Name, string? StructName = null)
{
    public bool IsStruct => StructName != null;
    public override string ToString() => StructName != null ? "struct " + StructName : Name;
}

public abstract record Node(int Line, string File)
{
    /// <summary>From 1; 0 where the node was not built from source.</summary>
    public int Column { get; init; }
}

public abstract record Expr(int Line, string File) : Node(Line, File);
public sealed record IntLit(int Line, string File, int Value) : Expr(Line, File);
public sealed record FloatLit(int Line, string File, float Value) : Expr(Line, File);
public sealed record StringLit(int Line, string File, string Value) : Expr(Line, File);
public sealed record ObjectLit(int Line, string File, bool Self) : Expr(Line, File);
public sealed record VectorLit(int Line, string File, Expr X, Expr Y, Expr Z) : Expr(Line, File);
public sealed record NameExpr(int Line, string File, string Name) : Expr(Line, File);
public sealed record CallExpr(int Line, string File, string Name, List<Expr> Args) : Expr(Line, File);
public sealed record MemberExpr(int Line, string File, Expr Target, string Field) : Expr(Line, File);
public sealed record UnaryExpr(int Line, string File, string Op, Expr Operand) : Expr(Line, File);
/// <summary>++/-- before (Prefix) or after the operand.</summary>
public sealed record IncDecExpr(int Line, string File, string Op, Expr Target, bool Prefix) : Expr(Line, File);
public sealed record BinaryExpr(int Line, string File, string Op, Expr Left, Expr Right) : Expr(Line, File);
public sealed record AssignExpr(int Line, string File, string Op, Expr Target, Expr Value) : Expr(Line, File);
public sealed record CondExpr(int Line, string File, Expr Cond, Expr Then, Expr Else) : Expr(Line, File);

public abstract record Stmt(int Line, string File) : Node(Line, File);
public sealed record BlockStmt(int Line, string File, List<Stmt> Body) : Stmt(Line, File);
public sealed record VarDeclStmt(int Line, string File, TypeRef Type, List<(string Name, Expr? Init, int Line, int Column)> Vars, bool Const) : Stmt(Line, File);
public sealed record ExprStmt(int Line, string File, Expr Expr) : Stmt(Line, File);
public sealed record IfStmt(int Line, string File, Expr Cond, Stmt Then, Stmt? Else) : Stmt(Line, File);
public sealed record WhileStmt(int Line, string File, Expr Cond, Stmt Body) : Stmt(Line, File);
public sealed record DoStmt(int Line, string File, Stmt Body, Expr Cond) : Stmt(Line, File);
public sealed record ForStmt(int Line, string File, Expr? Init, Expr? Cond, Expr? Step, Stmt Body) : Stmt(Line, File);
public sealed record SwitchStmt(int Line, string File, Expr Value, List<Stmt> Body) : Stmt(Line, File);
public sealed record CaseStmt(int Line, string File, Expr? Value) : Stmt(Line, File);
public sealed record BreakStmt(int Line, string File) : Stmt(Line, File);
public sealed record ContinueStmt(int Line, string File) : Stmt(Line, File);
public sealed record ReturnStmt(int Line, string File, Expr? Value) : Stmt(Line, File);
public sealed record EmptyStmt(int Line, string File) : Stmt(Line, File);

public sealed record Param(TypeRef Type, string Name, Expr? Default);
public sealed record FunctionDecl(int Line, string File, TypeRef Returns, string Name, List<Param> Params, BlockStmt? Body) : Node(Line, File);
public sealed record StructDecl(int Line, string File, string Name, List<(TypeRef Type, string Name)> Fields) : Node(Line, File);
public sealed record GlobalDecl(int Line, string File, VarDeclStmt Decl) : Node(Line, File);

/// <summary>Recursive-descent parser for NWScript; includes are expanded through <paramref name="include"/>.</summary>
public sealed class NssParser
{
    readonly List<Token> _t;
    int _p;
    readonly HashSet<string> _engineTypes;
    readonly Func<string, string?> _include;
    readonly HashSet<string> _included;
    // What NssCompiler.Analyze collects on the way; null when only compiling.
    readonly List<NssSymbol>? _symbols;
    readonly List<NssInclude>? _includes;
    // Where NssCompiler.Analyze gathers errors; with it a syntax error is noted and parsing goes on. Null: it throws.
    readonly NssErrors? _errors;
    string _function = "";
    readonly List<(TypeRef Type, Token Name)> _params = new();

    public readonly List<Node> Decls = new();

    NssParser(List<Token> tokens, HashSet<string> engineTypes, Func<string, string?> include, HashSet<string> included,
        List<NssSymbol>? symbols = null, List<NssInclude>? includes = null, NssErrors? errors = null)
    {
        _errors = errors;
        _t = tokens;
        _engineTypes = engineTypes;
        _include = include;
        _included = included;
        _symbols = symbols;
        _includes = includes;
    }

    /// <summary>
    /// Parses as the plain overload does, and notes what is declared and included on the way; what was seen before a
    /// syntax error stays in the lists.
    /// </summary>
    public static List<Node> Parse(string source, string file, IEnumerable<string> engineTypes, Func<string, string?> include,
        List<NssSymbol> symbols, List<NssInclude> includes)
    {
        var types = new HashSet<string>(engineTypes, StringComparer.Ordinal);
        var included = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { file };
        var p = new NssParser(NssLexer.Tokenize(source, file, types), types, include, included, symbols, includes);
        p.TopLevel();
        return p.Decls;
    }

    /// <summary>
    /// Parses as above, but goes on past errors, noting them in <paramref name="errors"/>: after one in a statement
    /// at the next statement, after one in a declaration at the next declaration.
    /// </summary>
    internal static List<Node> Parse(string source, string file, IEnumerable<string> engineTypes, Func<string, string?> include,
        List<NssSymbol> symbols, List<NssInclude> includes, NssErrors errors)
    {
        var types = new HashSet<string>(engineTypes, StringComparer.Ordinal);
        var included = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { file };
        var p = new NssParser(NssLexer.Tokenize(source, file, types, errors), types, include, included, symbols, includes, errors);
        p.TopLevel();
        return p.Decls;
    }

    /// <summary>
    /// Notes a syntax error unless it only follows from one already noted: the token before it stands on a line that
    /// has an error (an unfinished string, say, makes the next line look wrong too).
    /// </summary>
    void Report(NssCompileException e)
    {
        var before = _t[Math.Max(Math.Min(_p, _t.Count - 1) - 1, 0)];
        if (_errors!.Has(before.File, before.Line)) _errors.MarkSyntax(e.File, e.Line);
        else _errors.Add(e, syntax: true);
    }

    /// <summary>Adds a declaration; one that ends past a syntax error is marked as not to be type-checked.</summary>
    void Declare(Node d)
    {
        Decls.Add(d);
        if (_errors != null && _errors.SyntaxBefore(d.File, _t[Math.Max(_p - 1, 0)].Line)) _errors.Unchecked.Add(d);
    }

    /// <summary>Skips to where the next declaration starts: past a semicolon or a balanced closing brace.</summary>
    void SkipDeclaration()
    {
        for (int depth = 0; Cur.Kind != TokenKind.End; _p++)
        {
            if (Cur.Kind != TokenKind.Operator) continue;
            if (Cur.Text == "{") depth++;
            else if (Cur.Text == "}" && --depth <= 0) { _p++; return; }
            else if (Cur.Text == ";" && depth == 0) { _p++; return; }
        }
    }

    /// <summary>Skips to where the next statement of the block starts: past a semicolon, or up to the block's closing brace.</summary>
    void SkipStatement()
    {
        for (int depth = 0; Cur.Kind != TokenKind.End; _p++)
        {
            if (Cur.Kind != TokenKind.Operator) continue;
            if (Cur.Text == "{") depth++;
            else if (Cur.Text == "}") { if (depth == 0) return; if (--depth == 0) { _p++; return; } }
            else if (Cur.Text == ";" && depth == 0) { _p++; return; }
        }
    }

    void Note(Token at, NssSymbolKind kind, string type, string signature, string container = "") =>
        _symbols?.Add(new NssSymbol(at.Text, kind, type, signature, at.File, at.Line, at.Column, false, container));

    static bool IsOp(Token t, string text) => t.Kind == TokenKind.Operator && t.Text == text;

    /// <summary>The source between two tokens, respaced.</summary>
    string Text(int from, int to)
    {
        var sb = new System.Text.StringBuilder();
        for (int i = from; i < to; i++)
        {
            var t = _t[i];
            if (i > from)
            {
                var b = _t[i - 1];
                bool words = t.Kind != TokenKind.Operator && b.Kind != TokenKind.Operator;
                if (words || IsOp(b, ",") || IsOp(t, "=") || IsOp(b, "=")) sb.Append(' ');
            }
            if (t.Kind == TokenKind.String) sb.Append("\"").Append(t.Text.Replace("\"", "\\" + "\"").Replace("\n", "\\" + "n")).Append("\"");
            else sb.Append(t.Text);
        }
        return sb.ToString();
    }

    public static List<Node> Parse(string source, string file, IEnumerable<string> engineTypes, Func<string, string?> include)
    {
        var types = new HashSet<string>(engineTypes, StringComparer.Ordinal);
        var included = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { file };
        var p = new NssParser(NssLexer.Tokenize(source, file, types), types, include, included);
        p.TopLevel();
        return p.Decls;
    }

    /// <summary>Parses a lone expression (a default parameter value from nwscript.nss).</summary>
    public static Expr ParseExpression(string text, IEnumerable<string> engineTypes)
    {
        var types = new HashSet<string>(engineTypes, StringComparer.Ordinal);
        var p = new NssParser(NssLexer.Tokenize(text, "nwscript", types), types, _ => null, new HashSet<string>());
        return p.Expression();
    }

    Token Cur => _t[_p];
    Token Peek(int n = 1) => _t[Math.Min(_p + n, _t.Count - 1)];
    bool Is(string text) => Cur.Kind is TokenKind.Operator or TokenKind.Keyword && Cur.Text == text;
    bool Accept(string text)
    {
        if (!Is(text)) return false;
        _p++;
        return true;
    }
    NssCompileException Error(string message, Token? at = null) => new((at ?? Cur).File, (at ?? Cur).Line, message, (at ?? Cur).Column);
    void Expect(string text, string message)
    {
        if (!Accept(text)) throw Error(message);
    }

    bool IsTypeStart() =>
        Cur.Kind == TokenKind.Keyword && (Cur.Text is "int" or "float" or "string" or "object" or "vector" or "void" or "struct" or "action" || _engineTypes.Contains(Cur.Text));

    TypeRef ParseType()
    {
        var t = Cur;
        if (Accept("struct"))
        {
            if (Cur.Kind != TokenKind.Identifier) throw Error("UNDEFINED STRUCTURE");
            return new TypeRef("struct", _t[_p++].Text);
        }
        if (!IsTypeStart()) throw Error("VARIABLE DEFINED WITHOUT TYPE");
        _p++;
        return new TypeRef(t.Text);
    }

    void TopLevel()
    {
        while (Cur.Kind != TokenKind.End)
        {
            if (_errors == null) { Declaration(); continue; }
            try { Declaration(); }
            catch (NssCompileException e)
            {
                Report(e);
                SkipDeclaration();
            }
        }
    }

    void Declaration()
    {
        {
            if (Cur.Kind == TokenKind.Include)
            {
                var name = Cur.Text;
                var at = Cur;
                _p++;
                if (name.Equals("nwscript", StringComparison.OrdinalIgnoreCase) || !_included.Add(name))
                {
                    _includes?.Add(new NssInclude(name, at.File, at.Line, true));
                    return;
                }
                var src = _include(name);
                _includes?.Add(new NssInclude(name, at.File, at.Line, src != null));
                if (src == null)
                {
                    var missing = new NssCompileException(at.File, at.Line, "FILE NOT FOUND", at.Column);
                    if (_errors == null) throw missing;
                    // What the file would have declared is unknown from here on.
                    _errors.Add(missing, syntax: true);
                    return;
                }
                var inner = new NssParser(NssLexer.Tokenize(src, name, _engineTypes, _errors), _engineTypes, _include, _included, _symbols, _includes, _errors);
                inner.TopLevel();
                Decls.AddRange(inner.Decls);
                return;
            }
            if (Cur.Kind == TokenKind.Define) { _p++; return; }
            if (Accept(";")) return;
            var start = Cur;
            bool isConst = Accept("const");
            if (Is("struct") && Peek().Kind == TokenKind.Identifier && Peek(2).Text == "{")
            {
                var structName = Peek();
                _p += 2;
                Declare(StructBody(start, structName));
                return;
            }
            int from = _p;
            var type = ParseType();
            if (Cur.Kind != TokenKind.Identifier) throw Error("FUNCTION DEFINITION MISSING NAME");
            var name1 = Cur;
            if (Peek().Text == "(" && Peek().Kind == TokenKind.Operator)
            {
                _p += 2;
                var ps = Params();
                string signature = _symbols != null ? Text(from, _p) : "";
                if (Accept(";"))
                {
                    // A prototype stands until the implementation is seen, which then is where the function is.
                    if (_symbols != null && !_symbols.Exists(s => s.Kind == NssSymbolKind.Function && s.Name == name1.Text))
                        Note(name1, NssSymbolKind.Function, type.ToString(), signature);
                    Declare(new FunctionDecl(start.Line, start.File, type, name1.Text, ps, null) { Column = start.Column });
                    return;
                }
                if (!Is("{")) throw Error("NO SEMICOLON AFTER EXPRESSION");
                if (_symbols != null)
                {
                    _symbols.RemoveAll(s => s.Kind == NssSymbolKind.Function && s.Name == name1.Text);
                    Note(name1, NssSymbolKind.Function, type.ToString(), signature);
                    foreach (var (pt, pn) in _params) Note(pn, NssSymbolKind.Parameter, pt.ToString(), pt + " " + pn.Text, name1.Text);
                }
                _function = name1.Text;
                try { Declare(new FunctionDecl(start.Line, start.File, type, name1.Text, ps, Block()) { Column = start.Column }); }
                finally { _function = ""; }
                return;
            }
            Declare(new GlobalDecl(start.Line, start.File, VarList(start, type, isConst)) { Column = start.Column });
        }
    }

    StructDecl StructBody(Token start, Token name)
    {
        Expect("{", "NO LEFT BRACE ON STRUCTURE");
        Note(name, NssSymbolKind.Struct, "struct " + name.Text, "struct " + name.Text);
        var fields = new List<(TypeRef, string)>();
        while (!Accept("}"))
        {
            var ft = ParseType();
            do
            {
                if (Cur.Kind != TokenKind.Identifier) throw Error("BAD VARIABLE NAME");
                Note(Cur, NssSymbolKind.Field, ft.ToString(), ft + " " + Cur.Text, name.Text);
                fields.Add((ft, _t[_p++].Text));
            } while (Accept(","));
            Expect(";", "NO SEMICOLON AFTER EXPRESSION");
        }
        Expect(";", "NO SEMICOLON AFTER STRUCTURE");
        return new StructDecl(start.Line, start.File, name.Text, fields) { Column = start.Column };
    }

    List<Param> Params()
    {
        var ps = new List<Param>();
        _params.Clear();
        if (Accept(")")) return ps;
        do
        {
            if (Is("void") && Peek().Text == ")") { _p++; break; }
            var pt = ParseType();
            if (Cur.Kind != TokenKind.Identifier) throw Error("MALFORMED PARAMETER LIST");
            _params.Add((pt, Cur));
            var pn = _t[_p++].Text;
            Expr? def = Accept("=") ? Expression() : null;
            ps.Add(new Param(pt, pn, def));
        } while (Accept(","));
        Expect(")", "MALFORMED PARAMETER LIST");
        return ps;
    }

    VarDeclStmt VarList(Token start, TypeRef type, bool isConst)
    {
        var vars = new List<(string, Expr?, int, int)>();
        do
        {
            if (Cur.Kind != TokenKind.Identifier) throw Error("BAD VARIABLE NAME");
            var n = _t[_p++];
            if (_symbols != null)
                Note(n, _function.Length > 0 ? NssSymbolKind.Local : isConst ? NssSymbolKind.Constant : NssSymbolKind.Global,
                    type.ToString(), (isConst ? "const " : "") + type + " " + n.Text, _function);
            Expr? init = Accept("=") ? Expression() : null;
            vars.Add((n.Text, init, n.Line, n.Column));
        } while (Accept(","));
        Expect(";", "NO SEMICOLON AFTER EXPRESSION");
        return new VarDeclStmt(start.Line, start.File, type, vars, isConst) { Column = start.Column };
    }

    // ---- statements ----

    BlockStmt Block()
    {
        var start = Cur;
        Expect("{", "NO LEFT BRACE ON STATEMENT");
        var body = new List<Stmt>();
        while (!Is("}"))
        {
            if (Cur.Kind == TokenKind.End) throw Error("UNEXPECTED END COMPOUND STATEMENT");
            if (_errors == null) { body.Add(Statement()); continue; }
            try { body.Add(Statement()); }
            catch (NssCompileException e)
            {
                Report(e);
                SkipStatement();
            }
        }
        _p++;
        return new BlockStmt(start.Line, start.File, body) { Column = start.Column };
    }

    Stmt Statement()
    {
        var t = Cur;
        if (Is("{")) return Block();
        if (Accept(";")) return new EmptyStmt(t.Line, t.File) { Column = t.Column };
        if (Is("const") || IsTypeStart())
        {
            bool isConst = Accept("const");
            var type = ParseType();
            return VarList(t, type, isConst);
        }
        if (Accept("if"))
        {
            Expect("(", "NO LEFT BRACKET ON EXPRESSION");
            var c = Expression();
            Expect(")", "NO RIGHT BRACKET ON EXPRESSION");
            var then = Statement();
            Stmt? els = Accept("else") ? Statement() : null;
            return new IfStmt(t.Line, t.File, c, then, els) { Column = t.Column };
        }
        if (Accept("while"))
        {
            Expect("(", "NO LEFT BRACKET ON EXPRESSION");
            var c = Expression();
            Expect(")", "NO RIGHT BRACKET ON EXPRESSION");
            return new WhileStmt(t.Line, t.File, c, Statement()) { Column = t.Column };
        }
        if (Accept("do"))
        {
            var body = Statement();
            Expect("while", "NO WHILE AFTER DO KEYWORD");
            Expect("(", "NO LEFT BRACKET ON EXPRESSION");
            var c = Expression();
            Expect(")", "NO RIGHT BRACKET ON EXPRESSION");
            Expect(";", "NO SEMICOLON AFTER EXPRESSION");
            return new DoStmt(t.Line, t.File, body, c) { Column = t.Column };
        }
        if (Accept("for"))
        {
            Expect("(", "NO LEFT BRACKET ON EXPRESSION");
            Expr? init = Is(";") ? null : Expression();
            Expect(";", "NO SEMICOLON AFTER EXPRESSION");
            Expr? cond = Is(";") ? null : Expression();
            Expect(";", "NO SEMICOLON AFTER EXPRESSION");
            Expr? step = Is(")") ? null : Expression();
            Expect(")", "NO RIGHT BRACKET ON EXPRESSION");
            return new ForStmt(t.Line, t.File, init, cond, step, Statement()) { Column = t.Column };
        }
        if (Accept("switch"))
        {
            Expect("(", "NO LEFT BRACKET ON EXPRESSION");
            var v = Expression();
            Expect(")", "NO RIGHT BRACKET ON EXPRESSION");
            var block = Block();
            return new SwitchStmt(t.Line, t.File, v, block.Body) { Column = t.Column };
        }
        if (Accept("case"))
        {
            var v = Expression();
            Expect(":", "NO COLON AFTER CASE LABEL");
            return new CaseStmt(t.Line, t.File, v) { Column = t.Column };
        }
        if (Accept("default"))
        {
            Expect(":", "NO COLON AFTER DEFAULT LABEL");
            return new CaseStmt(t.Line, t.File, null) { Column = t.Column };
        }
        if (Accept("break")) { Expect(";", "NO SEMICOLON AFTER EXPRESSION"); return new BreakStmt(t.Line, t.File) { Column = t.Column }; }
        if (Accept("continue")) { Expect(";", "NO SEMICOLON AFTER EXPRESSION"); return new ContinueStmt(t.Line, t.File) { Column = t.Column }; }
        if (Accept("return"))
        {
            Expr? v = Is(";") ? null : Expression();
            Expect(";", "NO SEMICOLON AFTER EXPRESSION");
            return new ReturnStmt(t.Line, t.File, v) { Column = t.Column };
        }
        if (Is("else")) throw Error("ELSE WITHOUT CORRESPONDING IF");
        var e = Expression();
        Expect(";", "NO SEMICOLON AFTER EXPRESSION");
        return new ExprStmt(t.Line, t.File, e) { Column = t.Column };
    }

    // ---- expressions (C precedence) ----

    public Expr Expression() => Assignment();

    static readonly HashSet<string> AssignOps = new() { "=", "+=", "-=", "*=", "/=", "%=", "&=", "|=", "^=", "<<=", ">>=", ">>>=" };

    Expr Assignment()
    {
        var left = Conditional();
        if (Cur.Kind == TokenKind.Operator && AssignOps.Contains(Cur.Text))
        {
            var op = _t[_p++];
            var right = Assignment();
            return new AssignExpr(op.Line, op.File, op.Text, left, right) { Column = op.Column };
        }
        return left;
    }

    Expr Conditional()
    {
        var c = Binary(0);
        if (Is("?"))
        {
            var q = _t[_p++];
            var a = Assignment();
            Expect(":", "NO COLON IN CONDITIONAL EXPRESSION");
            var b = Assignment();
            return new CondExpr(q.Line, q.File, c, a, b) { Column = q.Column };
        }
        return c;
    }

    static readonly string[][] Levels =
    {
        new[] { "||" }, new[] { "&&" }, new[] { "|" }, new[] { "^" }, new[] { "&" },
        new[] { "==", "!=" }, new[] { "<", "<=", ">", ">=" }, new[] { "<<", ">>", ">>>" },
        new[] { "+", "-" }, new[] { "*", "/", "%" },
    };

    Expr Binary(int level)
    {
        if (level == Levels.Length) return Unary();
        var left = Binary(level + 1);
        while (Cur.Kind == TokenKind.Operator && Array.IndexOf(Levels[level], Cur.Text) >= 0)
        {
            var op = _t[_p++];
            var right = Binary(level + 1);
            left = new BinaryExpr(op.Line, op.File, op.Text, left, right) { Column = op.Column };
        }
        return left;
    }

    Expr Unary()
    {
        var t = Cur;
        if (Cur.Kind == TokenKind.Operator && Cur.Text is "-" or "!" or "~" or "+")
        {
            _p++;
            var operand = Unary();
            return t.Text == "+" ? operand : new UnaryExpr(t.Line, t.File, t.Text, operand) { Column = t.Column };
        }
        if (Cur.Kind == TokenKind.Operator && Cur.Text is "++" or "--")
        {
            _p++;
            return new IncDecExpr(t.Line, t.File, t.Text, Unary(), true) { Column = t.Column };
        }
        return Postfix();
    }

    Expr Postfix()
    {
        var e = Primary();
        while (true)
        {
            var t = Cur;
            if (Accept("."))
            {
                if (Cur.Kind != TokenKind.Identifier) throw Error("UNDEFINED FIELD IN STRUCTURE");
                e = new MemberExpr(t.Line, t.File, e, _t[_p++].Text) { Column = t.Column };
            }
            else if (Cur.Kind == TokenKind.Operator && Cur.Text is "++" or "--")
            {
                _p++;
                e = new IncDecExpr(t.Line, t.File, t.Text, e, false) { Column = t.Column };
            }
            else return e;
        }
    }

    Expr Primary()
    {
        var t = Cur;
        switch (t.Kind)
        {
            case TokenKind.Int: _p++; return new IntLit(t.Line, t.File, t.IntValue) { Column = t.Column };
            case TokenKind.Float: _p++; return new FloatLit(t.Line, t.File, t.FloatValue) { Column = t.Column };
            case TokenKind.String: _p++; return new StringLit(t.Line, t.File, t.Text) { Column = t.Column };
            case TokenKind.Identifier:
                _p++;
                if (t.Text == "OBJECT_SELF") return new ObjectLit(t.Line, t.File, true) { Column = t.Column };
                if (t.Text == "OBJECT_INVALID") return new ObjectLit(t.Line, t.File, false) { Column = t.Column };
                if (Accept("("))
                {
                    var args = new List<Expr>();
                    if (!Accept(")"))
                    {
                        do args.Add(Assignment()); while (Accept(","));
                        Expect(")", "NO RIGHT BRACKET ON EXPRESSION");
                    }
                    return new CallExpr(t.Line, t.File, t.Text, args) { Column = t.Column };
                }
                return new NameExpr(t.Line, t.File, t.Text) { Column = t.Column };
            case TokenKind.Operator when t.Text == "(":
            {
                _p++;
                var e = Expression();
                Expect(")", "NO RIGHT BRACKET ON EXPRESSION");
                return e;
            }
            case TokenKind.Operator when t.Text == "[":
            {
                _p++;
                Expr x = Is("]") ? new FloatLit(t.Line, t.File, 0) { Column = t.Column } : Expression(), y = new FloatLit(t.Line, t.File, 0) { Column = t.Column }, z = new FloatLit(t.Line, t.File, 0) { Column = t.Column };
                if (Accept(",")) { y = Expression(); if (Accept(",")) z = Expression(); }
                Expect("]", "NO RIGHT BRACKET ON VECTOR");
                return new VectorLit(t.Line, t.File, x, y, z) { Column = t.Column };
            }
            case TokenKind.End: throw Error("UNEXPECTED END OF FILE");
            default: throw Error("NO SEMICOLON AFTER EXPRESSION");
        }
    }
}
