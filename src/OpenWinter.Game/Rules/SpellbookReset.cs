using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 682: empties one class's spellbook and offers its spells again. A spontaneous caster forgets what it knows (a class
/// that knows its whole list gets it back at once, and chooses its advanced learning anew); a class with a PRC8 prepared book
/// only loses what it has prepared. PRC8's arrays and its radial feats go with them; the casts left today stay.
/// </summary>
public static class SpellbookReset
{
    static bool Spontaneous(World w, int cls) => PrcKnownLearning.SystemOf(cls) == null && SpontaneousLearning.Handles(w, cls);

    static bool PreparedBook(World w, int cls) =>
        cls >= 10 && cls != ArchvSpellbook.ClassArchivist && PrcSpellLists.Exists(w, cls) && CreatureRules.MemorizesSpells(w, cls);

    public static bool Has(World w, int cls) => cls >= 0 && (Spontaneous(w, cls) || PreparedBook(w, cls));

    /// <summary>PRC8's arrays of the class's book (not NewSpellbookMem_, the casts left).</summary>
    static IEnumerable<string> Arrays(int cls, bool spontaneous)
    {
        // Spellbook<class> would read as the level arrays of the base classes (0-9); those have none of their own.
        if (spontaneous && cls >= 10) yield return $"Spellbook{cls}";
        for (int level = 0; level < 10; level++)
        {
            yield return $"Spellbook{level}_{cls}";
            yield return $"SpellbookIDX{level}_{cls}";
        }
        if (spontaneous) yield return $"AdvancedLearning_{cls}";
    }

    public static bool Clear(World w, Creature c, CreatureClass cc)
    {
        int cls = cc.Class;
        if (!Has(w, cls)) return false;
        bool spontaneous = Spontaneous(w, cls);
        var arrays = Arrays(cls, spontaneous).ToList();
        string known = $"Spellbook_Known_{cls}_";
        bool Theirs(string name) => arrays.Any(a => name.Equals(a, StringComparison.OrdinalIgnoreCase) || name.StartsWith(a + "_", StringComparison.OrdinalIgnoreCase))
            || spontaneous && name.StartsWith(known, StringComparison.OrdinalIgnoreCase);
        // the character's own, and what PRC8 keeps on its hidden items
        var holders = new List<LocalVariables> { c.Locals };
        holders.AddRange(c.Equipment.Values.Concat(c.Inventory).Select(i => i.Locals));
        foreach (var locals in holders)
        {
            foreach (var name in locals.Ints.Keys.Where(Theirs).ToList()) locals.Ints.Remove(name);
            foreach (var name in locals.Strings.Keys.Where(Theirs).ToList()) locals.Strings.Remove(name);
        }
        foreach (var (name, value) in PrcPsionics.Read(w, c, arrays))
            if (value != 0) PrcPsionics.Write(w, c, name, 0);

        // the radial feats of the book on the skin
        if (c.Equipment.GetValueOrDefault(EquipSlot.CreatureArmour) is { } skin && PrcSpellLists.Exists(w, cls))
        {
            var radial = PrcSpellLists.TableRows(w, cls).Values.Select(x => x.ImprovedFeat).Where(f => f > 0).ToHashSet();
            var effects = w.System<EffectSystem>();
            foreach (var p in skin.Properties.Where(p => p.Type == NwRules.IpBonusFeat && radial.Contains(p.SubType)).ToList()) effects.RemoveItemProperty(skin, p);
        }
        if (!spontaneous) return true;

        foreach (var list in cc.KnownSpells) list.Clear();
        string forgotten = $"{SpontaneousLearning.ForgottenPrefix}{cls}_";
        foreach (var name in c.Locals.Ints.Keys.Where(n => n.StartsWith(forgotten, StringComparison.Ordinal)).ToList()) c.Locals.Ints.Remove(name);
        SpontaneousLearning.FillKnowsAll(w, c, cc);
        // an old save can still hold PRC8's copy: what it would merge back is marked as given up
        if (PrcSpellLists.Exists(w, cls))
            foreach (var (_, spell) in PrcSpellLists.Known(w, c, cls).ToList())
                if (!cc.KnownSpells.Any(l => l.Contains(spell))) c.Locals.Ints[SpontaneousLearning.ForgottenLocal(cls, spell)] = 1;
        return true;
    }

    public readonly record struct OwedLevel(int Level, int Count, List<int> Choices);

    /// <summary>What a spontaneous class may still choose: per spell level, and its advanced learning.</summary>
    public static (List<OwedLevel> Levels, int AdvancedCount, List<(int Level, int Spell)> Advanced) Owed(World w, Creature c, CreatureClass cc)
    {
        var levels = new List<OwedLevel>();
        var advanced = new List<(int, int)>();
        int cls = cc.Class;
        if (!Spontaneous(w, cls)) return (levels, 0, advanced);
        int caster = w.ClassicRules ? cc.Level : Math.Max(ForkExtraCasterLevels.OwnLevels(w, c, cls), CreatureRules.CasterLevel(w, c, cls));
        if (!SpontaneousLearning.KnowsAll(w, cls))
        {
            for (int level = 0; level < 10; level++)
            {
                int need = ProgressionRules.KnownCount(w, cls, caster, level, c) - cc.KnownSpells[level].Count;
                if (need <= 0) continue;
                var options = CreatureRules.ClassSpellsFor(w, c, cls, level)
                    .Where(sp => !cc.KnownSpells[level].Contains(sp) && ForkSchools.MayLearn(w, c, cls, sp)).Distinct().ToList();
                if (options.Count > 0) levels.Add(new(level, Math.Min(need, options.Count), options));
            }
            return (levels, 0, advanced);
        }
        var listed = Enumerable.Range(0, 10).SelectMany(l => ProgressionRules.ClassSpells(w, cls, l)).ToHashSet();
        var pool = PrcSpellLists.AdvancedLearningSpells(w, cls).Select(e => e.Spell).ToHashSet();
        int had = cc.KnownSpells.SelectMany(l => l).Count(sp => pool.Contains(sp) && !listed.Contains(sp));
        int owed = SpontaneousLearning.AdvancedLearningCount(cls, cc.Level) - had;
        if (owed <= 0) return (levels, 0, advanced);
        foreach (var (level, list) in SpontaneousLearning.AdvancedLearningPool(w, cls, SpontaneousLearning.HighestKnownLevel(w, cls, caster), cc))
            advanced.AddRange(list.Select(sp => (level, sp)));
        return (levels, Math.Min(owed, advanced.Count), advanced);
    }

    /// <summary>Learns these from what is owed; false, and nothing learnt, when one is not offered or there are too many.</summary>
    public static bool Learn(World w, Creature c, CreatureClass cc, IReadOnlyList<int> spells)
    {
        if (spells.Count == 0 || spells.Distinct().Count() != spells.Count) return false;
        var (levels, advancedCount, advanced) = Owed(w, c, cc);
        var left = levels.ToDictionary(l => l.Level, l => l.Count);
        var take = new List<(int Level, int Spell)>();
        foreach (int spell in spells)
        {
            var from = levels.FirstOrDefault(l => l.Choices.Contains(spell) && left[l.Level] > 0);
            if (from.Choices != null) { left[from.Level]--; take.Add((from.Level, spell)); }
            else if (advancedCount > 0 && advanced.FirstOrDefault(a => a.Spell == spell) is { Spell: > 0 } al) { advancedCount--; take.Add(al); }
            else return false;
        }
        foreach (var (level, spell) in take)
        {
            cc.KnownSpells[level].Add(spell);
            SpontaneousLearning.ClearForgotten(c, cc.Class, spell);
        }
        return true;
    }
}
