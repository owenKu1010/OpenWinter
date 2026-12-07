using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The thaumaturgist's conjuring (a fork addition): Augment Summoning on every summoning spell, Extended Summoning, and
/// the class requirement "able to cast this spell" (SPELLOR rows). Subschools are the ones the module lists in
/// prc_spells.2da; without that table no spell counts as a summoning.
/// </summary>
public static class ForkSummoning
{
    public const int FeatAugment = 2510, FeatExtended = 27252;

    /// <summary>PRC8's SUBSCHOOL_SUMMONING in prc_spells.2da.</summary>
    const int Summoning = 0x1000;

    /// <summary>PRC8's scripts mark a creature they have already strengthened with this.</summary>
    const string AugmentedLocal = "Augmented";

    public static bool IsSummoning(World w, int spell)
    {
        var t = w.Resources.TwoDA("prc_spells");
        if (spell < 0 || spell >= t.RowCount) return false;
        return (CreatureRules.Hex(t.Get(spell, "Subschool")) & Summoning) != 0;
    }

    /// <summary>
    /// What the engine still has to multiply a cast's durations by. Extended Summoning doubles a summoning spell as Extend
    /// Spell would and adds up with it: two doublings make three times, as the book adds multipliers. A cast the spell's
    /// own script has already extended (<paramref name="full"/>) only wants the other half.
    /// </summary>
    public static float Stretch(World w, GameObject caster, SpellCastInfo info, int full)
    {
        bool engine = ForkMetaMagic.EngineExtends(full);
        if (caster is not Creature c || info.CastItem != GameObject.InvalidId || !IsSummoning(w, info.SpellId)
            || !CreatureRules.HasFeat(w, c, FeatExtended, ignoreUses: true))
            return engine ? 2f : 1f;
        return engine ? 3f : (full & 2) != 0 ? 1.5f : 2f;
    }

    /// <summary>Augment Summoning, tabletop rules: what a summoning spell calls has +4 Strength and Constitution.</summary>
    public static void Augment(World w, Creature master, Creature summoned, int spell)
    {
        if (ForkMetaMagic.Classic(w) || !IsSummoning(w, spell) || !CreatureRules.HasFeat(w, master, FeatAugment, ignoreUses: true) && !ForkRuneCircleCasting.AugmentsSummons(w, master)) return;
        if (summoned.Locals.Ints.GetValueOrDefault(AugmentedLocal) != 0) return;
        summoned.Locals.Ints[AugmentedLocal] = 1;
        summoned.Locals.Touch(AugmentedLocal);
        var k = EffectConstants.Of(w);
        foreach (int ability in new[] { NwRules.AbilityStr, NwRules.AbilityCon })
        {
            var e = new Effect { Type = k["EFFECT_TYPE_ABILITY_INCREASE"], Creator = master.Id, SpellId = spell, SubType = k["SUBTYPE_SUPERNATURAL"] };
            e.Ints[0] = ability;
            e.Ints[1] = 4;
            w.System<EffectSystem>().Apply(e, k.Permanent, summoned, 0);
        }
    }

    /// <summary>
    /// Whether the character could cast the spell: it is in a spellbook, or on the list of a class that prepares from its
    /// whole list, at a level the class has slots for.
    /// </summary>
    public static bool CanCast(World w, Creature c, int spell)
    {
        foreach (var cc in c.Classes)
        {
            if (!CreatureRules.IsSpellCaster(w, cc.Class)) continue;
            bool knows = ProgressionRules.HasKnownTable(w, cc.Class) || ProgressionRules.HasSpellbook(w, cc.Class);
            for (int level = 1; level <= 9; level++)
            {
                if (CreatureRules.SpellSlots(w, c, cc.Class, level) <= 0) continue;
                IEnumerable<int> list = knows ? cc.KnownSpells[level] : CreatureRules.ClassSpellsFor(w, c, cc.Class, level, cc.School);
                if (list.Contains(spell) && ForkSchools.MayCast(w, c, cc.Class, spell)) return true;
            }
        }
        return false;
    }
}
