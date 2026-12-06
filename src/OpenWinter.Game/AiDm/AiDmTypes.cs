using System.Text.Json;

namespace OpenWinter.Game.AiDm;

/// <summary>One call to the model: fixed instructions, the scene as it is now, and the tools it may ask for.</summary>
public sealed record AiDmRequest(string Model, string System, string Scene, IReadOnlyList<AiDmTool> Tools, int MaxOutputTokens, string Effort);

/// <summary>An action the model asked for; nothing runs until <see cref="AiDmTools.Validate"/> accepts it.</summary>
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
public sealed record AiDmTrigger(bool AskedByPlayer, uint Player, string Reason);

/// <summary>Carries out accepted actions in the world (game thread). Returns null, or why it could not be done.</summary>
public interface IAiDmExecutor
{
    string? Execute(AiDmTrigger trigger, AiDmToolCall call);
}
