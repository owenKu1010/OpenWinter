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
/// Request 768: To empty and ToDomain 1 means the spells of the caster's own domains, each at its domain level.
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
            bool ofDomain = t.GetInt(i, "To", -1) < 0 && t.GetInt(i, "ToDomain", 0) == 1;
            int domain = ofDomain ? DomainLevel(w, c, cc, spell) : -1;
            if (ofDomain ? domain < 0 : !Takes(w, t, i, spell)) continue;
            if (t.GetInt(i, "Class", -1) is int k and >= 0 && k != cc.Class) continue;
            if (!CreatureRules.HasFeat(w, c, t.GetInt(i, "Feat", -1), ignoreUses: true)) continue;
            int level = ofDomain ? domain : t.GetInt(i, "Level", -1);
            if (level < 0) level = CreatureRules.SpellLevelFor(w, c, cc.Class, spell);
            if (level < 0 && Cell(t, i, "ToList") is { Length: > 0 } list && int.TryParse(w.Resources.TwoDA("spells").Get(spell, list), out int listed)) level = listed;
            if (level < 0 || level > 9) continue;
            from = t.GetInt(i, "From", -1);
            return level;
        }
        return -1;
    }

    static int DomainLevel(World w, Creature c, CreatureClass cc, int spell)
    {
        for (int level = 1; level <= 9; level++)
            if (ForkDomainSpells.Grants(w, c, cc, level, spell)) return level;
        return -1;
    }

    static string Cell(TwoDA t, int row, string column) => t.Get(row, column) is var s && s != "****" ? s.Trim() : "";

    /// <summary>Whether the row's To (one spell, or the set ToSchool / ToDescriptor / ToList names) takes the spell.</summary>
    static bool Takes(World w, TwoDA t, int row, int spell)
    {
        if (t.GetInt(row, "To", -1) is >= 0 and var to) return to == spell;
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
            if (t.GetInt(i, "ToDomain", 0) == 1)
            {
                var domains = new List<int> { cc.Domain1, cc.Domain2 };
                domains.AddRange(Progression.ForkVariantEffects.ExtraDomains(w, c, cc.Class));
                for (int l = 1; l <= 9; l++)
                    foreach (int d in domains)
                        if (ForkDomainSpells.Raw(w, d, l) is >= 0 and var granted && Level(w, c, cc, granted, out int given) is >= 0 and int at && !list.Any(x => x.Item1 == granted)) list.Add((granted, at, given));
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
                if (Takes(w, t, i, sp) && Level(w, c, cc, sp, out int from) is >= 0 and int level && !list.Any(x => x.Item1 == sp)) list.Add((sp, level, from));
        }
        return list;
    }
}
