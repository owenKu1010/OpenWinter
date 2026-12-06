using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Capabilities;

/// <summary>
/// Request 493: a capability card. A system that wants the AI dungeon master to see it and use it writes one: what the system is
/// (<see cref="Summary"/>, <see cref="Guide"/>), what to tell the DM about the scene (<see cref="Scene"/>), what the DM may do with it
/// (<see cref="Tools"/>) and what it may tell the DM happened (<see cref="Events"/>, raised through <see cref="AiDmCapabilities.Notify"/>).
/// Cards are found by reflection like <see cref="IWorldSystem"/>: any concrete class with a constructor taking <see cref="World"/> or none.
/// A class that is also an <see cref="IWorldSystem"/> is the very instance the world already has. Everything here runs on the game
/// thread; the card knows nothing of the model, the prompt or the host's settings. See docs/FORK_API.md and 設計-493-能力卡.md.
/// </summary>
public interface IAiDmCapability
{
    /// <summary>Lower-case snake_case, unique among all cards ("age", "planes"). The DM asks for a card by it.</summary>
    string Name { get; }

    /// <summary>English, one or two sentences (at most <see cref="AiDmCapabilities.MaxSummaryChars"/>): what this is and when to open it. Always shown to the DM in the catalog, so keep it short.</summary>
    string Summary { get; }

    /// <summary>English rules notes (at most <see cref="AiDmCapabilities.MaxGuideChars"/>), shown only while the card is open. Written by the card's author, never read from a module.</summary>
    string Guide => "";

    /// <summary>The classes this card speaks for (its rules and systems). The coverage test counts them as handled; at least one.</summary>
    IReadOnlyList<Type> Covers { get; }

    /// <summary>The card's tools. Read when cards are collected and again by <see cref="AiDmCapabilities.Refresh"/>.</summary>
    IReadOnlyList<AiDmToolSpec> Tools => [];

    /// <summary>The kinds of thing this card's system may tell the DM about.</summary>
    IReadOnlyList<AiDmEventSpec> Events => [];

    /// <summary>
    /// Facts for the scene, only when they matter (nothing when they do not): a few short English lines. A card that returns lines is
    /// open for this call, so its tools are offered without the DM asking. Read-only and quick: it runs for every card on every call.
    /// </summary>
    IEnumerable<string> Scene(World w, AiDmParty party) => [];
}

/// <summary>
/// A card whose tools can change while the game runs (a module's table of tools). The collector reads its tools again when
/// <see cref="ToolsVersion"/> is no longer equal to what it was when they were read; a tool whose name another card already has is left out.
/// </summary>
public interface IAiDmDynamicCapability : IAiDmCapability
{
    /// <summary>Anything that compares equal while the tools are the same (the table object the tools were made from).</summary>
    object ToolsVersion { get; }
}

/// <summary>The players of the area a call is about, the one it is about, and the area.</summary>
public sealed record AiDmParty(IReadOnlyList<Creature> Players, Creature? About, Area? Area);

/// <summary>A kind of event a card's system may raise: its name and one English sentence on what it means.</summary>
public sealed record AiDmEventSpec(string Name, string Description);

/// <summary>What a system told the DM. <see cref="Weight"/>: 0 for information, 1 worth a word, 2 urgent.</summary>
public sealed record AiDmNote(string Card, string Event, string Text, Area? Area, Creature? About, int Weight);
