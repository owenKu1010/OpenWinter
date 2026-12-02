using System.Globalization;
using System.Numerics;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Scripting;

public enum ScriptDebugAction { Continue, Pause }

/// <summary>
/// A script debugger attached to a VM through <see cref="ScriptVM.Debugger"/> (request 234). Both calls come on the
/// thread running the script, before the instruction at <c>offset</c> runs. <see cref="ScriptDebugger"/> is the
/// ready-made one (breakpoints, stepping, named variables); this interface is for hosts that want their own.
/// </summary>
public interface IScriptDebugger
{
    /// <summary>Before each instruction of a watched script: whether to stop here.</summary>
    ScriptDebugAction OnInstruction(ScriptThread thread, int offset);

    /// <summary>
    /// After <see cref="OnInstruction"/> asked to stop: returns when the script may go on. The script, and the game tick
    /// that runs it, wait meanwhile. Throwing a <see cref="ScriptException"/> aborts the script.
    /// </summary>
    void Paused(ScriptThread thread, int offset);
}

/// <summary>One script function call on a thread's stack as the VM tracks it while a debugger is attached.</summary>
/// <param name="Function">The called function's first code offset; for a stored action (DelayCommand…) the offset it resumed at.</param>
/// <param name="Base">The stack cell the function's frame starts at (its parameters lie below it).</param>
/// <param name="Resumed">A stored action's code: <paramref name="Base"/> is the bottom of the captured frame, parameters included.</param>
/// <param name="Offset">Where the call stands: the instruction about to run (innermost) or the call it waits on.</param>
public readonly record struct ScriptCallFrame(int Function, int Base, bool Resumed, int Offset);

public sealed partial class ScriptThread
{
    struct DebugFrame { public int Function, Base; public bool Resumed; }

    List<DebugFrame>? _debugFrames;

    /// <summary>Calls tracked on this thread (0: not watched by a debugger).</summary>
    public int DebugDepth => _debugFrames?.Count ?? 0;

    void BeginDebug(int entry) =>
        _debugFrames = new() { new DebugFrame { Function = entry, Base = _bp, Resumed = entry != 0 } };

    /// <summary>The interpreter's per-instruction hook while a debugger is attached.</summary>
    void DebugStep(IScriptDebugger debugger, in NcsInstruction ins)
    {
        var frames = _debugFrames!;
        // LongJmp replaces the return stack: keep the tracked calls in step with it.
        while (frames.Count > Returns.Count + 1) frames.RemoveAt(frames.Count - 1);
        while (frames.Count < Returns.Count + 1) frames.Add(new DebugFrame { Function = -1, Base = -1 });
        if (debugger.OnInstruction(this, ins.Offset) == ScriptDebugAction.Pause) debugger.Paused(this, ins.Offset);
        if (ins.Op == 0x1E) frames.Add(new DebugFrame { Function = ins.A, Base = _sp });
        else if (ins.Op == 0x20 && Returns.Count > 0) frames.RemoveAt(frames.Count - 1);
    }

    /// <summary>
    /// The tracked calls, outermost first, with <paramref name="offset"/> as where the innermost stands (outer calls stand
    /// at the JSR that made the next one). Empty when the thread is not watched.
    /// </summary>
    public IReadOnlyList<ScriptCallFrame> CallFrames(int offset)
    {
        if (_debugFrames == null) return Array.Empty<ScriptCallFrame>();
        var returns = Returns.ToArray(); // innermost first
        var list = new List<ScriptCallFrame>(_debugFrames.Count);
        for (int k = 0; k < _debugFrames.Count; k++)
        {
            var f = _debugFrames[k];
            int at = k == _debugFrames.Count - 1 ? offset
                : returns.Length - 1 - k is var r and >= 0 ? returns[r] - 6 : -1; // a JSR is 6 bytes
            list.Add(new ScriptCallFrame(f.Function, f.Base, f.Resumed, at));
        }
        return list;
    }
}

/// <summary>A variable's value while a script is paused.</summary>
public sealed class ScriptVariableValue
{
    public required string Name;
    public required string Type;
    public NcsDebugVariableKind Kind;
    /// <summary>The value as text ("12", "1.5", "\"abc\"", "0x00000123 (TAG)", "(1, 2, 3)", "{ a = 1, b = 2 }").</summary>
    public required string Text;
    /// <summary>int, float, string, uint (object id), Vector3, the engine structure itself, or null for a structure.</summary>
    public object? Raw;
    /// <summary>A structure's or vector's members.</summary>
    public IReadOnlyList<ScriptVariableValue>? Fields;
}

/// <summary>One call on the paused script stack.</summary>
public sealed class ScriptPausedFrame
{
    public required string Script;
    /// <summary>The function's name ("" when the script has no debug information).</summary>
    public string Function = "";
    public int Offset;
    /// <summary>Source file and line (empty and 0 without debug information, or in the compiler's own entry code).</summary>
    public string File = "";
    public int Line;
    /// <summary>OBJECT_SELF of the script this call is in.</summary>
    public uint Self;
    public string SelfText = "";
    /// <summary>Parameters and locals alive here (empty without debug information).</summary>
    public IReadOnlyList<ScriptVariableValue> Locals = Array.Empty<ScriptVariableValue>();
    /// <summary>The script's globals (the same for every call of one script run).</summary>
    public IReadOnlyList<ScriptVariableValue> Globals = Array.Empty<ScriptVariableValue>();
}

/// <summary>Where a script stopped and everything it can see, taken when it stopped.</summary>
public sealed class ScriptPause
{
    public required string Script;
    public int Offset;
    public string File = "";
    public int Line;
    /// <summary>Whether it stopped at a breakpoint (else a step or <see cref="ScriptDebugger.Break"/>).</summary>
    public bool AtBreakpoint;
    /// <summary>Innermost first, through scripts that ExecuteScript'ed the paused one.</summary>
    public required IReadOnlyList<ScriptPausedFrame> Frames;
    /// <summary>The paused thread itself, for reading more while it waits (its stack is not to be changed).</summary>
    public required ScriptThread Thread;
}

/// <summary>
/// The engine's script debugger (request 234). Attach it with <c>vm.Debugger = debugger</c>; give it each script's
/// debug information (<see cref="AddSymbols"/> or <see cref="FindSymbols"/>); set breakpoints by script and code offset
/// or by line. When a script stops, <see cref="Stopped"/> is raised on the script's thread with a <see cref="ScriptPause"/>
/// and the script waits — and with it the game tick that ran it, so the world does not move on — until
/// <see cref="Resume"/>, <see cref="StepInto"/>, <see cref="StepOver"/>, <see cref="StepOut"/> or <see cref="Abort"/>
/// is called, from any thread. When the host's interface runs on the same thread as the game tick, set
/// <see cref="Pump"/>: it is called every <see cref="PumpInterval"/> milliseconds while the script waits, to keep the
/// window drawing and taking input; the step calls may be made from inside it.
/// <para>Scripts that run while one is paused (from inside the pump, say) are not stopped.</para>
/// </summary>
public sealed class ScriptDebugger : IScriptDebugger
{
    enum Mode { Run, Break, Into, Over, Out }
    enum Command { Resume, Into, Over, Out, Abort }

    readonly object _lock = new();
    // Replaced whole on change, so the script thread reads it without locking.
    volatile Dictionary<string, HashSet<int>> _breakpoints = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, NcsDebugInfo> _symbols = new(StringComparer.OrdinalIgnoreCase);

    volatile Mode _mode;
    int _stepDepth;
    ScriptThread? _stepRoot;
    Command? _command;
    bool _inPause;
    volatile ScriptPause? _current;

    /// <summary>Debug information for a script not given with <see cref="AddSymbols"/> (e.g. read from a file); null: none.</summary>
    public Func<string, NcsDebugInfo?>? FindSymbols;
    /// <summary>Text shown after an object id (its tag, say); null or empty: the id alone.</summary>
    public Func<uint, string?>? DescribeObject;
    /// <summary>Called repeatedly while a script waits, on its thread; null: just wait.</summary>
    public Action? Pump;
    public int PumpInterval = 15;

    /// <summary>A script stopped (raised on its thread, before it waits).</summary>
    public event Action<ScriptPause>? Stopped;
    /// <summary>The stopped script goes on (raised on its thread).</summary>
    public event Action? Continued;

    /// <summary>The stop in progress, or null while scripts run.</summary>
    public ScriptPause? Current => _current;
    public bool IsPaused => _current != null;

    // ------------------------------------------------------------------ symbols and breakpoints

    /// <summary>Gives the debug information of a script (by default under the name it was compiled with).</summary>
    public void AddSymbols(NcsDebugInfo info, string? script = null)
    {
        lock (_lock) _symbols[script ?? info.Script] = info;
    }

    public NcsDebugInfo? Symbols(string script)
    {
        lock (_lock)
            if (_symbols.TryGetValue(script, out var info)) return info;
        var found = FindSymbols?.Invoke(script);
        if (found != null) lock (_lock) _symbols[script] = found;
        return found;
    }

    void ChangeBreakpoints(Action<Dictionary<string, HashSet<int>>> change)
    {
        lock (_lock)
        {
            var copy = new Dictionary<string, HashSet<int>>(StringComparer.OrdinalIgnoreCase);
            foreach (var (k, v) in _breakpoints) copy[k] = new HashSet<int>(v);
            change(copy);
            foreach (var k in copy.Where(kv => kv.Value.Count == 0).Select(kv => kv.Key).ToList()) copy.Remove(k);
            _breakpoints = copy;
        }
    }

    public void SetBreakpoint(string script, int offset) =>
        ChangeBreakpoints(b => { if (!b.TryGetValue(script, out var s)) b[script] = s = new(); s.Add(offset); });

    public void ClearBreakpoint(string script, int offset) => ChangeBreakpoints(b => b.GetValueOrDefault(script)?.Remove(offset));

    /// <summary>Clears one script's breakpoints, or all with null.</summary>
    public void ClearBreakpoints(string? script = null) => ChangeBreakpoints(b => { if (script == null) b.Clear(); else b.Remove(script); });

    public IReadOnlyCollection<int> Breakpoints(string script) =>
        _breakpoints.TryGetValue(script, out var s) ? s.ToArray() : Array.Empty<int>();

    /// <summary>
    /// Sets breakpoints on a source line through the script's debug information: on that line, or the first line after
    /// it in the same file that has code. Returns the line used; 0 when there is none (or no debug information).
    /// </summary>
    public int SetBreakpointAtLine(string script, string file, int line)
    {
        if (Symbols(script) is not { } info) return 0;
        var (at, offsets) = info.BreakpointAt(file, line);
        if (offsets.Length > 0) ChangeBreakpoints(b => { if (!b.TryGetValue(script, out var s)) b[script] = s = new(); s.UnionWith(offsets); });
        return at;
    }

    /// <summary>Clears the breakpoints <see cref="SetBreakpointAtLine"/> set for this line.</summary>
    public void ClearBreakpointAtLine(string script, string file, int line)
    {
        if (Symbols(script) is not { } info) return;
        var offsets = info.Lines.Where(l => l.Line == line && string.Equals(l.File, file, StringComparison.OrdinalIgnoreCase)).Select(l => l.Offset).ToList();
        ChangeBreakpoints(b => b.GetValueOrDefault(script)?.ExceptWith(offsets));
    }

    // ------------------------------------------------------------------ control

    /// <summary>Stops at the next instruction any script runs.</summary>
    public void Break() => _mode = Mode.Break;

    public void Resume() => Send(Command.Resume);
    /// <summary>Goes on to the next line, entering the functions (and scripts) it calls.</summary>
    public void StepInto() => Send(Command.Into);
    /// <summary>Goes on to the next line in this function (or, at its end, its caller's).</summary>
    public void StepOver() => Send(Command.Over);
    /// <summary>Goes on until this function returns.</summary>
    public void StepOut() => Send(Command.Out);
    /// <summary>Ends the stopped script as a script error would.</summary>
    public void Abort() => Send(Command.Abort);

    void Send(Command c)
    {
        lock (_lock)
        {
            _command = c;
            Monitor.PulseAll(_lock);
        }
    }

    static int Depth(ScriptThread t)
    {
        int d = 0;
        foreach (var r in t.VM.Running) d += r.DebugDepth;
        return d;
    }

    bool LineStart(NcsProgram p, int offset) => Symbols(p.Name) is not { } info || info.IsLineStart(offset);

    public ScriptDebugAction OnInstruction(ScriptThread thread, int offset)
    {
        if (_inPause) return ScriptDebugAction.Continue;
        var bps = _breakpoints;
        if (bps.Count > 0 && bps.TryGetValue(thread.Program.Name, out var set) && set.Contains(offset)) return ScriptDebugAction.Pause;
        var mode = _mode;
        if (mode == Mode.Run) return ScriptDebugAction.Continue;
        if (mode == Mode.Break) return ScriptDebugAction.Pause;
        // A step ends with the run it began in: the next script that starts on its own runs freely.
        if (thread.VM.Running.Count == 0 || thread.VM.Running[0] != _stepRoot) { _mode = Mode.Run; return ScriptDebugAction.Continue; }
        int depth = Depth(thread);
        bool stop = mode switch
        {
            Mode.Into => LineStart(thread.Program, offset),
            Mode.Over => depth <= _stepDepth && LineStart(thread.Program, offset),
            _ => depth < _stepDepth,
        };
        return stop ? ScriptDebugAction.Pause : ScriptDebugAction.Continue;
    }

    public void Paused(ScriptThread thread, int offset)
    {
        _inPause = true;
        Command command;
        try
        {
            var bps = _breakpoints;
            var pause = Snapshot(thread, offset);
            pause.AtBreakpoint = bps.TryGetValue(thread.Program.Name, out var set) && set.Contains(offset);
            lock (_lock) _command = null;
            _current = pause;
            Stopped?.Invoke(pause);
            while (true)
            {
                Command? c;
                lock (_lock)
                {
                    if (_command == null) Monitor.Wait(_lock, Pump == null ? Timeout.Infinite : Math.Max(1, PumpInterval));
                    c = _command;
                    _command = null;
                }
                if (c != null) { command = c.Value; break; }
                Pump?.Invoke();
            }
        }
        finally
        {
            _current = null;
            _inPause = false;
        }
        _stepDepth = Depth(thread);
        _stepRoot = thread.VM.Running.Count > 0 ? thread.VM.Running[0] : null;
        _mode = command switch { Command.Into => Mode.Into, Command.Over => Mode.Over, Command.Out => Mode.Out, _ => Mode.Run };
        Continued?.Invoke();
        if (command == Command.Abort) throw new ScriptException("ABORTED BY DEBUGGER");
    }

    // ------------------------------------------------------------------ what a stopped script sees

    ScriptPause Snapshot(ScriptThread paused, int offset)
    {
        var frames = new List<ScriptPausedFrame>();
        var running = paused.VM.Running;
        int last = running.LastIndexOf(paused);
        if (last < 0) frames.AddRange(Frames(paused, offset));
        for (int i = last; i >= 0; i--)
            frames.AddRange(Frames(running[i], running[i] == paused ? offset : running[i].CallIp));
        var top = frames.Count > 0 ? frames[0] : null;
        return new ScriptPause
        {
            Script = paused.Program.Name, Offset = offset, File = top?.File ?? "", Line = top?.Line ?? 0, Frames = frames, Thread = paused,
        };
    }

    /// <summary>One script thread's calls, innermost first.</summary>
    IEnumerable<ScriptPausedFrame> Frames(ScriptThread t, int offset)
    {
        var info = Symbols(t.Program.Name);
        var cells = t.StackCells.ToArray();
        var calls = t.CallFrames(offset);
        if (calls.Count == 0) calls = new[] { new ScriptCallFrame(-1, -1, false, offset) };
        var globals = Globals(t, info, cells, calls);
        string self = ObjectText(t.Self);
        var result = new List<ScriptPausedFrame>(calls.Count);
        for (int k = calls.Count - 1; k >= 0; k--)
        {
            var c = calls[k];
            var frame = new ScriptPausedFrame { Script = t.Program.Name, Offset = c.Offset, Self = t.Self, SelfText = self, Globals = globals };
            if (info != null && c.Offset >= 0)
            {
                var fn = info.FunctionAt(c.Offset);
                frame.Function = fn?.Name ?? "";
                if (info.LineAt(c.Offset) is { } line) { frame.File = line.File; frame.Line = line.Line; }
                if (fn != null && c.Base >= 0)
                {
                    int bottom = c.Base + (c.Resumed ? fn.ParamsSize / 4 : 0);
                    frame.Locals = info.VariablesAt(c.Offset).Select(v => Read(info, v, cells, bottom + v.Pos / 4)).ToList();
                }
            }
            result.Add(frame);
        }
        return result;
    }

    IReadOnlyList<ScriptVariableValue> Globals(ScriptThread t, NcsDebugInfo? info, Cell[] cells, IReadOnlyList<ScriptCallFrame> calls)
    {
        if (info == null || info.GlobalsSize == 0) return Array.Empty<ScriptVariableValue>();
        int size = info.GlobalsSize / 4, bp = t.BasePointer, start;
        if (bp > 0 && bp >= size) start = bp - size;
        else if (info.Function("#globals") is { } g && calls.FirstOrDefault(c => c.Function == g.Start) is { Base: >= 0 } setup) start = setup.Base; // still being set up
        else return Array.Empty<ScriptVariableValue>();
        return info.Globals.Where(v => start + (v.Pos + info.SizeOf(v.Type)) / 4 <= cells.Length)
            .Select(v => Read(info, v, cells, start + v.Pos / 4)).ToList();
    }

    ScriptVariableValue Read(NcsDebugInfo info, NcsDebugVariable v, Cell[] cells, int at)
    {
        var value = Value(info, v.Name, v.Type, cells, at);
        value.Kind = v.Kind;
        return value;
    }

    ScriptVariableValue Value(NcsDebugInfo info, string name, string type, Cell[] cells, int at)
    {
        int n = Math.Max(1, info.SizeOf(type) / 4);
        if (at < 0 || at + n > cells.Length) return new ScriptVariableValue { Name = name, Type = type, Text = "(not on the stack)" };
        var c = cells[at];
        switch (type)
        {
            case "int": return new() { Name = name, Type = type, Text = c.I.ToString(CultureInfo.InvariantCulture), Raw = c.I };
            case "float": return new() { Name = name, Type = type, Text = c.F.ToString("0.0########", CultureInfo.InvariantCulture), Raw = c.F };
            case "string":
            {
                var s = c.R as string ?? "";
                return new() { Name = name, Type = type, Text = "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n") + "\"", Raw = s };
            }
            case "object":
            {
                uint id = unchecked((uint)c.I);
                return new() { Name = name, Type = type, Text = ObjectText(id), Raw = id };
            }
            case "vector":
            {
                var v = new Vector3(cells[at].F, cells[at + 1].F, cells[at + 2].F);
                var fields = new[] { "x", "y", "z" }.Select((f, i) => Value(info, f, "float", cells, at + i)).ToList();
                return new() { Name = name, Type = type, Text = $"({fields[0].Text}, {fields[1].Text}, {fields[2].Text})", Raw = v, Fields = fields };
            }
        }
        if (type.StartsWith("struct ", StringComparison.Ordinal))
        {
            var fields = info.Structs.TryGetValue(type[7..], out var fs)
                ? fs.Select(f => Value(info, f.Name, f.Type, cells, at + f.Offset / 4)).ToList()
                : new List<ScriptVariableValue>();
            return new() { Name = name, Type = type, Text = "{ " + string.Join(", ", fields.Select(f => $"{f.Name} = {f.Text}")) + " }", Fields = fields };
        }
        return new() { Name = name, Type = type, Text = c.R?.ToString() ?? "(none)", Raw = c.R };
    }

    string ObjectText(uint id)
    {
        if (id == GameObject.InvalidId) return "OBJECT_INVALID";
        var text = $"0x{id:X8}";
        string? more = null;
        try { more = DescribeObject?.Invoke(id); } catch (Exception) { }
        return string.IsNullOrEmpty(more) ? text : $"{text} ({more})";
    }
}
