using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Spells;

/// <summary>
/// Spontaneous conversion: a prepared spell given up for another. By the book a good cleric converts into the cure
/// spells, an evil one into the inflict ones, a neutral one into either as the host chose
/// (<see cref="World.NeutralClericsInflict"/>), and a druid into Summon Nature's Ally (Summon Creature where the rules
/// have no such spell); any prepared spell of the same or a higher level that isn't a domain spell can go.
/// Under classic rules it is the data's (spells.2da SpontaneouslyCast, classes.2da CanCastSpontaneously) and a spell of
/// exactly that level. With 5th edition preparation a use of the level is spent and the prepared spell stays.
/// </summary>
public static partial class SpellSlots
{
    static bool ConvertsInto(World w, Creature c, CreatureClass cc, int spell)
    {
        if (!w.Pnp(PnpRule.Conversion)) return SpellTable.SpontaneouslyCast(w, spell) && CanSpontaneouslyConvert(w, cc.Class);
        if (cc.Class == NwRules.ClassCleric) return !ForkSpont.SwapsDomain(w, c, cc) && IsHealingConversion(w, c, spell);
        if (cc.Class == NwRules.ClassDruid)
        {
            int level = CreatureRules.SpellLevelForClass(w, cc.Class, spell);
            return IsNaturesAlly(w, spell) || IsSummonCreature(w, spell) && level >= 0
                && !ProgressionRules.ClassSpells(w, cc.Class, level, cc.School).Any(s => IsNaturesAlly(w, s));
        }
        return SpellTable.SpontaneouslyCast(w, spell) && CanSpontaneouslyConvert(w, cc.Class);
    }

    /// <summary>A cure spell for a good cleric, an inflict spell for an evil one, a neutral one's as the host chose.</summary>
    public static bool IsHealingConversion(World w, Creature c, int spell)
    {
        bool inflicts = c.GoodEvil <= 30 || c.GoodEvil < 70 && w.NeutralClericsInflict;
        return Words(w, spell).Contains(inflicts ? "Inflict" : "Cure", StringComparer.OrdinalIgnoreCase);
    }

    static string[] Words(World w, int spell) => SpellTable.Get(w, spell, "Label").Split('_');
    static bool IsNaturesAlly(World w, int spell) => SpellTable.Get(w, spell, "Label").Contains("SUMMON_NATURE", StringComparison.OrdinalIgnoreCase);
    static bool IsSummonCreature(World w, int spell) => SpellTable.Get(w, spell, "Label").StartsWith("Summon_Creature_", StringComparison.OrdinalIgnoreCase);

    /// <summary>What can be given up for a conversion that needs a slot of <paramref name="needed"/>, lowest level first: one entry a use.</summary>
    static IEnumerable<(int Level, int Index)> Burnable(World w, Creature c, int ci, int needed, int only = -1)
    {
        int last = w.Pnp(PnpRule.Conversion) ? 9 : needed;
        for (int level = needed; level <= last; level++)
        {
            if (w.FiveESpellPrep)
            {
                for (int n = CreatureRules.SlotsLeft(w, c, ci, level); n > 0; n--) yield return (level, -1);
                continue;
            }
            var list = c.Classes[ci].Memorized[level];
            for (int i = 0; i < list.Count; i++)
                if (list[i].Spell >= 0 && (only < 0 || list[i].Spell == only) && list[i].Ready && !c.DomainSlots.Contains((ci, level, i))) yield return (level, i);
        }
    }

    static int UsesOf(World w, Creature c, int ci, int spell, int level, int from) =>
        ForkSpont.Total(w, c, c.Classes[ci], spell) is > 0 and var total
            ? Burnable(w, c, ci, 1).Sum(x => x.Level) / total
            : Burnable(w, c, ci, level, from).Count();

    /// <summary>The creature string that keeps the spells a player chose to give up for a conversion paid by a sum of levels.</summary>
    public const string PickLocal = "OW_SPONT_PICK_";

    /// <summary>
    /// The prepared spells that pay a sum of levels: the player's own choice while all of it is still there and enough,
    /// else the lowest ones, none that is not needed. Null when there is not enough.
    /// </summary>
    static List<(int Level, int Index)>? Paying(World w, Creature c, int ci, int spell, int total)
    {
        var open = Burnable(w, c, ci, 1).ToList();
        if (c.Locals.Strings.GetValueOrDefault(PickLocal + spell) is { Length: > 0 } picked)
        {
            var left = open.ToList();
            var chosen = new List<(int Level, int Index)>();
            foreach (var part in picked.Split(','))
            {
                var p = part.Split(':');
                if (p.Length != 3 || !int.TryParse(p[0], out int pci) || pci != ci || !int.TryParse(p[1], out int level) || !int.TryParse(p[2], out int index)) break;
                if (!left.Remove((level, index))) { chosen.Clear(); break; }
                chosen.Add((level, index));
            }
            if (chosen.Sum(x => x.Level) >= total) return chosen;
        }
        var take = new List<(int Level, int Index)>();
        foreach (var entry in open.OrderBy(x => x.Level))
        {
            take.Add(entry);
            if (take.Sum(x => x.Level) >= total) break;
        }
        int sum = take.Sum(x => x.Level);
        if (sum < total) return null;
        foreach (var entry in take.ToList())
            if (sum - entry.Level >= total) { take.Remove(entry); sum -= entry.Level; }
        return take;
    }

    /// <summary>
    /// The player picks, one after another, the prepared spells to give up the next time the conversion into
    /// <paramref name="spell"/> is cast. Nothing is spent now; cancelling keeps nothing. <paramref name="then"/> gets true when
    /// the choice adds up. False when it could not ask (no such conversion, not enough prepared, no player).
    /// </summary>
    public static bool AskPayment(World w, Creature c, int spell, string title, Action<bool> then)
    {
        CreatureRules.EnsureInit(w, c);
        for (int ci = 0; ci < c.Classes.Count; ci++)
        {
            if (ForkSpont.Total(w, c, c.Classes[ci], spell) is not (> 0 and var total)) continue;
            var open = Burnable(w, c, ci, 1).ToList();
            if (open.Sum(x => x.Level) < total) continue;
            c.Locals.Strings.Remove(PickLocal + spell);
            return AskNext(w, c, ci, spell, total, title, open, [], then);
        }
        return false;
    }

    static bool AskNext(World w, Creature c, int ci, int spell, int total, string title, List<(int Level, int Index)> open, List<(int Level, int Index)> chosen, Action<bool> then)
    {
        var rows = open.Select(x => x.Index < 0 ? $"Spell level {x.Level} slot" : $"Spell level {x.Level}: {ProgressionRules.SpellName(w, c.Classes[ci].Memorized[x.Level][x.Index].Spell)}").ToList();
        return Rules.ForkPrompt.Choose(w, c, $"{title} ({chosen.Sum(x => x.Level)}/{total})", rows.Take(Rules.ForkPrompt.MaxListRows).ToList(), at =>
        {
            chosen.Add(open[at]);
            open.RemoveAt(at);
            if (chosen.Sum(x => x.Level) >= total)
            {
                c.Locals.Strings[PickLocal + spell] = string.Join(',', chosen.Select(x => $"{ci}:{x.Level}:{x.Index}"));
                c.Locals.Touch(PickLocal + spell);
                then(true);
            }
            else if (!AskNext(w, c, ci, spell, total, title, open, chosen, then)) then(false);
        }, () => then(false));
    }

    /// <summary>The slot of a conversion paid by a sum of levels, or null; what counterspelling with one asks for too.</summary>
    static SpellSlot? FindSummed(World w, Creature c, int ci, int spell, int level, int total)
    {
        if (w.Pnp(PnpRule.Conversion) && Paying(w, c, ci, spell, total) is { Count: > 0 } pay)
            return new SpellSlot
            {
                Kind = SlotKind.Memorized, ClassIndex = ci, Class = c.Classes[ci].Class, SlotLevel = pay[0].Level, SlotIndex = pay[0].Index,
                SpellLevel = level, Spontaneous = true, FiveE = w.FiveESpellPrep, Also = pay.Skip(1).ToList(), SummedSpell = spell,
            };
        return null;
    }

    /// <summary>A counterspell paid by a sum of levels (request 768 (4)): the slot, or null.</summary>
    public static SpellSlot? FindSummedCounter(World w, Creature c, int spell)
    {
        for (int ci = 0; ci < c.Classes.Count; ci++)
            if (ForkSpont.Total(w, c, c.Classes[ci], spell) > 0 && Find(w, c, spell, NwRules.MetaNone, c.Classes[ci].Class, 0, true) is { } slot) return slot;
        return null;
    }

    /// <summary>The spells a prepared class can convert into, with how many prepared spells could go for each.</summary>
    public static List<(int Spell, int Level, int Uses)> Conversions(World w, Creature c, int ci)
    {
        var result = new List<(int, int, int)>();
        var cc = c.Classes[ci];
        if (!CreatureRules.MemorizesSpells(w, cc.Class)) return result;
        // ponytail: the listing only looks at classes that have conversions at all, so wizards' long lists aren't walked
        var feats = ForkSpont.Of(w, c, cc);
        // Request 696 G: a singer is offered every spell of the levels it casts (shown ready: the day's limit only brings the headache).
        if (Rules.ForkSongCast.Has(w, c, cc.Class))
        {
            for (int level = 0; level < 10; level++)
                if (CreatureRules.SpellSlots(w, c, cc.Class, level) > 0 && !Rules.ForkSongCast.Banned(w, c, level))
                    foreach (int spell in ProgressionRules.ClassSpells(w, cc.Class, level, cc.School).Distinct())
                        if (SpellTable.Exists(w, spell))
                            result.Add((spell, level, Math.Max(1, CreatureRules.SpellSlots(w, c, cc.Class, level) - Rules.ForkSongCast.Used(w, c, ci, level))));
            return result;
        }
        if (cc.Class is not (NwRules.ClassCleric or NwRules.ClassDruid) && !CanSpontaneouslyConvert(w, cc.Class))
            return feats.Select(x => (x.Spell, x.Level, UsesOf(w, c, ci, x.Spell, x.Level, x.From))).ToList();
        for (int level = 0; level < 10; level++)
            foreach (int spell in ProgressionRules.ClassSpells(w, cc.Class, level, cc.School).Distinct())
                if (SpellTable.Exists(w, spell) && ConvertsInto(w, c, cc, spell)) result.Add((spell, level, Burnable(w, c, ci, level).Count()));
        foreach (var (spell, level, from) in feats)
            if (SpellTable.Exists(w, spell) && !result.Any(x => x.Item1 == spell)) result.Add((spell, level, UsesOf(w, c, ci, spell, level, from)));
        return result;
    }
}
