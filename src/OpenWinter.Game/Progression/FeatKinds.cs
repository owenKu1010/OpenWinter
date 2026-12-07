using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Progression;

/// <summary>
/// The kind of a feat for the level-up feat list's folding groups and tabs. feat.2da has only TOOLSCATEGORIES (combat, defence,
/// magic, class and racial, other: and over half of the module's feats leave it empty), so the name, the label, the spell and the
/// class that grants it decide; the first match wins in the order of <see cref="Of"/>:
/// tool, epic, meta (metamagic), incarnum, psionic, divine, craft, armor, weapon, resist, skill, enemy (favoured enemy), cast,
/// shape, spell (spell-like abilities), "class:N" (a feat of class N's table), then TOOLSCATEGORIES (combat, defense, cast,
/// class), and "other" for what is left. The client's tabs fold "class:N" into "class" and show each class as a group.
/// </summary>
public static class FeatKinds
{
    public const string Meta = "meta", Divine = "divine", Incarnum = "incarnum", Psionic = "psionic", Epic = "epic", Tool = "tool", Craft = "craft",
        Armor = "armor", Weapon = "weapon", Resist = "resist", Skill = "skill", Enemy = "enemy", Cast = "cast", Shape = "shape", Spell = "spell",
        Combat = "combat", Defense = "defense", Class = "class", Other = "other", Breath = "breath";

    /// <summary>
    /// The breath weapon tab (user 12-07): the metabreath feats of the Draconomicon, the breath feats of Races of the Dragon,
    /// and the true dragons' own breath and its energy swap. By label, so feats added later under these names land here too.
    /// </summary>
    static readonly Regex BreathLabel = new(
        "^(Clinging|Lingering|Enlarge|Heighten|Maximize|Recover|Shape|Spreading|Extend_?Spreading|Tempest|Split|Quicken)_?Breath$" +
        "|^(Entangling_Exhalation|Exhaled_Barrier|Exhaled_Immunity|Extra_Exhalation(_\\d+)?|Furious_Inhalation|ZH_DragonBreath|ZH_BreathSubst)$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    static readonly Regex MetaLabel = new("metamagic|empower|maximi[sz]e|quicken|extend|silent|still ?spell|enlarge|widen|persistent|heighten|energy ?sub",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static readonly Regex DivineLabel = new("divine|turn(?!ing out)|domain|_dom_|cleric", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static readonly Regex IncarnumLabel = new("incarn|soulmeld|meld|essentia", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static readonly Regex PsionicLabel = new("psi(?!c?e)|psionic|manifest", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static readonly Regex CraftLabel = new("craft|scribe|brew|forge", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static readonly Regex EpicLabel = new("^feat_epic|^epic", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static readonly Regex WeaponName = new("武器|重击|致命一击|连击|射击|擅长.*(?:斧|剑|弓|锤)|多重攻击|劈砍", RegexOptions.Compiled);

    /// <summary>The feats of the module that are metamagic: compute once, then ask <see cref="Of"/> with it.</summary>
    public static HashSet<int> MetaFeats(World w) => SpellbookRequests.MetaFeatsOf(w).Select(m => m.Feat).ToHashSet();

    static readonly ConditionalWeakTable<World, Dictionary<int, int>> Granting = new();

    /// <summary>For each feat, the first class (lowest row) whose feat table lists it, whatever the list: -1 where none does.</summary>
    public static Dictionary<int, int> ClassOf(World w) => Granting.GetValue(w, world =>
    {
        var map = new Dictionary<int, int>();
        var classes = world.Resources.TwoDA("classes");
        for (int c = 0; c < classes.RowCount; c++)
        {
            var table = CreatureRules.ClassTable(world, c, "FeatsTable");
            for (int r = 0; r < table.RowCount; r++)
                if (table.GetInt(r, "FeatIndex", -1) is >= 0 and var f) map.TryAdd(f, c);
        }
        return map;
    });

    public static string Of(World w, int feat, string name, HashSet<int> metaFeats, Dictionary<int, int>? classOf = null)
    {
        var feats = w.Resources.TwoDA("feat");
        string label = feats.Get(feat, "LABEL");
        if (name.Contains("玩家工具") || name.Contains("DM工具")) return Tool;
        if (BreathLabel.IsMatch(label)) return Breath;
        if (name.StartsWith("传奇") || name.StartsWith("超凡") || name.StartsWith("自动法术") || EpicLabel.IsMatch(label)) return Epic;
        if (metaFeats.Contains(feat) || name.Contains("超魔") || MetaLabel.IsMatch(label) && name.Contains("法术")) return Meta;
        if (name.Contains("魂能") || name.Contains("魂器") || IncarnumLabel.IsMatch(label)) return Incarnum;
        if (name.Contains("灵能") || PsionicLabel.IsMatch(label)) return Psionic;
        if (name.Contains("神圣") || name.Contains("神术") || name.Contains("领域") || name.Contains("驱散亡灵") || DivineLabel.IsMatch(label)) return Divine;
        if (name.Contains("制作") || name.Contains("书写卷轴") || name.Contains("酿造") || CraftLabel.IsMatch(label)) return Craft;
        if (name.Contains("护甲") || name.Contains("盾")) return Armor;
        if (WeaponName.IsMatch(name)) return Weapon;
        if (name.Contains("元素抵抗") || name.Contains("伤害减免") || name.Contains("抗性")) return Resist;
        if (name.Contains("技能")) return Skill;
        if (name.Contains("宿敌")) return Enemy;
        if (name.Contains("专攻法术") || name.Contains("法术抵抗") || name.Contains("战斗施法") || name.Contains("法术穿透") || name.Contains("法术")) return Cast;
        if (name.Contains("变形") || name.Contains("化身") || name.Contains("兽形")) return Shape;
        if (name.Contains("偷袭") || name.Contains("夺命攻击")) return Combat;
        if (name.Contains("直觉闪避") || name.Contains("直觉防御")) return Defense;
        int category = feats.GetInt(feat, "TOOLSCATEGORIES", 0);
        if (category is 5 or 6 or 0 && feats.GetInt(feat, "SPELLID", -1) >= 0) return Spell;
        if (category is 5 or 0 && (classOf ?? ClassOf(w)).TryGetValue(feat, out int cls)) return Class + ":" + cls;
        return category switch { 1 or 2 => Combat, 3 => Defense, 4 => Cast, 5 => Class, _ => Other };
    }
}
