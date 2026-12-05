using OpenWinter.Editor.Commands;
using OpenWinter.Aurora.Resources;
using OpenWinter.Editor.Storage;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Scripting.Compiler;
using Godot;

namespace OpenWinter.Client.Editor;

/// <summary>
/// Script debugging (request 267): breakpoints in the script gutter, kept with the debugger session so they outlive
/// the editor's trip to the game; and the debug information the debugger asks for while a test play runs.
/// </summary>
public partial class EditorScreen
{
    /// <summary>Takes the breakpoints marked in the text into the session (call before the text is replaced or the script closed).</summary>
    void SyncBreakpoints()
    {
        if (_script == null || _code == null) return;
        var lines = new List<int>();
        foreach (var l in _code.GetBreakpointedLines()) lines.Add(System.Convert.ToInt32(l) + 1);
        ScriptDebugSession.SetLines(_script.Name, lines);
    }

    /// <summary>Marks the session's breakpoints of the open script in the gutter.</summary>
    void ShowBreakpoints()
    {
        if (_script == null) return;
        _code.ClearBreakpointedLines();
        if (ScriptDebugSession.Lines.TryGetValue(_script.Name, out var lines))
            foreach (int l in lines) if (l <= _code.GetLineCount()) _code.SetLineAsBreakpoint(l - 1, true);
    }

    /// <summary>Before a test play: the debugger can read the module's scripts, and knows where the breakpoints are.</summary>
    void ArmDebugger()
    {
        SyncBreakpoints();
        if (_module == null) return;
        var module = _module;
        ScriptDebugSession.Source = name => module.Archive.Find(name, ScriptEdit.Nss) is { } item ? Aurora.Text.Windows1252.GetString(module.Archive.Read(item)) : null;
        // The game's own definitions come with the call: the editor is set aside while the game runs.
        ScriptDebugSession.Symbols = (name, defs) => SymbolsFor(module, name, defs);
    }

    /// <summary>
    /// Debug information of a module script, from compiling its stored source again. Only when that gives the very
    /// compiled file the module holds: offsets of another compile would stop in the wrong places.
    /// </summary>
    NcsDebugInfo? SymbolsFor(ModuleFile? module, string name, NssDefinitions? defs)
    {
        if (module == null || defs == null) { GD.Print($"[debug] {name}: no module or no definitions"); return null; }
        if (module.Archive.Find(name, ScriptEdit.Nss) is not { } src || module.Archive.Find(name, ScriptEdit.Ncs) is not { } stored) { GD.Print($"[debug] {name}: the module has no source or no compiled file for it"); return null; }
        try
        {
            byte[]? ncs = NssCompiler.Compile(Aurora.Text.Windows1252.GetString(module.Archive.Read(src)), name, defs, IncludeResolver(from: module), out _, out var info);
            if (ncs == null || info == null) return null;
            if (!ncs.AsSpan().SequenceEqual(module.Archive.Read(stored)))
            {
                GD.Print($"[debug] {name}: the module's compiled file is not what its source compiles to now; store the script again to debug it");
                return null;
            }
            return info;
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException or FormatException or IndexOutOfRangeException or KeyNotFoundException or NullReferenceException or InvalidCastException or OverflowException)
        { GD.Print($"[debug] {name}: {e.Message}"); return null; }
    }

    public void DevBreakpoint(int line)
    {
        if (_script == null) return;
        _code.SetLineAsBreakpoint(line - 1, !_code.IsLineBreakpointed(line - 1));
        SyncBreakpoints();
    }
}
