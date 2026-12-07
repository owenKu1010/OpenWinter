using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 604, sun-and-moon slots (Dungeonscape; fork_variant SunMoon 1): at each spell level above 0 one slot holds two
/// prepared spells. The Sun spell can be cast only on the surface by day, the Moon spell only underground or at night;
/// casting either spends the slot. The slot's entry in the prepared list holds whichever applies now.
/// </summary>
public static class ForkSunMoon
{
    /// <summary>Creature local string: OW_SUNMOON_ + class row + _ + spell level = "slot,sun,moon".</summary>
    public const string Local = "OW_SUNMOON_";

    static string Key(int cls, int level) => Local + cls + "_" + level;

    public static bool Has(World w, Creature c, int cls) => ForkVariants.Mine(w, c, cls).Any(v => v.SunMoon);

    public static bool IsSun(World w, Creature c) => c.Area?.IsUnderground != true && !w.Clock.IsNight;

    /// <summary>Makes slot <paramref name="slot"/> of the level the sun-and-moon slot, with those two spells from the book.</summary>
    public static bool Set(World w, Creature c, int cls, int level, int slot, int sun, int moon)
    {
        int ci = CreatureRules.ClassIndex(c, cls);
        if (ci < 0 || level < 1 || level > 9 || !Has(w, c, cls)) return false;
        var cc = c.Classes[ci];
        if (!cc.KnownSpells[level].Contains(sun) || !cc.KnownSpells[level].Contains(moon)) return false;
        if (!CreatureRules.EnsureSlot(w, c, cls, level, slot) || c.DomainSlots.Contains((ci, level, slot))) return false;
        if (!ForkSchools.FitsSpecialistSlots(w, c, ci, level, slot, sun) || !ForkSchools.FitsSpecialistSlots(w, c, ci, level, slot, moon)) return false;
        var old = cc.Memorized[level][slot];
        // A slot already spent stays spent; an empty one waits for the next rest like any preparation.
        cc.Memorized[level][slot] = (IsSun(w, c) ? sun : moon, 0, old.Spell >= 0 && old.Ready);
        c.Locals.Strings[Key(cls, level)] = $"{slot},{sun},{moon}";
        return true;
    }

    /// <summary>Puts the spell that applies now into each sun-and-moon slot; a slot prepared with something else stops being one.</summary>
    public static void Tick(World w, Creature c)
    {
        foreach (var cc in c.Classes)
        {
            if (!c.Locals.Strings.ContainsKey(ForkVariants.Local + cc.Class)) continue;
            for (int level = 1; level <= 9; level++)
            {
                if (!c.Locals.Strings.TryGetValue(Key(cc.Class, level), out var text)) continue;
                var p = text.Split(',').Select(x => int.TryParse(x, out int n) ? n : -1).ToArray();
                var list = cc.Memorized[level];
                if (p.Length != 3 || p[0] < 0 || p[0] >= list.Count || list[p[0]].Spell != p[1] && list[p[0]].Spell != p[2] || !Has(w, c, cc.Class))
                {
                    c.Locals.Strings.Remove(Key(cc.Class, level));
                    continue;
                }
                int now = IsSun(w, c) ? p[1] : p[2];
                if (list[p[0]].Spell != now) list[p[0]] = (now, 0, list[p[0]].Ready);
            }
        }
    }

    /// <summary>The player's windows: which prepared slot, then which spell from the book joins it for the other half of the day.</summary>
    public static bool Ask(World w, Creature c)
    {
        var slots = new List<(int Class, int Level, int Slot, int Spell)>();
        foreach (var cc in c.Classes)
        {
            if (!Has(w, c, cc.Class)) continue;
            for (int level = 1; level <= 9; level++)
                for (int i = 0; i < cc.Memorized[level].Count; i++)
                    if (cc.Memorized[level][i].Spell >= 0) slots.Add((cc.Class, level, i, cc.Memorized[level][i].Spell));
        }
        return ForkPrompt.Choose(w, c, "Choose the sun-and-moon slot.", slots.Select(s => $"{s.Level}: {ProgressionRules.SpellName(w, s.Spell)}").ToList(), picked =>
        {
            var s = slots[picked];
            var book = c.Classes[CreatureRules.ClassIndex(c, s.Class)].KnownSpells[s.Level].Where(x => x != s.Spell).ToList();
            ForkPrompt.Choose(w, c, IsSun(w, c) ? "Choose its Moon spell." : "Choose its Sun spell.", book.Select(x => ProgressionRules.SpellName(w, x)).ToList(), other =>
            {
                bool sun = IsSun(w, c);
                Set(w, c, s.Class, s.Level, s.Slot, sun ? s.Spell : book[other], sun ? book[other] : s.Spell);
            });
        });
    }
}
