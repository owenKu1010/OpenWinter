using System.Text.Json;

namespace OpenWinter.Game.AiDm;

/// <summary>A tool the model may ask for: its permission level and its arguments as JSON-schema properties.</summary>
public sealed record AiDmTool(string Name, int Level, string Description, IReadOnlyDictionary<string, JsonElement> Properties, IReadOnlyList<string> Required);

/// <summary>
/// The AI Dungeon Master's tool table and the server-side check every requested action passes before it runs.
/// The limits live here, not in the prompt, so nothing a player types can raise them.
/// </summary>
public static class AiDmTools
{
    static JsonElement P(string type, string description) => JsonSerializer.SerializeToElement(new { type, description });
    static AiDmTool T(string name, int level, string description, string[] required, params (string Name, JsonElement Schema)[] props) =>
        new(name, level, description, props.ToDictionary(p => p.Name, p => p.Schema), required);

    const string Target = "Object id from the scene list (the hex id after #).";

    public static readonly IReadOnlyList<AiDmTool> All =
    [
        T("narrate", 1, "Describe the scene or what happens, to every player in the area. Use for scene-setting and consequences, not for an NPC's words.",
            ["text"], ("text", P("string", "Narration in Simplified Chinese."))),
        T("whisper_player", 1, "Tell one player something only they notice or know.",
            ["player", "text"], ("player", P("string", Target)), ("text", P("string", "Simplified Chinese."))),
        T("ask_check", 1, "Ask a player for a skill, saving throw or ability check; the engine rolls and reports the result.",
            ["player", "kind", "id", "dc", "reason"], ("player", P("string", Target)), ("kind", P("string", "skill, save or ability")),
            ("id", P("integer", "Skill row, save 1-3 (Fort, Ref, Will) or ability 0-5.")), ("dc", P("integer", "5 to 40.")), ("reason", P("string", "Shown to the player."))),
        T("npc_say", 2, "Have an NPC say a line aloud in character.",
            ["npc", "text"], ("npc", P("string", Target)), ("text", P("string", "The NPC's words, Simplified Chinese.")), ("volume", P("string", "talk (default), whisper or shout"))),
        T("npc_emote", 2, "Have an NPC play an animation.", ["npc", "animation"], ("npc", P("string", Target)), ("animation", P("string", "bow, greet, nod, laugh, taunt, sit, kneel, worship, drink, read"))),
        T("npc_move_to", 2, "Have an NPC walk or run to another object.", ["npc", "to"], ("npc", P("string", Target)), ("to", P("string", Target)), ("run", P("boolean", "Run instead of walk."))),
        T("npc_follow", 2, "Have an NPC follow someone.", ["npc", "whom"], ("npc", P("string", Target)), ("whom", P("string", Target))),
        T("npc_attack", 2, "Have an NPC attack someone. Only when the story has clearly come to blows.", ["npc", "whom"], ("npc", P("string", Target)), ("whom", P("string", Target))),
        T("npc_set_attitude", 2, "Change how an NPC regards the party.", ["npc", "attitude"], ("npc", P("string", Target)), ("attitude", P("string", "friendly, neutral or hostile"))),
        T("spawn_encounter", 3, "Bring creatures into the area near the party, within the encounter budget given in the scene.",
            ["blueprints", "near"], ("blueprints", JsonSerializer.SerializeToElement(new { type = "array", items = new { type = "string" }, description = "Creature blueprints from the scene's palette list, at most 8." })), ("near", P("string", Target))),
        T("set_weather", 3, "Change the area's weather.", ["weather"], ("weather", P("string", "clear, rain or snow"))),
        T("play_vfx", 3, "Play a visual effect on an object.", ["target", "vfx"], ("target", P("string", Target)), ("vfx", P("integer", "visualeffects row."))),
        T("quest_update", 4, "Create or update a quest in the party's journal.", ["quest", "title", "text", "state"],
            ("quest", P("string", "A short id you choose and reuse.")), ("title", P("string", "Simplified Chinese.")), ("text", P("string", "Simplified Chinese.")), ("state", P("string", "active, done or failed"))),
        T("give_xp", 4, "Award experience to the party, within the cap given in the scene.", ["amount", "reason"], ("amount", P("integer", "Per character.")), ("reason", P("string", "Shown to the players."))),
        T("give_gold", 4, "Give gold to a player, within the cap given in the scene.", ["player", "amount"], ("player", P("string", Target)), ("amount", P("integer", "Gold pieces."))),
    ];

    /// <summary>The tools whose level the host has turned on.</summary>
    public static IReadOnlyList<AiDmTool> Enabled(AiDmSettings s) => All.Where(t => s.LevelOn(t.Level)).ToList();

    static readonly Dictionary<string, string[]> Choices = new()
    {
        ["kind"] = ["skill", "save", "ability"], ["volume"] = ["talk", "whisper", "shout"], ["attitude"] = ["friendly", "neutral", "hostile"],
        ["weather"] = ["clear", "rain", "snow"], ["state"] = ["active", "done", "failed"],
        ["animation"] = ["bow", "greet", "nod", "laugh", "taunt", "sit", "kneel", "worship", "drink", "read"],
    };

    /// <summary>
    /// Null when the call may go to the executor; otherwise why it is refused. Checks what needs no world: the tool
    /// exists and its level is on, required arguments are there with the right type, text fits, numbers are in range.
    /// Whether a target exists and may be touched is the executor's check.
    /// </summary>
    public static string? Validate(AiDmSettings s, AiDmToolCall call)
    {
        var tool = All.FirstOrDefault(t => t.Name == call.Name);
        if (tool == null) return $"unknown tool '{call.Name}'";
        if (!s.LevelOn(tool.Level)) return $"permission level {tool.Level} is off";
        if (call.Args.ValueKind != JsonValueKind.Object) return "arguments are not an object";
        foreach (var name in tool.Required)
            if (!call.Args.TryGetProperty(name, out var v) || v.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined) return $"missing '{name}'";
        foreach (var arg in call.Args.EnumerateObject())
        {
            if (!tool.Properties.TryGetValue(arg.Name, out var schema)) return $"unknown argument '{arg.Name}'";
            string type = schema.GetProperty("type").GetString()!;
            bool ok = type switch
            {
                "string" => arg.Value.ValueKind == JsonValueKind.String,
                "integer" => arg.Value.ValueKind == JsonValueKind.Number && arg.Value.TryGetInt32(out _),
                "boolean" => arg.Value.ValueKind is JsonValueKind.True or JsonValueKind.False,
                "array" => arg.Value.ValueKind == JsonValueKind.Array && arg.Value.EnumerateArray().All(e => e.ValueKind == JsonValueKind.String),
                _ => false,
            };
            if (!ok) return $"'{arg.Name}' is not {type}";
            if (type == "string")
            {
                string text = arg.Value.GetString()!;
                if (text.Trim().Length == 0 && tool.Required.Contains(arg.Name)) return $"'{arg.Name}' is empty";
                if (text.Length > s.MaxTextChars) return $"'{arg.Name}' is longer than {s.MaxTextChars} characters";
                if (Choices.TryGetValue(arg.Name, out var allowed) && !allowed.Contains(text)) return $"'{arg.Name}' must be one of: {string.Join(", ", allowed)}";
            }
        }
        int Int(string n) => call.Args.GetProperty(n).GetInt32();
        return call.Name switch
        {
            "ask_check" when Int("dc") is < 5 or > 40 => "dc must be 5 to 40",
            "ask_check" when Int("id") < 0 => "id is negative",
            "spawn_encounter" when call.Args.GetProperty("blueprints").GetArrayLength() is 0 or > 8 => "1 to 8 blueprints",
            "give_xp" or "give_gold" when Int("amount") <= 0 => "amount must be positive",
            "play_vfx" when Int("vfx") < 0 => "vfx is negative",
            _ => null,
        };
    }

    /// <summary>An object id as the scene lists it ("#1a2b" or "1a2b"); false when it is not hex.</summary>
    public static bool TryId(JsonElement args, string name, out uint id)
    {
        id = 0;
        return args.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
            && uint.TryParse(v.GetString()!.TrimStart('#'), System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out id);
    }
}
