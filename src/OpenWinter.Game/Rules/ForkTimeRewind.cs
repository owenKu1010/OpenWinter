using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Areas;

namespace OpenWinter.Game.Rules;

/// <summary>
/// 接口 256: turning time back a round. Every round (six seconds) the creatures of each area with a player in it are noted:
/// where they stand, their hit points, whether they are dead, and their effects with the time each had left. <see cref="Rewind"/>
/// puts every creature of an area back as it was at the start of the previous round: what it was doing is dropped, it stands
/// where it stood, effects it has gained since are gone, those it has lost come back with the time they had then, the dead
/// come back to life with the hit points they had. Creatures that came into being since stay as they are; one destroyed
/// since doesn't come back. Who remembers is the script's business. The notes are not saved: after a load the first
/// round has none.
/// </summary>
public sealed class ForkTimeRewind : IWorldSystem
{
    public const float RoundSeconds = 6;
    const int Kept = 3;

    sealed record Shot(double At, Dictionary<uint, Was> Creatures);
    sealed record Was(Location At, int HitPoints, bool Dead, List<(Effect Leaf, double Left)> Effects);

    readonly World _world;
    readonly Dictionary<uint, List<Shot>> _shots = new();
    float _next = RoundSeconds;

    public ForkTimeRewind(World world) => _world = world;

    /// <summary>Request 706-13: the notes taken as each creature's last two turns began (turn-based).</summary>
    readonly Dictionary<uint, List<(uint Area, Shot Shot)>> _turns = new();

    public void TurnBegan(Creature c)
    {
        if (c.Area is not { } area) return;
        if (!_turns.TryGetValue(c.Id, out var list)) _turns[c.Id] = list = new();
        list.Add((area.Id, Note(area)));
        if (list.Count > 2) list.RemoveAt(0);
    }

    public int Order => 0;

    public void Step(float dt)
    {
        if ((_next -= dt) > 0) return;
        _next = RoundSeconds;
        var live = new HashSet<uint>();
        foreach (var area in _world.Areas)
        {
            if (!area.Objects.Any(o => o is Creature { IsPC: true })) continue;
            live.Add(area.Id);
            Snapshot(area);
        }
        foreach (uint id in _shots.Keys.Where(id => !live.Contains(id)).ToList()) _shots.Remove(id);
    }

    /// <summary>Notes the area's creatures now (also done every round on its own). False: not an area.</summary>
    public bool Snapshot(Area? area)
    {
        if (area == null) return false;
        var shot = Note(area);
        if (!_shots.TryGetValue(area.Id, out var list)) _shots[area.Id] = list = new();
        list.Add(shot);
        if (list.Count > Kept) list.RemoveAt(0);
        return true;
    }

    Shot Note(Area area)
    {
        var k = EffectConstants.Of(_world);
        var shot = new Shot(_world.RuleTime, new());
        foreach (var o in area.Objects)
        {
            if (o is not Creature { IsDestroyed: false } c) continue;
            var effects = c.Effects.Where(e => !e.Innate)
                .Select(e => (e, e.DurationType == k.Temporary ? Math.Max(0, e.ExpiresAt - _world.RuleTime) : 0)).ToList();
            shot.Creatures[c.Id] = new Was(new Location(area.Id, c.Position, c.FacingDegrees), c.CurrentHitPoints, c.IsDead, effects);
        }
        return shot;
    }

    /// <summary>
    /// Turns the area back to the start of the previous round (the newest note at least a round old, or the oldest there
    /// is). The number of creatures put back; 0 when there is no note of the area.
    /// </summary>
    public int Rewind(Area? area)
    {
        if (area == null || !_shots.TryGetValue(area.Id, out var list) || list.Count == 0) return 0;
        var shot = list.LastOrDefault(s => _world.RuleTime - s.At >= RoundSeconds - 0.01) ?? list[0];
        int n = PutBack(shot);
        // What came after is undone: the notes taken since don't hold any more.
        list.RemoveAll(s => s.At > shot.At);
        return n;
    }

    /// <summary>
    /// Request 706-13: the creature's area goes back to how it was as the creature's previous turn began (turn-based; in real
    /// time, or with no such note, as <see cref="Rewind"/>). The number of creatures put back.
    /// </summary>
    public int RewindTurn(Creature c)
    {
        if (c.Area is not { } area) return 0;
        if (!_turns.TryGetValue(c.Id, out var list) || list.Count == 0 || list[0].Area != area.Id || _world.System<Combat.ForkTurnBased>().Order == null) return Rewind(area);
        var shot = list[0].Shot;
        int n = PutBack(shot);
        list.RemoveRange(1, list.Count - 1);
        if (_shots.TryGetValue(area.Id, out var rounds)) rounds.RemoveAll(s => s.At > shot.At);
        return n;
    }

    int PutBack(Shot shot)
    {
        double now = _world.RuleTime;
        var effects = _world.System<EffectSystem>();
        var k = EffectConstants.Of(_world);
        int n = 0;
        foreach (var (id, was) in shot.Creatures)
        {
            if (_world.Get(id) is not Creature { IsDestroyed: false } c) continue;
            ActionQueues.Clear(_world, c);
            if (c.IsDead && !was.Dead) HitPoints.Resurrect(_world, c);
            if (c.Area?.Id != was.At.Area || System.Numerics.Vector3.DistanceSquared(c.Position, was.At.Position) > 0.01f) _world.Jump(c, was.At, teleport: false);   // turned back in time: not a teleport (request 253)
            var keep = was.Effects.Select(x => x.Leaf).ToHashSet();
            foreach (var e in c.Effects.Where(e => !e.Innate && !keep.Contains(e)).ToList()) effects.RemoveOnly(c, e);
            foreach (var (leaf, left) in was.Effects)
            {
                if (c.Effects.Contains(leaf))
                {
                    if (leaf.DurationType == k.Temporary) leaf.ExpiresAt = now + Math.Max(0.05, left);
                }
                else effects.Restore(c, leaf, left);
            }
            if (!c.IsDead)
            {
                c.CurrentHitPoints = Math.Max(1, Math.Min(was.HitPoints, Math.Max(1, c.MaxHitPoints)));
                _world.MarkChanged(c);
            }
            n++;
        }
        return n;
    }
}
