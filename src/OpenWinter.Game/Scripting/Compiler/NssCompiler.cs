namespace OpenWinter.Game.Scripting.Compiler;

/// <summary>
/// The in-process NWScript compiler behind ExecuteScriptChunk and CompileScript (an independent
/// implementation of the language, producing NCS the VM runs).
/// </summary>
public static partial class NssCompiler
{
    /// <summary>
    /// Compiles <paramref name="source"/>; returns the NCS file, or null with <paramref name="error"/> worded like the
    /// original compiler ("name(line): ERROR: MESSAGE"). Includes are read through <paramref name="include"/>.
    /// </summary>
    /// <param name="mainOnly">Only void main() counts as an entry point (chunks); otherwise StartingConditional does too.</param>
    public static byte[]? Compile(string source, string name, NssDefinitions defs, Func<string, string?> include, out string error, bool mainOnly = false) =>
        Compile(source, name, defs, include, out error, out _, mainOnly, debug: false);

    /// <summary>
    /// As above, and also writes debug information (request 234): source lines by code offset, functions, and variables
    /// with their stack positions. <paramref name="debugInfo"/> is null when compiling fails.
    /// </summary>
    public static byte[]? Compile(string source, string name, NssDefinitions defs, Func<string, string?> include, out string error, out NcsDebugInfo? debugInfo, bool mainOnly = false) =>
        Compile(source, name, defs, include, out error, out debugInfo, mainOnly, debug: true);

    static byte[]? Compile(string source, string name, NssDefinitions defs, Func<string, string?> include, out string error, out NcsDebugInfo? debugInfo, bool mainOnly, bool debug)
    {
        error = "";
        debugInfo = null;
        try
        {
            var decls = NssParser.Parse(source, name, defs.EngineStructures, include);
            var info = debug ? new NcsDebugInfo() : null;
            var ncs = NssCodeGen.Generate(defs, decls, name, mainOnly, info);
            debugInfo = info;
            return ncs;
        }
        catch (NssCompileException e)
        {
            error = e.Line > 0 ? $"{e.File}({e.Line}): ERROR: {e.Message}" : $"{e.File}: ERROR: {e.Message}";
            return null;
        }
    }
}
