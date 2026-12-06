using OpenWinter.Game.Areas;
using OpenWinter.Game.Capabilities;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.AiDm;

/// <summary>
/// Carries the AI Dungeon Master's actions out through the world's capability cards (request 493): the cards say what
/// tools exist, the collector checks the arguments, each card checks the world and does the work. Tools that need a
/// player's confirmation (<see cref="AiDmToolSpec.Irreversible"/>) are neither offered nor run until that prompt exists.
/// <paramref name="note"/> hears what was done, for the DM's own record of the scene.
/// </summary>
public sealed class AiDmWorldExecutor(World world, AiDmSettings settings, Func<IEnumerable<Creature>> players, Action<Area?, string>? note = null, AiDmCapabilities? cards = null) : IAiDmExecutor
{
    const string NeedsConfirmation = "this needs the player's confirmation, which is not available yet";

    /// <summary>The cards the model opened for the call about to be made.</summary>
    public IReadOnlyCollection<string> Opened = [];

    /// <summary>The world's own cards, unless a test brings its own.</summary>
    AiDmCapabilities Caps => cards ?? world.AiCapabilities;

    /// <summary>The players in the area of the one the call is about; a call about nobody is about everyone.</summary>
    public AiDmParty Party(AiDmTrigger trigger)
    {
        var about = world.Get(trigger.Player) as Creature;
        var list = players().Where(p => about?.Area == null || p.Area == about.Area).ToList();
        return new AiDmParty(list, about, about?.Area ?? list.FirstOrDefault()?.Area);
    }

    AiDmContext Context(AiDmTrigger trigger) => new()
    {
        World = world, Party = Party(trigger), Reason = trigger.Reason, AskedByPlayer = trigger.AskedByPlayer,
        Note = note ?? ((_, _) => { }), LevelOn = settings.LevelOn, MaxText = settings.MaxTextChars,
    };

    /// <summary>A card's tool in the shape the providers send.</summary>
    public static AiDmTool Shape(AiDmToolSpec t) => new(t.Name, t.Level, t.Description, AiDmCapabilities.Properties(t), AiDmCapabilities.Required(t));

    /// <summary>The closed cards worth listing to the model: those with nothing but facts, or with a tool of a level the host has on.</summary>
    public IReadOnlyList<string> Catalogue() => Caps.Cards
        .Where(c => c.Tools.Count == 0 || c.Tools.Any(t => !t.Resident && !t.Irreversible && settings.LevelOn(t.Level)))
        .Select(c => $"{c.Name} — {c.Summary}" + (c.Tools.Count > 0 ? " *" : "")).ToList();

    public IReadOnlyList<AiDmTool> Tools(AiDmTrigger trigger)
    {
        bool catalogue = Catalogue().Count > 0;   // nothing to open: do not offer the opener
        return Caps.ToolsFor(world, Party(trigger), Opened, settings.LevelOn)
            .Where(t => !t.Irreversible && (catalogue || t.Name != NarrationCard.OpenTool)).Select(Shape).ToList();
    }

    string? Held(AiDmToolCall call) => Caps.Tool(call.Name) is { Tool.Irreversible: true } ? NeedsConfirmation : null;

    /// <summary>
    /// A weak model sometimes writes a tool call out as the words to say ("_npc_say(#64c, ...)"), which would put tool
    /// names and object ids in front of the player. Such a line is refused, whatever tool carries it.
    /// </summary>
    string? Leaked(AiDmToolCall call)
    {
        if (call.Name is "remember" or "set_clock" || Caps.Tool(call.Name) is not { } found || !found.Tool.Params.Any(p => p.Name == "text" && p.Type == AiDmType.String)) return null;
        if (call.Args.ValueKind != System.Text.Json.JsonValueKind.Object || !call.Args.TryGetProperty("text", out var t) || t.ValueKind != System.Text.Json.JsonValueKind.String) return null;
        string text = t.GetString() ?? "";
        if (Caps.Cards.Any(c => c.Tools.Any(s => text.Contains(s.Name + "(", StringComparison.OrdinalIgnoreCase) || text.Contains(s.Name + " (", StringComparison.OrdinalIgnoreCase))))
            return "'text' holds a tool call written out as words; call that tool itself and put only the words the players should read in 'text'";
        return ObjectId.IsMatch(text) ? "'text' shows an object id (#...) to the players; use the character's name" : null;
    }

    static readonly System.Text.RegularExpressions.Regex ObjectId = new(@"#[0-9a-f]{2,8}(?![0-9A-Za-z])", System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>
    /// The commonest slip of a small model: the tool's own call wrapped around the words, narrate("...") inside narrate.
    /// The meaning is plain, so the wrapper is taken off rather than the line lost.
    /// </summary>
    static AiDmToolCall Unwrapped(AiDmToolCall call)
    {
        if (call.Args.ValueKind != System.Text.Json.JsonValueKind.Object || !call.Args.TryGetProperty("text", out var t) || t.ValueKind != System.Text.Json.JsonValueKind.String) return call;
        var m = System.Text.RegularExpressions.Regex.Match(t.GetString() ?? "",
            @"^[_\s`]*" + System.Text.RegularExpressions.Regex.Escape(call.Name) + @"\s*\(\s*(?:\{\s*""text""\s*:\s*)?[""“](?<t>.*?)[""”]\s*\}?\s*\)[_\s`]*$", System.Text.RegularExpressions.RegexOptions.Singleline);
        if (!m.Success) return call;
        var o = System.Text.Json.Nodes.JsonNode.Parse(call.Args.GetRawText())!.AsObject();
        o["text"] = m.Groups["t"].Value;
        return call with { Args = System.Text.Json.JsonDocument.Parse(o.ToJsonString()).RootElement.Clone() };
    }

    public string? Check(AiDmTrigger trigger, AiDmToolCall call) => Held(call = Unwrapped(call)) ?? Leaked(call) ?? Caps.Preview(Context(trigger), new AiDmCall(call.Name, call.Args));

    public string? Execute(AiDmTrigger trigger, AiDmToolCall call) => Held(call = Unwrapped(call)) ?? Leaked(call) ?? Caps.Run(Context(trigger), new AiDmCall(call.Name, call.Args)).Error;
}
