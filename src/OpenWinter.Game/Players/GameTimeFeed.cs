using System.Runtime.CompilerServices;
using System.Text.Json;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Players;

/// <summary>
/// The game date, the time and the moon, for the client's HUD (request 364). A "game-time" notify to each player: sent when
/// the player joins and on entering an area, then whenever the game day, the hour, the moon's phase, a full-moon day or the
/// days to the next one change (a module local <c>OW_MOON_*</c> that moves the moon counts). Both rule sets get it.
/// Nothing is sent without an output (an editor, a headless world).
/// </summary>
public sealed class GameTimeFeed : IWorldSystem
{
    const float Interval = 0.5f;

    readonly World _world;
    readonly ConditionalWeakTable<PlayerSession, Last> _last = new();
    float _timer;
    sealed class Last { public string Key = ""; }

    public GameTimeFeed(World world) { _world = world; }

    public int Order => 100;

    /// <summary>Sends the payload again at the next update: the session has a fresh area.</summary>
    public void Resend(PlayerSession session, bool now = true)
    {
        if (_last.TryGetValue(session, out var last)) last.Key = "";
        if (now) _timer = 0; // a load keeps the timer as saved: the snapshot of a loaded world matches the one saved
    }

    public void Step(float dt)
    {
        _timer -= dt;
        if (_timer > 0 || _world.Output == null) return;
        _timer = Interval;
        var clock = _world.Clock;
        int phase = ForkMoon.Phase(_world), toFull = ForkMoon.DaysToFull(_world);
        bool full = ForkMoon.IsFull(_world);
        string key = $"{clock.DayNumber}/{clock.Hour}/{phase}/{full}/{toFull}";
        JsonElement? payload = null;
        foreach (var pc in _world.ConnectedPCs.ToList())
        {
            if (FamiliarPossession.SessionOf(pc) is not { } session) continue;
            var last = _last.GetOrCreateValue(session);
            if (last.Key == key) continue;
            last.Key = key;
            payload ??= JsonDocument.Parse(JsonSerializer.Serialize(new
            {
                day = clock.DayNumber, year = clock.Year, month = clock.Month, dayOfMonth = clock.Day,
                hour = clock.Hour, minute = clock.Minute, minutesPerHour = clock.MinutesPerHour,
                moonPhase = phase, fullMoon = full, daysToFullMoon = toFull,
                moonDay = ForkMoon.Day(_world), moonCycle = ForkMoon.Cycle(_world),
            })).RootElement;
            _world.Output.Notify("game-time", pc, payload.Value, pc);
        }
    }
}
