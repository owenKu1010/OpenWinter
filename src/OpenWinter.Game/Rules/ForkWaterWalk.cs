using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// 接口 302: walking on water (XPH body equilibrium). While a creature holds an effect marked so
/// (<see cref="Effect.WaterWalk"/>) or has the local <see cref="Local"/>, water too deep to walk in is ground to it: it
/// crosses at its walking speed in its walking motion, makes no Swim check and isn't swimming (no drowning, no being in
/// the water). Clients draw it on the surface. It ends with the effect, and is saved with it; a creature that can't swim
/// and loses it over deep water is put on the nearest walkable ground. Both rule sets.
/// </summary>
public static class ForkWaterWalk
{
    public const string Local = "OW_WATERWALK";

    public static bool Of(Creature c)
    {
        if (c.Locals.Ints.GetValueOrDefault(Local) != 0) return true;
        if (c.Effects.Count == 0) return false;
        foreach (var e in Society.PerceptionSystem.Effects(c))
            if (e.WaterWalk) return true;
        return false;
    }

    /// <summary>Deep water is ground it can move over: by swimming, or walking on it.</summary>
    public static bool Crosses(World w, Creature c) => CreatureRules.CanSwim(w, c) || Of(c);

    /// <summary>Request 709: a creature int the boat's script sets: over deep water it sits in a boat, upright at the surface.</summary>
    public const string BoatLocal = "OW_BOAT";

    public static bool Boated(World w, Creature c) => c.Locals.Ints.GetValueOrDefault(BoatLocal) > 0 && CreatureRules.IsSwimming(w, c);

    /// <summary>The creature is walking on water right now: deep water, not walkable ground, under it.</summary>
    public static bool OnWater(World w, Creature c) =>
        Boated(w, c) || c.Area is { } area && !CreatureRules.IsFlying(c) && Of(c)
        && area.Walkmesh.GroundHeight(c.Position.X, c.Position.Y, c.Position.Z) == null
        && area.Walkmesh.Swimming.GroundHeight(c.Position.X, c.Position.Y, c.Position.Z) != null;

    /// <summary>An effect ended: one that can't swim, left over deep water, is put on the nearest ground.</summary>
    public static void Removed(World w, Effect e, GameObject target)
    {
        if (!e.WaterWalk || target is not Creature { IsDestroyed: false } c || c.Area is not { } area
            || Crosses(w, c) || CreatureRules.IsFlying(c)
            || area.Walkmesh.GroundHeight(c.Position.X, c.Position.Y, c.Position.Z) != null
            || area.Walkmesh.Swimming.GroundHeight(c.Position.X, c.Position.Y, c.Position.Z) == null
            || area.Walkmesh.NearestWalkable(c.Position, 40f) is not { } shore) return;
        c.Position = shore;
        area.CreatureGrid.Update(c);
        c.Actions.Clear();
        w.MarkChanged(c);
    }

    /// <summary>A copy of <paramref name="e"/> whose holder walks on water (or no longer marked so).</summary>
    public static Effect Mark(Effect e, bool on)
    {
        var copy = e.Copy();
        copy.WaterWalk = on;
        foreach (var leaf in copy.Linked) leaf.WaterWalk = on;
        return copy;
    }

    /// <summary>MarkWaterWalk (push the effect, then 1 to mark or 0; pops OW_YES, then the effect).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "MarkWaterWalk")]
    static void MarkCall(Nwnx.NwnxCall n)
    {
        bool on = n.PopInt() != 0;
        var e = n.PopEffect() ?? new Effect();
        n.Push(new Nwnx.NwnxValue(Nwnx.NwnxType.Effect, Mark(e, on)));
        n.Push(1);
    }
}
