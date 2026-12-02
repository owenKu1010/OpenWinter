using OpenWinter.Game.Scripting;
using OpenWinter.Game.Scripting.Compiler;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Script debugging (request 234): compiler debug information, breakpoints, stepping, named values, pausing.</summary>
public class ScriptDebuggerTests
{
    const string Source =
        "int g = 5;\n" +                    // 1
        "struct S { int a; float b; };\n" + // 2
        "int Add(int x, int y)\n" +         // 3
        "{\n" +                             // 4
        "    int s = x + y;\n" +            // 5
        "    return s;\n" +                 // 6
        "}\n" +                             // 7
        "void main()\n" +                   // 8
        "{\n" +                             // 9
        "    int n = 1;\n" +                // 10
        "    n = Add(n, 2);\n" +            // 11
        "    struct S st;\n" +              // 12
        "    st.a = n;\n" +                 // 13
        "    DelayCommand(1.0, Show(n));\n" + // 14
        "}\n" +                             // 15
        "void Show(int k)\n" +              // 16
        "{\n" +                             // 17
        "    int z = k * 2;\n" +            // 18
        "}\n";                              // 19

    const string Defs = "void DelayCommand(float fSeconds, action aActionToDelay);\n";

    sealed class Engine : IScriptEngine
    {
        public ScriptSituation? Delayed;
        public object? Call(ScriptThread thread, NssFunction function, object?[] args)
        {
            if (function.Name == "DelayCommand") Delayed = (ScriptSituation?)args[1];
            return null;
        }
        public object DefaultEngineValue(NssType type) => 0;
        public bool EngineEquals(NssType type, object? a, object? b) => false;
    }

    static (ScriptVM Vm, Engine Engine, NcsProgram Program, NcsDebugInfo Info) Make(string source = Source)
    {
        var defs = NssDefinitions.Parse(Defs);
        // Show is used before it is declared: give a prototype.
        var ncs = NssCompiler.Compile(source.Replace("int g = 5;\n", "int g = 5; void Show(int k);\n"), "dbgtest", defs, _ => null, out var error, out var info);
        Assert.True(ncs != null, error);
        var engine = new Engine();
        var vm = new ScriptVM(defs, engine) { JitThreshold = -1 };
        return (vm, engine, new NcsProgram("dbgtest", ncs!), info!);
    }

    [Fact]
    public void TheCompilerWritesLinesFunctionsAndVariables()
    {
        var (_, _, p, info) = Make();
        Assert.Equal("dbgtest", info.Script);
        Assert.Equal(4, info.GlobalsSize);
        foreach (var name in new[] { "#entry", "#globals", "main", "Add", "Show" }) Assert.NotNull(info.Function(name));
        var add = info.Function("Add")!;
        Assert.Equal(8, add.ParamsSize);
        Assert.Equal("int", add.Returns);
        // Parameters sit below the frame base, the first nearest it.
        var x = info.Variables.Single(v => v.Name == "x");
        Assert.Equal((NcsDebugVariableKind.Param, -4, "Add"), (x.Kind, x.Pos, x.Function));
        Assert.Equal(-8, info.Variables.Single(v => v.Name == "y").Pos);
        Assert.Equal(NcsDebugVariableKind.Global, info.Variables.Single(v => v.Name == "g").Kind);
        Assert.Equal("struct S", info.Variables.Single(v => v.Name == "st").Type);
        Assert.Equal(new[] { "a", "b" }, info.Structs["S"].Select(f => f.Name));
        // A breakpoint on the brace goes to the first line with code after it.
        var (line, offsets) = info.BreakpointAt("dbgtest", 4);
        Assert.Equal(5, line);
        Assert.Single(offsets);
        Assert.Equal(5, info.LineAt(offsets[0])!.Value.Line);
        Assert.Equal("Add", info.FunctionAt(offsets[0])!.Name);
        Assert.Null(info.LineAt(0));                       // the compiler's entry code is on no line
        Assert.All(info.Lines, l => p.IndexAt(l.Offset));  // every line starts on an instruction
        // The text form reads back the same.
        Assert.Equal(info.ToText(), NcsDebugInfo.Parse(info.ToText()).ToText());
        Assert.Throws<FormatException>(() => NcsDebugInfo.Parse("NDB V1.0\n"));
    }

    [Fact]
    public void ABreakpointStopsWithTheCallStackAndNamedValues()
    {
        var (vm, _, p, info) = Make();
        var dbg = new ScriptDebugger();
        dbg.AddSymbols(info);
        Assert.Equal(6, dbg.SetBreakpointAtLine("dbgtest", "dbgtest", 6));
        ScriptPause? seen = null;
        dbg.Stopped += pause => { seen = pause; dbg.Resume(); };
        vm.Debugger = dbg;
        vm.Run(p, 0x123);
        Assert.NotNull(seen);
        Assert.True(seen!.AtBreakpoint);
        Assert.Equal((6, "dbgtest"), (seen.Line, seen.File));
        var add = seen.Frames[0];
        Assert.Equal("Add", add.Function);
        Assert.Equal(new[] { "x=1", "y=2", "s=3" }, add.Locals.Select(v => $"{v.Name}={v.Text}"));
        Assert.Equal("0x00000123", add.SelfText);
        var main = seen.Frames[1];
        Assert.Equal(("main", 11), (main.Function, main.Line));
        Assert.Equal("n=1", main.Locals.Select(v => $"{v.Name}={v.Text}").Single());
        Assert.Equal("g=5", add.Globals.Select(v => $"{v.Name}={v.Text}").Single());
        Assert.Equal("#entry", seen.Frames[^1].Function);
        Assert.False(dbg.IsPaused);

        // Without the breakpoint nothing stops; detached, nothing is asked.
        seen = null;
        dbg.ClearBreakpointAtLine("dbgtest", "dbgtest", 6);
        Assert.Empty(dbg.Breakpoints("dbgtest"));
        vm.Run(p, 0);
        Assert.Null(seen);
    }

    [Fact]
    public void StepsGoIntoOverAndOutOfCalls()
    {
        var (vm, _, p, info) = Make();
        var dbg = new ScriptDebugger();
        dbg.AddSymbols(info);
        vm.Debugger = dbg;

        List<int> Walk(Action first, Action<ScriptDebugger> step, int limit = 20)
        {
            var lines = new List<int>();
            dbg.Stopped += Handler;
            first();
            vm.Run(p, 0);
            dbg.Stopped -= Handler;
            return lines;
            void Handler(ScriptPause pause)
            {
                lines.Add(pause.Line);
                if (lines.Count >= limit) dbg.Resume(); else step(dbg);
            }
        }

        // Break stops at the very first instruction (the entry code, on no line); then line by line, into Add.
        Assert.Equal(new[] { 0, 1, 10, 11, 5, 6, 12, 13, 14 }, Walk(dbg.Break, d => d.StepInto()));
        // Over: Add runs without stopping.
        dbg.SetBreakpointAtLine("dbgtest", "dbgtest", 10);
        Assert.Equal(new[] { 10, 11, 12, 13, 14 }, Walk(() => { }, d => d.StepOver()));
        dbg.ClearBreakpoints();
        // Out of Add: back in main, in the middle of line 11 (the assignment is left).
        dbg.SetBreakpointAtLine("dbgtest", "dbgtest", 5);
        var stops = new List<(string, int)>();
        dbg.Stopped += Out;
        vm.Run(p, 0);
        dbg.Stopped -= Out;
        Assert.Equal(new[] { ("Add", 5), ("main", 11) }, stops);
        void Out(ScriptPause pause)
        {
            stops.Add((pause.Frames[0].Function, pause.Line));
            if (stops.Count == 1) dbg.StepOut(); else dbg.Resume();
        }
    }

    [Fact]
    public void AStoredActionShowsTheFrameItWasStoredFrom()
    {
        var (vm, engine, p, info) = Make();
        vm.Run(p, 0);
        var delayed = engine.Delayed!;
        var dbg = new ScriptDebugger();
        dbg.AddSymbols(info);
        dbg.SetBreakpointAtLine("dbgtest", "dbgtest", 18);
        ScriptPause? seen = null;
        dbg.Stopped += pause => { seen = pause; dbg.Resume(); };
        vm.Debugger = dbg;
        vm.Run(delayed, 0);
        Assert.Equal("k=3", seen!.Frames[0].Locals.Select(v => $"{v.Name}={v.Text}").Single(v => v.StartsWith("k=")));
        Assert.Equal("main", seen.Frames[1].Function);
        Assert.Contains("n=3", seen.Frames[1].Locals.Select(v => $"{v.Name}={v.Text}"));
        Assert.Contains("st={ a = 3, b = 0.0 }", seen.Frames[1].Locals.Select(v => $"{v.Name}={v.Text}"));
        Assert.Equal("g=5", seen.Frames[0].Globals.Single().Name + "=" + seen.Frames[0].Globals.Single().Text);
    }

    [Fact]
    public void APausedScriptWaitsWhileTheHostPumpsOrAnotherThreadDecides()
    {
        var (vm, _, p, info) = Make();
        var dbg = new ScriptDebugger { PumpInterval = 1 };
        dbg.AddSymbols(info);
        dbg.SetBreakpointAtLine("dbgtest", "dbgtest", 13);
        vm.Debugger = dbg;
        // Same thread: the pump runs until it says go on.
        int pumps = 0;
        dbg.Pump = () => { if (++pumps == 3) dbg.Resume(); };
        vm.Run(p, 0);
        Assert.Equal(3, pumps);
        // Another thread: the script waits until told.
        dbg.Pump = null;
        var run = Task.Run(() => vm.Run(p, 0));
        var until = DateTime.UtcNow.AddSeconds(10);
        while (!dbg.IsPaused && DateTime.UtcNow < until) Thread.Sleep(1);
        Assert.True(dbg.IsPaused);
        Assert.Equal(13, dbg.Current!.Line);
        Assert.False(run.IsCompleted);
        dbg.Resume();
        Assert.True(run.Wait(10_000));
        // Abort ends the script as an error.
        dbg.Stopped += _ => dbg.Abort();
        Assert.Equal("ABORTED BY DEBUGGER", Assert.Throws<ScriptException>(() => vm.Run(p, 0)).Message);
    }

    [Fact]
    public void AnAttachedDebuggerSeesEvenCompiledScripts()
    {
        var (_, engine, p, info) = Make();
        var vm = new ScriptVM(NssDefinitions.Parse(Defs), engine) { JitThreshold = 0, BackgroundCompile = false };
        vm.Run(p, 0);
        Assert.NotNull(p.Compiled);
        var dbg = new ScriptDebugger();
        dbg.AddSymbols(info);
        dbg.SetBreakpointAtLine("dbgtest", "dbgtest", 5);
        int stops = 0;
        dbg.Stopped += _ => { stops++; dbg.Resume(); };
        vm.Debugger = dbg;
        vm.Run(p, 0);
        Assert.Equal(1, stops);
        vm.Debugger = null;
        vm.Run(p, 0);
        Assert.Equal(1, stops);
    }
}
