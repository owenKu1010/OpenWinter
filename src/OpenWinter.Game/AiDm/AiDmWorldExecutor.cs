using OpenWinter.Game.Areas;
using OpenWinter.Game.Capabilities;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.AiDm;

/// <summary>
/// Carries the AI Dungeon Master's actions out through the world's capability cards (request 493): the cards say what
/// tools exist, the collector checks the arguments, each card checks the world and does the work. A tool that needs a
/// player's consent (<see cref="AiDmToolSpec.Irreversible"/>) is not run when the model calls it: the player is asked
/// through <see cref="AskConsent"/> with the sentence the model wrote for them, and it runs when they say yes
/// (<see cref="RunConsented"/>). Without a way to ask, such tools are neither offered nor run.
/// <paramref name="note"/> hears what was done, for the DM's own record of the scene.
/// </summary>
public sealed class AiDmWorldExecutor(World world, AiDmSettings settings, Func<IEnumerable<Creature>> players, Action<Area?, string>? note = null, AiDmCapabilities? cards = null) : IAiDmExecutor
{
    const string NeedsConfirmation = "this needs the player's confirmation, which is not available yet";
    /// <summary>The extra argument of a tool that needs consent: what the player is told before they answer.</summary>
    public const string ConsentParam = "tell_player";
    public const string Waiting = "not done yet: the player has been asked and must agree first. Do not call it again; you will be told their answer";

    /// <summary>Puts a request to the player: (trigger, the call without its sentence, the sentence). Null when asked, else why not.</summary>
    public Func<AiDmTrigger, AiDmToolCall, string, string?>? AskConsent;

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
    public static AiDmTool Shape(AiDmToolSpec t)
    {
        if (!t.Irreversible) return new(t.Name, t.Level, t.Description, AiDmCapabilities.Properties(t), AiDmCapabilities.Required(t));
        var properties = new Dictionary<string, System.Text.Json.JsonElement>(AiDmCapabilities.Properties(t))
        {
            [ConsentParam] = System.Text.Json.JsonSerializer.SerializeToElement(new { type = "string", maxLength = 200, description = "One sentence in Simplified Chinese telling the player exactly what you are about to do and why. They read it and answer yes or no; nothing happens until they agree." }),
        };
        return new(t.Name, t.Level, t.Description + " Needs the player's consent: it is not done when you call it, the player is asked first.", properties, [.. AiDmCapabilities.Required(t), ConsentParam]);
    }

    /// <summary>The closed cards worth listing to the model: those with nothing but facts, or with a tool of a level the host has on.</summary>
    public IReadOnlyList<string> Catalogue() => Caps.Cards
        .Where(c => c.Name != RulingCard.CardName)   // opens by itself while a request waits (request 764)
        .Where(c => c.Tools.Count == 0 || c.Tools.Any(t => !t.Resident && (!t.Irreversible || AskConsent != null) && settings.LevelOn(t.Level)))
        .Select(c => $"{c.Name} — {c.Summary}" + (c.Tools.Count > 0 ? " *" : "")).ToList();

    public IReadOnlyList<AiDmTool> Tools(AiDmTrigger trigger)
    {
        bool catalogue = Catalogue().Count > 0;   // nothing to open: do not offer the opener
        return Caps.ToolsFor(world, Party(trigger), Opened, settings.LevelOn)
            .Where(t => (!t.Irreversible || AskConsent != null) && (catalogue || t.Name != NarrationCard.OpenTool)).Select(Shape).ToList();
    }

    bool NeedsConsent(AiDmToolCall call) => Caps.Tool(call.Name) is { Tool.Irreversible: true };

    /// <summary>A call that needs consent, parted into the call the card understands and the sentence for the player.</summary>
    static (AiDmToolCall Call, string Text) Parted(AiDmToolCall call)
    {
        if (call.Args.ValueKind != System.Text.Json.JsonValueKind.Object) return (call, "");
        var o = System.Text.Json.Nodes.JsonNode.Parse(call.Args.GetRawText())!.AsObject();
        string text = o[ConsentParam] is System.Text.Json.Nodes.JsonValue v && v.TryGetValue(out string? s) ? s.Trim() : "";
        o.Remove(ConsentParam);
        return (call with { Args = System.Text.Json.JsonDocument.Parse(o.ToJsonString()).RootElement.Clone() }, text);
    }

    /// <summary>Why a call that needs consent cannot even be put to the player; null when it can.</summary>
    string? Proposal(AiDmTrigger trigger, AiDmToolCall call, out AiDmToolCall bare, out string text)
    {
        (bare, text) = Parted(call);
        if (AskConsent == null) return NeedsConfirmation;
        if (text.Length == 0) return $"'{ConsentParam}' is needed: one sentence telling the player what you are about to do";
        if (ObjectId.IsMatch(text)) return $"'{ConsentParam}' shows an object id (#...) to the player; use names";
        return Caps.Preview(Context(trigger), new AiDmCall(bare.Name, bare.Args));
    }

    /// <summary>Runs a call the player has agreed to (the call as <see cref="AskConsent"/> was given it). Null when done, else why not.</summary>
    public string? RunConsented(AiDmTrigger trigger, AiDmToolCall bare, out string result)
    {
        var done = Caps.Run(Context(trigger), new AiDmCall(bare.Name, bare.Args));
        result = done.Result;
        return done.Error;
    }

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

    public string? Check(AiDmTrigger trigger, AiDmToolCall call) => NeedsConsent(call = Unwrapped(call))
        ? Leaked(call) ?? Proposal(trigger, call, out _, out _)
        : Leaked(call) ?? Caps.Preview(Context(trigger), new AiDmCall(call.Name, call.Args));

    public string? Execute(AiDmTrigger trigger, AiDmToolCall call)
    {
        call = Unwrapped(call);
        if (!NeedsConsent(call)) return Leaked(call) ?? Caps.Run(Context(trigger), new AiDmCall(call.Name, call.Args)).Error;
        // Asked, not done: the model is told so in the next scene, the log shows it as held.
        return Leaked(call) ?? Proposal(trigger, call, out var bare, out string text) ?? AskConsent!(trigger, bare, text) ?? Waiting;
    }
}
