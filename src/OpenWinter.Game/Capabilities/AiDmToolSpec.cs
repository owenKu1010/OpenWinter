using System.Text.Json;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Capabilities;

/// <summary>What a parameter holds. <see cref="ObjectId"/> is an object id as the scene lists it ("#1a2b" or "1a2b").</summary>
public enum AiDmType { String, Integer, Number, Boolean, StringArray, ObjectId }

/// <summary>
/// A tool parameter. The collector checks type, presence, range, choices and length before the card's own code runs.
/// <see cref="Min"/> and <see cref="Max"/> bound an integer or number; for a string <see cref="Max"/> is the most characters, for a list the most items.
/// </summary>
public sealed record AiDmParam(string Name, AiDmType Type, string Description)
{
    public bool Required { get; init; } = true;
    public int Min { get; init; } = int.MinValue;
    public int Max { get; init; } = int.MaxValue;
    /// <summary>A string may only be one of these.</summary>
    public IReadOnlyList<string>? Choices { get; init; }
}

/// <summary>
/// A tool the DM may ask for. <see cref="Level"/> is the permission level the host turns on or off: 1 narration, 2 NPCs, 3 encounters and
/// environment, 4 quests and rewards. <see cref="Check"/> looks at the world and returns null to go ahead or why not (English, shown to the model);
/// <see cref="Execute"/> does it. Both run on the game thread. A tool of the DM's own core (a <see cref="Resident"/> one) is given every time;
/// the others only while their card is open. An <see cref="Irreversible"/> tool is one the DM must have a player confirm.
/// </summary>
public sealed record AiDmToolSpec(string Name, int Level, string Description, IReadOnlyList<AiDmParam> Params,
    Func<AiDmContext, AiDmArgs, string?> Check, Func<AiDmContext, AiDmArgs, AiDmDone> Execute)
{
    public bool Resident { get; init; }
    public bool Irreversible { get; init; }
}

/// <summary>An action the model asked for. Nothing runs until <see cref="AiDmCapabilities.Validate"/> accepts it.</summary>
public sealed record AiDmCall(string Name, JsonElement Args);

/// <summary>What a tool run is given. The host fills in the levels it has on and its text limit.</summary>
public sealed class AiDmContext
{
    public required World World { get; init; }
    public required AiDmParty Party { get; init; }
    /// <summary>Why the DM is being called.</summary>
    public string Reason { get; init; } = "";
    public bool AskedByPlayer { get; init; }
    /// <summary>Writes down what was done in the scene record the DM reads next time (area, English line).</summary>
    public Action<Area?, string> Note { get; init; } = (_, _) => { };
    public Func<int, bool> LevelOn { get; init; } = _ => true;
    public int MaxText { get; init; } = 1000;
}

/// <summary>
/// What a tool did. <see cref="Error"/> is set when it did not (<see cref="Refuse"/>); otherwise <see cref="Result"/> is a line for the model.
/// <see cref="Undo"/> takes the action back (null when it can be done again, or why not) and is described by <see cref="UndoLabel"/>; it must check
/// its own premise (the thing is still there) and take back only what this action did. <see cref="Touches"/> lists the object ids the action
/// made or changed: an action cannot be undone while a later one that is not undone touches the same ids.
/// </summary>
public sealed record AiDmDone(string? Error, string Result = "", string UndoLabel = "", Func<string?>? Undo = null, IReadOnlyList<uint>? Touches = null)
{
    public static AiDmDone Ok(string result = "", string undoLabel = "", Func<string?>? undo = null, IReadOnlyList<uint>? touches = null) => new(null, result, undoLabel, undo, touches);
    public static AiDmDone Refuse(string why) => new(why);
}

/// <summary>One kept action (request 499). Newest first in <see cref="AiDmCapabilities.History"/>.</summary>
public sealed record AiDmHistory(int Id, DateTime At, string Card, string Tool, string Args, string Result, string UndoLabel, bool CanUndo, bool Undone);
