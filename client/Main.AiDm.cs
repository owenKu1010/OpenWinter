using Godot;
using OpenWinter.Game.AiDm;

namespace OpenWinter.Client;

public partial class Main
{
    string _aiDmApplied = "";

    static string AiDmKey(OpenWinter.Client.Preferences.AiDmOptions o) => System.Text.Json.JsonSerializer.Serialize(o);

    /// <summary>The Options window was confirmed: a change to the DM's page takes effect in the game that is running, not the next one.</summary>
    void OnAiDmOptions(OpenWinter.Client.Preferences.GameSettings s)
    {
        if (_server == null || !IsInsideTree() || AiDmKey(s.AiDm) == _aiDmApplied) return;
        // The page previews every keystroke (a key being typed, a model name): wait until the typing has stopped.
        int turn = ++_aiDmTurn;
        GetTree().CreateTimer(1.2).Timeout += () =>
        {
            if (turn == _aiDmTurn && IsInsideTree() && _server != null && AiDmKey(Settings.Current.AiDm) != _aiDmApplied) ApplyAiDm();
        };
    }

    int _aiDmTurn;

    public override void _ExitTree() => Settings.Changed -= OnAiDmOptions;

    /// <summary>
    /// Turns the AI Dungeon Master of the local game on or off as the Options page says. The page wins when it is switched
    /// on; otherwise config/local.json (an enabled "aiDm" object). Why it could not start is kept for the panel, so the
    /// host is not left guessing.
    /// </summary>
    void ApplyAiDm()
    {
        if (_server == null) return;
        var aiDm = _server.World.System<AiDmSystem>();
        string aiDmLogs = System.IO.Path.Combine(_cfg.WriteRoot ?? _cfg.UserRoot, "logs");
        var o = Settings.Current.AiDm;
        _aiDmApplied = AiDmKey(o);
        if (!o.Enabled)
        {
            if (!aiDm.ConfigureFromFile(_cfg.SourcePath, aiDmLogs) && aiDm.Director != null) aiDm.Configure(new AiDmSettings());
            return;
        }
        try
        {
            bool[] levels = [true, o.Npcs, o.Encounters, o.Rewards];
            aiDm.Configure(new OpenWinter.Game.AiDm.AiDmSettings
            {
                Plan = !o.PlanEnabled || o.PlanModel.Trim().Length == 0 ? null : new OpenWinter.Game.AiDm.AiDmSettings
                {
                    Enabled = true,
                    Provider = o.PlanProvider != 0 ? OpenWinter.Game.AiDm.AiDmProviderKind.OpenAiCompatible : OpenWinter.Game.AiDm.AiDmProviderKind.Anthropic,
                    Model = o.PlanModel.Trim(), Endpoint = OpenWinter.Client.Preferences.AiDmOptions.EndpointOf(o.PlanProvider, o.PlanEndpoint),
                    ApiKey = o.PlanApiKey.Length > 0 || o.PlanProvider != o.Provider ? o.PlanApiKey : o.ApiKey,
                    Levels = levels, MaxOutputTokens = 2000, Effort = "medium",
                    TimeoutSeconds = OpenWinter.Client.Preferences.AiDmOptions.TimeoutOf(o.PlanProvider, planning: true),
                    MaxCallsPerMinute = Math.Clamp(o.CallsPerMinute, 1, 60),
                    DailyTokenBudget = Math.Max(0, o.DailyKiloTokens) * 1000L,
                },
                Enabled = true,
                Provider = o.Provider != 0 ? OpenWinter.Game.AiDm.AiDmProviderKind.OpenAiCompatible : OpenWinter.Game.AiDm.AiDmProviderKind.Anthropic,
                Model = o.Model, Endpoint = OpenWinter.Client.Preferences.AiDmOptions.EndpointOf(o.Provider, o.Endpoint), ApiKey = o.ApiKey,
                Levels = levels,
                TimeoutSeconds = OpenWinter.Client.Preferences.AiDmOptions.TimeoutOf(o.Provider, planning: false),
                MaxCallsPerMinute = Math.Clamp(o.CallsPerMinute, 1, 60),
                DailyTokenBudget = Math.Max(0, o.DailyKiloTokens) * 1000L,
            }, null, aiDmLogs);
            GD.Print($"[aidm] on (options): {o.Provider switch { 0 => "Claude", 2 => "DeepSeek", 3 => "Command Code", _ => "local/other" }}, model {o.Model}");
        }
        catch (Exception e)   // e.g. no key at all: the game still goes on, and the panel says why
        {
            GD.PushWarning($"[aidm] not started: {e.Message}");
            aiDm.StartFailed(e.Message);
        }
    }
}
