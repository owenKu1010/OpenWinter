using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Feats that open another spell list to a creature's arcane classes (a fork addition; fork_spellaccess.2da: Feat,
/// Column, a class column of spells.2da). Written for the Rainbow Servant's Cleric Spell Access (Complete Divine):
/// the spells are learnt and cast with the arcane class's own slots and ability, at the other list's level; one that
/// is on neither the sorcerer/wizard nor the bard list is cast as a divine spell; scrolls and staves of that list's
/// spells can be used. Only classes whose spellbook the engine keeps: PRC8's own spellbooks don't see it.
/// </summary>
public static partial class CreatureRules
{
    static IEnumerable<string> AccessColumns(World w, Creature c)
    {
        var t = w.Resources.TwoDA("fork_spellaccess");
        for (int row = 0; row < t.RowCount; row++)
            if (t.GetInt(row, "Feat", -1) is int feat and >= 0 && HasFeat(w, c, feat, ignoreUses: true))
                yield return t.Get(row, "Column");
    }

    static bool TakesAccess(World w, int cls) =>
        cls >= 0 && w.Resources.TwoDA("classes").GetInt(cls, "Arcane") != 0 && SpellColumn(w, cls).Length > 0;

    /// <summary>The level the other list gives the spell to this class of this creature, or -1.</summary>
    static int AccessLevel(World w, Creature c, int cls, int spell)
    {
        if (spell < 0 || !TakesAccess(w, cls)) return -1;
        var spells = w.Resources.TwoDA("spells");
        foreach (var column in AccessColumns(w, c))
            if (int.TryParse(spells.Get(spell, column), out int level)) return level;
        return -1;
    }

    /// <summary><see cref="SpellLevelForClass"/>, counting the lists the creature's feats open to the class.</summary>
    /// <summary>GetSpellLevelByClass as a script asks it: a creature of a variant that swaps spells in that class (request 379) gets its own list, anyone else the class's.</summary>
    public static int SpellLevelForCaller(World w, GameObject? self, int cls, int spell) =>
        self is Creature c && Progression.ForkVariantEffects.SpellSwaps(w, c, cls).Count > 0 ? SpellLevelFor(w, c, cls, spell) : SpellLevelForClass(w, cls, spell);

    public static int SpellLevelFor(World w, Creature c, int cls, int spell)
    {
        // Request 379: a variant's ReplaceSpells (old>new) takes the old spell off the class's list and puts the new one on at its level.
        foreach (var (old, @new, stated) in Progression.ForkVariantEffects.SpellSwaps(w, c, cls))
        {
            if (old >= 0 && spell == old) return -1;
            if (@new >= 0 && spell == @new)
            {
                if (stated >= 0) return stated;
                if (old >= 0 && SpellLevelForClass(w, cls, old) is >= 0 and var at) return at;
            }
        }
        if (Spells.ForkElementCaster.SectLevel(w, c, cls, spell) is >= 0 and var sect) return sect;   // request 716
        if (ForkSpellLists.KnownDomainLevel(w, c, cls, spell) is >= 0 and var known) return known;   // request 717
        int own = SpellLevelForClass(w, cls, spell);
        if (own >= 0) return own;
        // A spell the tabletop list no longer has stays usable where the character already holds it.
        if (Spells.ForkSpellLevels.Override(w, cls, spell) == -1 && ClassIndex(c, cls) is >= 0 and var index)
            for (int level = 0; level <= 9; level++)
                if (c.Classes[index].KnownSpells[level].Contains(spell) || c.Classes[index].Memorized[level].Any(m => m.Spell == spell)) return level;
        int access = AccessLevel(w, c, cls, spell);
        return access >= 0 ? access : ForkSpellLists.ExtraLevel(w, c, cls, spell);
    }

    /// <summary>The spells of a level the class can learn: its own list, then what the creature's feats open to it.</summary>
    public static IEnumerable<int> ClassSpellsFor(World w, Creature c, int cls, int level, int school = -1)
    {
        var own = Progression.ProgressionRules.ClassSpells(w, cls, level, school);
        if (Progression.ForkVariantEffects.SpellSwaps(w, c, cls) is { Count: > 0 } swaps)
        {
            var kept = own.Where(s => !swaps.Any(x => x.Old == s)).ToList();
            foreach (var (old, @new, stated) in swaps)
                if (@new >= 0 && (stated >= 0 ? stated : old >= 0 ? SpellLevelForClass(w, cls, old) : -1) == level && !kept.Contains(@new)
                    && (school < 0 || Spells.SpellTable.School(w, @new) == school)) kept.Add(@new);
            own = kept;
        }
        // Chosen domains, fork_spelllist and spells picked off the list (ForkSpellLists).
        var extra = ForkSpellLists.ExtraSpells(w, c, cls, level);
        if (extra.Count > 0)
        {
            var mine = own.ToList();
            own = mine.Concat(extra.Where(s => !mine.Contains(s)));
        }
        if (!TakesAccess(w, cls) || !AccessColumns(w, c).Any()) return own;
        var other = new List<int>();
        int rows = w.Resources.TwoDA("spells").RowCount;
        for (int spell = 0; spell < rows; spell++)
            if (SpellLevelForClass(w, cls, spell) < 0 && AccessLevel(w, c, cls, spell) == level
                && w.Resources.TwoDA("spells").GetInt(spell, "UserType", 1) == 1)
                other.Add(spell);
        return own.Concat(other);
    }

    /// <summary>A spell this class only has through another list, cast as divine: it isn't on the arcane lists.</summary>
    public static bool ChanneledAsDivine(World w, Creature c, int cls, int spell)
    {
        if (SpellLevelForClass(w, cls, spell) >= 0 || AccessLevel(w, c, cls, spell) < 0) return false;
        return Spells.ForkSpellLevels.ColumnLevel(w, spell, "Wiz_Sorc") < 0 && Spells.ForkSpellLevels.ColumnLevel(w, spell, "Bard") < 0;
    }

    /// <summary>A scroll, wand or staff whose spells are all on a list open to one of the creature's classes.</summary>
    public static bool AccessItemSpell(World w, Creature c, Item item)
    {
        if (!AccessColumns(w, c).Any()) return false;
        var iprp = w.Resources.TwoDA("iprp_spells");
        var cast = item.Properties.Where(p => p.Valid && p.Type == Inventory.ItemRules.PropCastSpell).ToList();
        return cast.Count > 0 && cast.All(p => iprp.GetInt(p.SubType, "SpellIndex", -1) is int s and >= 0
            && c.Classes.Any(k => k.Level > 0 && AccessLevel(w, c, k.Class, s) >= 0));
    }
}
