using System.Collections.Concurrent;

namespace OpenWinter.Game.AiDm;

/// <summary>
/// Runs the AI Dungeon Master's calls: gate (switch, budget, one call at a time), model call in the background, then
/// on the game thread validate every requested action and hand the accepted ones to the executor. Game-thread only,
/// except that the provider's task completes elsewhere and is picked up by <see cref="Pump"/>.
/// </summary>
public sealed class AiDmDirector(AiDmSettings settings, IAiDmProvider everyday, IAiDmExecutor executor, AiDmLog? log = null, Func<DateTime>? clock = null, IAiDmProvider? planProvider = null)
{
    readonly Func<DateTime> _now = clock ?? (() => DateTime.Now);
    readonly ConcurrentQueue<(int Generation, AiDmTrigger Trigger, AiDmReply Reply, bool Plan)> _done = new();
    CancellationTokenSource? _inFlight;
    int _generation;
    bool _stopped;

    public AiDmBudget Budget { get; } = new(settings);
    /// <summary>The planning model's own budget; the everyday one when the host set no second model.</summary>
    public AiDmBudget PlanBudget => _planBudget ?? Budget;
    IAiDmProvider? _planProvider = planProvider;
    readonly AiDmBudget? _planBudget = settings.Plan != null ? new AiDmBudget(settings.Plan) : null;
    public bool Busy => _inFlight != null;
    /// <summary>The last reason a call failed or was held back, for the host's status line.</summary>
    public string LastProblem { get; private set; } = "";
    /// <summary>Actions waiting for a human DM when <see cref="AiDmSettings.ProposeOnly"/> is on.</summary>
    public List<(AiDmTrigger Trigger, AiDmToolCall Call)> Proposals { get; } = [];
    /// <summary>An answer was applied (game thread): the trigger, the reply and how many actions ran. Not raised for answers dropped by <see cref="Stop"/>.</summary>
    public event Action<AiDmTrigger, AiDmReply, int>? Answered;

    /// <summary>Asks the DM to act on the scene. Null when the call started; otherwise why it did not.</summary>
    /// <param name="plan">A campaign-planning call: goes to the second model when the host set one.</param>
    public string? Request(AiDmTrigger trigger, string system, string scene, bool plan = false)
    {
        if (!settings.Enabled || _stopped) return "off";
        if (Busy) return "busy";
        var use = plan && settings.Plan != null ? settings.Plan : settings;
        var provider = plan && settings.Plan != null ? _planProvider ??= CreateProvider(use) : everyday;
        if ((plan ? PlanBudget : Budget).TryStart(trigger, _now()) is { } why) return LastProblem = why;
        var request = new AiDmRequest(use.Model, system, AiDmPrompt.Clip(scene, use.MaxSceneChars), executor.Tools(trigger), use.MaxOutputTokens, use.Effort);
        var cts = _inFlight = new CancellationTokenSource(TimeSpan.FromSeconds(use.TimeoutSeconds));
        int generation = _generation;
        _ = Task.Run(async () =>
        {
            AiDmReply reply;
            try { reply = await provider.Complete(request, cts.Token).ConfigureAwait(false); }
            catch (Exception e) { reply = AiDmReply.Failed(e is OperationCanceledException ? "timed out" : e.Message); }   // a provider must not throw; if one does the game still goes on
            _done.Enqueue((generation, trigger, reply, plan));
        });
        return null;
    }

    /// <summary>The switch: nothing new starts, and an answer still on its way is thrown away when it lands.</summary>
    public void Stop()
    {
        _stopped = true;
        _generation++;
        _inFlight?.Cancel();
        Proposals.Clear();
    }

    public void Resume() => _stopped = false;

    /// <summary>Call every server step: applies answers that have arrived. Returns how many actions ran.</summary>
    public int Pump()
    {
        int ran = 0;
        while (_done.TryDequeue(out var item))
        {
            _inFlight?.Dispose();
            _inFlight = null;
            var (generation, trigger, reply, plan) = item;
            var now = _now();
            (plan ? PlanBudget : Budget).Spend(reply.InputTokens + reply.OutputTokens, now);   // tokens were spent even if the answer is discarded
            var actions = new List<AiDmLog.Action>();
            int before = ran;
            if (generation == _generation)
            {
                if (reply.Stop == AiDmStop.Error) LastProblem = reply.Error;
                else if (reply.Stop == AiDmStop.Refused) LastProblem = "the model declined";
                var calls = reply.Calls.ToList();
                // Prose outside a tool call is narration, when there is nothing else and narration is allowed.
                if (calls.Count == 0 && reply.Text.Length > 0)
                    calls.Add(new AiDmToolCall("narrate", System.Text.Json.JsonSerializer.SerializeToElement(new { text = reply.Text.Length > settings.MaxTextChars ? reply.Text[..settings.MaxTextChars] : reply.Text })));
                foreach (var call in calls)
                {
                    string? refused = executor.Check(trigger, call);
                    if (refused == null)
                    {
                        if (settings.ProposeOnly) { Proposals.Add((trigger, call)); refused = "waiting for approval"; }
                        else if ((refused = executor.Execute(trigger, call)) == null) ran++;
                    }
                    actions.Add(new AiDmLog.Action(call.Name, call.Args.ValueKind == System.Text.Json.JsonValueKind.Undefined ? "" : call.Args.GetRawText(), refused));
                }
            }
            log?.Write(now, trigger, plan && settings.Plan != null ? settings.Plan.Model : settings.Model, reply, actions);
            if (generation == _generation) Answered?.Invoke(trigger, reply, ran - before);
        }
        return ran;
    }

    /// <summary>A human DM's verdict on a proposal: run it or drop it.</summary>
    public string? Decide(int index, bool approve)
    {
        if (index < 0 || index >= Proposals.Count) return "no such proposal";
        var (trigger, call) = Proposals[index];
        Proposals.RemoveAt(index);
        return approve ? executor.Execute(trigger, call) : null;
    }

    /// <summary>The provider the settings name.</summary>
    public static IAiDmProvider CreateProvider(AiDmSettings s) => s.Provider == AiDmProviderKind.Anthropic
        ? new AnthropicProvider(s.ResolveKey())
        : new OpenAiCompatProvider(s.Endpoint, s.ResolveKey());
}
