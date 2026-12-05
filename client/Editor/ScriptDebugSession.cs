using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Client.Editor;

/// <summary>
/// The script debugger of the module editor (request 267): the breakpoints set in the editor's script gutter, and the
/// engine's <see cref="ScriptDebugger"/> that the test play attaches to the game's script machine. Static, because a
/// test play reloads the scene and the editor is set aside meanwhile.
/// Nothing is attached while no breakpoint is set, so scripts run at full speed.
/// </summary>
public static class ScriptDebugSession
{
    public static readonly ScriptDebugger Debugger = new();

    /// <summary>Breakpoint lines (1-based) by script name.</summary>
    public static readonly Dictionary<string, SortedSet<int>> Lines = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Raised on the game thread when a script stops; Main shows the panel.</summary>
    public static Action<ScriptPause>? Stopped;
    public static Action? Continued;
    /// <summary>What shows while a script is stopped; Main makes it.</summary>
    public static ScriptDebugPanel? Overlay;
    /// <summary>Raised after each redraw while a script waits (development captures use it).</summary>
    public static Action? Pumped;
    /// <summary>Source text of a script of the module, for the panel; null when unknown.</summary>
    public static Func<string, string?>? Source;

    /// <summary>Debug information of a script of the module, given the running game's definitions; null: none.</summary>
    public static Func<string, NssDefinitions?, NcsDebugInfo?>? Symbols;

    static ScriptHost? _attached;
    static bool _wired;

    public static bool Any => Lines.Values.Any(s => s.Count > 0);

    public static void SetLines(string script, IEnumerable<int> lines)
    {
        var set = new SortedSet<int>(lines);
        if (set.Count == 0) Lines.Remove(script); else Lines[script] = set;
    }

    static void Wire()
    {
        if (_wired) return;
        _wired = true;
        Debugger.Stopped += p => Stopped?.Invoke(p);
        Debugger.Continued += () => Continued?.Invoke();
        // While a script waits the game tick waits with it: keep the window drawing and answering.
        Debugger.Pump = () =>
        {
            DisplayServer.ProcessEvents();
            Input.FlushBufferedEvents();
            Overlay?.Poll();
            RenderingServer.ForceSync();
            RenderingServer.ForceDraw();
            Pumped?.Invoke();
        };
    }

    /// <summary>
    /// Called every frame by the game: attaches the debugger to the world's script machine (a new one after each
    /// module load) and sets the breakpoints on it. Cheap when there are none.
    /// </summary>
    public static void Attach(ScriptHost? host)
    {
        if (host == null) return;
        if (!Any)
        {
            if (_attached == host && host.VM.Debugger == Debugger) { host.VM.Debugger = null; Debugger.ClearBreakpoints(); }
            return;
        }
        if (_attached == host && host.VM.Debugger == Debugger) return;
        Wire();
        _attached = host;
        host.VM.Debugger = Debugger;
        var defs = host.Definitions;
        Debugger.FindSymbols = name => Symbols?.Invoke(name, defs);
        Debugger.ClearBreakpoints();
        foreach (var (script, lines) in Lines)
            foreach (int line in lines)
            {
                int at = Debugger.SetBreakpointAtLine(script, script, line);
                GD.Print($"[debug] breakpoint {script}:{line} -> {(at > 0 ? "line " + at : "no code, or no debug information")}");
            }
    }
}
