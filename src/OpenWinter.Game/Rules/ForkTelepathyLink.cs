using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// 接口 258: a telepathic link between two creatures (Correspond, XPH p.88: "no matter where on the same plane... or a
/// different plane"): what one says (talk, whisper; a shout is heard by all anyway) reaches the other's player whatever
/// the area or distance, as plain words (the link carries the meaning, whatever the language). One link a creature; a new
/// one ends the old, for both ends. It lasts the seconds given, and ends when either end is gone or dead.
/// Kept on both creatures (<see cref="Local"/>, <see cref="LeftLocal"/>), so a save keeps it.
/// </summary>
public sealed class ForkTelepathyLink : IWorldSystem
{
    public const string Local = "OW_TELEPATHY_LINK", LeftLocal = "OW_TELEPATHY_LINK_LEFT";
    /// <summary>What a player's chat line from the far end starts with.</summary>
    public const string Mark = "〔心灵传讯〕";
    const float FindEvery = 5;

    readonly World _world;
    readonly HashSet<uint> _linked = new();
    float _find;

    public ForkTelepathyLink(World world) => _world = world;

    /// <summary>Links <paramref name="a"/> and <paramref name="b"/> for <paramref name="seconds"/> (0 or less: ends their links). False: the same creature, or one is missing.</summary>
    public bool Link(Creature? a, Creature? b, float seconds)
    {
        if (a == null || b == null || a == b) return false;
        End(a);
        End(b);
        if (seconds <= 0) return true;
        foreach (var (x, y) in new[] { (a, b), (b, a) })
        {
            x.Locals.Objects[Local] = y.Id;
            x.Locals.Floats[LeftLocal] = seconds;
            _linked.Add(x.Id);
        }
        return true;
    }

    /// <summary>Ends the creature's link, at both ends. False: it had none.</summary>
    public bool End(Creature c)
    {
        if (!c.Locals.Objects.TryGetValue(Local, out uint other)) return false;
        Drop(c);
        if (_world.Get(other) is Creature o && o.Locals.Objects.GetValueOrDefault(Local) == c.Id) Drop(o);
        return true;
    }

    void Drop(Creature c)
    {
        c.Locals.Objects.Remove(Local);
        c.Locals.Floats.Remove(LeftLocal);
        _linked.Remove(c.Id);
    }

    /// <summary>The creature at the other end, or null (no link, or the other end is gone, dead or no longer linked back).</summary>
    public static Creature? Partner(World w, GameObject speaker) =>
        speaker is Creature c && c.Locals.Objects.TryGetValue(Local, out uint id) && c.Locals.Floats.GetValueOrDefault(LeftLocal) > 0
        && w.Get(id) is Creature { IsDestroyed: false, IsDead: false } o && o.Locals.Objects.GetValueOrDefault(Local) == c.Id
            ? o : null;

    /// <summary>Seconds left on the creature's link (0: none).</summary>
    public static float Left(GameObject c) => c.Locals.Objects.ContainsKey(Local) ? c.Locals.Floats.GetValueOrDefault(LeftLocal) : 0;

    public void Step(float dt)
    {
        if ((_find -= dt) <= 0)
        {
            _find = FindEvery;
            foreach (var area in _world.Areas)
                foreach (var o in area.Objects)
                    if (o is Creature c && c.Locals.Objects.ContainsKey(Local)) _linked.Add(c.Id);
        }
        if (_linked.Count == 0) return;
        foreach (uint id in _linked.ToList())
        {
            if (_world.Get(id) is not Creature { IsDestroyed: false } c || !c.Locals.Objects.ContainsKey(Local)) { _linked.Remove(id); continue; }
            float left = c.Locals.Floats.GetValueOrDefault(LeftLocal) - dt;
            if (left <= 0 || c.IsDead || Partner(_world, c) == null) End(c);
            else c.Locals.Floats[LeftLocal] = left;
        }
    }
}
