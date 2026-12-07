using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Incorporeal for a while and back (request 626: a soulmeld's ghostly rounds, a cloak that lets you pass through walls): puts the creature's
/// <see cref="ForkIncorporeal.Local"/> to 1 for the seconds asked and puts back what it was (a creature that is incorporeal of its own, or never,
/// stays so). The same rules as any incorporeal creature (MM p.310): nonmagical weapons pass through it, it crosses walls (force stops it), and
/// <see cref="ForkIncorporeal.Settle"/> keeps it out of a wall when it ends. Tabletop rules, as <see cref="ForkIncorporeal"/> is.
/// </summary>
public sealed class ForkIncorporealTimer : IWorldSystem
{
    /// <summary>Creature ints: the second (game time) it ends; the local it had before, plus 2 (so 0 is unset).</summary>
    public const string UntilLocal = "OW_INC_UNTIL", PreviousLocal = "OW_INC_PREV";

    readonly World _world;
    float _wait;
    public ForkIncorporealTimer(World world) { _world = world; }
    public int Order => 59;

    /// <summary>Makes the creature incorporeal for <paramref name="seconds"/> (a longer time already running stays); 0 or less ends it. False for no creature.</summary>
    public static bool Begin(World w, Creature? c, double seconds)
    {
        if (c == null || c.IsDestroyed) return false;
        if (seconds <= 0) { End(w, c); return true; }
        var ints = c.Locals.Ints;
        int until = (int)Math.Ceiling(w.Time + seconds);
        if (ints.TryGetValue(UntilLocal, out int now))
        {
            if (now < until) ints[UntilLocal] = until;
            return true;
        }
        ints[PreviousLocal] = ints.GetValueOrDefault(ForkIncorporeal.Local) + 2;
        ints[ForkIncorporeal.Local] = 1;
        ints[UntilLocal] = until;
        foreach (var name in new[] { UntilLocal, PreviousLocal, ForkIncorporeal.Local }) c.Locals.Touch(name);
        w.MarkChanged(c);
        return true;
    }

    public static bool Active(World w, Creature c) => c.Locals.Ints.TryGetValue(UntilLocal, out int until) && w.Time < until;

    /// <summary>Ends it now, giving back what the creature was. False when it was not on a timer.</summary>
    public static bool End(World w, Creature c)
    {
        var ints = c.Locals.Ints;
        if (!ints.Remove(UntilLocal)) return false;
        int prev = ints.GetValueOrDefault(PreviousLocal) - 2;
        ints.Remove(PreviousLocal);
        if (prev == 0) ints.Remove(ForkIncorporeal.Local); else ints[ForkIncorporeal.Local] = prev;
        foreach (var name in new[] { UntilLocal, PreviousLocal, ForkIncorporeal.Local }) c.Locals.Touch(name);
        w.MarkChanged(c);
        return true;
    }

    public void Step(float dt)
    {
        if ((_wait += dt) < 0.5f) return;
        _wait = 0;
        foreach (var c in _world.AllObjects.OfType<Creature>().ToList())
            if (c.Locals.Ints.ContainsKey(UntilLocal) && !Active(_world, c)) End(_world, c);
    }
}
