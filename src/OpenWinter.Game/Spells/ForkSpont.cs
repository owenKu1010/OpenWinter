using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Spells;

/// <summary>
/// fork_spont.2da (E41): a feat that lets a prepared caster give up a prepared spell for another spell on the spot, as a
/// cleric does for cure spells. Columns: Feat (needed), Class (classes.2da row; empty: any prepared class), From
/// (optional: only this prepared spell may be given up; empty: any prepared spell of the level or higher, as the
/// cleric's conversion), To (the spell cast), Level (optional: the spell level the conversion costs, for a spell that
/// is not on the class's own list; empty: its level in the class). Tabletop rules only. Request 604: To may be left empty for a
/// set of spells, named by ToSchool (spells.2da School letters, joined by commas), ToDescriptor (prc_spells.2da Descriptor bits, hex)
/// and ToList (a spells.2da column: only the spells on that list, at its level when the class has none of its own); all given must hold.
/// Request 768: Total (4) is paid with several prepared spells of level 1 and up whose levels add to at least that (UA
/// Spontaneous Dispelling: no metamagic; usable to counterspell); ToDomain (5) 1 takes the spells of the caster's own
/// domains at their domain level (PHB2 Spontaneous Domain Casting), in place of the cleric's cure or inflict conversion.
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
            if (!Takes(w, t, i, spell, c, cc)) continue;
            if (t.GetInt(i, "Class", -1) is int k and >= 0 && k != cc.Class) continue;
            if (!CreatureRules.HasFeat(w, c, t.GetInt(i, "Feat", -1), ignoreUses: true)) continue;
            int level = t.GetInt(i, "Level", -1);
            if (level < 0 && t.GetInt(i, "ToDomain", 0) != 0) level = DomainLevel(w, c, cc, spell);
            if (level < 0) level = CreatureRules.SpellLevelFor(w, c, cc.Class, spell);
            if (level < 0 && Cell(t, i, "ToList") is { Length: > 0 } list && int.TryParse(w.Resources.TwoDA("spells").Get(spell, list), out int listed)) level = listed;
            if (level < 0 || level > 9) continue;
            from = t.GetInt(i, "From", -1);
            return level;
        }
        return -1;
    }

    static string Cell(TwoDA t, int row, string column) => t.Get(row, column) is var s && s != "****" ? s.Trim() : "";

    /// <summary>Whether the row's To (one spell, or the set ToSchool / ToDescriptor / ToList names) takes the spell.</summary>
    static bool Takes(World w, TwoDA t, int row, int spell, Creature c, CreatureClass cc)
    {
        if (t.GetInt(row, "To", -1) is >= 0 and var to) return to == spell;
        if (t.GetInt(row, "ToDomain", 0) != 0) return DomainLevel(w, c, cc, spell) > 0;
        string schools = Cell(t, row, "ToSchool"), list = Cell(t, row, "ToList");
        int descriptor = ForkSpellLists.Hex(t.Get(row, "ToDescriptor"));
        if (schools.Length == 0 && list.Length == 0 && descriptor == 0) return false;
        var spells = w.Resources.TwoDA("spells");
        if (spell < 0 || spell >= spells.RowCount) return false;
        if (schools.Length > 0 && !schools.Split(new[] { ' ', ',', ';' }, StringSplitOptions.RemoveEmptyEntries).Contains(spells.Get(spell, "School"), StringComparer.OrdinalIgnoreCase)) return false;
        if (descriptor != 0)
        {
            var p = w.Resources.TwoDA("prc_spells");
            if (spell >= p.RowCount || (ForkSpellLists.Hex(p.Get(spell, "Descriptor")) & descriptor) == 0) return false;
        }
        return list.Length == 0 || int.TryParse(spells.Get(spell, list), out _);
    }

    /// <summary>The lowest level one of the class's domains gives the spell at, or -1.</summary>
    static int DomainLevel(World w, Creature c, CreatureClass cc, int spell)
    {
        for (int l = 1; l <= 9; l++)
            if (Requests.SpellbookRequests.DomainSpellsOf(w, c, cc, l).Contains(spell)) return l;
        return -1;
    }

    /// <summary>The sum of prepared spell levels a conversion into the spell is paid with (request 768 (4)); 0 for an ordinary one.</summary>
    public static int Total(World w, Creature c, CreatureClass cc, int spell)
    {
        if (!w.Pnp(PnpRule.Conversion)) return 0;
        var t = w.Resources.TwoDA(Table);
        for (int i = 0; i < t.RowCount; i++)
            if (t.GetInt(i, "Total", 0) is > 0 and var total && Takes(w, t, i, spell, c, cc)
                && !(t.GetInt(i, "Class", -1) is int k and >= 0 && k != cc.Class)
                && CreatureRules.HasFeat(w, c, t.GetInt(i, "Feat", -1), ignoreUses: true)) return total;
        return 0;
    }

    /// <summary>Whether the class has traded its cure or inflict conversion for its domain spells (request 768 (5)).</summary>
    public static bool SwapsDomain(World w, Creature c, CreatureClass cc)
    {
        if (!w.Pnp(PnpRule.Conversion)) return false;
        var t = w.Resources.TwoDA(Table);
        for (int i = 0; i < t.RowCount; i++)
            if (t.GetInt(i, "ToDomain", 0) != 0 && !(t.GetInt(i, "Class", -1) is int k and >= 0 && k != cc.Class)
                && CreatureRules.HasFeat(w, c, t.GetInt(i, "Feat", -1), ignoreUses: true)) return true;
        return false;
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
            if (spell >= 0) { if (Level(w, c, cc, spell, out int from) is >= 0 and int level) list.Add((spell, level, from)); continue; }
            // a set (request 604): the spells of the class's own list and of the named list it takes
            if (!CreatureRules.HasFeat(w, c, t.GetInt(i, "Feat", -1), ignoreUses: true)) continue;
            if (t.GetInt(i, "ToDomain", 0) != 0)
            {
                if (t.GetInt(i, "Class", -1) is int only and >= 0 && only != cc.Class) continue;
                for (int l = 1; l <= 9; l++)
                    foreach (int sp in Requests.SpellbookRequests.DomainSpellsOf(w, c, cc, l))
                        if (!list.Any(x => x.Item1 == sp)) list.Add((sp, l, -1));
                continue;
            }
            var candidates = new HashSet<int>();
            for (int l = 0; l <= 9; l++) foreach (var sp in Progression.ProgressionRules.ClassSpells(w, cc.Class, l, cc.School)) candidates.Add(sp);
            if (Cell(t, i, "ToList") is { Length: > 0 } col)
            {
                var spells = w.Resources.TwoDA("spells");
                for (int sp = 0; sp < spells.RowCount; sp++) if (int.TryParse(spells.Get(sp, col), out _)) candidates.Add(sp);
            }
            foreach (int sp in candidates)
                if (Takes(w, t, i, sp, c, cc) && Level(w, c, cc, sp, out int from) is >= 0 and int level && !list.Any(x => x.Item1 == sp)) list.Add((sp, level, from));
        }
        return list;
    }
}
