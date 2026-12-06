using System.Text.Encodings.Web;
using System.Text.Json;

namespace OpenWinter.Game.AiDm;

/// <summary>
/// One JSON line per call in logs/aidm-yyyy-MM-dd.jsonl: why it was called, the tokens, what the model asked for and
/// what was refused. Never the key, and not the prompt.
/// </summary>
public sealed class AiDmLog(string folder)
{
    static readonly JsonSerializerOptions Json = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    readonly object _gate = new();

    public sealed record Action(string Tool, string Args, string? Refused);

    public void Write(DateTime now, AiDmTrigger trigger, string model, AiDmReply reply, IReadOnlyList<Action> actions)
    {
        string line = JsonSerializer.Serialize(new
        {
            time = now.ToString("o"), reason = trigger.Reason, asked = trigger.AskedByPlayer, model,
            stop = reply.Stop.ToString(), input = reply.InputTokens, output = reply.OutputTokens, error = reply.Error, actions,
        }, Json);
        try
        {
            lock (_gate)
            {
                Directory.CreateDirectory(folder);
                File.AppendAllText(Path.Combine(folder, $"aidm-{now:yyyy-MM-dd}.jsonl"), line + "\n");
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }   // a full or locked disk must not stop the game
    }
}
