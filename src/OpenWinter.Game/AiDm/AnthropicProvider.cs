using System.Text.Json;
using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Models.Messages;

namespace OpenWinter.Game.AiDm;

/// <summary>Claude through the official Anthropic SDK. The only file that touches the SDK.</summary>
public sealed class AnthropicProvider : IAiDmProvider
{
    readonly AnthropicClient _client;

    /// <summary>An empty key leaves the SDK's own lookup (ANTHROPIC_API_KEY, a signed-in profile).</summary>
    public AnthropicProvider(string apiKey) => _client = apiKey.Length > 0 ? new AnthropicClient { ApiKey = apiKey } : new AnthropicClient();

    /// <summary>The request as the SDK takes it. The system prompt and tools are the stable prefix and are cached; the scene changes every call.</summary>
    public static MessageCreateParams Build(AiDmRequest r)
    {
        var tools = new List<ToolUnion>();
        foreach (var t in r.Tools)
            tools.Add(new Tool
            {
                Name = t.Name,
                Description = t.Description,
                InputSchema = new() { Properties = t.Properties.ToDictionary(p => p.Key, p => p.Value), Required = t.Required.ToList() },
            });
        var p = new MessageCreateParams
        {
            Model = r.Model,
            MaxTokens = r.MaxOutputTokens,
            System = new List<TextBlockParam> { new() { Text = r.System, CacheControl = new CacheControlEphemeral() } },
            Tools = tools,
            Messages = [new UserMessageParam { Content = r.Scene }],
        };
        Effort? effort = r.Effort.ToLowerInvariant() switch { "low" => Effort.Low, "medium" => Effort.Medium, "high" => Effort.High, _ => null };
        return effort is { } e ? p with { OutputConfig = new OutputConfig { Effort = e } } : p;
    }

    public async Task<AiDmReply> Complete(AiDmRequest request, CancellationToken ct)
    {
        try
        {
            var response = await _client.Messages.Create(Build(request), ct).ConfigureAwait(false);
            var text = new List<string>();
            var calls = new List<AiDmToolCall>();
            foreach (var block in response.Content)
            {
                if (block.TryPickText(out TextBlock? t)) text.Add(t.Text);
                else if (block.TryPickToolUse(out ToolUseBlock? use)) calls.Add(new AiDmToolCall(use.Name, JsonSerializer.SerializeToElement(use.Input)));
            }
            long input = response.Usage.InputTokens + (response.Usage.CacheReadInputTokens ?? 0) + (response.Usage.CacheCreationInputTokens ?? 0);
            var stop = response.StopReason == "refusal" ? AiDmStop.Refused : response.StopReason == "max_tokens" ? AiDmStop.Truncated : AiDmStop.Ok;
            // A refusal carries no usable content; a truncated answer may end in a cut-off tool call, which validation rejects.
            return new AiDmReply(stop, stop == AiDmStop.Refused ? "" : string.Join("\n", text).Trim(), stop == AiDmStop.Refused ? [] : calls, input, response.Usage.OutputTokens);
        }
        catch (AnthropicUnauthorizedException) { return AiDmReply.Failed("the API key was not accepted"); }
        catch (AnthropicRateLimitException) { return AiDmReply.Failed("rate limited by the provider"); }
        catch (AnthropicApiException e) { return AiDmReply.Failed("provider error: " + e.Message); }
        catch (OperationCanceledException) { return AiDmReply.Failed("timed out"); }
        catch (Exception e) when (e is HttpRequestException or IOException or AnthropicIOException) { return AiDmReply.Failed("network error: " + e.Message); }
    }
}
