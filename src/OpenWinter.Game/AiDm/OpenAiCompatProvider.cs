using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace OpenWinter.Game.AiDm;

/// <summary>
/// A model behind an OpenAI-compatible chat endpoint: a local model (Ollama, LM Studio, llama.cpp) or another cloud.
/// Not used for Claude, which goes through <see cref="AnthropicProvider"/>.
/// </summary>
public sealed class OpenAiCompatProvider(string endpoint, string apiKey, HttpMessageInvoker? client = null) : IAiDmProvider
{
    static readonly HttpClient Shared = new(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) }) { Timeout = Timeout.InfiniteTimeSpan };

    public static string Body(AiDmRequest r) => JsonSerializer.Serialize(new
    {
        model = r.Model,
        max_tokens = r.MaxOutputTokens,
        messages = new object[] { new { role = "system", content = r.System }, new { role = "user", content = r.Scene } },
        tools = r.Tools.Select(t => new
        {
            type = "function",
            function = new { name = t.Name, description = t.Description, parameters = new { type = "object", properties = t.Properties, required = t.Required } },
        }),
    });

    /// <summary>Reads a chat completion. Tool arguments arrive as a JSON string; one that does not parse becomes an empty call the validator refuses.</summary>
    public static AiDmReply Parse(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            if (root.TryGetProperty("error", out var err)) return AiDmReply.Failed("provider error: " + (err.ValueKind == JsonValueKind.Object && err.TryGetProperty("message", out var m) ? m.ToString() : err.ToString()));
            var choice = root.GetProperty("choices")[0];
            var msg = choice.GetProperty("message");
            string text = msg.TryGetProperty("content", out var c) && c.ValueKind == JsonValueKind.String ? c.GetString()!.Trim() : "";
            var calls = new List<AiDmToolCall>();
            if (msg.TryGetProperty("tool_calls", out var tc) && tc.ValueKind == JsonValueKind.Array)
                foreach (var call in tc.EnumerateArray())
                {
                    var f = call.GetProperty("function");
                    JsonElement args;
                    try
                    {
                        var a = f.GetProperty("arguments");
                        args = a.ValueKind == JsonValueKind.String ? JsonSerializer.Deserialize<JsonElement>(a.GetString()!) : a.Clone();
                    }
                    catch (Exception e) when (e is JsonException or KeyNotFoundException) { args = default; }
                    calls.Add(new AiDmToolCall(f.GetProperty("name").GetString() ?? "", args));
                }
            long input = 0, output = 0;
            if (root.TryGetProperty("usage", out var u) && u.ValueKind == JsonValueKind.Object)
            {
                if (u.TryGetProperty("prompt_tokens", out var pt) && pt.TryGetInt64(out long x)) input = x;
                if (u.TryGetProperty("completion_tokens", out var ot) && ot.TryGetInt64(out long y)) output = y;
            }
            bool cut = choice.TryGetProperty("finish_reason", out var fr) && fr.ValueKind == JsonValueKind.String && fr.GetString() == "length";
            return new AiDmReply(cut ? AiDmStop.Truncated : AiDmStop.Ok, text, calls, input, output);
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or IndexOutOfRangeException)
        {
            return AiDmReply.Failed("the provider's answer could not be read");
        }
    }

    public async Task<AiDmReply> Complete(AiDmRequest request, CancellationToken ct)
    {
        try
        {
            using var message = new HttpRequestMessage(HttpMethod.Post, endpoint.TrimEnd('/') + "/chat/completions")
            {
                Content = new StringContent(Body(request), Encoding.UTF8, "application/json"),
            };
            if (apiKey.Length > 0) message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
            using var response = await (client ?? Shared).SendAsync(message, ct).ConfigureAwait(false);
            string body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                var parsed = Parse(body);
                return parsed.Stop == AiDmStop.Error && parsed.Error.StartsWith("provider error", StringComparison.Ordinal) ? parsed : AiDmReply.Failed($"HTTP {(int)response.StatusCode}");
            }
            return Parse(body);
        }
        catch (OperationCanceledException) { return AiDmReply.Failed("timed out"); }
        catch (Exception e) when (e is HttpRequestException or IOException or UriFormatException or InvalidOperationException) { return AiDmReply.Failed("network error: " + e.Message); }
    }
}
