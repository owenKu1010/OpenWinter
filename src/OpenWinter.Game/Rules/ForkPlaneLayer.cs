using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// 接口 330 (DMG 3.5 p.150-152: the Ethereal Plane and the Plane of Shadow are coterminous with the Material Plane): the
/// layer of the same area a creature is in, <see cref="Material"/>, <see cref="Ethereal"/> or <see cref="Shadow"/>.
/// Tabletop rules with the plane traits on (PnpRule.PlaneTraits); under classic rules, or with that rule off, everything
/// is on the material layer whatever was set.
/// <list type="bullet">
/// <item>Kept in the object's int local <see cref="Local"/> (saved with it; none = material). A creature's comes from
/// <see cref="Set"/> (OW_PlaneLayerSet); a script may put it on a placeable, door or item (an ethereal wall) too.</item>
/// <item>Perceiving (<see cref="Sees"/>, sight and hearing alike): the same layer, or from the ethereal or shadow layer the
/// material one (from the ethereal only 60 feet around, dim and grey, as the DMG has it); the material layer sees an ethereal creature only with <see cref="CreatureRules.SeesEthereal"/>
/// and a shadow one not at all. Neither of the other two sees the other.</item>
/// <item>Touching (<see cref="Touches"/>): only the same layer. Attacks, spells and powers aimed at a creature or object,
/// spell shapes (GetFirstObjectInShape asked by a creature), creatures bumping one another and picking up items.</item>
/// </list>
/// <item>Moving (<see cref="EtherealGround"/>): the ethereal cross the area by Walkmesh.Ethereal: through walls, closed
/// doors and placeables, over water and pits, stopped only by things on the ethereal or force layer and the map's edge.</item>
/// <item>Force (<see cref="Force"/>, things only): on every layer at once, so it is seen and touched from each and stops
/// the ethereal; a spell or power with the force descriptor from the material layer reaches the ethereal one
/// (<see cref="SpellReaches"/>).</item>
/// </summary>
public static class ForkPlaneLayer
{
    public const string Local = "OW_PLANE_LAYER";
    public const int Material = 0, Ethereal = 1, Shadow = 2;
    /// <summary>A thing (not a creature) on every layer at once: a force effect (DMG: force reaches the Ethereal Plane).</summary>
    public const int Force = 3;
    /// <summary>A thing (not a creature) out of the time stream (request 577 item 2, <see cref="ForkOutOfTime"/>): on no layer anyone perceives or touches; not tied to the plane traits rule.</summary>
    public const int OutOfTime = 4;
    public const float EtherealSightFeet = 60;

    static bool On(World w) => w.Pnp(PnpRule.PlaneTraits);

    /// <summary>The layer the object is on (material while the rule is off).</summary>
    public static int Of(World w, GameObject? o)
    {
        if (o == null) return Material;
        int layer = o.Locals.Ints.GetValueOrDefault(Local);
        if (layer == OutOfTime && o is not Creature) return OutOfTime;
        return On(w) && (layer is Ethereal or Shadow || layer == Force && o is not Creature) ? layer : Material;
    }

    /// <summary>Puts a creature on a layer: false for a layer that doesn't exist. Material clears the local.</summary>
    public static bool Set(World w, GameObject o, int layer)
    {
        if (layer is not (Material or Ethereal or Shadow) && !(layer == Force && o is not Creature)) return false;
        // request 624: a dimensionally anchored creature cannot leave the material layer (PHB p.221)
        if (layer is Ethereal or Shadow && o is Creature held && o.Locals.Ints.GetValueOrDefault(Local) == Material && ForkPlanes.Anchored(held)) return false;
        if (layer == Material) o.Locals.Ints.Remove(Local);
        else o.Locals.Ints[Local] = layer;
        o.Locals.Touch(Local);
        w.MarkChanged(o);                                    // perception sorts out the rest at its next update
        if (o is not Creature && o.Area is { } area) area.Walkmesh.EtherealChanged();
        return true;
    }

    /// <summary>The area's ground as the ethereal cross it (Walkmesh.Ethereal), told what in it is solid to them.</summary>
    public static Areas.Walkmesh EtherealGround(World w, Areas.Area area)
    {
        var wm = area.Walkmesh;
        // A force object (layer Force) stops the ethereal and the incorporeal alike, whether or not the plane traits are on.
        wm.SolidToEthereal ??= owner => w.Get((uint)owner) is { } o && (Of(w, o) is Ethereal or Force || o is not Creature && o.Locals.Ints.GetValueOrDefault(Local) == Force);
        return wm.Ethereal;
    }

    /// <summary>
    /// Whether the creature crosses the area as the ethereal do (through walls, closed doors and placeables; see
    /// <see cref="EtherealGround"/>): on the Ethereal layer, or incorporeal (request 165; MM p.310, tabletop rules only,
    /// <see cref="Combat.ForkIncorporeal.Passes"/>). Force effects stop both.
    /// </summary>
    public static bool CrossesWalls(World w, Creature c) => Of(w, c) == Ethereal || Combat.ForkIncorporeal.Passes(w, c);

    /// <summary>Whether the observer can perceive the target as far as layers go.</summary>
    public static bool Sees(World w, GameObject observer, GameObject target)
    {
        int from = Of(w, observer), to = Of(w, target);
        if (to == OutOfTime) return false;
        if (from == to || to == Force) return true;
        // DMG: from the Ethereal Plane the Material Plane is seen and heard only 60 feet around.
        if (to == Material) return from != Ethereal || observer.Area == target.Area
            && System.Numerics.Vector3.Distance(observer.Position, target.Position) <= EtherealSightFeet * CreatureRules.FeetToMeters;
        return from == Material && to == Ethereal && observer is Creature c && CreatureRules.SeesEthereal(w, c);
    }

    /// <summary>Whether the two can touch: attack, aim at, bump into, pick up.</summary>
    public static bool Touches(World w, GameObject a, GameObject b) =>
        Of(w, a) is var x && Of(w, b) is var y && x != OutOfTime && y != OutOfTime && (x == y || x == Force || y == Force);

    const int DescriptorForce = 0x800;

    /// <summary>
    /// Whether a spell or power of <paramref name="caster"/> reaches <paramref name="target"/>: the same layer, or a force
    /// effect (spells.2da Descriptor, or the caster's PRC_Descriptor, has force) from the material layer into the ethereal
    /// (DMG: force effects extend onto the Ethereal Plane).
    /// </summary>
    public static bool SpellReaches(World w, GameObject caster, GameObject target, int spell)
    {
        if (Touches(w, caster, target)) return true;
        return spell >= 0 && Of(w, caster) == Material && Of(w, target) == Ethereal
            && (ForkDescriptorResistance.Descriptors(w, caster, spell) & DescriptorForce) != 0;
    }

    /// <summary>PlaneLayerSet (push the creature, the layer; pops 1 when done, 0 when not).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "PlaneLayerSet")]
    static void SetCall(Nwnx.NwnxCall n)
    {
        int layer = n.PopInt();
        var o = n.PopObject();
        n.Push(o != null && Set(n.World, o, layer) ? 1 : 0);
    }

    /// <summary>PlaneLayerGet (push the object; pops its layer: 0 material, 1 ethereal, 2 shadow).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "PlaneLayerGet")]
    static void GetCall(Nwnx.NwnxCall n) => n.Push(Of(n.World, n.PopObject()));
}
