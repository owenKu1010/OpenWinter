using System.Text.Json;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Requests;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Sends the class panel (<see cref="ClassPanels.Wire"/>) as a "class-panel" notify to the players who asked for it:
/// at once on the "class-panel" request, then about once a second whenever the groups changed. A client that never asks
/// is sent nothing. The panel stays on its own notify until the status channel (ForkStatus) can carry its rows whole:
/// ForkStatus rows have no arguments for their texts, no object per list line and no fixed target (接口需求, A8).
/// </summary>
public sealed class ClassPanelFeed : IWorldSystem
{
    const float Interval = 1f;
    readonly World _world;
    readonly Dictionary<uint, string> _sent = new();
    float _timer;

    public ClassPanelFeed(World world) { _world = world; }

    public int Order => 103;

    /// <summary>Check again shortly (something on the panel just changed).</summary>
    public void Soon(Creature pc) { if (_sent.ContainsKey(pc.Id)) _timer = Math.Min(_timer, 0.2f); }

    /// <summary>Whether this player is being kept up to date.</summary>
    public bool Watching(Creature pc) => _sent.ContainsKey(pc.Id);

    void Send(Creature pc, bool always)
    {
        var groups = ClassPanels.Describe(_world, pc).Select(g => g.Wire()).ToArray();
        string json = JsonSerializer.Serialize(groups);
        if (!always && _sent.GetValueOrDefault(pc.Id) == json) return;
        _sent[pc.Id] = json;
        // The time goes with it so that the client can count the timers down by itself.
        _world.Output?.Notify(ClassPanels.NotifyKind, pc, new { time = _world.Time, groups }, pc);
    }

    public void Step(float dt)
    {
        _timer -= dt;
        if (_timer > 0 || _sent.Count == 0) return;
        _timer = Interval;
        if (_world.Output == null) return;
        foreach (var id in _sent.Keys.ToList())
        {
            if (_world.Get<Creature>(id) is not { HasPlayer: true, IsDestroyed: false } pc) { _sent.Remove(id); continue; }
            Send(pc, false);
        }
    }

    /// <summary>The client asks for the panel; from then on it is told when the panel changes.</summary>
    [ClientRequest(ClassPanels.NotifyKind)]
    static void Ask(Request r) => r.World.System<ClassPanelFeed>().Send(r.Player, true);
}
