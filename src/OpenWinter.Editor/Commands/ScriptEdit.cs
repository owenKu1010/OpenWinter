using System.Text.RegularExpressions;
using OpenWinter.Editor.Storage;

namespace OpenWinter.Editor.Commands;

/// <summary>
/// Gives a resource of the module new bytes, adding it when the module has none of that name.
/// Undo gives the old bytes back, or takes the resource out again. The resource is found by
/// name each time: a save reopens the file, and the entries of before are then other objects.
/// </summary>
public sealed class SetResourceCommand(ModuleFile module, string name, ushort type, byte[] data, string label) : IEditCommand
{
    bool _added;
    byte[] _old = [];

    public string Label => label;

    public void Do()
    {
        if (module.Archive.Find(name, type) is { } item)
        {
            _added = false;
            _old = module.Archive.Read(item);
            module.Archive.Replace(item, data);
        }
        else
        {
            _added = true;
            module.AddResource(name, type, data);
        }
    }

    public void Undo()
    {
        if (_added) module.RemoveResource(name, type);
        else if (module.Archive.Find(name, type) is { } item) module.Archive.Replace(item, _old);
    }
}

/// <summary>What a new script starts as.</summary>
public enum ScriptKind
{
    /// <summary>Run by an event: <c>void main()</c>.</summary>
    Event,
    /// <summary>Asked by a conversation whether a line shows: <c>int StartingConditional()</c>.</summary>
    Condition,
    /// <summary>Functions for other scripts to <c>#include</c>; never compiled by itself.</summary>
    Include,
}

/// <summary>A script's source as text, and how its file wrote it.</summary>
/// <param name="Text">The source, lines ending in a line feed alone.</param>
/// <param name="CrLf">The file ends its lines with carriage return and line feed.</param>
/// <param name="Kind">The encoding the file's bytes are in.</param>
public sealed record ScriptSource(string Text, bool CrLf, TextKind Kind);

/// <summary>One thing the compiler said about a script.</summary>
/// <param name="File">The script it is in: the one compiled, or one it includes.</param>
/// <param name="Line">From 1; 0 where the compiler names no line.</param>
public sealed record ScriptFinding(string File, int Line, string Message)
{
    /// <summary>What the compiler says of a script that has neither <c>main</c> nor <c>StartingConditional</c>.</summary>
    public const string NoEntry = "NO FUNCTION MAIN() IN SCRIPT";

    /// <summary>True when the script only lacks an entry point, as a file of functions for others does.</summary>
    public bool IsNoEntry => Message == NoEntry;

    /// <summary>Reads "name(line): ERROR: MESSAGE" or "name: ERROR: MESSAGE"; anything else is a finding with no line.</summary>
    public static ScriptFinding Parse(string error, string script)
    {
        var m = Regex.Match(error, @"^(?<file>[^():]+)(\((?<line>\d+)\))?: ERROR: (?<message>.*)$", RegexOptions.Singleline);
        return m.Success
            ? new ScriptFinding(m.Groups["file"].Value, m.Groups["line"].Success ? int.Parse(m.Groups["line"].Value) : 0, m.Groups["message"].Value)
            : new ScriptFinding(script, 0, error);
    }
}

/// <summary>Scripts of a module: their text, what they include, and the commands that store them.</summary>
public static class ScriptEdit
{
    public const ushort Nss = 2009, Ncs = 2010;

    /// <summary>The source a new script starts with.</summary>
    public static string Template(ScriptKind kind) => kind switch
    {
        ScriptKind.Event => "void main()\n{\n    object oSelf = OBJECT_SELF;\n\n}\n",
        ScriptKind.Condition => "int StartingConditional()\n{\n    object oSpeaker = GetPCSpeaker();\n\n    return TRUE;\n}\n",
        _ => "// Functions for other scripts: #include \"this file's name\" in them.\n\n",
    };

    /// <summary>A script's bytes as text. Bytes valid as both Chinese code pages follow the module's encoding.</summary>
    public static ScriptSource Read(ModuleFile module, byte[] raw)
    {
        var kind = TextCodec.Detect(raw);
        if (kind == TextKind.GbkOrBig5) kind = module.TextEncoding == TextKind.Big5 ? TextKind.Big5 : TextKind.Gbk;
        string text = TextCodec.Decode(raw, kind);
        bool crlf = text.Contains("\r\n");
        return new ScriptSource(crlf ? text.Replace("\r\n", "\n") : text, crlf, kind);
    }

    /// <summary>
    /// The text as the bytes of a script file: in the encoding the file was in where every
    /// character has a form there, else in the module's. Null when neither can hold the text.
    /// </summary>
    public static byte[]? Write(ModuleFile module, string text, bool crlf, TextKind kind)
    {
        text = text.Replace("\r\n", "\n");
        if (crlf) text = text.Replace("\n", "\r\n");
        // A file of plain ASCII says nothing of an encoding: text beyond it goes in the module's.
        TextKind[] tries = kind == TextKind.Ascii ? [module.TextEncoding] : [kind, module.TextEncoding];
        foreach (var k in tries)
            if (TextCodec.CanEncode(text, k)) return TextCodec.Encode(text, k);
        return null;
    }

    static readonly Regex IncludeLine = new(@"^[ \t]*#include[ \t]+""(?<name>[^""\r\n]+)""", RegexOptions.Multiline | RegexOptions.Compiled);

    /// <summary>The names a script includes, as written in its <c>#include</c> lines, lower case, each once.</summary>
    public static List<string> Includes(string source) =>
        IncludeLine.Matches(source).Select(m => m.Groups["name"].Value.Trim().ToLowerInvariant()).Distinct().ToList();

    /// <summary>
    /// The scripts that include <paramref name="name"/>, straight or through others, out of
    /// <paramref name="sources"/> (script name to source text). The script itself is not among them.
    /// </summary>
    public static List<string> Dependants(string name, IReadOnlyDictionary<string, string> sources)
    {
        var users = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (script, source) in sources)
            foreach (string inc in Includes(source))
            {
                if (!users.TryGetValue(inc, out var list)) users[inc] = list = [];
                list.Add(script);
            }
        var found = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { name };
        var queue = new Queue<string>([name]);
        while (queue.Count > 0)
        {
            if (!users.TryGetValue(queue.Dequeue(), out var list)) continue;
            foreach (string user in list)
                if (seen.Add(user)) { found.Add(user); queue.Enqueue(user); }
        }
        found.Sort(StringComparer.OrdinalIgnoreCase);
        return found;
    }

    /// <summary>Why a script cannot be given this name, in English; null when it can.</summary>
    public static string? NameRefusal(ErfArchive archive, string name)
    {
        if (name.Length == 0) return "Give the script a file name.";
        if (name.Length > ResourceEdit.NameSize || name.Any(c => c is not ((>= 'a' and <= 'z') or (>= '0' and <= '9') or '_')))
            return "The file name takes letters without accents, digits and the underscore only, 16 at most.";
        if (archive.Find(name, Nss) != null || archive.Find(name, Ncs) != null) return "The module already has a script of this name.";
        return null;
    }

    /// <summary>
    /// Stores a script: its source where that differs from what the module holds, and the
    /// compiled files given (of the script itself and of the scripts that include it) where
    /// they differ. All of it undoes as one. Null when nothing would change.
    /// </summary>
    public static IEditCommand? Store(ModuleFile module, string name, byte[]? source, IReadOnlyList<(string Name, byte[] Ncs)> compiled, string label)
    {
        var parts = new List<IEditCommand>();
        if (source != null && Differs(module, name, Nss, source)) parts.Add(new SetResourceCommand(module, name, Nss, source, label));
        foreach (var (script, ncs) in compiled)
            if (Differs(module, script, Ncs, ncs)) parts.Add(new SetResourceCommand(module, script, Ncs, ncs, label));
        return parts.Count == 0 ? null : new CompositeCommand(label, parts);
    }

    /// <summary>
    /// Takes a script out of the module: its source and its compiled file, as one change that
    /// undo takes back. Null when the module has neither. What names the script elsewhere
    /// (events, conversations, other scripts' includes) is left as it is.
    /// </summary>
    public static IEditCommand? Delete(ModuleFile module, string name, string label)
    {
        var parts = new List<IEditCommand>();
        foreach (ushort type in new[] { Nss, Ncs })
            if (module.Archive.Find(name, type) != null) parts.Add(new RemoveResourceCommand(module, name, type, label));
        return parts.Count == 0 ? null : new CompositeCommand(label, parts);
    }

    /// <summary>The lines of a source that have <paramref name="find"/>, numbered from 1, each with its text trimmed.</summary>
    public static List<(int Line, string Text)> Find(string source, string find, bool matchCase)
    {
        var found = new List<(int, string)>();
        if (find.Length == 0) return found;
        var how = matchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        int line = 0;
        foreach (string text in source.Split('\n'))
        {
            line++;
            if (text.Contains(find, how)) found.Add((line, text.Trim()));
        }
        return found;
    }

    /// <summary>True for a field that holds the name of a script: an event of an object, an area or the module, or a script of a conversation.</summary>
    public static bool IsScriptSlot(GffField field)
    {
        if (field.Type != GffType.ResRef) return false;
        string label = field.Label;
        return label.StartsWith("On", StringComparison.Ordinal) || label.StartsWith("Mod_On", StringComparison.Ordinal)
            || label.Contains("Script", StringComparison.Ordinal) || label is "Active" or "EndConversation" or "EndConverAbort";
    }

    /// <summary>What a rename changed besides the script's own two files.</summary>
    public readonly record struct RenameCount(int Fields, int Resources, int Includes);

    /// <summary>
    /// Gives a script another name: its source and compiled file move, every script field of
    /// the module's resources that names it follows, and so does every <c>#include</c> line
    /// that names it. One change that undo takes back. Null when the module has no such
    /// script. Names built in script text (ExecuteScript and the like) are not looked for.
    /// </summary>
    public static (IEditCommand Command, RenameCount Count)? Rename(ModuleFile module, string from, string to, string label)
    {
        var parts = new List<IEditCommand>();
        int fields = 0, resources = 0, includes = 0;
        byte[] newName = System.Text.Encoding.ASCII.GetBytes(to);
        byte[] lower = System.Text.Encoding.ASCII.GetBytes(from.ToLowerInvariant());
        var includeOfIt = new Regex(@"^([ \t]*#include[ \t]+"")" + Regex.Escape(from) + @"("")", RegexOptions.Multiline | RegexOptions.IgnoreCase);
        var moved = new List<(ushort Type, byte[] Data)>();
        foreach (var item in module.Archive.Items.ToList())
        {
            bool self = item.Name.Equals(from, StringComparison.OrdinalIgnoreCase);
            if (item.Type == Ncs) { if (self) moved.Add((Ncs, module.Archive.Read(item))); continue; }
            if (item.Type == Nss)
            {
                byte[] raw = module.Archive.Read(item);
                string text = System.Text.Encoding.Latin1.GetString(raw);
                string changed = includeOfIt.Replace(text, m => { includes++; return m.Groups[1].Value + to + m.Groups[2].Value; });
                byte[] now = changed == text ? raw : System.Text.Encoding.Latin1.GetBytes(changed);
                if (self) moved.Add((Nss, now));
                else if (changed != text) parts.Add(new SetResourceCommand(module, item.Name, Nss, now, label));
                continue;
            }
            // Other resources: only those whose bytes have the name at all are opened as trees.
            var doc = module.Opened(item);
            if (doc == null)
            {
                byte[] raw = module.Archive.Read(item);
                if (!ModuleFile.LooksLikeGff(raw) || !HasName(raw, lower)) continue;
                try { doc = module.Gff(item); }
                catch (GffFormatException) { continue; }
            }
            int before = fields;
            Walk(doc.Root);
            if (fields > before) resources++;
            void Walk(GffStruct node)
            {
                foreach (var f in node.Fields)
                {
                    if (f.Value is GffStruct one) Walk(one);
                    else if (f.Value is List<GffStruct> many) foreach (var s in many) Walk(s);
                    else if (IsScriptSlot(f) && f.Value is byte[] held && held.Length == lower.Length && HasName(held, lower))
                    {
                        parts.Add(new SetFieldCommand(node, f.Label, GffType.ResRef, newName, label));
                        fields++;
                    }
                }
            }
        }
        if (moved.Count == 0) return null;
        foreach (var (type, data) in moved)
        {
            parts.Add(new RemoveResourceCommand(module, from, type, label));
            parts.Add(new AddResourceCommand(module, to, type, data, label));
        }
        return (new CompositeCommand(label, parts), new RenameCount(fields, resources, includes));
    }

    /// <summary>True when the bytes hold the lower-case ASCII name somewhere, capitals and small letters alike.</summary>
    internal static bool HasName(ReadOnlySpan<byte> data, ReadOnlySpan<byte> lower)
    {
        if (lower.Length == 0) return false;
        for (int i = 0; i + lower.Length <= data.Length; i++)
        {
            int k = 0;
            while (k < lower.Length && (data[i + k] | (data[i + k] is >= (byte)'A' and <= (byte)'Z' ? 0x20 : 0)) == lower[k]) k++;
            if (k == lower.Length) return true;
        }
        return false;
    }

    static bool Differs(ModuleFile module, string name, ushort type, byte[] data) =>
        module.Archive.Find(name, type) is not { } item || !module.Archive.Read(item).AsSpan().SequenceEqual(data);
}
