using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 533a: what the undead and acquired templates of the Monster Manual (skeleton, zombie, ghost, lich) need beyond the
/// effects fork_template already puts on a creature. More columns of fork_template.2da (tabletop rules only):
/// <list type="bullet">
/// <item>SetAbility ("Con:none;Int:none;Wis:10;Cha:1"): an ability the creature has none of ("none": it counts as 10, a modifier
/// of 0, and nothing adds to it) or has the one value of (Wis 10, Cha 1; effects still add to that value). Where more templates
/// say, the later one counts.</item>
/// <item>SkillMod ("Hide:8;Listen:8"; a skills.2da row or Label): a bonus (or, negative, a penalty) to skills, an effect that goes
/// with the template. NoSkills 1: the creature's skill ranks all count as 0 (untrained checks still work: the ability modifier is
/// there).</item>
/// <item>NatACBySize ("1=0;2=1;3=2;4=2;5=3;6=6;7=10": a size number, the creature size 1 tiny or smaller to 7 colossal, and the
/// natural armour from that size up to the next entry): added to NatAC, and follows the creature when its size changes.</item>
/// <item>HitDie (12): the die of every Hit Die the creature takes from then on, a player's included (its level planner and the legal-character
/// check read it): a level of a d6 class gives a d12. For a creature that isn't a player's it is done at once, for all its Hit Dice:
/// HDDrop 1 takes away the Hit Dice of its levels in player classes (at least one is left; the Hit Dice of its monster classes
/// stay), HDMult (2 for the zombie) multiplies what is left, and the hit points are worked out again from d12 (the expected
/// roll as the planner gives it: a whole die up to the level MIN_LEVEL_FOR_MAX_HP, then the middle); what it had is kept and put back
/// when the template goes. Base attack bonus and saves are the classes' own: the book's (half the Hit Dice; a third, a third, half
/// and 2) come from a monster class in classes.2da that RacialClass/RacialHD give.</item>
/// <item>FeatsReplace 1: the creature loses all its feats and has only those the template's Feats gives; they are given back when the
/// template goes.</item>
/// <item>SingleAction 1 (the zombie): one move or one standard action a round, never both: a round's swings are one and the
/// turn-based action economy refuses a second kind. A charge (a full-round action) still lets it move and attack.</item>
/// </list>
/// </summary>
public sealed partial class ForkTemplates
{
    /// <summary>Creature local ints the sums of the templates' columns are kept in (<see cref="Sync"/>): <see cref="AbilityLocals"/> per ability (-1 none, else the value), <see cref="NoSkillsLocal"/>, <see cref="SingleActionLocal"/>.</summary>
    public const string NoSkillsLocal = "OW_TEMPLATE_NOSKILLS", SingleActionLocal = "OW_TEMPLATE_SINGLE", AbilityPrefix = "OW_TEMPLATE_ABIL_";
    public static readonly string[] AbilityLocals = Enumerable.Range(0, 6).Select(a => AbilityPrefix + a).ToArray();
    /// <summary>Creature local string: the feats a FeatsReplace template took away (";"), by label. Local ints: how its Hit Dice were before (classes ";"), and its base hit points.</summary>
    const string LostFeatsPrefix = "OW_TEMPLATE_LOST_", HdClassesPrefix = "OW_TEMPLATE_HDC_", HdHitPointsPrefix = "OW_TEMPLATE_HDP_";
    static readonly string[] AbilityNames = ["Str", "Dex", "Con", "Int", "Wis", "Cha"];

    // ------------------------------------------------------------------ what the sheet reads

    /// <summary>A template says the creature has no such ability score (-1) or only this one (a value above 0); null for neither.</summary>
    public static int? AbilityOverride(Creature c, int ability) =>
        (uint)ability < 6 && c.Locals.Ints.Count > 0 && c.Locals.Ints.TryGetValue(AbilityLocals[ability], out int v) && v != 0 ? v : null;

    /// <summary>Whether a template takes the creature's skill ranks away.</summary>
    public static bool NoSkills(Creature c) => c.Locals.Ints.Count > 0 && c.Locals.Ints.GetValueOrDefault(NoSkillsLocal) != 0;

    /// <summary>Whether a template leaves the creature one move or one standard action a round.</summary>
    public static bool SingleAction(Creature c) => c.Locals.Ints.Count > 0 && c.Locals.Ints.GetValueOrDefault(SingleActionLocal) != 0;

    /// <summary>The die the creature's templates make of every new Hit Die (HitDie), or 0.</summary>
    public static int HitDieOver(World w, Creature c)
    {
        if (!c.Locals.Strings.ContainsKey(ListLocal) || !On(w)) return 0;
        int die = 0;
        foreach (var label in Of(c))
            if (Row(w, label) is >= 0 and var row) die = Math.Max(die, Int(w, row, "HitDie"));
        return die;
    }

    /// <summary>The value a size map ("1=0;2=1;3=2") gives for a size: the entry of the biggest size up to it; 0 when none is.</summary>
    public static int BySize(string cell, int size)
    {
        int value = 0, at = int.MinValue;
        foreach (var part in List(cell))
        {
            int eq = part.IndexOf('=');
            if (eq <= 0 || !int.TryParse(part[..eq], out int from) || !int.TryParse(part[(eq + 1)..], out int v)) continue;
            if (from <= size && from >= at) { value = v; at = from; }
        }
        return value;
    }

    /// <summary>A skill's row from a skills.2da row number or Label (blanks and underscores ignored, any case); -1 when there is none.</summary>
    static int SkillRow(World w, string name)
    {
        if (int.TryParse(name, out int row)) return row;
        var t = w.Resources.TwoDA("skills");
        string Plain(string s) => s.Replace("_", "").Replace(" ", "").ToLowerInvariant();
        string want = Plain(name);
        for (int r = 0; r < t.RowCount; r++)
            if (Plain(t.Get(r, "Label")) == want) return r;
        return -1;
    }

    /// <summary>The skill bonuses and penalties a row's SkillMod names, as (skill row, amount).</summary>
    static IEnumerable<(int Skill, int Amount)> SkillMods(World w, int row)
    {
        foreach (var pair in List(Cell(w, row, "SkillMod")))
        {
            var parts = pair.Split(':', StringSplitOptions.TrimEntries);
            if (parts.Length == 2 && int.TryParse(parts[1], out int amount) && amount != 0 && SkillRow(w, parts[0]) is >= 0 and var skill)
                yield return (skill, amount);
        }
    }

    // ------------------------------------------------------------------ keeping the sums

    /// <summary>
    /// Puts the creature's locals right with what its templates say now (SetAbility, NoSkills, SingleAction): called as one
    /// goes on or off and every few seconds with the effects. Hit points follow an ability that changed.
    /// </summary>
    public static void Sync(World w, Creature c)
    {
        var abilities = new int[6];
        bool noSkills = false, single = false;
        foreach (var label in Of(c))
        {
            if (Row(w, label) is not (>= 0 and var row)) continue;
            foreach (var pair in List(Cell(w, row, "SetAbility")))
            {
                var parts = pair.Split(':', StringSplitOptions.TrimEntries);
                int a = parts.Length == 2 ? Array.FindIndex(AbilityNames, n => string.Equals(n, parts[0], StringComparison.OrdinalIgnoreCase)) : -1;
                if (a < 0) continue;
                if (string.Equals(parts[1], "none", StringComparison.OrdinalIgnoreCase)) abilities[a] = -1;
                else if (int.TryParse(parts[1], out int value) && value > 0) abilities[a] = value;
            }
            if (Int(w, row, "NoSkills") == 1) noSkills = true;
            if (Int(w, row, "SingleAction") == 1) single = true;
        }
        bool changed = false;
        for (int a = 0; a < 6; a++) changed |= Put(c, AbilityLocals[a], abilities[a]);
        Put(c, NoSkillsLocal, noSkills ? 1 : 0);
        Put(c, SingleActionLocal, single ? 1 : 0);
        if (changed) CreatureRules.SyncHitPoints(w, c);
    }

    /// <summary>Sets a creature local int (0 takes it away); true when that changed anything.</summary>
    static bool Put(Creature c, string name, int value)
    {
        int now = c.Locals.Ints.GetValueOrDefault(name);
        if (now == value) return false;
        if (value == 0) ForgetInt(c, name); else SetInt(c, name, value);
        return true;
    }

    // ------------------------------------------------------------------ feats

    /// <summary>FeatsReplace: the feats the creature has that the row's own Feats doesn't give are taken away, and remembered.</summary>
    static void ReplaceFeats(World w, Creature c, string label, int row)
    {
        string key = LostFeatsPrefix + label.ToUpperInvariant();
        if (Int(w, row, "FeatsReplace") != 1 || c.Locals.Strings.ContainsKey(key)) return;
        var keep = List(Cell(w, row, "Feats")).Select(s => int.TryParse(s, out int f) ? f : -1).ToHashSet();
        var lost = c.Feats.Where(f => !keep.Contains(f)).Distinct().ToList();
        if (lost.Count == 0) return;
        c.Feats.RemoveAll(f => !keep.Contains(f));
        SetString(c, key, string.Join(';', lost));
    }

    /// <summary>What <see cref="ReplaceFeats"/> took away comes back (the ones the creature has again are not doubled).</summary>
    static void RestoreFeats(Creature c, string label)
    {
        string key = LostFeatsPrefix + label.ToUpperInvariant();
        foreach (var s in List(c.Locals.Strings.GetValueOrDefault(key) ?? ""))
            if (int.TryParse(s, out int feat) && !c.Feats.Contains(feat)) c.Feats.Add(feat);
        Forget(c, key);
    }

    // ------------------------------------------------------------------ Hit Dice of a creature that isn't a player's

    /// <summary>
    /// HitDie, HDDrop and HDMult for a creature that isn't a player's (a player's levels were chosen; only its new ones take the
    /// die, <see cref="HitDieOver"/>): done once, remembered so <see cref="RestoreHitDice"/> can put it back.
    /// </summary>
    static void RebuildHitDice(World w, Creature c, string label, int row)
    {
        int die = Int(w, row, "HitDie");
        string key = HdClassesPrefix + label.ToUpperInvariant();
        if (c.IsPC || die <= 0 || c.Locals.Strings.ContainsKey(key)) return;
        CreatureRules.EnsureInit(w, c);
        if (c.Classes.Count == 0) return;
        SetString(c, key, string.Join(';', c.Classes.Select(x => x.Class + ":" + x.Level)));
        SetInt(c, HdHitPointsPrefix + label.ToUpperInvariant(), c.BaseHitPoints);

        if (Int(w, row, "HDDrop") == 1)
        {
            // The levels of player classes go; the monster classes' (the creature's own Hit Dice) stay. One is always left.
            bool racial = c.Classes.Any(x => !ProgressionRules.IsPlayerClass(w, x.Class));
            var keepOne = racial ? null : c.Classes.OrderByDescending(x => x.Level).First();
            foreach (var cc in c.Classes.Where(x => ProgressionRules.IsPlayerClass(w, x.Class)).ToList())
            {
                if (cc == keepOne) cc.Level = 1;
                else c.Classes.Remove(cc);
            }
        }
        int mult = Math.Max(1, Int(w, row, "HDMult"));
        if (mult > 1)
        {
            // The Hit Dice that are left, times mult, are all of the class with most of them (a monster's own first).
            var most = c.Classes.OrderByDescending(x => !ProgressionRules.IsPlayerClass(w, x.Class)).ThenByDescending(x => x.Level).First();
            most.Level += c.TotalLevel * (mult - 1);
        }
        int hp = 0;
        for (int i = 1; i <= c.TotalLevel; i++) hp += LevelApplier.ExpectedHitPoints(w, i, die);
        c.BaseHitPoints = hp;
        CreatureRules.SyncHitPoints(w, c);
        w.MarkChanged(c);
    }

    /// <summary>Puts the Hit Dice and base hit points back that <see cref="RebuildHitDice"/> changed.</summary>
    static void RestoreHitDice(World w, Creature c, string label)
    {
        string key = HdClassesPrefix + label.ToUpperInvariant(), hpKey = HdHitPointsPrefix + label.ToUpperInvariant();
        if (!c.Locals.Strings.TryGetValue(key, out var saved)) return;
        var was = new Dictionary<int, int>();
        foreach (var pair in List(saved))
        {
            var parts = pair.Split(':');
            if (parts.Length == 2 && int.TryParse(parts[0], out int cls) && int.TryParse(parts[1], out int level)) was[cls] = level;
        }
        foreach (var (cls, level) in was)
        {
            var cc = c.Classes.FirstOrDefault(x => x.Class == cls);
            if (cc == null) c.Classes.Add(new CreatureClass { Class = cls, Level = level });
            else cc.Level = level;
        }
        if (c.Locals.Ints.TryGetValue(hpKey, out int hp)) c.BaseHitPoints = hp;
        Forget(c, key);
        ForgetInt(c, hpKey);
        CreatureRules.SyncHitPoints(w, c);
        w.MarkChanged(c);
    }
}
