using System.Text.Json;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Progression;

/// <summary>
/// Spells a player is owed without taking a level. An earlier version emptied the known spells of a class that
/// learns from a known table (bard, sorcerer) when the spellbook opened, and saves kept the empty list; a
/// character at its last level has no level-up left to pick them again. "spell-relearn-data" answers
/// "spell-relearn-plan" (the level-up plan's shape, so the same spell step shows it) for the first class that is
/// owed spells, and "spell-relearn-apply" learns the picks. The server offers it once per character
/// ("spell-relearn-offer") after the player is in the game.
/// </summary>
public static class SpellRelearn
{
    /// <summary>What the class is owed: per spell level, the table's count at its level less what it knows.</summary>
    public static SpellPick? Owed(World w, Creature c, CreatureClass cc)
    {
        int cls = cc.Class;
        // Invocations, utterances, mysteries still owed (a new character's first level, or missed): the level-up's own pick.
        if (PrcKnownLearning.Handles(w, cls))
        {
            var known = new LevelPlan { Class = cls };
            return ProgressionRules.PlanPrcKnown(w, c, c, new LevelChoice { Class = cls }, known, swap: false) ? known.Spells[0] : null;
        }
        if (!ProgressionRules.HasKnownTable(w, cls) || !CreatureRules.IsSpellCaster(w, cls)) return null;
        if (ManeuverLearning.Applies(w, cls) || ForkPsionics.IsManifester(w, cls)) return null;
        var pick = new SpellPick { Class = cls };
        for (int lvl = 0; lvl < 10; lvl++)
        {
            int need = ProgressionRules.KnownCount(w, cls, KnownAt(w, c, cc), lvl, c) - cc.KnownSpells[lvl].Count;
            if (need <= 0) continue;
            var options = CreatureRules.ClassSpellsFor(w, c, cls, lvl)
                .Where(sp => !cc.KnownSpells[lvl].Contains(sp) && ForkSchools.MayLearn(w, c, cls, sp)).ToList();
            if (options.Count == 0) continue;
            pick.PerLevel[lvl] = Math.Min(need, options.Count);
            pick.Choices[lvl] = options;
        }
        return pick.PerLevel.Count > 0 ? pick : null;
    }

    /// <summary>The level the known-spells table is read at: the class level, but a pure dragon's racial row counts Hit Dice, so it uses its age's caster level.</summary>
    static int KnownAt(World w, Creature c, CreatureClass cc) =>
        cc.Class == ForkExtraCasterLevels.DragonRow ? CreatureRules.CasterLevel(w, c, cc.Class)
        : ForkRaceCast.Levels(w, c, cc.Class) > 0 ? CreatureRules.KnownSpellLevel(w, c, cc.Class) : cc.Level;

    /// <summary>The first class of the character that is owed spells (-1: none).</summary>
    public static int OwedClass(World w, Creature c) =>
        c.Classes.FirstOrDefault(cc => Owed(w, c, cc) != null)?.Class ?? -1;

    /// <summary>The picks for a class and every rule the chosen spells break (all of what is owed must be chosen).</summary>
    public static LevelPlan Plan(World w, Creature c, int cls, Dictionary<int, List<int>> spells)
    {
        var plan = new LevelPlan { Class = cls };
        var cc = c.Classes.FirstOrDefault(k => k.Class == cls);
        if (cc == null || Owed(w, c, cc) is not { } pick)
        {
            plan.Errors.Add(new("class", "No spells are owed to this class."));
            return plan;
        }
        plan.NewCharacterLevel = c.TotalLevel;
        plan.NewClassLevel = cc.Level;
        if (pick.PrcKnown != null)
        {
            ProgressionRules.PlanPrcKnown(w, c, c, new LevelChoice { Class = cls, Spells = spells }, plan, swap: false);
            return plan;
        }
        plan.Spells.Add(pick);
        var seen = new HashSet<int>();
        foreach (var (lvl, list) in spells)
        {
            var options = pick.Choices.GetValueOrDefault(lvl) ?? new List<int>();
            foreach (var sp in list)
            {
                if (!seen.Add(sp)) { plan.Errors.Add(new("spells", $"{ProgressionRules.SpellName(w, sp)} chosen twice.")); continue; }
                if (!options.Contains(sp)) plan.Errors.Add(new("spells", $"{ProgressionRules.SpellName(w, sp)} can't be learnt as a level {lvl} spell now."));
            }
            if (list.Count > pick.PerLevel.GetValueOrDefault(lvl))
                plan.Errors.Add(new("spells", $"Too many level {lvl} spells: {pick.PerLevel.GetValueOrDefault(lvl)} can be learnt."));
        }
        foreach (var (lvl, n) in pick.PerLevel)
        {
            int chosen = spells.GetValueOrDefault(lvl)?.Count ?? 0;
            if (chosen < n) plan.Errors.Add(new("spells", $"Choose {n - chosen} more level {lvl} spell(s)."));
        }
        return plan;
    }

    /// <summary>The first spells on the class list for everything owed (the Recommended button).</summary>
    public static Dictionary<int, List<int>> Recommended(World w, Creature c, int cls)
    {
        var cc = c.Classes.FirstOrDefault(k => k.Class == cls);
        var result = new Dictionary<int, List<int>>();
        if (cc == null || Owed(w, c, cc) is not { } pick) return result;
        if (pick.PrcKnown != null && PrcKnownLearning.Offer(w, c, c, cls) is { } offer)
        {
            // The highest first, each kept only if all chosen still fit (grades, lexicons, mystery tiers).
            var chosen = new List<int>();
            foreach (var p in offer.Choices.OrderByDescending(p => p.Level))
                if (chosen.Count < offer.Count && PrcKnownLearning.Fit(offer, [.. chosen, p.Spell]) != null) chosen.Add(p.Spell);
            foreach (var p in offer.Choices.Where(p => chosen.Contains(p.Spell)))
                (result.TryGetValue(pick.PerLevel.Count > 0 ? p.Group : p.Level, out var l) ? l : result[pick.PerLevel.Count > 0 ? p.Group : p.Level] = []).Add(p.Spell);
            return result;
        }
        foreach (var (lvl, n) in pick.PerLevel) result[lvl] = pick.Choices[lvl].Take(n).ToList();
        return result;
    }

    /// <summary>Learns the chosen spells. Returns the broken rules (empty on success).</summary>
    public static List<RuleError> Learn(World w, Creature c, int cls, Dictionary<int, List<int>> spells)
    {
        var plan = Plan(w, c, cls, spells);
        if (!plan.Ok) return plan.Errors;
        if (PrcKnownLearning.Handles(w, cls))
        {
            if (!PrcKnownLearning.Learn(w, c, cls, spells.Values.SelectMany(l => l).ToList()))
                return [new RuleError("spells", "These can't be learnt now.")];
            PrcKnownLearning.OfferPathBonus(w, c);
            return [];
        }
        var cc = c.Classes.First(k => k.Class == cls);
        foreach (var (lvl, list) in spells)
            foreach (var sp in list)
                if (!cc.KnownSpells[lvl].Contains(sp)) cc.KnownSpells[lvl].Add(sp);
        return new List<RuleError>();
    }

    /// <summary>Asks for the window again ({class}, or the first class owed): the book's "Learn…" of invocations and the like.</summary>
    [ClientRequest("spell-relearn-ask")]
    static void Ask(Request r)
    {
        var (w, c) = (r.World, r.Player);
        int cls = r.Int("class", -1);
        if (cls < 0 || c.Classes.FirstOrDefault(k => k.Class == cls) is not { } cc || Owed(w, c, cc) == null) cls = OwedClass(w, c);
        if (cls >= 0) w.Output?.Notify("spell-relearn-offer", c, new { @class = cls }, c);
    }

    [ClientRequest("spell-relearn-data")]
    static void Data(Request r)
    {
        var (w, c) = (r.World, r.Player);
        var ch = r.Element("choice") is { ValueKind: JsonValueKind.Object } json ? LevelChoice.FromJson(json) : new LevelChoice();
        int cls = ch.Class >= 0 ? ch.Class : OwedClass(w, c);
        LevelChoice? auto = null;
        if (r.Bool("auto")) ch = auto = new LevelChoice { Class = cls, Spells = Recommended(w, c, cls) };
        w.Output?.Notify("spell-relearn-plan", c, ChargenData.Plan(w, Plan(w, c, cls, ch.Spells), auto), c);
    }

    [ClientRequest("spell-relearn-apply")]
    static void Apply(Request r)
    {
        var (w, c) = (r.World, r.Player);
        var ch = r.Element("choice") is { ValueKind: JsonValueKind.Object } json ? LevelChoice.FromJson(json) : new LevelChoice();
        var errors = Learn(w, c, ch.Class, ch.Spells);
        w.Output?.Notify("spell-relearn-result", c, new
        {
            ok = errors.Count == 0,
            errors = errors.Select(e => new { code = e.Code, message = e.Message }).ToArray(),
            // Another class of the character may be owed spells too: the window asks again.
            more = errors.Count == 0 && OwedClass(w, c) >= 0,
        }, c);
        if (errors.Count == 0) w.Output?.Notify("character-sheet", c, CharacterRequests.Sheet(w, c), c);
    }

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Creature, object> Offered = new();

    /// <summary>Tells the player's client, once per character, that spells are owed (it opens the window).</summary>
    public static void Offer(World w, Creature pc)
    {
        if (!pc.IsPC || Offered.TryGetValue(pc, out _)) return;
        Offered.Add(pc, new object());
        // What PRC keeps in its own arrays counts as known.
        PrcSpellLists.RefreshKnown(w, pc);
        if (OwedClass(w, pc) >= 0) w.Output?.Notify("spell-relearn-offer", pc, new { @class = OwedClass(w, pc) }, pc);
    }
}
