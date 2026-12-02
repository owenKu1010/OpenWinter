using System.Runtime.CompilerServices;

namespace OpenWinter.Game.Scripting.Compiler;

public enum NssSeverity { Error, Warning }

/// <summary>One finding of <see cref="NssCompiler.Analyze"/>. Line and column are from 1; 0 where not known.</summary>
public sealed record NssDiagnostic(string File, int Line, int Column, NssSeverity Severity, string Message);

public enum NssSymbolKind { Function, Global, Constant, Struct, Field, Parameter, Local }

/// <summary>
/// Something a script declares, and where. <paramref name="Signature"/> is how it is written ("int Foo(object o, int n = 1)",
/// "const int MAX", "struct pair"); <paramref name="Container"/> is the function of a parameter or local and the
/// structure of a field. <paramref name="Engine"/> marks what nwscript.nss declares.
/// </summary>
public sealed record NssSymbol(string Name, NssSymbolKind Kind, string Type, string Signature,
    string File, int Line, int Column, bool Engine, string Container = "");

/// <summary>An #include directive: what it names, where it stands, and whether the file was there.</summary>
public sealed record NssInclude(string Name, string FromFile, int Line, bool Found);

public sealed record NssAnalysis(IReadOnlyList<NssDiagnostic> Diagnostics, IReadOnlyList<NssSymbol> Symbols, IReadOnlyList<NssInclude> Includes)
{
    public bool HasErrors => Diagnostics.Any(d => d.Severity == NssSeverity.Error);
}

/// <summary>
/// The errors one <see cref="NssCompiler.Analyze"/> gathers, in the order found. A line keeps its first error only;
/// where the syntax errors stand is remembered, since what is declared past one cannot be trusted.
/// </summary>
internal sealed class NssErrors
{
    public readonly List<NssCompileException> List = new();
    /// <summary>Declarations that end past a syntax error: their bodies and initialisers are not type-checked.</summary>
    public readonly HashSet<Node> Unchecked = new(ReferenceEqualityComparer.Instance);
    readonly HashSet<(string File, int Line)> _lines = new();
    readonly List<(string File, int Line)> _syntax = new();

    public bool AnySyntax => _syntax.Count > 0;
    public bool Has(string file, int line) => _lines.Contains((file, line));
    public void MarkSyntax(string file, int line) => _syntax.Add((file, line));

    public void Add(NssCompileException e, bool syntax = false)
    {
        if (syntax) MarkSyntax(e.File, e.Line);
        if (_lines.Add((e.File, e.Line))) List.Add(e);
    }

    /// <summary>Whether a syntax error stands at or before this line of the file, or anywhere in another file.</summary>
    public bool SyntaxBefore(string file, int line) => _syntax.Exists(s => s.File != file || s.Line <= line);
}

public static partial class NssCompiler
{
    /// <summary>
    /// Checks a script without producing NCS (a fork addition, for editors): what is wrong with it, what it and its
    /// includes declare, and what it includes. Messages are worded as <see cref="Compile"/> words them. A file with no
    /// entry point (an include file) gets a warning instead, and every function in it is still checked, called or not.
    /// <para>
    /// Several errors come back at once, in the order found (reading, then syntax, then types). After a syntax error
    /// parsing goes on at the next statement or declaration; a line keeps its first error only. Types are checked one
    /// function at a time, each giving its first error at most. What is declared past a syntax error (in the same
    /// file, or anywhere once an included file has one or is missing) is not type-checked, so that one slip does not
    /// bring a row of errors that are not there. Every error has its column.
    /// </para>
    /// Safe to call from any thread: it reads <paramref name="defs"/> and calls <paramref name="include"/>, nothing else.
    /// </summary>
    public static NssAnalysis Analyze(string source, string name, NssDefinitions defs, Func<string, string?> include, bool mainOnly = false)
    {
        var diagnostics = new List<NssDiagnostic>();
        var symbols = new List<NssSymbol>();
        var includes = new List<NssInclude>();
        var errors = new NssErrors();
        bool hasMain = true;
        try
        {
            var decls = NssParser.Parse(source, name, defs.EngineStructures, include, symbols, includes, errors);
            // A declaration lost to a syntax error may have been the entry point: no warning then.
            hasMain = NssCodeGen.Check(defs, decls, name, mainOnly, errors) || errors.AnySyntax;
        }
        catch (NssCompileException e)
        {
            errors.Add(e);
        }
        foreach (var e in errors.List) diagnostics.Add(new NssDiagnostic(e.File, e.Line, e.Column, NssSeverity.Error, e.Message));
        if (!hasMain) diagnostics.Add(new NssDiagnostic(name, 0, 0, NssSeverity.Warning, "NO FUNCTION MAIN() IN SCRIPT"));
        return new NssAnalysis(diagnostics, symbols, includes);
    }

    static readonly ConditionalWeakTable<NssDefinitions, IReadOnlyList<NssSymbol>> Engine = new();

    /// <summary>
    /// What nwscript.nss declares, as symbols (file "nwscript", column 0): the engine functions and constants. Built
    /// once per <paramref name="defs"/>; <see cref="Analyze"/> does not repeat them in its own list.
    /// </summary>
    public static IReadOnlyList<NssSymbol> EngineSymbols(NssDefinitions defs) => Engine.GetValue(defs, static d =>
    {
        var list = new List<NssSymbol>(d.Functions.Count + d.Constants.Count);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var f in d.Functions)
        {
            if (!seen.Add(f.Name)) continue;
            string ps = string.Join(", ", f.Params.Select(p => Word(p.Type) + " " + p.Name + (p.Default != null ? " = " + p.Default : "")));
            list.Add(new NssSymbol(f.Name, NssSymbolKind.Function, Word(f.Returns), $"{Word(f.Returns)} {f.Name}({ps})", "nwscript", d.Lines.GetValueOrDefault(f.Name), 0, true));
        }
        foreach (var (n, c) in d.Constants)
            list.Add(new NssSymbol(n, NssSymbolKind.Constant, Word(c.Type), $"{Word(c.Type)} {n} = {c.Value}", "nwscript", d.Lines.GetValueOrDefault(n), 0, true));
        return list;
    });

    static string Word(NssType t) => t.ToString().ToLowerInvariant();
}
