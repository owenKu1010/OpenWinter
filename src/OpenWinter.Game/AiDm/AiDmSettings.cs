using System.Text.Json;

namespace OpenWinter.Game.AiDm;

/// <summary>Where the AI Dungeon Master's model runs.</summary>
public enum AiDmProviderKind { Anthropic, OpenAiCompatible }

/// <summary>
/// The host's AI Dungeon Master settings (the "aiDm" object of config/local.json, which is not in git). Off by default.
/// Permission levels: 1 narration, 2 NPCs, 3 encounters and environment, 4 quests and rewards.
/// </summary>
public sealed class AiDmSettings
{
    public bool Enabled;
    public AiDmProviderKind Provider = AiDmProviderKind.Anthropic;
    /// <summary>Model id; the host can change it (a larger or smaller Claude, or a local model's name).</summary>
    public string Model = "claude-sonnet-5-5";
    /// <summary>Base URL of an OpenAI-compatible server (a local model such as Ollama, or another cloud); unused for Anthropic.</summary>
    public string Endpoint = "http://localhost:11434/v1";
    /// <summary>The key itself; empty reads the environment (<see cref="ApiKeyEnv"/>, and for Anthropic the SDK's own lookup).</summary>
    public string ApiKey = "";
    public string ApiKeyEnv = "OPENWINTER_AIDM_KEY";
    /// <summary>Thinking effort for Claude: low, medium, high, or empty to leave the model's default.</summary>
    public string Effort = "low";

    /// <summary>Levels 1–4; 1 and 2 are on by default, the host turns 3 and 4 on.</summary>
    public bool[] Levels = [true, true, false, false];
    /// <summary>A human DM approves each action before it runs.</summary>
    public bool ProposeOnly;

    public int MaxCallsPerMinute = 6;
    /// <summary>Seconds between two calls the DM starts on its own (not asked by a player).</summary>
    public int ProactiveCooldownSeconds = 60;
    /// <summary>Real minutes without a word from the DM, with a player in the game and no fight on, after which it is asked whether to stir things. 0 = never.</summary>
    public int IdleMinutes = 10;
    /// <summary>Input plus output tokens per calendar day; 0 = no cap.</summary>
    public long DailyTokenBudget = 500_000;
    /// <summary>Rough cap on the scene text sent with a call, in characters (about 6,000 tokens of Chinese).</summary>
    public int MaxSceneChars = 9000;
    public int MaxOutputTokens = 800;
    /// <summary>A local model may need a minute to load on its first call, so a local provider's default is 120.</summary>
    public int TimeoutSeconds = 30;
    public const int LocalTimeoutSeconds = 120;
    /// <summary>For the OpenAI-compatible clouds, whose models may think before they answer.</summary>
    public const int CloudTimeoutSeconds = 60;
    /// <summary>DeepSeek's OpenAI-format base address and its everyday model (api-docs.deepseek.com, 2026).</summary>
    public const string DeepSeekEndpoint = "https://api.deepseek.com", DeepSeekModel = "deepseek-flash";
    /// <summary>
    /// Command Code's Provider API (commandcode.ai/docs/provider, 2026). Only its models served on /chat/completions work
    /// here: the OpenAI and open models, not the Claude ones, which it serves on /messages.
    /// </summary>
    public const string CommandCodeEndpoint = "https://api.commandcode.ai/provider/v1", CommandCodeModel = "deepseek/deepseek-v4-flash";
    /// <summary>Longest narration or speech line a tool call may carry, in characters.</summary>
    public int MaxTextChars = 600;

    /// <summary>
    /// The second model, for the rare calls that plan the campaign (session zero, recaps, clocks, big turns): the "plan"
    /// object, with the same fields as the everyday model and its own daily budget. Null = planning uses the everyday model.
    /// </summary>
    public AiDmSettings? Plan;

    public bool LevelOn(int level) => level >= 1 && level <= Levels.Length && Levels[level - 1];

    /// <summary>The key to send: the configured one, else the environment variable; empty when neither is set.</summary>
    public string ResolveKey() =>
        ApiKey.Length > 0 ? ApiKey : Environment.GetEnvironmentVariable(ApiKeyEnv) ?? "";

    /// <summary>Reads the "aiDm" object; missing fields keep their defaults and out-of-range numbers are clamped.</summary>
    public static AiDmSettings FromJson(JsonElement o)
    {
        var s = new AiDmSettings();
        if (o.ValueKind != JsonValueKind.Object) return s;
        bool Bool(string n, bool d) => o.TryGetProperty(n, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : d;
        string Str(string n, string d) => o.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? d : d;
        long Num(string n, long d, long min, long max) => o.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out long x) ? Math.Clamp(x, min, max) : d;
        s.Enabled = Bool("enabled", s.Enabled);
        string provider = Str("provider", "anthropic").ToLowerInvariant();
        s.Provider = provider is "openai" or "openai-compatible" or "local" or "deepseek" or "commandcode" or "command-code" ? AiDmProviderKind.OpenAiCompatible : AiDmProviderKind.Anthropic;
        // The named clouds speak the same chat format as a local server; naming one only fills in its address and usual model.
        string preset = provider switch { "deepseek" => DeepSeekEndpoint, "commandcode" or "command-code" => CommandCodeEndpoint, _ => "" };
        s.Model = Str("model", s.Provider == AiDmProviderKind.Anthropic ? s.Model : provider == "deepseek" ? DeepSeekModel : preset.Length > 0 ? CommandCodeModel : "");
        s.Endpoint = Str("endpoint", preset.Length > 0 ? preset : s.Endpoint);
        s.ApiKey = Str("apiKey", "");
        s.ApiKeyEnv = Str("apiKeyEnv", s.ApiKeyEnv);
        s.Effort = Str("effort", s.Effort);
        if (o.TryGetProperty("levels", out var levels) && levels.ValueKind == JsonValueKind.Array)
        {
            s.Levels = [false, false, false, false];
            foreach (var l in levels.EnumerateArray())
                if (l.ValueKind == JsonValueKind.Number && l.TryGetInt32(out int n) && n is >= 1 and <= 4) s.Levels[n - 1] = true;
        }
        s.ProposeOnly = Bool("proposeOnly", s.ProposeOnly);
        s.MaxCallsPerMinute = (int)Num("maxCallsPerMinute", s.MaxCallsPerMinute, 1, 60);
        s.ProactiveCooldownSeconds = (int)Num("proactiveCooldownSeconds", s.ProactiveCooldownSeconds, 0, 3600);
        s.IdleMinutes = (int)Num("idleMinutes", s.IdleMinutes, 0, 240);
        s.DailyTokenBudget = Num("dailyTokenBudget", s.DailyTokenBudget, 0, long.MaxValue);
        s.MaxSceneChars = (int)Num("maxSceneChars", s.MaxSceneChars, 500, 100_000);
        s.MaxOutputTokens = (int)Num("maxOutputTokens", s.MaxOutputTokens, 64, 8000);
        s.TimeoutSeconds = (int)Num("timeoutSeconds", preset.Length > 0 ? CloudTimeoutSeconds : s.Provider == AiDmProviderKind.OpenAiCompatible ? LocalTimeoutSeconds : s.TimeoutSeconds, 5, 300);
        s.MaxTextChars = (int)Num("maxTextChars", s.MaxTextChars, 50, 4000);
        if (o.TryGetProperty("plan", out var plan) && plan.ValueKind == JsonValueKind.Object)
        {
            // Permissions and the switch are the host's one decision; the planning model only brings its own model, key and limits.
            s.Plan = FromJson(plan);
            s.Plan.Plan = null;
            s.Plan.Enabled = s.Enabled;
            s.Plan.Levels = s.Levels;
            s.Plan.ProposeOnly = s.ProposeOnly;
            if (!plan.TryGetProperty("maxOutputTokens", out _)) s.Plan.MaxOutputTokens = 2000;
            if (!plan.TryGetProperty("effort", out _)) s.Plan.Effort = "medium";
        }
        return s;
    }
}
