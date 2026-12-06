using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Class feats described in tables rather than in code (a fork addition; first made for the loremaster's secrets, Dungeon
/// Master's Guide 191-192). A module without the tables is unaffected.
/// </summary>
public static class ForkFeatTables
{
    public const string HitPoints = "HP", Fortitude = "FORT", Reflex = "REF", Will = "WILL", Attack = "ATTACK", Dodge = "DODGE";

    /// <summary>The loremaster's Instant Mastery: the feat, the local its script leaves (skill + 1), and the ranks it gives.</summary>
    const int FeatInstantMastery = 27220, MasteryRanks = 4;
    const string MasteryLocal = "ZH_LM_SKILL";

    /// <summary>Ranks of a skill that no level bought and are still lawful.</summary>
    public static int InstantMastery(Creature c, int skill) =>
        c.Feats.Contains(FeatInstantMastery) && c.Locals.Ints.GetValueOrDefault(MasteryLocal) == skill + 1 ? MasteryRanks : 0;

    static bool Has(World w, Creature c, int feat) => feat >= 0 && CreatureRules.HasFeat(w, c, feat, ignoreUses: true);

    /// <summary>
    /// fork_feat_hp.2da (Feat, PerLevel, Class; request 393, E82), tabletop rules only: hit points a feat gives for each level, of
    /// the class named (a classes.2da row; blank = every level). Amounts of all the feats the creature has add up; Toughness's
    /// fixed +3 is not this.
    /// </summary>
    public static int HitPointsPerLevel(World w, Creature c)
    {
        if (!Combat.ForkClassRules.Pnp(w)) return 0;
        var t = w.Resources.TwoDA("fork_feat_hp");
        int sum = 0;
        for (int i = 0; i < t.RowCount; i++)
        {
            if (!Has(w, c, t.GetInt(i, "Feat", -1))) continue;
            int cls = t.GetInt(i, "Class", -1);
            sum += t.GetInt(i, "PerLevel", 0) * (cls >= 0 ? CreatureRules.ClassLevel(c, cls) : c.TotalLevel);
        }
        return sum;
    }

    /// <summary>fork_featbonus.2da (Feat, Kind, Amount): flat bonuses of feats; different feats add up.</summary>
    public static int Bonus(World w, Creature c, string kind)
    {
        var t = w.Resources.TwoDA("fork_featbonus");
        int bonus = 0;
        for (int i = 0; i < t.RowCount; i++)
            if (t.Get(i, "Kind").Equals(kind, StringComparison.OrdinalIgnoreCase) && Has(w, c, t.GetInt(i, "Feat", -1))) bonus += t.GetInt(i, "Amount");
        return bonus;
    }

    /// <summary>
    /// fork_feat_ability.2da (Feat, Ability, Amount; request 377), tabletop rules only: a feat that raises an ability score for
    /// good, as the stored score does (the kobold warrior's Con +2). Ability is a name (Str Dex Con Int Wis Cha) or 0-5; the
    /// amounts of all the feats the creature owns add up; the feats are read from the creature's list, not the uses left.
    /// </summary>
    public static int AbilityGrowth(World w, Creature c, int ability)
    {
        if (!Combat.ForkClassRules.Pnp(w)) return 0;
        var t = w.Resources.TwoDA("fork_feat_ability");
        int sum = 0;
        for (int i = 0; i < t.RowCount; i++)
        {
            if (!c.Feats.Contains(t.GetInt(i, "Feat", -1))) continue;
            string a = t.Get(i, "Ability").Trim();
            int which = int.TryParse(a, out int n) ? n : NwRules.AbilityFromLabel(a);
            if (which == ability) sum += t.GetInt(i, "Amount");
        }
        return sum;
    }

    /// <summary>
    /// fork_feat_hit.2da (Feat, BaseItems, Bonus, Focus; request 377), tabletop rules only: the attack bonus a feat gives with
    /// weapons of these baseitems.2da rows (a list split by ';'), as Weapon Focus's own. Focus 1: the feat also counts as Weapon
    /// Focus for them, where another feat or a class asks for it (<see cref="StandsFor"/>), not for the attack bonus again.
    /// </summary>
    public static int WeaponHit(World w, Creature c, int baseItem)
    {
        if (!Combat.ForkClassRules.Pnp(w)) return 0;
        var t = w.Resources.TwoDA("fork_feat_hit");
        int sum = 0;
        for (int i = 0; i < t.RowCount; i++)
            if (c.Feats.Contains(t.GetInt(i, "Feat", -1)) && Items(t.Get(i, "BaseItems")).Contains(baseItem)) sum += t.GetInt(i, "Bonus");
        return sum;
    }

    /// <summary>Whether a feat of fork_feat_hit with Focus 1, which <paramref name="have"/> holds, counts as <paramref name="feat"/> (a Weapon Focus feat of its weapons).</summary>
    public static bool StandsFor(World w, ICollection<int> have, int feat)
    {
        if (!Combat.ForkClassRules.Pnp(w)) return false;
        var t = w.Resources.TwoDA("fork_feat_hit");
        if (t.RowCount == 0) return false;
        var items = w.Resources.TwoDA("baseitems");
        for (int i = 0; i < t.RowCount; i++)
        {
            if (t.GetInt(i, "Focus", 0) != 1 || !have.Contains(t.GetInt(i, "Feat", -1))) continue;
            foreach (int item in Items(t.Get(i, "BaseItems")))
                if (item >= 0 && item < items.RowCount && items.GetInt(item, "WeaponFocusFeat", -1) == feat) return true;
        }
        return false;
    }

    static IEnumerable<int> Items(string list) =>
        list.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(x => int.TryParse(x, out int n) ? n : -1);

    /// <summary>
    /// fork_feat_skill.2da (Feat, Skill, Amount; request 378), tabletop rules only: a feat that adds to a skill's total, as an
    /// untyped bonus (the kobold rogue's +2 Search, the bard's +5 Knowledge). Skill is a skills.2da row or its Label; the amounts
    /// of all the feats the creature owns add up, and a skill the creature has no ranks to use stays unusable (the rank sum counts).
    /// </summary>
    public static int SkillBonus(World w, Creature c, int skill) => SkillBonus(w, c, skill, null, versusRows: false);

    /// <summary>
    /// Request 416 (5): the rows of fork_feat_skill that name an opponent in their Versus column (<c>Race:row</c>, <c>Appearance:row</c> or <c>Subtype:name</c>;
    /// the opponent counts as that, as an animal companion's horse does), for a check made against <paramref name="versus"/> (Handle Animal against a horse).
    /// Not in the plain rank. Zero when there is no opponent or it is not that kind.
    /// </summary>
    public static int SkillVersus(World w, Creature c, int skill, GameObject? versus) =>
        versus is Creature && versus != c ? SkillBonus(w, c, skill, versus, versusRows: true) : 0;

    static int SkillBonus(World w, Creature c, int skill, GameObject? versus, bool versusRows)
    {
        if (!Combat.ForkClassRules.Pnp(w)) return 0;
        var t = w.Resources.TwoDA("fork_feat_skill");
        if (t.RowCount == 0) return 0;
        var skills = w.Resources.TwoDA("skills");
        int sum = 0;
        for (int i = 0; i < t.RowCount; i++)
        {
            if (!c.Feats.Contains(t.GetInt(i, "Feat", -1))) continue;
            string which = t.Get(i, "Skill").Trim();
            if (!(int.TryParse(which, out int row) ? row == skill : skills.Get(skill, "Label").Equals(which, StringComparison.OrdinalIgnoreCase))) continue;
            string against = t.Get(i, "Versus").Trim();
            if ((against.Length > 0 && against != "****") != versusRows) continue;     // rows with an opponent count only against one
            if (versusRows && !IsKind(w, versus as Creature, against)) continue;
            if (t.Get(i, "Cond") is { Length: > 0 } cond && !ForkBonuses.Holds(w, c, cond)) continue;
            sum += t.GetInt(i, "Amount");
        }
        return sum;
    }

    static bool IsKind(World w, Creature? other, string spec)
    {
        if (other == null) return false;
        var p = spec.Split(':', 2, StringSplitOptions.TrimEntries);
        if (p.Length != 2) return false;
        return p[0].ToLowerInvariant() switch
        {
            "race" => int.TryParse(p[1], out int race) && other.CountsAsRace(race),
            "appearance" => int.TryParse(p[1], out int look) && other.AppearanceType == look,
            "subtype" => ForkRaceGaps.HasSubtype(w, other, p[1]),
            _ => false,
        };
    }

    /// <summary>
    /// fork_feat_speed.2da (Feat, Kind, Feet; request 378), tabletop rules only: feet a feat adds to a movement action of that
    /// Kind (Withdraw, Run, Charge ...: a word the action's own code asks for). The amounts of all the feats the creature owns add up.
    /// </summary>
    public static int SpeedBonus(World w, Creature c, string kind)
    {
        if (!Combat.ForkClassRules.Pnp(w)) return 0;
        var t = w.Resources.TwoDA("fork_feat_speed");
        int sum = 0;
        for (int i = 0; i < t.RowCount; i++)
            if (t.Get(i, "Kind").Trim().Equals(kind, StringComparison.OrdinalIgnoreCase) && c.Feats.Contains(t.GetInt(i, "Feat", -1))) sum += t.GetInt(i, "Feet");
        return sum;
    }

    /// <summary>FeatSpeedBonus (push the creature, the kind; pops the feet).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "FeatSpeedBonus")]
    static void SpeedCall(Nwnx.NwnxCall n)
    {
        string kind = n.PopString();
        n.Push(n.PopObject<Creature>() is { } c ? SpeedBonus(n.World, c, kind) : 0);
    }

    /// <summary>fork_extrafeat.2da (Feat): taking this feat at a level gives a general feat to choose at the same level.</summary>
    public static int ExtraFeats(World w, IEnumerable<int> chosen)
    {
        var t = w.Resources.TwoDA("fork_extrafeat");
        if (t.RowCount == 0) return 0;
        var picks = chosen.ToHashSet();
        return Enumerable.Range(0, t.RowCount).Count(i => picks.Contains(t.GetInt(i, "Feat", -1)));
    }

    /// <summary>
    /// fork_slotfeat.2da (Feat, Level): one more spell slot of that level, as a high ability score gives it, so for a class
    /// that has the spell level and the ability for it. The book gives one slot: the class with the highest caster level gets it.
    /// </summary>
    public static int BonusSlots(World w, Creature c, int cls, int level)
    {
        var t = w.Resources.TwoDA("fork_slotfeat");
        int slots = 0;
        for (int i = 0; i < t.RowCount; i++)
            if (t.GetInt(i, "Level", -1) == level && Has(w, c, t.GetInt(i, "Feat", -1))) slots++;
        return slots > 0 && SlotClass(w, c, level) == cls ? slots : 0;
    }

    static int SlotClass(World w, Creature c, int level)
    {
        int best = -1, bestLevel = 0;
        foreach (var cc in c.Classes)
        {
            if (!CreatureRules.IsSpellCaster(w, cc.Class) || !HasSpellLevel(w, c, cc.Class, level)) continue;
            int caster = CreatureRules.CasterLevel(w, c, cc.Class);
            if (caster > bestLevel) (best, bestLevel) = (cc.Class, caster);
        }
        return best;
    }

    /// <summary>The class's spell table has the spell level now (a 0 counts) and the casting ability is high enough for it.</summary>
    static bool HasSpellLevel(World w, Creature c, int cls, int level)
    {
        var table = CreatureRules.ClassTable(w, cls, "SpellGainTable");
        int row = Math.Min(CreatureRules.CasterLevel(w, c, cls), table.RowCount) - 1;
        if (row < 0 || !int.TryParse(table.Get(row, $"SpellLevel{level}"), out _)) return false;
        int ability = PrcCastingAbility.Required(w, c, cls);
        return ability < 0 || CreatureRules.AbilityScore(w, c, ability) >= 10 + level;
    }

    /// <summary>
    /// The different spells of a school the creature can cast, and the highest level among them: the spells known or in the
    /// spellbook, or the whole class list for a class that prepares from it, of each level it has slots for. Other classes'
    /// copies of a spell (the same name) count once, and so do the parts of a spell's menu.
    /// </summary>
    public static (int Count, int Highest) SchoolSpells(World w, Creature c, int school)
    {
        var spells = w.Resources.TwoDA("spells");
        var names = new HashSet<string>();
        int highest = -1;
        foreach (var cc in c.Classes)
        {
            if (!CreatureRules.IsSpellCaster(w, cc.Class)) continue;
            bool knows = ProgressionRules.HasKnownTable(w, cc.Class) || ProgressionRules.HasSpellbook(w, cc.Class);
            for (int level = 0; level <= 9; level++)
            {
                if (CreatureRules.SpellSlots(w, c, cc.Class, level) <= 0 && !(level == 0 && HasSpellLevel(w, c, cc.Class, 0))) continue;
                IEnumerable<int> list = knows ? cc.KnownSpells[level] : CreatureRules.ClassSpellsFor(w, c, cc.Class, level, cc.School);
                foreach (int spell in list)
                {
                    if (!SpellTable.Exists(w, spell) || SpellTable.School(w, spell) != school || spells.GetInt(spell, "Master", -1) >= 0) continue;
                    if (!ForkSchools.MayCast(w, c, cc.Class, spell)) continue;
                    names.Add(spells.Get(spell, "Name") is { Length: > 0 } name ? name : $"#{spell}");
                    highest = Math.Max(highest, level);
                }
            }
        }
        return (names.Count, highest);
    }
}
