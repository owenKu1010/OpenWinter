using System.Globalization;
using System.Text;

namespace OpenWinter.Game.Scripting;

/// <summary>
/// Debug information for one compiled script (request 234): which source line each stretch of code belongs to, the
/// script's functions, and its variables with where they live on the stack. The in-process compiler writes it when
/// asked (<see cref="Compiler.NssCompiler.Compile(string, string, NssDefinitions, Func{string, string?}, out string, out NcsDebugInfo?, bool)"/>);
/// <see cref="ScriptDebugger"/> reads it to turn lines into breakpoints and stack cells into named values.
/// Offsets are NCS code offsets (as the VM counts them, after the 13-byte header). Stack positions are in bytes: a
/// local's or parameter's from the base of its function's frame (the stack height when the function was entered;
/// parameters are below it, so negative), a global's from the bottom of the globals block.
/// <para>Saved as text by <see cref="ToText"/> (first line "OWDB 1", then one tab-separated record per line);
/// <see cref="Parse"/> reads it back. This is the fork's own format, not the original's .ndb.</para>
/// </summary>
public sealed class NcsDebugInfo
{
    public const string Magic = "OWDB 1";

    /// <summary>The script's name, as the compiler was given it.</summary>
    public string Script = "";
    /// <summary>Size of the globals block in bytes (0: no globals).</summary>
    public int GlobalsSize;
    /// <summary>Where each line's code starts, by offset. A line's code runs until the next entry.</summary>
    public readonly List<NcsDebugLine> Lines = new();
    public readonly List<NcsDebugFunction> Functions = new();
    public readonly List<NcsDebugVariable> Variables = new();
    /// <summary>Structure layouts by name (without "struct "): field name, type, byte offset.</summary>
    public readonly Dictionary<string, List<NcsDebugField>> Structs = new(StringComparer.Ordinal);

    int[]? _starts;

    /// <summary>Notes that the code at <paramref name="offset"/> belongs to a line; an entry at the same offset is replaced.</summary>
    public void AddLine(int offset, string file, int line)
    {
        _starts = null;
        if (Lines.Count > 0 && Lines[^1].Offset == offset) Lines[^1] = new(offset, file, line);
        else Lines.Add(new(offset, file, line));
    }

    int[] Starts()
    {
        if (_starts != null) return _starts;
        Lines.Sort((a, b) => a.Offset.CompareTo(b.Offset));
        return _starts = Lines.Select(l => l.Offset).ToArray();
    }

    /// <summary>Whether a line's code starts at this offset (where stepping stops).</summary>
    public bool IsLineStart(int offset) => Array.BinarySearch(Starts(), offset) >= 0;

    /// <summary>The line the code at <paramref name="offset"/> belongs to, or null (the compiler's own entry code).</summary>
    public NcsDebugLine? LineAt(int offset)
    {
        var s = Starts();
        int i = Array.BinarySearch(s, offset);
        if (i < 0) i = ~i - 1;
        if (i < 0) return null;
        var f = FunctionAt(offset);
        // Code past the end of the function the entry lies in belongs to no line.
        return f != null && Lines[i].Offset < f.Start ? null : Lines[i];
    }

    /// <summary>The function whose code holds <paramref name="offset"/>.</summary>
    public NcsDebugFunction? FunctionAt(int offset)
    {
        NcsDebugFunction? best = null;
        foreach (var f in Functions)
            if (offset >= f.Start && offset < f.End && (best == null || f.End - f.Start < best.End - best.Start)) best = f;
        return best;
    }

    public NcsDebugFunction? Function(string name) => Functions.FirstOrDefault(f => f.Name == name);

    /// <summary>
    /// Where a breakpoint on <paramref name="line"/> of <paramref name="file"/> goes: that line, or the first line after it
    /// with code, and every offset its code starts at. Line 0 and empty offsets: no code at or after the line.
    /// </summary>
    public (int Line, int[] Offsets) BreakpointAt(string file, int line)
    {
        Starts();
        var inFile = Lines.Where(l => string.Equals(l.File, file, StringComparison.OrdinalIgnoreCase) && l.Line >= line).ToList();
        if (inFile.Count == 0) return (0, Array.Empty<int>());
        int at = inFile.Min(l => l.Line);
        return (at, inFile.Where(l => l.Line == at).Select(l => l.Offset).ToArray());
    }

    /// <summary>The variables alive at <paramref name="offset"/>: parameters and locals of the function there, then globals.</summary>
    public IEnumerable<NcsDebugVariable> VariablesAt(int offset)
    {
        var f = FunctionAt(offset);
        foreach (var v in Variables)
            if (v.Kind != NcsDebugVariableKind.Global && f != null && v.Function == f.Name && offset >= v.Start && offset < v.End) yield return v;
    }

    public IEnumerable<NcsDebugVariable> Globals => Variables.Where(v => v.Kind == NcsDebugVariableKind.Global);

    // ------------------------------------------------------------------ text form

    public string ToText()
    {
        var sb = new StringBuilder();
        sb.Append(Magic).Append('\n');
        sb.Append("script\t").Append(Script).Append('\n');
        sb.Append("globals\t").Append(N(GlobalsSize)).Append('\n');
        foreach (var (name, fields) in Structs)
            sb.Append("struct\t").Append(name).Append('\t')
              .Append(string.Join(";", fields.Select(f => $"{f.Name}:{f.Type}:{N(f.Offset)}"))).Append('\n');
        foreach (var f in Functions)
            sb.Append("func\t").Append(N(f.Start)).Append('\t').Append(N(f.End)).Append('\t').Append(N(f.ParamsSize)).Append('\t')
              .Append(f.Returns).Append('\t').Append(f.Name).Append('\n');
        foreach (var v in Variables)
            sb.Append("var\t").Append(v.Kind.ToString().ToLowerInvariant()).Append('\t').Append(N(v.Start)).Append('\t').Append(N(v.End)).Append('\t')
              .Append(N(v.Pos)).Append('\t').Append(v.Type).Append('\t').Append(v.Function).Append('\t').Append(v.Name).Append('\n');
        foreach (var l in Lines)
            sb.Append("line\t").Append(N(l.Offset)).Append('\t').Append(N(l.Line)).Append('\t').Append(l.File).Append('\n');
        return sb.ToString();
    }

    static string N(int v) => v.ToString(CultureInfo.InvariantCulture);
    static int I(string s) => int.Parse(s, NumberStyles.Integer, CultureInfo.InvariantCulture);

    /// <summary>Reads <see cref="ToText"/>'s form; throws <see cref="FormatException"/> when it is not one.</summary>
    public static NcsDebugInfo Parse(string text)
    {
        var lines = text.Replace("\r", "").Split('\n');
        if (lines.Length == 0 || lines[0] != Magic) throw new FormatException("not OWDB 1 debug information");
        var d = new NcsDebugInfo();
        foreach (var line in lines.Skip(1))
        {
            if (line.Length == 0) continue;
            var p = line.Split('\t');
            switch (p[0])
            {
                case "script": d.Script = p[1]; break;
                case "globals": d.GlobalsSize = I(p[1]); break;
                case "struct":
                    d.Structs[p[1]] = p.Length < 3 || p[2].Length == 0 ? new() : p[2].Split(';').Select(f =>
                    {
                        var q = f.Split(':');
                        return new NcsDebugField(q[0], q[1], I(q[2]));
                    }).ToList();
                    break;
                case "func": d.Functions.Add(new NcsDebugFunction { Start = I(p[1]), End = I(p[2]), ParamsSize = I(p[3]), Returns = p[4], Name = p[5] }); break;
                case "var":
                    d.Variables.Add(new NcsDebugVariable
                    {
                        Kind = Enum.Parse<NcsDebugVariableKind>(p[1], ignoreCase: true), Start = I(p[2]), End = I(p[3]), Pos = I(p[4]),
                        Type = p[5], Function = p[6], Name = p[7],
                    });
                    break;
                case "line": d.Lines.Add(new NcsDebugLine(I(p[1]), p[3], I(p[2]))); break;
                default: throw new FormatException($"unknown debug record '{p[0]}'");
            }
        }
        return d;
    }

    /// <summary>The size in bytes of a value of the named type (struct layouts from this script).</summary>
    public int SizeOf(string type) => type switch
    {
        "vector" => 12,
        "void" or "action" => 0,
        _ when type.StartsWith("struct ", StringComparison.Ordinal) =>
            Structs.TryGetValue(type[7..], out var fs) && fs.Count > 0 ? fs[^1].Offset + SizeOf(fs[^1].Type) : 0,
        _ => 4,
    };
}

public readonly record struct NcsDebugLine(int Offset, string File, int Line);

public readonly record struct NcsDebugField(string Name, string Type, int Offset);

public sealed class NcsDebugFunction
{
    public required string Name;
    /// <summary>First code offset and the offset just past its last instruction.</summary>
    public int Start, End;
    /// <summary>Bytes of arguments below the frame base.</summary>
    public int ParamsSize;
    public string Returns = "void";
}

public enum NcsDebugVariableKind { Param, Local, Global }

public sealed class NcsDebugVariable
{
    public required string Name;
    /// <summary>"int", "float", "string", "object", "vector", "struct name", or an engine structure's name ("effect", "location"…).</summary>
    public required string Type;
    public NcsDebugVariableKind Kind;
    /// <summary>The function it belongs to ("" for globals).</summary>
    public string Function = "";
    /// <summary>Byte position: from the function's frame base, or from the bottom of the globals.</summary>
    public int Pos;
    /// <summary>Alive from <see cref="Start"/> up to, not including, <see cref="End"/> (code offsets).</summary>
    public int Start, End = -1;
}
