using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Capabilities;

/// <summary>
/// Request 494: tools for the AI dungeon master made from a table and a script, so a module author or the data lines need no C#. The table
/// <see cref="Table"/> has one row per tool: <c>Name</c> (snake_case, not the name of any other tool), <c>Label</c> (what the host's panel shows),
/// <c>Description</c> (English, for the model), <c>Params</c> (the parameters, see below), <c>Level</c> (1 to 4) and <c>Script</c> (the module script to run).
/// No table, no tools.
/// <para>Params is a JSON list of <c>{"name","type","description","required","min","max","choices"}</c>; <c>type</c> is string, integer, number, boolean,
/// strings or object. A 2DA cell cannot hold a double quote, so write single quotes: <c>[{'name':'who','type':'object','description':'The captain.'}]</c>
/// (the text then has no apostrophes in it).</para>
/// <para>When the DM calls the tool the engine runs the script with OBJECT_SELF = the player the call is about (the module when there is none). Each argument is a
/// local variable on it named <c>OW_AI_ARG_</c> + the parameter's name (string, int, float, an object, or for strings one string joined with "|"; an optional
/// argument that was left out is not set). The script reports with two local strings on OBJECT_SELF: <c>OW_AI_RESULT</c> (one line for the model) and
/// <c>OW_AI_REFUSE</c> (set it to say it did not, and why). All of these are removed again afterwards. The script runs with a module author's power, so a tool of
/// this card is never below permission level 3 and is marked irreversible (a player must confirm it), whatever its row says, and is kept in the history under the card name <c>module_tools</c>.</para>
/// </summary>
public sealed class ModuleToolsCard(World world) : IAiDmDynamicCapability
{
    public const string Table = "fork_ai_tools", ArgLocal = "OW_AI_ARG_", ResultLocal = "OW_AI_RESULT", RefuseLocal = "OW_AI_REFUSE";
    /// <summary>The lowest permission level a module script's tool is given.</summary>
    public const int MinLevel = 3;
    const int MaxResult = 300;

    static readonly Regex Snake = new("^[a-z][a-z0-9_]*$", RegexOptions.Compiled);

    public string Name => "module_tools";
    public string Summary => "Special actions the module's author gave you, each running one of the module's own scripts.";
    public string Guide => "These tools belong to this module only. Use one when its description fits the story; the module's script does the rest and tells you what happened.";
    public IReadOnlyList<Type> Covers => [typeof(ModuleToolsCard)];

    public object ToolsVersion => world.Resources.TwoDA(Table);

    /// <summary>Why rows of the table were left out the last time the tools were read (row number and reason).</summary>
    public IReadOnlyList<string> Skipped { get; private set; } = [];

    public IReadOnlyList<AiDmToolSpec> Tools
    {
        get
        {
            var skipped = new List<string>();
            var tools = new List<AiDmToolSpec>();
            var t = world.Resources.TwoDA(Table);
            if (t.RowCount > 0 && t.ColumnIndex("Name") >= 0)
                for (int r = 0; r < t.RowCount; r++)
                {
                    string? why = null;
                    var spec = Row(t, r, tools, ref why);
                    if (spec != null) tools.Add(spec);
                    else if (why != null) skipped.Add($"row {r}: {why}");
                }
            Skipped = skipped;
            foreach (var s in skipped) Console.Error.WriteLine($"[aidm] {Table} {s}");
            return tools;
        }
    }

    AiDmToolSpec? Row(Aurora.Formats.TwoDA t, int r, List<AiDmToolSpec> before, ref string? why)
    {
        string Get(string c) => t.ColumnIndex(c) < 0 ? "" : (t.Get(r, c) ?? "").Trim();
        string name = Get("Name");
        if (name.Length == 0) return null;                                    // an unused row
        if (!Snake.IsMatch(name)) { why = $"the name '{name}' is not lower snake_case"; return null; }
        if (before.Any(b => b.Name == name)) { why = $"the name '{name}' is used by an earlier row"; return null; }
        string description = Get("Description");
        if (description.Length == 0) { why = $"'{name}' has no Description"; return null; }
        string script = Get("Script");
        if (script.Length == 0 || script.Length > 16) { why = $"'{name}' needs a Script of 1 to 16 characters"; return null; }
        if (!int.TryParse(Get("Level"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int level) || level is < 1 or > 4) { why = $"'{name}' has no Level of 1 to 4"; return null; }
        var ps = ParseParams(Get("Params"), out why);
        if (ps == null) { why = $"'{name}': {why}"; return null; }
        var spec = new AiDmToolSpec(name, Math.Max(level, MinLevel), description, ps, (ctx, _) => CheckScript(ctx, script), (ctx, args) => Run(ctx, name, script, ps, args))
        {
            Irreversible = true,   // the script cannot be taken back, so the DM has a player confirm it (a row with an undo script, later, would not be marked)
        };
        return spec;
    }

    /// <summary>The parameters a Params cell describes (empty for an empty cell); null with the reason in <paramref name="why"/> when it is not right.</summary>
    public static IReadOnlyList<AiDmParam>? ParseParams(string cell, out string? why)
    {
        why = null;
        if (cell.Length == 0 || cell == "****") return [];
        string json = cell.Contains('"') ? cell : cell.Replace('\'', '"');
        var list = new List<AiDmParam>();
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Array) { why = "Params is not a list"; return null; }
            foreach (var e in doc.RootElement.EnumerateArray())
            {
                if (e.ValueKind != JsonValueKind.Object) { why = "a parameter is not an object"; return null; }
                string? Str(string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
                string? name = Str("name");
                if (name == null || !Snake.IsMatch(name)) { why = $"the parameter name '{name}' is not lower snake_case"; return null; }
                if (list.Any(p => p.Name == name)) { why = $"the parameter '{name}' appears twice"; return null; }
                var type = Str("type") switch
                {
                    "string" => (AiDmType?)AiDmType.String, "integer" => AiDmType.Integer, "number" => AiDmType.Number, "boolean" => AiDmType.Boolean,
                    "strings" => AiDmType.StringArray, "object" => AiDmType.ObjectId, _ => null,
                };
                if (type == null) { why = $"the parameter '{name}' has the type '{Str("type")}', which is not string, integer, number, boolean, strings or object"; return null; }
                string? description = Str("description");
                if (string.IsNullOrWhiteSpace(description)) { why = $"the parameter '{name}' has no description"; return null; }
                bool required = !e.TryGetProperty("required", out var rq) || rq.ValueKind != JsonValueKind.False;
                int min = e.TryGetProperty("min", out var mn) && mn.TryGetInt32(out int a) ? a : int.MinValue;
                int max = e.TryGetProperty("max", out var mx) && mx.TryGetInt32(out int b) ? b : int.MaxValue;
                List<string>? choices = e.TryGetProperty("choices", out var ch) && ch.ValueKind == JsonValueKind.Array
                    ? ch.EnumerateArray().Where(c => c.ValueKind == JsonValueKind.String).Select(c => c.GetString()!).ToList() : null;
                if (min > max) { why = $"the parameter '{name}' has min above max"; return null; }
                if (choices != null && (choices.Count == 0 || type != AiDmType.String)) { why = $"the parameter '{name}' has choices that are empty or not for a string"; return null; }
                list.Add(new AiDmParam(name, type.Value, description!) { Required = required, Min = min, Max = max, Choices = choices });
            }
        }
        catch (JsonException ex)
        {
            why = "Params is not valid JSON (" + ex.Message + ")";
            return null;
        }
        return list;
    }

    string? CheckScript(AiDmContext ctx, string script)
    {
        if (ctx.World.Scripts == null) return "scripts are off in this game";
        return ctx.World.Scripts.Has(script) ? null : "the module's script for this tool is missing";
    }

    static uint Self(AiDmContext ctx) => ctx.Party.About?.Id ?? ctx.Party.Players.FirstOrDefault()?.Id ?? ctx.World.Module.Id;

    AiDmDone Run(AiDmContext ctx, string name, string script, IReadOnlyList<AiDmParam> ps, AiDmArgs args)
    {
        var w = ctx.World;
        var self = w.Get(Self(ctx)) ?? w.Module;
        var locals = self.Locals;
        void Clear()
        {
            foreach (var p in ps)
            {
                string key = ArgLocal + p.Name;
                locals.Ints.Remove(key); locals.Floats.Remove(key); locals.Strings.Remove(key); locals.Objects.Remove(key);
            }
            locals.Strings.Remove(ResultLocal);
            locals.Strings.Remove(RefuseLocal);
        }
        Clear();
        try
        {
            foreach (var p in ps)
            {
                if (!args.Has(p.Name)) continue;
                string key = ArgLocal + p.Name;
                switch (p.Type)
                {
                    case AiDmType.String: locals.Strings[key] = args.Str(p.Name); break;
                    case AiDmType.Integer: locals.Ints[key] = args.Int(p.Name); break;
                    case AiDmType.Number: locals.Floats[key] = (float)args.Num(p.Name); break;
                    case AiDmType.Boolean: locals.Ints[key] = args.Bool(p.Name) ? 1 : 0; break;
                    case AiDmType.StringArray: locals.Strings[key] = string.Join("|", args.Strings(p.Name)); break;
                    case AiDmType.ObjectId: if (args.Object(p.Name) is { } o) locals.Objects[key] = o.Id; break;
                }
            }
            w.Scripts!.Run(script, self.Id);
            if (w.Scripts.LastRunFailed) return AiDmDone.Refuse("the module's script failed");
            string refuse = locals.Strings.GetValueOrDefault(RefuseLocal, "").Trim();
            if (refuse.Length > 0) return AiDmDone.Refuse(Clip(refuse));
            string result = locals.Strings.GetValueOrDefault(ResultLocal, "").Trim();
            result = result.Length > 0 ? Clip(result) : name + " done";
            ctx.Note(ctx.Party.Area, $"(module tool {name}) {result}");
            return AiDmDone.Ok(result);
        }
        finally { Clear(); }
    }

    static string Clip(string s) => s.Length > MaxResult ? s[..MaxResult] : s;
}
