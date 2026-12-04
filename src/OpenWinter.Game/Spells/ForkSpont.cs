using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Spells;

/// <summary>
/// fork_spont.2da (E41): a feat that lets a prepared caster give up a prepared spell for another spell on the spot, as a
/// cleric does for cure spells. Columns: Feat (needed), Class (classes.2da row; empty: any prepared class), From
/// (optional: only this prepared spell may be given up; empty: any prepared spell of the level or higher, as the
/// cleric's conversion), To (the spell cast), Level (optional: the spell level the conversion costs, for a spell that
/// is not on the class's own list; empty: its level in the class). Tabletop rules only.
/// </summary>
public static class ForkSpont
{
    public const string Table = "fork_spont";

    /// <summary>The slot level a conversion into <paramref name="spell"/> costs this class, or -1 with no row the caster's feats allow.</summary>
    public static int Level(World w, Creature c, CreatureClass cc, int spell, out int from)
    {
        from = -1;
        if (!w.Pnp(PnpRule.Conversion)) return -1;
        var t = w.Resources.TwoDA(Table);
        for (int i = 0; i < t.RowCount; i++)
        {
            if (t.GetInt(i, "To", -1) != spell) continue;
            if (t.GetInt(i, "Class", -1) is int k and >= 0 && k != cc.Class) continue;
            if (!CreatureRules.HasFeat(w, c, t.GetInt(i, "Feat", -1), ignoreUses: true)) continue;
            int level = t.GetInt(i, "Level", -1);
            if (level < 0) level = CreatureRules.SpellLevelFor(w, c, cc.Class, spell);
            if (level < 0 || level > 9) continue;
            from = t.GetInt(i, "From", -1);
            return level;
        }
        return -1;
    }

    /// <summary>Every conversion the caster's feats give this class: (spell, level, the spell given up or -1).</summary>
    public static List<(int Spell, int Level, int From)> Of(World w, Creature c, CreatureClass cc)
    {
        var list = new List<(int, int, int)>();
        if (!w.Pnp(PnpRule.Conversion)) return list;
        var t = w.Resources.TwoDA(Table);
        for (int i = 0; i < t.RowCount; i++)
        {
            int spell = t.GetInt(i, "To", -1);
            if (spell >= 0 && Level(w, c, cc, spell, out int from) is >= 0 and int level) list.Add((spell, level, from));
        }
        return list;
    }
}
