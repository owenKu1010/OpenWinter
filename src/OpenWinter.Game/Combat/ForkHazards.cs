using System.Numerics;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Request 642 item 1 (597 item 7, the psionic Death Urge: "when faced with a cliff, fire or the like, it throws itself in"):
/// places that are marked as dangers, and a creature driven into one. A danger is any object of the area (trigger, waypoint,
/// placeable, area of effect) with a local int: <see cref="CliffLocal"/> (the drop in feet), <see cref="FireLocal"/> or
/// <see cref="LavaLocal"/>. Walkmeshes carry no record of a drop's depth, so a cliff is only where a builder marked one.
/// </summary>
public static class ForkHazards
{
    public const string CliffLocal = "OW_CLIFF", FireLocal = "OW_FIRE", LavaLocal = "OW_LAVA";
    const float Arrived = 1.5f;
    const double Step = 1.0;

    public static bool Is(GameObject o) =>
        o.Locals.Ints.GetValueOrDefault(CliffLocal) > 0 || o.Locals.Ints.GetValueOrDefault(FireLocal) > 0 || o.Locals.Ints.GetValueOrDefault(LavaLocal) > 0;

    /// <summary>The nearest danger within <paramref name="metres"/> of the creature, or null.</summary>
    public static GameObject? Find(Creature c, float metres) =>
        c.Area?.Objects.Where(o => o != c && o is not Creature && !o.IsDestroyed && Is(o) && Vector3.Distance(o.Position, c.Position) <= metres)
            .OrderBy(o => Vector3.DistanceSquared(o.Position, c.Position)).FirstOrDefault();

    /// <summary>Drives the creature into the danger, whatever it is asked to do, for up to <paramref name="seconds"/>. False when it can't be.</summary>
    public static bool Drive(World w, Creature? c, GameObject? danger, double seconds = 30)
    {
        if (c == null || danger == null || c.IsDead || c.Area == null || danger.Area != c.Area || !Is(danger) || seconds <= 0) return false;
        Tick(w, c.Id, danger.Id, w.Time + seconds);
        return true;
    }

    static void Tick(World w, uint cid, uint did, double until)
    {
        if (w.Get(cid) is not Creature c || c.IsDead || c.IsDestroyed || w.Get(did) is not { } danger || danger.Area != c.Area || w.Time >= until) return;
        if (Vector3.Distance(c.Position, danger.Position) <= Arrived) { Harm(w, c, danger); return; }
        ActionQueues.Clear(w, c);
        c.Actions.Add(new MoveAction { TargetObject = did, Run = true, Range = Arrived / 2 });
        w.After(Step, () => Tick(w, cid, did, until), persist: false);
    }

    /// <summary>
    /// What arriving does: a cliff is the fall (ForkFall), fire 1d6 fire damage (DMG p.303, "Catching on Fire"). Lava harms by its own
    /// rule where the creature touches it. Returns the damage dealt.
    /// </summary>
    public static int Harm(World w, Creature c, GameObject danger, Func<int, int, int>? roll = null)
    {
        if (danger.Locals.Ints.GetValueOrDefault(CliffLocal) is > 0 and var feet)
            return ForkFall.Fall(w, c, feet * CreatureRules.FeetToMeters, FallSource.Push, roll: roll);
        if (danger.Locals.Ints.GetValueOrDefault(FireLocal) > 0)
            return HitPoints.Damage(w, c, danger.Id, roll?.Invoke(1, 6) ?? Random.Shared.Next(1, 7), CombatK.DamageFire);
        return 0;
    }

    /// <summary>FindHazard (push the creature, then the metres; pops the object, invalid when none).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "FindHazard")]
    static void FindHazardCall(Nwnx.NwnxCall n)
    {
        float metres = n.PopFloat();
        var c = n.PopObject<Creature>();
        n.PushObject(c == null ? GameObject.InvalidId : Find(c, metres)?.Id ?? GameObject.InvalidId);
    }

    /// <summary>DriveIntoHazard (push the creature, the danger, the seconds; pops 1, 0 when it can't be).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "DriveIntoHazard")]
    static void DriveCall(Nwnx.NwnxCall n)
    {
        double seconds = n.PopFloat();
        var danger = n.PopObject<GameObject>();
        var c = n.PopObject<Creature>();
        n.Push(Drive(n.World, c, danger, seconds) ? 1 : 0);
    }
}
