using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Progression;

/// <summary>
/// A spontaneous caster trading one spell it knows for another of the same level when it gains certain levels (PHB 3.5
/// sorcerer and bard; Complete Adventurer spellthief). classes.2da ForkSpellSwap says when: "first:every:gap" — from which
/// class level, every how many levels after, and how many levels below the highest spell it can cast the traded spell must
/// be (2 when left out). A class that writes the column trades under both rule sets; a sorcerer ("4:2:2") and a bard
/// ("5:3:2") without it trade under the tabletop rules only.
/// </summary>
public static class SpellSwapPlanner
{
    public const string Column = "ForkSpellSwap";

    /// <summary>When the class trades: (first level, every, gap), or null for never.</summary>
    public static (int First, int Every, int Gap)? Rule(World w, int cls)
    {
        string text = w.Resources.TwoDA("classes").Get(cls, Column);
        if (text.Length == 0)
        {
            if (!Combat.ForkClassRules.Pnp(w)) return null;
            text = cls switch { NwRules.ClassSorcerer => "4:2:2", NwRules.ClassBard => "5:3:2", _ => "" };
            if (text.Length == 0) return null;
        }
        var parts = text.Split(':');
        if (!int.TryParse(parts[0], out int first) || first < 1) return null;
        int every = parts.Length > 1 && int.TryParse(parts[1], out int e) ? e : 0;
        int gap = parts.Length > 2 && int.TryParse(parts[2], out int g) ? g : 2;
        return (first, Math.Max(0, every), Math.Max(0, gap));
    }

    /// <summary>Whether reaching this class level lets the class trade a spell.</summary>
    public static bool AtLevel(World w, int cls, int classLevel) =>
        ProgressionRules.HasKnownTable(w, cls) && Rule(w, cls) is { } r
        && (classLevel == r.First || (r.Every > 0 && classLevel > r.First && (classLevel - r.First) % r.Every == 0));

    /// <summary>
    /// Called after the level's new spells are in <paramref name="cc"/> (the planned copy): fills what may be traded and
    /// checks the choice, making the trade in the copy when it is good.
    /// </summary>
    public static void Plan(World w, Creature s, LevelChoice ch, LevelPlan plan, CreatureClass cc)
    {
        int cls = ch.Class;
        bool asked = ch.SpellSwapForget >= 0 || ch.SpellSwapLearn >= 0;
        if (!AtLevel(w, cls, cc.Level) || Rule(w, cls) is not { } rule)
        {
            if (asked) plan.Errors.Add(new("spell-swap", "No spell can be traded at this level."));
            return;
        }
        int casterLevel = Math.Max(cc.Level, CreatureRules.CasterLevel(w, s, cls) - CreatureRules.ClassLevel(s, cls) + cc.Level);
        int max = ProgressionRules.MaxSpellLevel(w, cls, casterLevel) - rule.Gap;
        var fresh = ch.Spells.Values.SelectMany(l => l).ToHashSet();
        for (int lvl = 0; lvl <= Math.Min(max, 9); lvl++)
        {
            var known = cc.KnownSpells[lvl].Where(sp => !fresh.Contains(sp)).ToList();
            if (known.Count == 0) continue;
            var options = CreatureRules.ClassSpellsFor(w, s, cls, lvl).Where(sp => !cc.KnownSpells[lvl].Contains(sp) && ForkSchools.MayLearn(w, s, cls, sp)).ToList();
            if (options.Count == 0) continue;
            plan.SpellSwapKnown[lvl] = known;
            plan.SpellSwapChoices[lvl] = options;
        }
        plan.CanSwapSpell = plan.SpellSwapKnown.Count > 0;
        if (!asked) return;
        if (ch.SpellSwapForget < 0 || ch.SpellSwapLearn < 0) { plan.Errors.Add(new("spell-swap", "Choose both the spell to give up and the spell to learn.")); return; }
        int level = plan.SpellSwapKnown.FirstOrDefault(k => k.Value.Contains(ch.SpellSwapForget), new(-1, new())).Key;
        if (level < 0) { plan.Errors.Add(new("spell-swap", $"{ProgressionRules.SpellName(w, ch.SpellSwapForget)} can't be traded now.")); return; }
        if (!plan.SpellSwapChoices[level].Contains(ch.SpellSwapLearn))
        {
            plan.Errors.Add(new("spell-swap", $"{ProgressionRules.SpellName(w, ch.SpellSwapLearn)} can't be learnt in place of a level {level} spell."));
            return;
        }
        plan.SpellSwapLevel = level;
        cc.KnownSpells[level].Remove(ch.SpellSwapForget);
        cc.KnownSpells[level].Add(ch.SpellSwapLearn);
    }

    /// <summary>Makes the planned trade in the creature.</summary>
    public static void Apply(CreatureClass cc, LevelChoice ch, LevelPlan plan)
    {
        if (plan.SpellSwapLevel < 0) return;
        cc.KnownSpells[plan.SpellSwapLevel].Remove(ch.SpellSwapForget);
        if (!cc.KnownSpells[plan.SpellSwapLevel].Contains(ch.SpellSwapLearn)) cc.KnownSpells[plan.SpellSwapLevel].Add(ch.SpellSwapLearn);
    }
}
