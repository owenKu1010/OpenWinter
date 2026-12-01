using OpenWinter.Game.Scripting;
using OpenWinter.Game.Scripting.Compiler;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// NssCompiler.Analyze: a script checked without producing NCS — the first error with its file, line and column,
/// what the script and its includes declare, and what it includes. Compile stays as it was.
/// </summary>
public class NssAnalyzeTests
{
    const string Nwscript = """
        #define ENGINE_STRUCTURE_0 effect
        #define ENGINE_STRUCTURE_1 event
        #define ENGINE_STRUCTURE_2 location
        int TRUE = 1;
        string GREETING = "hello";

        // Says it.
        void PrintString(string sString);
        int GetHitDice(object oCreature);
        effect EffectDamage(int nAmount, int nType = 1);
        """;

    static readonly NssDefinitions Defs = NssDefinitions.Parse(Nwscript);

    static NssAnalysis Analyze(string source, params (string Name, string Source)[] files) =>
        NssCompiler.Analyze(source, "t", Defs, n => files.FirstOrDefault(f => f.Name == n).Source);

    static NssDiagnostic OnlyError(NssAnalysis a)
    {
        var d = Assert.Single(a.Diagnostics);
        Assert.Equal(NssSeverity.Error, d.Severity);
        Assert.True(a.HasErrors);
        return d;
    }

    static NssSymbol Symbol(NssAnalysis a, string name, NssSymbolKind kind) => Assert.Single(a.Symbols, s => s.Name == name && s.Kind == kind);

    [Fact]
    public void ACleanScriptHasNoFindings()
    {
        var a = Analyze("void main()\n{\n    PrintString(GREETING);\n}\n");
        Assert.Empty(a.Diagnostics);
        Assert.False(a.HasErrors);
    }

    [Fact]
    public void ASyntaxErrorIsPlacedByLineAndColumn()
    {
        // The semicolon is missed where the next token stands: line 4, the closing brace in column 1.
        var d = OnlyError(Analyze("void main()\n{\n    int n = 1\n}\n"));
        Assert.Equal(("t", 4, 1, "NO SEMICOLON AFTER EXPRESSION"), (d.File, d.Line, d.Column, d.Message));

        d = OnlyError(Analyze("void main()\n{\n\tif (TRUE PrintString(GREETING);\n}\n"));
        Assert.Equal((3, 11, "NO RIGHT BRACKET ON EXPRESSION"), (d.Line, d.Column, d.Message));       // a tab is one column
    }

    [Fact]
    public void ALexicalErrorIsPlacedByLineAndColumn()
    {
        var d = OnlyError(Analyze("void main()\n{\n    int n = 1 @ 2;\n}\n"));
        Assert.Equal((3, 15, "UNEXPECTED CHARACTER"), (d.Line, d.Column, d.Message));

        d = OnlyError(Analyze("/* a\n   comment */ void main() { PrintString(\"open); }\n"));
        Assert.Equal((2, 41, "UNEXPECTED END OF FILE"), (d.Line, d.Column, d.Message));
    }

    [Fact]
    public void ATypeErrorHasItsLineAndNoColumn()
    {
        var d = OnlyError(Analyze("void main()\n{\n    int n = 1;\n    PrintString(n);\n}\n"));
        Assert.Equal(("t", 4, 0), (d.File, d.Line, d.Column));
        // Worded as Compile words it.
        Assert.Null(NssCompiler.Compile("void main()\n{\n    int n = 1;\n    PrintString(n);\n}\n", "t", Defs, _ => null, out var error));
        Assert.Equal($"t(4): ERROR: {d.Message}", error);
    }

    [Fact]
    public void AnErrorInAnIncludeIsReportedInThatFile()
    {
        var a = Analyze("#include \"inc_a\"\nvoid main() { Twice(1); }\n", ("inc_a", "int Twice(int n)\n{\n    return n * ;\n}\n"));
        var d = OnlyError(a);
        Assert.Equal(("inc_a", 3, 16), (d.File, d.Line, d.Column));
        Assert.Equal([new NssInclude("inc_a", "t", 1, true)], a.Includes);
        // What was declared before the error is still told.
        Assert.Equal("inc_a", Symbol(a, "Twice", NssSymbolKind.Function).File);
    }

    [Fact]
    public void AMissingIncludeIsAnErrorAndIsListedAsNotFound()
    {
        var a = Analyze("#include \"nwscript\"\n  #include \"inc_none\"\nvoid main() { }\n");
        var d = OnlyError(a);
        Assert.Equal((2, 3, "FILE NOT FOUND"), (d.Line, d.Column, d.Message));
        Assert.Equal([new NssInclude("nwscript", "t", 1, true), new NssInclude("inc_none", "t", 2, false)], a.Includes);
    }

    [Fact]
    public void IncludesAreListedWhereTheyStandNestedOnesToo()
    {
        var a = Analyze("#include \"inc_a\"\n#include \"inc_b\"\nvoid main() { }\n",
            ("inc_a", "#include \"inc_b\"\nint A = 1;\n"), ("inc_b", "int B = 2;\n"));
        Assert.Empty(a.Diagnostics);
        Assert.Equal([new NssInclude("inc_a", "t", 1, true), new NssInclude("inc_b", "inc_a", 1, true), new NssInclude("inc_b", "t", 2, true)], a.Includes);
        Assert.Equal("inc_b", Symbol(a, "B", NssSymbolKind.Global).File);
    }

    [Fact]
    public void TheSymbolsTellWhatIsDeclaredAndWhere()
    {
        const string source = """
            struct pair { int first; string second; };
            const int MAX = 3;
            float fScale = 1.5, fOther;
            int Add(int a, int b = 2);

            int Add(int a, int b = 2)
            {
                int sum = a + b;
                return sum;
            }

            struct pair Make(string s = "x\"y") { struct pair p; p.second = s; return p; }

            void main()
            {
                effect e = EffectDamage(Add(MAX));
            }
            """;
        var a = Analyze(source);
        Assert.Empty(a.Diagnostics);

        var s = Symbol(a, "pair", NssSymbolKind.Struct);
        Assert.Equal(("struct pair", "t", 1, 8, false), (s.Type, s.File, s.Line, s.Column, s.Engine));
        s = Symbol(a, "second", NssSymbolKind.Field);
        Assert.Equal(("string", "pair", 1, 33), (s.Type, s.Container, s.Line, s.Column));

        s = Symbol(a, "MAX", NssSymbolKind.Constant);
        Assert.Equal(("int", "const int MAX", 2, 11), (s.Type, s.Signature, s.Line, s.Column));
        s = Symbol(a, "fOther", NssSymbolKind.Global);
        Assert.Equal(("float", "float fOther", 3, 21), (s.Type, s.Signature, s.Line, s.Column));

        // The implementation, not the prototype above it.
        s = Symbol(a, "Add", NssSymbolKind.Function);
        Assert.Equal(("int", "int Add(int a, int b = 2)", 6, 5, ""), (s.Type, s.Signature, s.Line, s.Column, s.Container));
        s = Symbol(a, "b", NssSymbolKind.Parameter);
        Assert.Equal(("int", "Add", 6, 20), (s.Type, s.Container, s.Line, s.Column));
        s = Symbol(a, "sum", NssSymbolKind.Local);
        Assert.Equal(("int", "Add", 8, 9), (s.Type, s.Container, s.Line, s.Column));

        s = Symbol(a, "Make", NssSymbolKind.Function);
        Assert.Equal(("struct pair", "struct pair Make(string s = \"x\\\"y\")"), (s.Type, s.Signature));
        s = Symbol(a, "e", NssSymbolKind.Local);
        Assert.Equal(("effect", "main"), (s.Type, s.Container));
        Assert.DoesNotContain(a.Symbols, x => x.Engine);
    }

    [Fact]
    public void APrototypeAloneIsWhereTheFunctionIs()
    {
        var a = Analyze("int Later(object o);\nvoid main() { }\n");
        var s = Symbol(a, "Later", NssSymbolKind.Function);
        Assert.Equal(("int Later(object o)", 1, 5), (s.Signature, s.Line, s.Column));
    }

    [Fact]
    public void AFileWithNoEntryPointIsWarnedAboutAndStillChecked()
    {
        var a = Analyze("int Twice(int n) { return n * 2; }\n");
        var d = Assert.Single(a.Diagnostics);
        Assert.Equal((NssSeverity.Warning, "NO FUNCTION MAIN() IN SCRIPT", 0), (d.Severity, d.Message, d.Line));
        Assert.False(a.HasErrors);

        // Nothing calls Twice, and its body is checked all the same.
        d = OnlyError(Analyze("int Twice(int n) { return n * GREETING; }\n"));
        Assert.Equal(1, d.Line);

        // So is a function main does not reach, which Compile lets pass.
        const string unused = "void Unused() { PrintString(1); }\nvoid main() { }\n";
        Assert.NotNull(NssCompiler.Compile(unused, "t", Defs, _ => null, out _));
        Assert.Equal(1, OnlyError(Analyze(unused)).Line);
    }

    [Fact]
    public void OnlyMainCountsWhenAsked()
    {
        const string source = "int StartingConditional() { return TRUE; }\n";
        Assert.Empty(Analyze(source).Diagnostics);
        var d = Assert.Single(NssCompiler.Analyze(source, "t", Defs, _ => null, mainOnly: true).Diagnostics);
        Assert.Equal(NssSeverity.Warning, d.Severity);
    }

    [Fact]
    public void TheEngineSymbolsComeFromNwscript()
    {
        var engine = NssCompiler.EngineSymbols(Defs);
        Assert.Same(engine, NssCompiler.EngineSymbols(Defs));
        Assert.All(engine, s => Assert.True(s.Engine && s.File == "nwscript"));
        var f = Assert.Single(engine, s => s.Name == "EffectDamage");
        Assert.Equal((NssSymbolKind.Function, "effect", "effect EffectDamage(int nAmount, int nType = 1)", 10), (f.Kind, f.Type, f.Signature, f.Line));
        var c = Assert.Single(engine, s => s.Name == "GREETING");
        Assert.Equal((NssSymbolKind.Constant, "string", "string GREETING = \"hello\"", 5), (c.Kind, c.Type, c.Signature, c.Line));
    }

    [Fact]
    public void CompileIsAsItWas()
    {
        Assert.Null(NssCompiler.Compile("void main()\n{\n    int n = 1\n}\n", "t", Defs, _ => null, out var error));
        Assert.Equal("t(4): ERROR: NO SEMICOLON AFTER EXPRESSION", error);
        Assert.Null(NssCompiler.Compile("int Twice(int n) { return n * 2; }\n", "t", Defs, _ => null, out error));
        Assert.Equal("t: ERROR: NO FUNCTION MAIN() IN SCRIPT", error);
        Assert.NotNull(NssCompiler.Compile("void main() { PrintString(GREETING); }\n", "t", Defs, _ => null, out error));
        Assert.Equal("", error);
    }
}
