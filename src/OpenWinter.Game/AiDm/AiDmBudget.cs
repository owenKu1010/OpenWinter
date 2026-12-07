namespace OpenWinter.Game.AiDm;

/// <summary>
/// The cost gate: calls per minute, the cooldown between calls the DM starts itself, and tokens per day. The clock is
/// passed in so the day rolls over on the host's local date and tests can move time.
/// </summary>
public sealed class AiDmBudget(AiDmSettings settings)
{
    readonly Queue<DateTime> _recent = new();
    DateTime _lastProactive = DateTime.MinValue;
    DateOnly _day;

    public long TokensToday { get; private set; }
    public long TokensSession { get; private set; }
    public int CallsSession { get; private set; }

    void Roll(DateTime now)
    {
        var today = DateOnly.FromDateTime(now);
        if (today != _day) { _day = today; TokensToday = 0; }
        while (_recent.Count > 0 && now - _recent.Peek() >= TimeSpan.FromMinutes(1)) _recent.Dequeue();
    }

    /// <summary>Whether today's tokens are used up.</summary>
    public bool Spent(DateTime now)
    {
        Roll(now);
        return settings.DailyTokenBudget > 0 && TokensToday >= settings.DailyTokenBudget;
    }

    /// <summary>Null when a call may start now (and it is then counted); otherwise why not.</summary>
    public string? TryStart(AiDmTrigger trigger, DateTime now)
    {
        Roll(now);
        if (settings.DailyTokenBudget > 0 && TokensToday >= settings.DailyTokenBudget) return "daily token budget used up";
        if (_recent.Count >= settings.MaxCallsPerMinute) return "too many calls this minute";
        if (!trigger.AskedByPlayer && !trigger.FollowUp)
        {
            if ((now - _lastProactive).TotalSeconds < settings.ProactiveCooldownSeconds) return "cooling down";
            _lastProactive = now;
        }
        _recent.Enqueue(now);
        CallsSession++;
        return null;
    }

    public void Spend(long tokens, DateTime now)
    {
        Roll(now);
        TokensToday += tokens;
        TokensSession += tokens;
    }
}
