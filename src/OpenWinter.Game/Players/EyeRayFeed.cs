using System.Runtime.CompilerServices;
using System.Text.Json;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Players;

/// <summary>
/// The eye rays a player's creature has, for the client's row of eyes (request 406; rays themselves are request 183,
/// <see cref="ForkBeholder"/>). An "eye-rays" notify to the controlling player: sent on joining and on entering an area, then
/// whenever any of it changes (a ray fired, a new round, an eye turned into a spell stalk, stalks owed or paid), and straight
/// after an "eye-ray" request. A creature whose race has no fork_eyeray rows gets one empty payload (so the client folds the
/// row away) and nothing more until that changes. Nothing is sent without an output.
/// </summary>
public sealed class EyeRayFeed : IWorldSystem
{
    const float Interval = 0.5f;
    public const string Notice = "eye-rays";

    readonly World _world;
    readonly ConditionalWeakTable<PlayerSession, Last> _last = new();
    float _timer;
    sealed class Last { public string Key = ""; }

    public EyeRayFeed(World world) { _world = world; }

    public int Order => 100;

    /// <summary>Sends the payload again at the next update: the session has a fresh area.</summary>
    public void Resend(PlayerSession session, bool now = true)
    {
        if (_last.TryGetValue(session, out var last)) last.Key = "";
        if (now) _timer = 0;
    }

    /// <summary>
    /// The payload: <c>{ rays: [{ ray, spell, name, state, feet }], arcs: [front, left, back, right], owed }</c>. <c>state</c> is
    /// <see cref="ForkBeholder.RayState"/> (1 ready, 0 none, -1 a spell stalk, -2 used this round, -7 stalks owed first);
    /// <c>feet</c> the range; <c>arcs</c> how many eyes have borne on each quarter this round (three at most);
    /// <c>owed</c> the spell stalks still to choose. Empty rays when the creature has none.
    /// </summary>
    public static object Data(World w, Creature c)
    {
        var rays = ForkBeholder.Rays(w, c);
        if (rays.Count == 0) return new { rays = new List<object>(), arcs = new[] { 0, 0, 0, 0 }, owed = 0 };
        var table = w.Resources.TwoDA(ForkBeholder.RayTable);
        return new
        {
            rays = rays.OrderBy(r => r.Index).Select(r => (object)new
            {
                ray = r.Index, spell = r.Spell, name = r.Name, state = ForkBeholder.RayState(w, c, r.Index),
                feet = table.GetFloat(r.Row, "Feet", 150f),
            }).ToList(),
            arcs = new[] { 0, 1, 2, 3 }.Select(a => ForkBeholder.ArcUsed(w, c, a)).ToArray(),
            above = ForkBeholder.ArcUsed(w, c, 4), below = ForkBeholder.ArcUsed(w, c, 5),
            owed = ForkBeholder.StalksOwed(w, c),
        };
    }

    /// <summary>Sends the creature's player the payload now, even when nothing changed.</summary>
    public void Send(Creature pc) => Send(pc, force: true);

    void Send(Creature pc, bool force)
    {
        if (_world.Output == null || FamiliarPossession.SessionOf(pc) is not { } session) return;
        var json = JsonSerializer.Serialize(Data(_world, pc));
        var last = _last.GetOrCreateValue(session);
        if (!force && last.Key == json) return;
        last.Key = json;
        _world.Output.Notify(Notice, pc, JsonDocument.Parse(json).RootElement, pc);
    }

    public void Step(float dt)
    {
        _timer -= dt;
        if (_timer > 0 || _world.Output == null) return;
        _timer = Interval;
        foreach (var pc in _world.ConnectedPCs.ToList()) Send(pc, force: false);
    }
}
