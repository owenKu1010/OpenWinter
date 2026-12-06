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

    public string? Check(AiDmTrigger trigger, AiDmToolCall call) => Held(call) ?? Caps.Preview(Context(trigger), new AiDmCall(call.Name, call.Args));

    public string? Execute(AiDmTrigger trigger, AiDmToolCall call) => Held(call) ?? Caps.Run(Context(trigger), new AiDmCall(call.Name, call.Args)).Error;
}
