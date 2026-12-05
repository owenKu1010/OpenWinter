using System.Numerics;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// 接口 417 item 10 (Otiluke's telekinetic sphere, reverse gravity: a creature held by a spell is lifted, carried and let
/// fall, instead of being paralysed where it stands). Lift raises a creature that is not flying on its own into the air
/// (the same height the engine gives a flier: the local <see cref="CreatureRules.FlyLocal"/>, so clients draw it up there
/// and the ground-bound rules treat it as off the ground), Carry moves it across the area at the height it hangs, and Drop
/// lets it fall: it takes the book's falling damage for the height (1d6 for each 10 feet, at most 20d6; gravity's die and
/// feather fall count, as for any fall). Holding it still, and for how long, stays the spell's own business (a hold
/// effect). Both rule sets.
/// </summary>
public static class ForkHoist
{
    /// <summary>Creature local int: 1 while the script has it hoisted.</summary>
    public const string Local = "OW_HOISTED";

    public const int Lifted = 1, NotCreature = -1, FliesItself = -2, NotHoisted = -1, OtherArea = -2, NoPlace = -3;

    public static bool IsHoisted(Creature c) => c.Locals.Ints.GetValueOrDefault(Local) != 0;

    /// <summary>
    /// Raises the creature <paramref name="feet"/> feet over the ground (more or less than it hangs now sets the height it
    /// climbs or sinks toward). 1 done; -1 not a living creature in an area; -2 it flies on wings of its own.
    /// </summary>
    public static int Lift(World w, Creature c, float feet)
    {
        if (c.IsDead || c.IsDestroyed || c.Area == null) return NotCreature;
        if (!IsHoisted(c) && (ForkFlight.IsAloft(c) || CreatureRules.IsFlying(c))) return FliesItself;
        int decimetres = (int)MathF.Round(Math.Clamp(feet, 0f, 1000f) * CreatureRules.FeetToMeters * 10f);
        if (decimetres <= 0) return Drop(w, c) is >= 0 ? Lifted : NotCreature;
        c.Locals.Ints[Local] = 1;
        c.Locals.Ints[CreatureRules.FlyLocal] = decimetres;
        w.MarkChanged(c);
        return Lifted;
    }

    /// <summary>
    /// Moves a creature across its area to <paramref name="at"/>, keeping the height it hangs at. 1 done; -1 not a creature in
    /// an area; -2 the place is in another area; -3 nothing to stand over there. A creature on the ground moves the same way (a held one).
    /// </summary>
    public static int Carry(World w, Creature c, Areas.Area area, Vector3 at)
    {
        if (c.IsDead || c.IsDestroyed || c.Area == null) return NotCreature;
        if (area != c.Area) return OtherArea;
        if (area.Walkmesh.NearestWalkable(at, 8f) is not { } ground) return NoPlace;
        c.Position = ground;
        area.CreatureGrid.Update(c);
        c.Actions.Clear();
        w.MarkChanged(c);
        return 1;
    }

    /// <summary>
    /// Lets a hoisted creature fall from where it hangs: the falling damage it takes (0 when none), -1 when it was not hoisted.
    /// </summary>
    public static int Drop(World w, Creature c)
    {
        if (!IsHoisted(c)) return NotHoisted;
        float metres = Math.Max(c.FlightAltitude, c.Locals.Ints.GetValueOrDefault(CreatureRules.FlyLocal) / 10f);
        c.Locals.Ints.Remove(Local);
        c.Locals.Ints.Remove(CreatureRules.FlyLocal);
        c.FlightAltitude = 0;
        w.MarkChanged(c);
        if (c.IsDead || ForkFlight.FeatherFalls(c)) return 0;
        int dice = ForkFlight.FallDice(metres - Combat.ForkRogueClassRules.SlowFallFeet(w, c) * CreatureRules.FeetToMeters, false);
        int die = ForkGravity.FallDie(w, c);
        if (dice <= 0 || die <= 0) return 0;
        int damage = 0;
        for (int i = 0; i < dice; i++) damage += Random.Shared.Next(1, die + 1);
        damage = ForkGravity.FallHurt(c, damage);
        if (damage <= 0) return 0;
        w.Output?.SendMessage(c, "You fall to the ground.");
        HitPoints.Damage(w, c, GameObject.InvalidId, new Dictionary<int, int> { [CombatK.DamageBludgeoning] = damage }, 0, ignoreReductions: true);
        return damage;
    }

    /// <summary>Hoist (push the creature, the feet; pops 1, -1 not a living creature, -2 it flies itself).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "Hoist")]
    static void LiftCall(Nwnx.NwnxCall n)
    {
        float feet = n.PopFloat();
        n.Push(n.PopObject<Creature>() is { } c ? Lift(n.World, c, feet) : NotCreature);
    }

    /// <summary>HoistMove (push the creature, a location; pops 1, -1 not a creature, -2 the place is in another area, -3 nothing to stand over there).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "HoistMove")]
    static void CarryCall(Nwnx.NwnxCall n)
    {
        var at = n.PopLocation();
        var c = n.PopObject<Creature>();
        n.Push(c == null ? NotCreature : c.Area == null || at.Area != c.Area.Id ? OtherArea : Carry(n.World, c, c.Area, at.Position));
    }

    /// <summary>HoistDrop (push the creature; pops the falling damage it took, 0 for none, -1 not hoisted).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "HoistDrop")]
    static void DropCall(Nwnx.NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c ? Drop(n.World, c) : NotHoisted);
}
