using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Forced landing and surfacing (request 563 item 11, Psionic Mind Lock and the like): for a time a flier comes down and can't fly (the same
/// OW_NO_FLY the wingless forms use), and a swimmer is held at the surface — it still swims, but doesn't go under. The end is kept by a world
/// system, so the script need not wait.
/// </summary>
public sealed class ForkGround : IWorldSystem
{
    /// <summary>Creature ints: the second (game time) the hold ends; 1 when the hold itself set OW_NO_FLY (so only then it is taken away).</summary>
    public const string UntilLocal = "OW_GROUND_UNTIL", SetLocal = "OW_GROUND_SET";

    readonly World _world;
    float _wait;
    public ForkGround(World world) { _world = world; }
    public int Order => 59;

    /// <summary>Holds the creature to the ground and the water's surface for <paramref name="seconds"/> (a longer hold already on stays); 0 or less lets it go. False for no creature.</summary>
    public static bool Force(World w, Creature? c, double seconds)
    {
        if (c == null || c.IsDestroyed) return false;
        if (seconds <= 0) { Release(c); return true; }
        var ints = c.Locals.Ints;
        int until = (int)Math.Ceiling(w.Time + seconds);
        bool had = ints.ContainsKey(UntilLocal);
        if (had && ints[UntilLocal] >= until) return true;
        if (!had)
        {
            bool already = ints.GetValueOrDefault(CreatureRules.NoFlyLocal) != 0;
            ints[SetLocal] = already ? 0 : 1;
            ints[CreatureRules.NoFlyLocal] = 1;
            c.Locals.Touch(CreatureRules.NoFlyLocal);
            c.Locals.Touch(SetLocal);
        }
        ints[UntilLocal] = until;
        c.Locals.Touch(UntilLocal);
        return true;
    }

    /// <summary>True while a hold is on the creature.</summary>
    public static bool Active(World w, Creature c) =>
        c.Locals.Ints.TryGetValue(UntilLocal, out int until) && w.Time < until;

    public static void Release(Creature c)
    {
        var ints = c.Locals.Ints;
        if (!ints.Remove(UntilLocal)) return;
        if (ints.GetValueOrDefault(SetLocal) != 0) { ints.Remove(CreatureRules.NoFlyLocal); c.Locals.Touch(CreatureRules.NoFlyLocal); }
        ints.Remove(SetLocal);
        c.Locals.Touch(UntilLocal);
        c.Locals.Touch(SetLocal);
    }

    public void Step(float dt)
    {
        if ((_wait += dt) < 0.5f) return;
        _wait = 0;
        foreach (var c in _world.AllObjects.OfType<Creature>().ToList())
            if (c.Locals.Ints.ContainsKey(UntilLocal) && !Active(_world, c)) Release(c);
    }
}
