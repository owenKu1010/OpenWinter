using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Requests;

/// <summary>
/// Request 772 (5): the "character-sheet" field <c>casting</c>, one entry for each class that casts or manifests:
/// {class, name, casterLevel, ability (0-5, -1 none), dcBase (10 + modifier), spontaneous, slots [{level, max, left}],
/// domains [{id, name}], school (name, "" for none), prohibited [names]}, and for a manifester powerPoints {max, left}
/// with manifesterLevel (null and 0 otherwise).
/// </summary>
public static class ForkSheetCasting
{
    public sealed record Slot(int level, int max, int left);
    public sealed record Named(int id, string name);
    public sealed record Points(int max, int left);
    public sealed record Entry(int @class, string name, int casterLevel, int ability, int dcBase, bool spontaneous,
        Slot[] slots, Named[] domains, string school, string[] prohibited, Points? powerPoints, int manifesterLevel);

    public static Entry[] Of(World w, Creature c)
    {
        var list = new List<Entry>();
        for (int ci = 0; ci < c.Classes.Count; ci++)
            if (One(w, c, ci) is { } entry) list.Add(entry);
        return list.ToArray();
    }

    static Entry? One(World w, Creature c, int ci)
    {
        var cl = c.Classes[ci];
        var manifest = ForkPsionics.BookOf(w, cl.Class);
        bool prcPsi = manifest == null && PrcPsionics.Active(w, cl.Class);
        bool psionic = manifest != null || prcPsi;
        // invocations, utterances and mysteries have no slots and no points
        if (!psionic && (PrcKnownLearning.Handles(w, cl.Class) || !CreatureRules.IsSpellCaster(w, cl.Class))) return null;
        bool memorizes = !psionic && CreatureRules.MemorizesSpells(w, cl.Class);

        int level;
        if (manifest != null) level = ForkPsionics.ManifesterLevel(w, c, cl.Class);
        else if (prcPsi) level = PrcPsionics.ManifesterLevel(w, c, cl.Class);
        else
        {
            level = Spells.SpellSlots.ClassCasterLevel(w, c, cl.Class);
            level += PrcCasterLevel.Always(w, c, cl.Class, level).Sum(b => b.Amount);   // as the spellbook shows it
        }

        var slots = new List<Slot>();
        if (!psionic)
            for (int sl = 0; sl < 10; sl++)
            {
                int max = memorizes ? CreatureRules.MemorizedSlotCount(w, c, cl.Class, sl) : CreatureRules.SpellSlots(w, c, cl.Class, sl);
                if (max <= 0) continue;
                int left = sl == 0 && w.UnlimitedCantrips ? max
                    : !memorizes || w.FiveESpellPrep ? CreatureRules.SlotsLeft(w, c, ci, sl)
                    : cl.Memorized[sl].Take(max).Count(m => m.Ready && SpellTable.Exists(w, m.Spell));
                slots.Add(new Slot(sl, max, left));
            }
        // a class that does not cast yet (a paladin before its first slot) has nothing to show
        if (level <= 0 && slots.Count == 0) return null;

        int ability = SpellbookRequests.CastingAbility(w, c, cl.Class, manifest);
        var domainTable = w.Resources.TwoDA("domains");
        var domains = new[] { cl.Domain1, cl.Domain2 }.Concat(ForkVariantEffects.ExtraDomains(w, c, cl.Class))
            .Where(d => d >= 0 && d < domainTable.RowCount).Distinct()
            .Select(d => new Named(d, Text(w, domainTable.GetInt(d, "Name", -1), domainTable.Get(d, "Label")))).ToArray();
        var schools = w.Resources.TwoDA("spellschools");
        string School(int s) => Text(w, schools.GetInt(s, "StringRef", -1), schools.Get(s, "Label"));
        int opposed = cl.School > 0 ? schools.GetInt(cl.School, "Opposition", -1) : -1;
        var barred = cl.School <= 0 ? [] : ForkSchools.ChoseBarred(w, cl) ? cl.Barred.ToArray() : opposed > 0 ? [opposed] : Array.Empty<int>();

        return new Entry(cl.Class, ProgressionRules.ClassName(w, cl.Class), level, ability,
            10 + (ability >= 0 ? CreatureRules.AbilityModifier(w, c, ability) : 0), !memorizes && !psionic,
            slots.ToArray(), domains, cl.School > 0 ? School(cl.School) : "", barred.Select(School).ToArray(),
            manifest != null ? new Points(ForkPsionics.MaxPoints(w, c), ForkPsionics.PointsLeft(w, c))
                : prcPsi ? new Points(PrcPsionics.MaxPoints(w, c), PrcPsionics.Points(c)) : null,
            psionic ? level : 0);
    }

    static string Text(World w, int strref, string fallback) => strref >= 0 ? w.Resources.TlkString(unchecked((uint)strref)) : fallback;

    /// <summary>What of the casting changes without anything else on the sheet changing, for its version token.</summary>
    public static IEnumerable<long> State(World w, Creature c)
    {
        for (int ci = 0; ci < c.Classes.Count; ci++)
        {
            var cl = c.Classes[ci];
            for (int sl = 0; sl < 10; sl++)
            {
                foreach (var m in cl.Memorized[sl]) yield return (long)m.Spell * 2 + (m.Ready ? 1 : 0);
                yield return c.SpellSlotsLeft.TryGetValue((ci, sl), out int left) ? left : -1;
            }
            if (ForkPsionics.BookOf(w, cl.Class) != null) yield return ForkPsionics.PointsLeft(w, c);
            else if (PrcPsionics.Active(w, cl.Class)) yield return PrcPsionics.Points(c);
        }
        yield return w.UnlimitedCantrips ? 1 : 0;
        yield return w.FiveESpellPrep ? 1 : 0;
    }
}
