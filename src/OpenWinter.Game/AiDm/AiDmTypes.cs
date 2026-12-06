using System.Text.Json;

namespace OpenWinter.Game.AiDm;

/// <summary>One call to the model: fixed instructions, the scene as it is now, and the tools it may ask for.</summary>
public sealed record AiDmRequest(string Model, string System, string Scene, IReadOnlyList<AiDmTool> Tools, int MaxOutputTokens, string Effort);

/// <summary>A tool as the providers send it: its permission level and its arguments as JSON-schema properties. Made from a capability card's tool.</summary>
public sealed record AiDmTool(string Name, int Level, string Description, IReadOnlyDictionary<string, JsonElement> Properties, IReadOnlyList<string> Required);

/// <summary>An action the model asked for; nothing runs until <see cref="IAiDmExecutor.Check"/> accepts it.</summary>
public sealed record AiDmToolCall(string Name, JsonElement Args);

public enum AiDmStop { Ok, Refused, Truncated, Error }

/// <summary>The model's answer. <see cref="Text"/> is prose outside any tool call.</summary>
public sealed record AiDmReply(AiDmStop Stop, string Text, IReadOnlyList<AiDmToolCall> Calls, long InputTokens, long OutputTokens, string Error = "")
{
    public static AiDmReply Failed(string error) => new(AiDmStop.Error, "", [], 0, 0, error);
}

/// <summary>A model backend. Called off the game thread; must not throw (failures come back as <see cref="AiDmStop.Error"/>).</summary>
public interface IAiDmProvider
{
    Task<AiDmReply> Complete(AiDmRequest request, CancellationToken ct);
}

/// <summary>Why the DM is being called. A player's question is never held back by the proactive cooldown.</summary>
/// <param name="Depth">0 for a turn's first call; 1 and 2 for its later halves (the model opened a capability, or a roll came back, and it goes on). Those are not held by the cooldown, and a turn has no fourth call.</param>
public sealed record AiDmTrigger(bool AskedByPlayer, uint Player, string Reason, int Depth = 0)
{
    public const int MaxDepth = 2;
    public bool FollowUp => Depth > 0;
}

/// <summary>The DM's hands in the world (game thread): which tools a call gets, whether a requested action would be accepted, and doing it. Check and Execute return null, or why not.</summary>
public interface IAiDmExecutor
{
    IReadOnlyList<AiDmTool> Tools(AiDmTrigger trigger);
    /// <summary>The arguments and the world both allow it. Runs nothing.</summary>
    string? Check(AiDmTrigger trigger, AiDmToolCall call);
    string? Execute(AiDmTrigger trigger, AiDmToolCall call);
}
