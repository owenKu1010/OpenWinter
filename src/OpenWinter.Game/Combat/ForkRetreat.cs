using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Combat;

/// <summary>
/// A forced retreat (request 564 item 1; Catatonia and fear that makes a player's creature flinch away): for the given seconds the creature runs away from an object,
/// whatever its player asks (the action queue is cleared each second and refilled with the run). Dead, gone from the area, or the time up: it ends by itself. The creature's
/// local int <see cref="UntilLocal"/> (world seconds) says how long; scripts may read it. Works for any creature (players included; others the AI does as well).
/// </summary>
public static class ForkRetreat
{
    public const string UntilLocal = "OW_RETREAT_UNTIL";
    const double Step = 1.0;

    /// <summary>Starts (or lengthens) the retreat. False when the creature or what it runs from is missing.</summary>
    public static bool Begin(World w, Creature? c, GameObject? from, double seconds)
    {
        if (c == null || from == null || c.IsDead || c.Area == null || seconds <= 0) return false;
        double until = w.Time + seconds;
        bool running = c.Locals.Ints.GetValueOrDefault(UntilLocal) > w.Time;
        c.Locals.Ints[UntilLocal] = Math.Max(c.Locals.Ints.GetValueOrDefault(UntilLocal), (int)Math.Ceiling(until));
        if (!running) Tick(w, c.Id, from.Id);
        return true;
    }

    static void Tick(World w, uint cid, uint fid)
    {
        if (w.Get(cid) is not Creature c || c.IsDead || c.IsDestroyed || c.Area == null || w.Time >= c.Locals.Ints.GetValueOrDefault(UntilLocal))
        {
            if (w.Get(cid) is Creature gone) gone.Locals.Ints.Remove(UntilLocal);
            return;
        }
        if (w.Get(fid) is { } from && from.Area == c.Area)
        {
            ActionQueues.Clear(w, c);
            c.Actions.Add(new MoveAction { TargetObject = fid, Run = true, Range = 40, Away = true });
        }
        w.After(Step, () => Tick(w, cid, fid), persist: false);
    }

    /// <summary>ForceRetreat (push the creature, the object it runs from, the seconds; request 564 item 1). Pops 1, 0 when it can't be.</summary>
    [Nwnx.NwnxFunc("OpenWinter", "ForceRetreat")]
    static void ForceRetreatCall(Nwnx.NwnxCall n)
    {
        double seconds = n.PopFloat();
        var from = n.PopObject<GameObject>();
        var c = n.PopObject<Creature>();
        n.Push(Begin(n.World, c, from, seconds) ? 1 : 0);
    }
}
