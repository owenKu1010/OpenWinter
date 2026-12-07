using OpenWinter.Game.Objects;
using OpenWinter.Game.Spells;
using OpenWinter.Game.WorldObjects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// A psionic seal cut on a door or a chest (request 676; Lords of Madness, Craft Psionic Seal): a visible magic trap that casts the power or spell
/// in it on whoever sets it off, and is gone afterwards. Disable Device DC 25 + the level takes it off. One to an object, and not on one that is
/// trapped already. Tabletop rules.
/// </summary>
public static class ForkPsiSeal
{
    public const string SpellLocal = "OW_SEAL_SPELL", LevelLocal = "OW_SEAL_ML", DcLocal = "OW_SEAL_DC";

    public static bool Place(World w, Creature? maker, GameObject target, int spell, int level)
    {
        if (w.ClassicRules || target is not (Door or Placeable) || target is not ITrappable trap || trap.IsTrapped) return false;
        if (spell < 0 || SpellTable.Get(w, spell, "ImpactScript").Length == 0) return false;
        int rank = int.TryParse(SpellTable.Get(w, spell, "Innate"), out int innate) ? innate : 1;
        int ability = maker == null ? 0 : Math.Max(0, Math.Max(CreatureRules.AbilityModifier(w, maker, NwRules.AbilityInt), CreatureRules.AbilityModifier(w, maker, NwRules.AbilityCha)));
        target.Locals.Ints[SpellLocal] = spell + 1;
        target.Locals.Ints[LevelLocal] = Math.Max(1, level);
        target.Locals.Ints[DcLocal] = 10 + rank + ability;
        trap.IsTrapped = true;
        trap.TrapBaseType = 255;                       // no trap script: the seal is all it does
        trap.TrapDetectDCValue = 0;
        trap.TrapDisarmDCValue = 25 + rank;
        trap.Trap.OneShot = true;
        trap.Trap.Recoverable = false;
        trap.Trap.Flagged = true;                      // it has to be seen
        if (maker != null) trap.Trap.Faction = w.Factions.FactionOf(maker) ?? maker.Faction;
        return true;
    }

    /// <summary>The trap went off: casts the seal's power on whoever did it and clears the seal. False: there is none.</summary>
    public static bool Fire(World w, GameObject on, Creature victim)
    {
        if (!on.Locals.Ints.TryGetValue(SpellLocal, out int stored) || stored <= 0) return false;
        int level = on.Locals.Ints.GetValueOrDefault(LevelLocal), dc = on.Locals.Ints.GetValueOrDefault(DcLocal);
        on.Locals.Ints.Remove(SpellLocal);
        var at = new Location(victim.Area?.Id ?? GameObject.InvalidId, victim.Position, 0);
        ForkCastAs.Cast(w, on, stored - 1, victim, at, level, dc: dc);
        return true;
    }

    /// <summary>PsiSealPlace (push the maker, the door or chest, the spell row, the manifester level): pops 1, 0 when it can't be.</summary>
    [Nwnx.NwnxFunc("OpenWinter", "PsiSealPlace")]
    static void PlaceCall(Nwnx.NwnxCall n)
    {
        int level = n.PopInt();
        int spell = n.PopInt();
        var target = n.PopObject<GameObject>();
        var maker = n.PopObject<Creature>();
        n.Push(target != null && Place(n.World, maker, target, spell, level) ? 1 : 0);
    }
}
