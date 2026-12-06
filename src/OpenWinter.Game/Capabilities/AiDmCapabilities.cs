using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Capabilities;

/// <summary>
/// Request 493 (with 499): the AI dungeon master's collector of capability cards, <c>world.AiCapabilities</c>. It finds the cards, checks their
/// shape once, checks every call's parameters, runs a call in three steps (parameters, then the card's <see cref="AiDmToolSpec.Check"/>, then
/// its <see cref="AiDmToolSpec.Execute"/>), keeps the last <see cref="HistorySize"/> actions with their undo, and passes the cards' notes on.
/// All on the game thread; what a provider on another thread needs (the catalog, the schemas, the scene lines) is plain data it is handed.
/// </summary>
public sealed class AiDmCapabilities
{
    public const int MaxSummaryChars = 160, MaxGuideChars = 1200, MaxSceneLines = 3, MaxSceneLineChars = 200, HistorySize = 10;

    static readonly Regex Snake = new("^[a-z][a-z0-9_]*$", RegexOptions.Compiled);

    readonly World _world;
    readonly List<IAiDmCapability> _cards;
    Dictionary<IAiDmCapability, IReadOnlyList<AiDmToolSpec>> _tools = new();
    Dictionary<string, (IAiDmCapability Card, AiDmToolSpec Tool)> _byTool = new();

    sealed class Entry
    {
        public int Id;
        public DateTime At;
        public string Card = "", Tool = "", Args = "", Result = "", UndoLabel = "";
        public Func<string?>? Undo;
        public HashSet<uint> Touches = new();
        public bool Undone;
    }

    readonly List<Entry> _history = new();   // newest first
    int _nextId = 1;

    /// <summary>Collects the given cards; throws <see cref="InvalidOperationException"/> listing every problem when one is badly formed.</summary>
    public AiDmCapabilities(World world, IEnumerable<IAiDmCapability> cards)
    {
        _world = world;
        _cards = cards.OrderBy(c => c.Name, StringComparer.Ordinal).ToList();
        Index();
    }

    public IReadOnlyList<IAiDmCapability> Cards => _cards;

    public IAiDmCapability? Find(string name) => _cards.FirstOrDefault(c => c.Name == name);

    /// <summary>The tool of that name and the card it belongs to.</summary>
    public (IAiDmCapability Card, AiDmToolSpec Tool)? Tool(string name)
    {
        Sync();
        return _byTool.TryGetValue(name, out var t) ? t : null;
    }

    /// <summary>Reads every card's tools again (the module changed, or a table of tools was loaded); throws, keeping the old ones, if the result is badly formed.</summary>
    public void Refresh() => Index();

    readonly Dictionary<IAiDmDynamicCapability, object> _versions = new();

    void Index()
    {
        // The tools of the fixed cards first; a dynamic card's tool whose name is already taken is left out (and said so), so a module's table cannot break the others.
        var tools = new Dictionary<IAiDmCapability, IReadOnlyList<AiDmToolSpec>>();
        var taken = new HashSet<string>();
        foreach (var card in _cards.Where(c => c is not IAiDmDynamicCapability))
        {
            var list = card.Tools.ToList();
            tools[card] = list;
            foreach (var t in list) taken.Add(t.Name);
        }
        foreach (var card in _cards.OfType<IAiDmDynamicCapability>())
        {
            _versions[card] = card.ToolsVersion;
            var list = new List<AiDmToolSpec>();
            foreach (var t in card.Tools)
            {
                if (taken.Add(t.Name)) list.Add(t);
                else Console.Error.WriteLine($"[aidm] card '{card.Name}': the tool '{t.Name}' is left out because another tool has that name");
            }
            tools[card] = list;
        }
        var problems = Problems(_cards, c => tools[c]);
        if (problems.Count > 0) throw new InvalidOperationException("AI dungeon master capability cards are badly formed:\n" + string.Join("\n", problems));
        var byTool = new Dictionary<string, (IAiDmCapability, AiDmToolSpec)>();
        foreach (var card in _cards)
            foreach (var t in tools[card]) byTool[t.Name] = (card, t);
        _tools = tools;
        _byTool = byTool;
    }

    /// <summary>A dynamic card whose tools changed (a module's table was loaded) is read again before anything is answered. A set that turns out badly formed keeps the old tools.</summary>
    void Sync()
    {
        foreach (var card in _cards.OfType<IAiDmDynamicCapability>())
        {
            if (_versions.TryGetValue(card, out var v) && Equals(v, card.ToolsVersion)) continue;
            try { Index(); }
            catch (InvalidOperationException ex) { Console.Error.WriteLine("[aidm] " + ex.Message); }
            return;
        }
    }

    // ---- what is wrong with a set of cards -----------------------------------------------------------------------

    /// <summary>Every way the cards are badly formed (empty when they are fine): names, limits, levels, parameters, events.</summary>
    public static IReadOnlyList<string> Problems(IEnumerable<IAiDmCapability> cards) => Problems(cards, c => c.Tools);

    static IReadOnlyList<string> Problems(IEnumerable<IAiDmCapability> cards, Func<IAiDmCapability, IReadOnlyList<AiDmToolSpec>> toolsOf)
    {
        var problems = new List<string>();
        var cardNames = new HashSet<string>();
        var toolNames = new HashSet<string>();
        foreach (var card in cards)
        {
            string name = card.Name;
            if (!Snake.IsMatch(name)) problems.Add($"card name '{name}' is not lower snake_case");
            if (!cardNames.Add(name)) problems.Add($"card name '{name}' is used more than once");
            if (card.Summary.Trim().Length == 0) problems.Add($"card '{name}': the summary is empty");
            if (card.Summary.Length > MaxSummaryChars) problems.Add($"card '{name}': the summary is over {MaxSummaryChars} characters");
            if (card.Guide.Length > MaxGuideChars) problems.Add($"card '{name}': the guide is over {MaxGuideChars} characters");
            if (card.Covers == null || card.Covers.Count == 0) problems.Add($"card '{name}': covers nothing (it must name at least one class)");
            foreach (var t in toolsOf(card))
            {
                if (!Snake.IsMatch(t.Name)) problems.Add($"tool name '{t.Name}' (card '{name}') is not lower snake_case");
                if (!toolNames.Add(t.Name)) problems.Add($"tool '{t.Name}' is used more than once");
                if (t.Level is < 1 or > 4) problems.Add($"tool '{t.Name}': level {t.Level} is not 1 to 4");
                if (t.Description.Trim().Length == 0) problems.Add($"tool '{t.Name}': no description");
                var seen = new HashSet<string>();
                foreach (var p in t.Params)
                {
                    if (!Snake.IsMatch(p.Name)) problems.Add($"tool '{t.Name}': parameter name '{p.Name}' is not lower snake_case");
                    if (!seen.Add(p.Name)) problems.Add($"tool '{t.Name}': parameter '{p.Name}' appears more than once");
                    if (p.Choices is { Count: 0 }) problems.Add($"tool '{t.Name}': parameter '{p.Name}' has empty choices");
                    if (p.Min > p.Max) problems.Add($"tool '{t.Name}': parameter '{p.Name}' has Min above Max");
                    if (p.Choices != null && p.Type != AiDmType.String) problems.Add($"tool '{t.Name}': parameter '{p.Name}' has choices but is not a string");
                }
            }
            var events = new HashSet<string>();
            foreach (var e in card.Events)
            {
                if (!Snake.IsMatch(e.Name)) problems.Add($"card '{name}': event name '{e.Name}' is not lower snake_case");
                if (!events.Add(e.Name)) problems.Add($"card '{name}': event '{e.Name}' appears more than once");
                if (e.Description.Trim().Length == 0) problems.Add($"card '{name}': event '{e.Name}' has no description");
            }
        }
        return problems;
    }

    // ---- what the model is shown -------------------------------------------------------------------------------------

    static bool IsResident(IReadOnlyList<AiDmToolSpec> tools) => tools.Count > 0 && tools.All(t => t.Resident);

    /// <summary>One line per card that is not wholly resident, "name — summary", with " *" when it has tools.</summary>
    public IReadOnlyList<string> Catalog()
    {
        Sync();
        return CatalogLines();
    }

    IReadOnlyList<string> CatalogLines() => _cards.Where(c => !IsResident(_tools[c]))
        .Select(c => $"{c.Name} — {c.Summary}" + (_tools[c].Count > 0 ? " *" : "")).ToList();

    /// <summary>The tools given every time, those of a level the host has on.</summary>
    public IReadOnlyList<AiDmToolSpec> ResidentTools(Func<int, bool> levelOn)
    {
        Sync();
        return _cards.SelectMany(c => _tools[c]).Where(t => t.Resident && levelOn(t.Level)).ToList();
    }

    /// <summary>The cards' tools that are not resident (those are given anyway), of a level the host has on.</summary>
    public IReadOnlyList<AiDmToolSpec> ToolsOf(IEnumerable<IAiDmCapability> cards, Func<int, bool> levelOn)
    {
        Sync();
        return cards.SelectMany(c => _tools.TryGetValue(c, out var t) ? t : Array.Empty<AiDmToolSpec>()).Where(t => !t.Resident && levelOn(t.Level)).ToList();
    }

    /// <summary>The cards open for this call: the ones the model asked for (<paramref name="opened"/>) and the ones with scene facts.</summary>
    public IReadOnlyList<IAiDmCapability> OpenCards(World w, AiDmParty party, IEnumerable<string> opened)
    {
        var asked = opened.ToHashSet();
        return _cards.Where(c => asked.Contains(c.Name) || SceneLines(c, w, party).Count > 0).ToList();
    }

    /// <summary>The tools for this call: the resident ones and those of the open cards.</summary>
    public IReadOnlyList<AiDmToolSpec> ToolsFor(World w, AiDmParty party, IEnumerable<string> opened, Func<int, bool> levelOn) =>
        ResidentTools(levelOn).Concat(ToolsOf(OpenCards(w, party, opened), levelOn)).ToList();

    /// <summary>The cards' scene facts that are not empty, each clipped to <see cref="MaxSceneLines"/> lines of <see cref="MaxSceneLineChars"/> characters. A card that throws is skipped.</summary>
    public IEnumerable<(string Card, IReadOnlyList<string> Lines)> SceneFacts(World w, AiDmParty party)
    {
        foreach (var c in _cards)
        {
            var lines = SceneLines(c, w, party);
            if (lines.Count > 0) yield return (c.Name, lines);
        }
    }

    static List<string> SceneLines(IAiDmCapability card, World w, AiDmParty party)
    {
        try
        {
            return card.Scene(w, party).Where(l => l.Trim().Length > 0).Take(MaxSceneLines)
                .Select(l => l.Length > MaxSceneLineChars ? l[..MaxSceneLineChars] : l).ToList();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[aidm] card '{card.Name}' failed to give its scene: {ex.Message}");
            return [];
        }
    }

    /// <summary>What the model reads when it opens a card: the summary, the guide and each tool with its parameters. Null when there is no such card.</summary>
    public string? Describe(string name)
    {
        Sync();
        if (Find(name) is not { } card) return null;
        var s = new StringBuilder();
        s.Append(card.Name).Append(": ").Append(card.Summary).Append('\n');
        if (card.Guide.Length > 0) s.Append(card.Guide).Append('\n');
        foreach (var t in _tools[card])
        {
            s.Append("- ").Append(t.Name).Append(" (level ").Append(t.Level.ToString(CultureInfo.InvariantCulture)).Append("): ").Append(t.Description);
            if (t.Params.Count > 0)
                s.Append(" Parameters: ").Append(string.Join(", ", t.Params.Select(p => p.Name + (p.Required ? "" : "?") + " (" + p.Description + ")")));
            s.Append('\n');
        }
        foreach (var e in card.Events) s.Append("- event ").Append(e.Name).Append(": ").Append(e.Description).Append('\n');
        return s.ToString().TrimEnd('\n');
    }

    /// <summary>The tool's parameters as JSON-schema properties, for the provider.</summary>
    public static IReadOnlyDictionary<string, JsonElement> Properties(AiDmToolSpec tool)
    {
        var map = new Dictionary<string, JsonElement>();
        foreach (var p in tool.Params)
        {
            var o = new Dictionary<string, object>();
            string description = p.Type == AiDmType.ObjectId ? p.Description + " Object id from the scene list (the hex id after #)." : p.Description;
            switch (p.Type)
            {
                case AiDmType.String or AiDmType.ObjectId:
                    o["type"] = "string";
                    if (p.Type == AiDmType.String && p.Max != int.MaxValue) o["maxLength"] = p.Max;
                    if (p.Choices != null) o["enum"] = p.Choices;
                    break;
                case AiDmType.Integer or AiDmType.Number:
                    o["type"] = p.Type == AiDmType.Integer ? "integer" : "number";
                    if (p.Min != int.MinValue) o["minimum"] = p.Min;
                    if (p.Max != int.MaxValue) o["maximum"] = p.Max;
                    break;
                case AiDmType.Boolean:
                    o["type"] = "boolean";
                    break;
                case AiDmType.StringArray:
                    o["type"] = "array";
                    o["items"] = new { type = "string" };
                    if (p.Max != int.MaxValue) o["maxItems"] = p.Max;
                    break;
            }
            o["description"] = description;
            map[p.Name] = JsonSerializer.SerializeToElement(o);
        }
        return map;
    }

    /// <summary>The names of the parameters the model must give.</summary>
    public static IReadOnlyList<string> Required(AiDmToolSpec tool) => tool.Params.Where(p => p.Required).Select(p => p.Name).ToList();

    /// <summary>Whether the DM must have a player confirm the tool: its own flag, or the host's own list (which can only add).</summary>
    public static bool IsIrreversible(AiDmToolSpec tool, IEnumerable<string> hostList) => tool.Irreversible || hostList.Contains(tool.Name);

    // ---- one call: parameters, check, execute -----------------------------------------------------------------------

    /// <summary>
    /// Null when the call's parameters are right and its level is on; otherwise why not (English). Checks the tool exists, the level, the arguments'
    /// presence, type, range, choices and length. Needs no world, so any thread may run it. <paramref name="maxText"/> is the host's longest string.
    /// </summary>
    public string? Validate(AiDmCall call, Func<int, bool> levelOn, int maxText)
    {
        if (Tool(call.Name) is not { } found) return $"unknown tool '{call.Name}'";
        var tool = found.Tool;
        if (!levelOn(tool.Level)) return $"permission level {tool.Level} is off";
        if (call.Args.ValueKind != JsonValueKind.Object) return "arguments are not an object";
        bool Absent(JsonElement v) => v.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined;
        foreach (var p in tool.Params)
            if (p.Required && (!call.Args.TryGetProperty(p.Name, out var v) || Absent(v))) return $"missing '{p.Name}'";
        foreach (var arg in call.Args.EnumerateObject())
        {
            var p = tool.Params.FirstOrDefault(q => q.Name == arg.Name);
            if (p == null) return $"unknown argument '{arg.Name}'";
            if (Absent(arg.Value)) continue;
            if (CheckValue(p, arg.Value, maxText) is { } why) return why;
        }
        return null;
    }

    static string? CheckValue(AiDmParam p, JsonElement v, int maxText)
    {
        switch (p.Type)
        {
            case AiDmType.String or AiDmType.ObjectId:
                if (v.ValueKind != JsonValueKind.String) return $"'{p.Name}' is not {(p.Type == AiDmType.ObjectId ? "an object id" : "string")}";
                string text = v.GetString()!;
                if (p.Type == AiDmType.ObjectId) return AiDmArgs.TryId(text, out _) ? null : $"'{p.Name}' is not an object id";
                if (text.Trim().Length == 0 && p.Required) return $"'{p.Name}' is empty";
                int limit = Math.Min(p.Max, maxText);
                if (text.Length > limit) return $"'{p.Name}' is longer than {limit} characters";
                if (p.Choices != null && !p.Choices.Contains(text)) return $"'{p.Name}' must be one of: {string.Join(", ", p.Choices)}";
                return null;
            case AiDmType.Integer:
                if (v.ValueKind != JsonValueKind.Number || !v.TryGetInt32(out int n)) return $"'{p.Name}' is not integer";
                return n < p.Min || n > p.Max ? $"'{p.Name}' must be {RangeText(p)}" : null;
            case AiDmType.Number:
                if (v.ValueKind != JsonValueKind.Number) return $"'{p.Name}' is not a number";
                double d = v.GetDouble();
                return d < p.Min || d > p.Max ? $"'{p.Name}' must be {RangeText(p)}" : null;
            case AiDmType.Boolean:
                return v.ValueKind is JsonValueKind.True or JsonValueKind.False ? null : $"'{p.Name}' is not boolean";
            default:
                if (v.ValueKind != JsonValueKind.Array || v.EnumerateArray().Any(e => e.ValueKind != JsonValueKind.String)) return $"'{p.Name}' is not a list of strings";
                int count = v.GetArrayLength();
                if (count > p.Max) return $"'{p.Name}' has more than {p.Max} items";
                if (p.Min > 0 && count < p.Min) return $"'{p.Name}' has fewer than {p.Min} items";
                return null;
        }
    }

    static string RangeText(AiDmParam p) =>
        p.Min != int.MinValue && p.Max != int.MaxValue ? $"{p.Min} to {p.Max}" : p.Min != int.MinValue ? $"at least {p.Min}" : $"at most {p.Max}";

    /// <summary>Everything a run does before the tool itself: the parameter checks and then the card's own check. Null means it would be accepted. Runs nothing.</summary>
    public string? Preview(AiDmContext ctx, AiDmCall call)
    {
        if (Validate(call, ctx.LevelOn, ctx.MaxText) is { } why) return why;
        var tool = Tool(call.Name)!.Value.Tool;
        try { return tool.Check(ctx, new AiDmArgs(ctx.World, call.Args)); }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[aidm] the check of '{tool.Name}' failed: {ex}");
            return "tool failed";
        }
    }

    /// <summary>Validates, checks and runs a call. A refusal or an exception comes back as an <see cref="AiDmDone.Error"/>; what was done is kept in <see cref="History"/>.</summary>
    public AiDmDone Run(AiDmContext ctx, AiDmCall call)
    {
        if (Preview(ctx, call) is { } why) return AiDmDone.Refuse(why);
        var (card, tool) = Tool(call.Name)!.Value;
        AiDmDone done;
        try { done = tool.Execute(ctx, new AiDmArgs(ctx.World, call.Args)); }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[aidm] '{tool.Name}' failed: {ex}");
            return AiDmDone.Refuse("tool failed");
        }
        if (done.Error != null) return done;
        _history.Insert(0, new Entry
        {
            Id = _nextId++, At = DateTime.UtcNow, Card = card.Name, Tool = tool.Name, Args = call.Args.GetRawText(), Result = done.Result,
            UndoLabel = done.UndoLabel, Undo = done.Undo, Touches = done.Touches?.ToHashSet() ?? new HashSet<uint>(),
        });
        if (_history.Count > HistorySize) _history.RemoveRange(HistorySize, _history.Count - HistorySize);
        return done;
    }

    // ---- history and undo (request 499) ----------------------------------------------------------------------------

    /// <summary>The last <see cref="HistorySize"/> actions that were done, newest first. Kept in memory only: a loaded save starts empty.</summary>
    public IReadOnlyList<AiDmHistory> History => _history
        .Select(e => new AiDmHistory(e.Id, e.At, e.Card, e.Tool, e.Args, e.Result, e.UndoLabel, e.Undo != null, e.Undone)).ToList();

    /// <summary>
    /// Takes an action back. Null when it was; otherwise why not. Any of the kept actions may be undone, but not while a later one that is not
    /// undone touched the same objects (it says which, and nothing else is undone for it), and the action's own undo checks that what it made is still there.
    /// </summary>
    public string? Undo(int id)
    {
        var e = _history.FirstOrDefault(h => h.Id == id);
        if (e == null) return "no such record";
        if (e.Undone) return "already undone";
        if (e.Undo == null) return "that cannot be undone";
        var later = _history.FirstOrDefault(h => h.Id > id && !h.Undone && h.Touches.Overlaps(e.Touches));
        if (later != null) return $"a later action (#{later.Id} {later.Tool}) depends on this one; undo it first";
        string? why;
        try { why = e.Undo(); }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[aidm] the undo of '{e.Tool}' failed: {ex}");
            why = "undo failed";
        }
        if (why != null) return why;
        e.Undone = true;
        return null;
    }

    // ---- events (request 493) -------------------------------------------------------------------------------------

    /// <summary>The DM's listener hears a card's note here (game thread; a listener that throws is reported and the others still hear it).</summary>
    public event Action<AiDmNote>? Notified;

    /// <summary>
    /// A system tells the DM something happened. The card and event must be declared by the card; false (and a line in the log) when not.
    /// <paramref name="weight"/>: 0 information, 1 worth a word, 2 urgent.
    /// </summary>
    public bool Notify(string card, string eventName, string text, Area? area, Creature? about, int weight)
    {
        if (Find(card) is not { } c || c.Events.All(e => e.Name != eventName))
        {
            Console.Error.WriteLine($"[aidm] '{card}' told the DM of '{eventName}', which it has not declared");
            return false;
        }
        var note = new AiDmNote(card, eventName, text, area, about, Math.Clamp(weight, 0, 2));
        if (Notified is { } handlers)
            foreach (var h in handlers.GetInvocationList())
                try { ((Action<AiDmNote>)h)(note); }
                catch (Exception ex) { Console.Error.WriteLine($"[aidm] a listener failed: {ex}"); }
        return true;
    }

    // ---- finding the cards in the game ---------------------------------------------------------------------------

    /// <summary>Every concrete card class of the game's assembly. One that is a world system is the world's own instance.</summary>
    public static IEnumerable<IAiDmCapability> Discover(World w)
    {
        foreach (var type in typeof(World).Assembly.GetTypes().OrderBy(t => t.FullName, StringComparer.Ordinal))
        {
            if (type.IsAbstract || type.IsInterface || type.IsGenericTypeDefinition || !typeof(IAiDmCapability).IsAssignableFrom(type)) continue;
            object? instance = typeof(IWorldSystem).IsAssignableFrom(type) ? w.Systems.FirstOrDefault(type.IsInstanceOfType) : null;
            instance ??= type.GetConstructor([typeof(World)])?.Invoke([w]) ?? type.GetConstructor(Type.EmptyTypes)?.Invoke(null);
            yield return (IAiDmCapability?)instance ?? throw new InvalidOperationException($"{type.Name} is a capability card but has no constructor taking World or nothing");
        }
    }
}
