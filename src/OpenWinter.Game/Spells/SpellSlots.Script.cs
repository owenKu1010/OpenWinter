using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Spells;

public static partial class SpellSlots
{
    public const string SpentLevelLocal = "OW_SPENT_LEVEL", SpentSpellLocal = "OW_SPENT_SPELL", SpentClassLocal = "OW_SPENT_CLASS";

    /// <summary>
    /// Request 740 (2): the prepared spells a script may take away, lowest level first. Only classes that prepare their spells;
    /// a domain spell is never one (as for a cleric's conversion), nor a cantrip that costs nothing to cast. Under 5e preparation
    /// the entries are the unused slots (Spell -1, Index -1).
    /// </summary>
    static IEnumerable<(int ClassIndex, int Level, int Index, int Spell)> Prepared(World w, Creature c, int cls, int minLevel, int maxLevel)
    {
        CreatureRules.EnsureInit(w, c);
        for (int level = Math.Max(0, minLevel); level <= (maxLevel < 0 ? 9 : Math.Min(9, maxLevel)); level++)
        {
            if (FreeCantrip(w, c, level, NwRules.MetaNone)) continue;
            for (int ci = 0; ci < c.Classes.Count; ci++)
            {
                if (cls >= 0 && c.Classes[ci].Class != cls || !CreatureRules.MemorizesSpells(w, c.Classes[ci].Class)) continue;
                if (w.FiveESpellPrep)
                {
                    if (CreatureRules.SlotsLeft(w, c, ci, level) > 0) yield return (ci, level, -1, -1);
                    continue;
                }
                var list = c.Classes[ci].Memorized[level];
                for (int i = 0; i < list.Count; i++)
                    if (list[i].Spell >= 0 && list[i].Ready && !c.DomainSlots.Contains((ci, level, i))) yield return (ci, level, i, list[i].Spell);
            }
        }
    }

    static int Take(World w, Creature c, (int ClassIndex, int Level, int Index, int Spell) e)
    {
        Spend(w, c, new SpellSlot
        {
            Kind = SlotKind.Memorized, ClassIndex = e.ClassIndex, Class = c.Classes[e.ClassIndex].Class, SlotLevel = e.Level, SlotIndex = e.Index,
            SpellLevel = e.Level, Meta = NwRules.MetaNone, FiveE = e.Index < 0,
        });
        c.Locals.Ints[SpentLevelLocal] = e.Level;
        c.Locals.Ints[SpentSpellLocal] = e.Spell;
        c.Locals.Ints[SpentClassLocal] = c.Classes[e.ClassIndex].Class;
        return e.Level;
    }

    /// <summary>OW_SpendPrepared: uses up the lowest prepared spell in the range; its level, or -1 when there is none.</summary>
    public static int SpendPrepared(World w, Creature c, int cls, int minLevel, int maxLevel)
    {
        foreach (var e in Prepared(w, c, cls, minLevel, maxLevel)) return Take(w, c, e);
        return -1;
    }

    /// <summary>
    /// OW_SpendPreparedAsk: the player picks which prepared spell to give up; <paramref name="then"/> gets its level, -1 when cancelled
    /// or it is gone by then. Returns how many were offered, -1 when it could not ask (no player, nothing to give up).
    /// </summary>
    public static int AskSpendPrepared(World w, Creature c, int cls, int minLevel, int maxLevel, string title, Action<int> then)
    {
        var offered = Prepared(w, c, cls, minLevel, maxLevel).DistinctBy(e => (e.ClassIndex, e.Level, e.Spell)).Take(ForkPrompt.MaxListRows).ToList();
        var texts = offered.Select(e => e.Spell < 0 ? $"Spell level {e.Level} slot" : $"Spell level {e.Level}: {Progression.ProgressionRules.SpellName(w, e.Spell)}").ToList();
        void Picked(int index)
        {
            var want = offered[index];
            foreach (var e in Prepared(w, c, cls, minLevel, maxLevel))
                if (e.ClassIndex == want.ClassIndex && e.Level == want.Level && e.Spell == want.Spell) { then(Take(w, c, e)); return; }
            then(-1);
        }
        return ForkPrompt.Choose(w, c, title, texts, Picked, () => then(-1)) ? offered.Count : -1;
    }
}
