using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 604, Transmutable Memory (Unearthed Arcana, transmuter variant; fork_variant TransmuteMemory 1): give up prepared
/// spells whose levels add up to no more than half the class level, and prepare others from the book whose levels add up to
/// no more than what was given up (0-level spells don't count). Once a day is the calling feat's uses. A spell of a level
/// with no slot given up gets a slot of its own until the next rest.
/// </summary>
public static class ForkTransmuteMemory
{
    /// <summary>Creature local string: the slots made for the day, "classIndex:level:count ".</summary>
    public const string Local = "OW_TRANSMEM";

    static int ClassOf(World w, Creature c) => c.Classes.FindIndex(k => ForkVariants.Mine(w, c, k.Class).Any(v => v.TransmuteMemory));

    public static int Budget(World w, Creature c) => ClassOf(w, c) is >= 0 and var i ? c.Classes[i].Level / 2 : 0;

    /// <summary>Does the swap, or nothing when any part of it isn't allowed.</summary>
    public static bool Apply(World w, Creature c, IReadOnlyList<(int Level, int Slot)> give, IReadOnlyList<(int Level, int Spell)> take)
    {
        int ci = ClassOf(w, c);
        if (ci < 0 || c.InCombat || give.Count == 0 || take.Count == 0 || give.Distinct().Count() != give.Count) return false;
        var cc = c.Classes[ci];
        if (give.Any(g => g.Level < 1 || g.Level > 9 || g.Slot < 0 || g.Slot >= cc.Memorized[g.Level].Count
                          || cc.Memorized[g.Level][g.Slot] is not { Spell: >= 0, Ready: true })) return false;
        int given = give.Sum(g => g.Level);
        if (given > cc.Level / 2 || take.Sum(t => t.Level) > given) return false;
        int max = ProgressionRules.MaxSpellLevel(w, cc.Class, CreatureRules.CasterLevel(w, c, cc.Class), c);
        if (take.Any(t => t.Level < 1 || t.Level > max || !cc.KnownSpells[t.Level].Contains(t.Spell) || !ForkSchools.MayCast(w, c, cc.Class, t.Spell))) return false;

        var free = give.ToList();
        foreach (var (level, slot) in give) cc.Memorized[level][slot] = (cc.Memorized[level][slot].Spell, cc.Memorized[level][slot].Meta, false);
        var made = new Dictionary<int, int>();
        foreach (var (level, spell) in take)
        {
            int at = free.FindIndex(f => f.Level == level);
            if (at >= 0)
            {
                cc.Memorized[level][free[at].Slot] = (spell, 0, true);
                free.RemoveAt(at);
                continue;
            }
            // Past the day's slots: pad to the full count first, so the made one never fills an ordinary slot.
            int full = CreatureRules.SpellSlots(w, c, cc.Class, level);
            while (cc.Memorized[level].Count < full) cc.Memorized[level].Add((-1, 0, false));
            cc.Memorized[level].Add((spell, 0, true));
            made[level] = made.GetValueOrDefault(level) + 1;
        }
        if (made.Count > 0)
            c.Locals.Strings[Local] = c.Locals.Strings.GetValueOrDefault(Local, "") + string.Concat(made.Select(m => $"{ci}:{m.Key}:{m.Value} "));
        return true;
    }

    /// <summary>Resting takes the made slots away again.</summary>
    public static void Rest(Creature c)
    {
        if (!c.Locals.Strings.Remove(Local, out var text)) return;
        foreach (var part in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var p = part.Split(':').Select(x => int.TryParse(x, out int n) ? n : -1).ToArray();
            if (p.Length != 3 || p[0] < 0 || p[0] >= c.Classes.Count || p[1] is < 0 or > 9) continue;
            var list = c.Classes[p[0]].Memorized[p[1]];
            for (int i = 0; i < p[2] && list.Count > 0; i++) list.RemoveAt(list.Count - 1);
        }
    }

    /// <summary>The player's windows: pick what to give up (until Done), then what to prepare (until Done).</summary>
    public static bool Ask(World w, Creature c) => ClassOf(w, c) >= 0 && !c.InCombat && AskGive(w, c, new());

    static bool AskGive(World w, Creature c, List<(int Level, int Slot)> give)
    {
        var cc = c.Classes[ClassOf(w, c)];
        int left = cc.Level / 2 - give.Sum(g => g.Level);
        var options = new List<(int Level, int Slot)>();
        for (int level = 1; level <= Math.Min(9, left); level++)
            for (int i = 0; i < cc.Memorized[level].Count; i++)
                if (cc.Memorized[level][i] is { Spell: >= 0, Ready: true } && !give.Contains((level, i))) options.Add((level, i));
        var lines = options.Select(o => $"{o.Level}: {ProgressionRules.SpellName(w, cc.Memorized[o.Level][o.Slot].Spell)}").ToList();
        if (give.Count > 0) lines.Add("Done");
        return ForkPrompt.Choose(w, c, "Choose a prepared spell to give up.", lines, picked =>
        {
            if (picked >= options.Count) { AskTake(w, c, give, new()); return; }
            give.Add(options[picked]);
            AskGive(w, c, give);
        });
    }

    static void AskTake(World w, Creature c, List<(int Level, int Slot)> give, List<(int Level, int Spell)> take)
    {
        var cc = c.Classes[ClassOf(w, c)];
        int left = give.Sum(g => g.Level) - take.Sum(t => t.Level);
        int max = ProgressionRules.MaxSpellLevel(w, cc.Class, CreatureRules.CasterLevel(w, c, cc.Class), c);
        var options = new List<(int Level, int Spell)>();
        for (int level = 1; level <= Math.Min(Math.Min(9, max), left); level++)
            options.AddRange(cc.KnownSpells[level].Select(s => (level, s)));
        if (options.Count == 0) { Apply(w, c, give, take); return; }
        var lines = options.Select(o => $"{o.Level}: {ProgressionRules.SpellName(w, o.Spell)}").ToList();
        if (take.Count > 0) lines.Add("Done");
        ForkPrompt.Choose(w, c, "Choose a spell to prepare.", lines, picked =>
        {
            if (picked >= options.Count) { Apply(w, c, give, take); return; }
            take.Add(options[picked]);
            AskTake(w, c, give, take);
        });
    }
}
