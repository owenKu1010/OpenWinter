using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Four arms (request 553, a thri-kreen: Complete Psionic p.149). A creature with four arms has two more weapon slots,
/// <see cref="EquipSlot.RightHand2"/> (slot 20) and <see cref="EquipSlot.LeftHand2"/> (21): racialtypes.2da <c>ForkArms</c> 4 (the race
/// a creature has, laid over or not), or the creature's own local int <c>OW_ARMS</c> (4 or more four arms, 1 to 3 the usual pair).
/// Only weapons go in them; nothing else is added (no armour, ring or shield slot). A weapon that takes both hands holds a whole pair of
/// hands: in the right hand 2 slot, with the left hand 2 slot left empty. Each extra weapon strikes once a round as an off-hand attack,
/// at the normal off-hand penalty, or at -2 with Multiweapon Fighting (feat.2da LABEL <c>ZH_MultiweaponFighting</c>, or the creature's
/// local int <c>OW_MULTIWEAPON</c>; MM p.304: all of its weapon attacks -2 instead of -6 and -10). No feat comes with the arms
/// (the rules give none). The natural attacks beside a weapon (a thri-kreen's bite, <c>Armed</c> in fork_natural) are the usual ones.
/// A creature that loses its arms puts the extra weapons away (<see cref="ForkExtraRings"/>, which ticks for both).
/// </summary>
public static class ForkArms
{
    public const string Local = "OW_ARMS", Column = "ForkArms", MultiweaponLocal = "OW_MULTIWEAPON", MultiweaponFeat = "ZH_MultiweaponFighting";

    /// <summary>How many arms the creature has: its own local OW_ARMS, else the race's ForkArms (2 when blank).</summary>
    public static int Count(World w, Creature c) => c.Locals.Ints.GetValueOrDefault(Local) is not 0 and var own
        ? own
        : w.Resources.TwoDA("racialtypes").GetInt(ForkRaceOverlay.TraitRace(c), Column, 2);

    public static bool Four(World w, Creature c) => Count(w, c) >= 4;

    /// <summary>Multiweapon Fighting: with three or more weapons in hand every attack is at -2.</summary>
    public static bool Multiweapon(World w, Creature c) =>
        c.Locals.Ints.GetValueOrDefault(MultiweaponLocal) != 0 || ForkEberronFeats.Has(w, c, MultiweaponFeat);

    /// <summary>The weapons in the two extra hand slots (the right hand 2 first), only while the creature has four arms.</summary>
    public static List<Item> Held(World w, Creature c)
    {
        var list = new List<Item>();
        if (!c.Equipment.ContainsKey(EquipSlot.RightHand2) && !c.Equipment.ContainsKey(EquipSlot.LeftHand2) || !Four(w, c)) return list;
        foreach (int bit in new[] { EquipSlot.RightHand2, EquipSlot.LeftHand2 })
            if (c.Equipment.TryGetValue(bit, out var item) && !item.IsDestroyed) list.Add(item);
        return list;
    }
}
