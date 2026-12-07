using OpenWinter.Game.Objects;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Rules;

/// <summary>
/// A creature that can't speak, gesture or handle materials (request 363, a hybrid lycanthrope's form: Monster Manual 3.5,
/// the lycanthrope template: no speaking): the creature locals <see cref="NoVerbal"/>, <see cref="NoSomatic"/> and
/// <see cref="NoMaterial"/> (1 = it lacks that component; a form table's Cast column sets them and takes them off with the form).
/// <see cref="ForkPreCast.Check"/> asks <see cref="Lacking"/> (PnP only): a spell that needs the component isn't cast, the slot kept.
/// Silent Spell frees a spell from the verbal component, Still Spell from the somatic one. A material component is a priced
/// one (fork_spellcomp gold) or an unpriced M.
/// </summary>
public static class ForkFormCasting
{
    public const string NoVerbal = "OW_NO_VERBAL", NoSomatic = "OW_NO_SOMATIC", NoMaterial = "OW_NO_MATERIAL";

    /// <summary>"verbal", "somatic" or "material" for the first component the spell needs and the creature lacks; else null.</summary>
    public static string? Lacking(World w, Creature c, int spell, int meta)
    {
        if (ForkForms.Switches(w, spell)) return null;   // request 742: changing shape asks nothing of the shape
        var l = c.Locals.Ints;
        // Request 657: a wild shape can't speak or gesture, unless the caster has Natural Spell (PHB p.98).
        if (c.PolymorphForm?.Shift is { NoSpeech: true } && !CreatureRules.HasFeat(w, c, ForkShift.NaturalSpell, ignoreUses: true))
        {
            if (SpellTable.Verbal(w, spell) && (meta & NwRules.MetaSilent) == 0) return "verbal";
            if (SpellTable.Somatic(w, spell) && (meta & NwRules.MetaStill) == 0) return "somatic";
        }
        if (l.GetValueOrDefault(NoVerbal) != 0 && SpellTable.Verbal(w, spell) && (meta & NwRules.MetaSilent) == 0) return "verbal";
        if (l.GetValueOrDefault(NoSomatic) != 0 && SpellTable.Somatic(w, spell) && (meta & NwRules.MetaStill) == 0) return "somatic";
        if (l.GetValueOrDefault(NoMaterial) != 0 && (SpellTable.ComponentGold(w, spell) > 0 || SpellTable.ComponentPouch(w, spell).M != 0)) return "material";
        return null;
    }
}
