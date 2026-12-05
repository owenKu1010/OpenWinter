using System.Text.RegularExpressions;

namespace OpenWinter.Client.Gameplay;

/// <summary>
/// Chinese wording for the reasons the server gives for a class that can't be taken (ProgressionRules.ClassErrors and
/// PrerequisiteErrors). Names inside them (feats, skills, classes, races) already come translated from the tlk.
/// A message without a pattern here is shown as it came.
/// </summary>
public static class ClassReasonText
{
    static readonly (Regex Pattern, string Chinese)[] Table =
    [
        R(@"^That class does not exist\.$", "该职业不存在。"),
        R(@"^Not in the version of its system this game plays\.$", "本局所选的系统版本没有这个职业。"),
        R(@"^the character's levels are in the new version of (.+); this game plays PRC8's\.$", "角色的等级是用新版「{0}」升的，本局用 PRC8 版，不能再升这套系统的职业。"),
        R(@"^the character's levels are in PRC8's version of (.+); this game plays the new one\.$", "角色的等级是用 PRC8 版「{0}」升的，本局用新版，不能再升这套系统的职业。"),
        R(@"^(.+) is not available to players\.$", "玩家不能选择{0}。"),
        R(@"^The maximum level has been reached\.$", "已达到最高等级。"),
        R(@"^(.+) is a prestige class and cannot be taken at first level\.$", "{0}是进阶职业，1 级时不能选择。"),
        R(@"^A character can have at most (\d+) classes\.$", "一个角色最多只能兼 {0} 个职业。"),
        R(@"^(.+) has a maximum of (\d+) levels\.$", "{0}最多 {1} 级。"),
        R(@"^(.+) levels past (\d+) need an epic character \(level (\d+) or higher\)\.$", "{0}超过 {1} 级的部分要史诗角色（{2} 级以上）。"),
        R(@"^You have broken your oath and need an atonement before taking (.+) levels\.$", "你破了誓言，要先赎罪才能再升{0}。"),
        R(@"^Requires a power point reserve of at least 1\.$", "需要至少 1 点灵能点"),
        R(@"^Requires having once lost a level or ability points to an undead's draining\.$", "需要曾被不死生物吸走等级或属性值"),
        R(@"^Requires having beaten a worthy opponent in single combat with nothing but daggers, kukris or punching daggers\.$", "需要曾只用匕首、反曲刀或拳刃单挑击败可敬的对手"),
        R(@"^Requires having slain an illithid, alone or in a party of no more than six\.$", "需要曾独自或在不超过六人的队伍中杀死一只夺心魔"),
        R(@"^Requires having explored underground alone and earned half a level's experience within a week, or having gone a year without sunlight\.$", "需要曾独自在地底探索、一周内赚到半级经验，或一年不见阳光"),
        R(@"^Requires the alignment: (.+)\.$", "需要阵营：{0}"),
        R(@"^Requires damage reduction (\d+)/(.+)\.$", "需要伤害减免 {0}/{1}"),
        R(@"^Requires (STR|DEX|CON|INT|WIS|CHA) (\d+)\.$", "需要{0} {1}"),
        R(@"^That class is for another race\.$", "这是别的种族的职业。"),
        R(@"^The levels of your race's class must be finished first\.$", "要先升完你种族的职业等级。"),
        R(@"^A race's class is begun at first level\.$", "种族职业只能从 1 级开始。"),
        R(@"^Your race begins in its own class\.$", "你的种族要从自己的种族职业开始。"),
        R(@"^(.+) levels past (\d+) are epic: they need character level 21\.$", "{0}超过 {1} 级属于传奇等级，角色要到 21 级才能继续。"),
        R(@"^Your alignment does not allow (.+) levels\.$", "你的阵营不能选择{0}。"),
        R(@"^Requires the feat (.+)\.$", "需要专长：{0}"),
        R(@"^Requires (\d+) ranks in (\d+) of these skills: (.+)\.$", "需要以下技能中的 {1} 种达到 {0} 级：{2}"),
        R(@"^Requires (\d+) of these feats: (.+)\.$", "需要以下专长中的 {0} 个：{1}"),
        R(@"^Requires (\d+) different spells of the school (.+), one of them of level (\d+) or higher\.$", "需要能施放 {0} 种不同的{1}法术，其中至少一种为 {2} 级或更高"),
        R(@"^Requires (\d+) ranks in (.+)\.$", "需要技能{1} {0} 级"),
        R(@"^Requires a base attack bonus of \+(\d+)\.$", "需要基本攻击加值 +{0}"),
        R(@"^This class is not allowed here \((.+)\)\.$", "需满足脚本条件，见职业说明（{0}）"),
        R(@"^Requires the ability to cast level (\d+) arcane spells\.$", "需要能施放 {0} 级奥术"),
        R(@"^Requires the ability to cast level (\d+) spells\.$", "需要能施放 {0} 级法术"),
        R(@"^Requires the ability to cast level (\d+) divine spells\.$", "需要能施放 {0} 级神术"),
        R(@"^Requires the ability to cast (?!level \d)(.+)\.$", "需要能施放：{0}"),
        R(@"^Requires the ability to manifest level (\d+) powers\.$", "需要能展现 {0} 级异能"),
        R(@"^Requires sneak attack \+(\d+)d6\.$", "需要偷袭 +{0}d6"),
        R(@"^Has more conditions of its own: see the class's description\.$", "另有脚本条件，见职业说明"),
        R(@"^Cannot be taken by a (.+)\.$", "{0}不能选择"),
        R(@"^Requires a base (Fortitude|Reflex|Will) save of (\d+)\.$", "需要基础{0}豁免 {1}"),
        R(@"^Requires one of the feats: (.+)\.$", "需要以下任一专长：{0}"),
        R(@"^Requires the race: (.+)\.$", "需要种族：{0}"),
        R(@"^Requires a level in: (.+)\.$", "需要以下任一职业等级：{0}"),
        R(@"^Requires the language (.+)\.$", "需要语言：{0}"),
        R(@"^Requires (\d+) of these languages: (.+)\.$", "需要会以下语言中的 {0} 种：{1}"),
        R(@"^Cannot have given up that school of magic\.$", "不能放弃该学派"),
        R(@"^Requires (\d+) spells of the descriptor (.+), one of them of level (\d+) or higher\.$", "需要会 {0} 个{1}描述符的法术，其中一个至少 {2} 级"),
        R(@"^Requires (\d+) spells of the descriptor (.+)\.$", "需要会 {0} 个{1}描述符的法术"),
        R(@"^Cannot be taken by the race (.+)\.$", "种族{0}不能选择"),
        R(@"^This class is not allowed in this module \((.+)\)\.$", "本模组不开放此职业（{0}）"),
        R(@"^Requires the domain (.+)\.$", "需要领域：{0}"),
        R(@"^Requires the gender: (.+)\.$", "需要性别：{0}"),
        R(@"^Requires the patron deity: (.+)\.$", "需要守护神：{0}"),
        R(@"^Requires one of: (.+)\.$", "需要以下任一项：{0}"),
        R(@"^Requires (\d+) of: (.+)\.$", "需要以下其中 {0} 项：{1}"),
        R(@"^Expanded Knowledge gives (\d+) of these powers: only they may come from another list, and they must be below your highest power level\.$", "其中 {0} 个名额来自扩展知识：只有它们能选别的清单的异能，而且位阶要低于你能展现的最高位阶"),
    ];

    static (Regex, string) R(string pattern, string chinese) => (new Regex(pattern, RegexOptions.CultureInvariant), chinese);

    /// <summary>Feat prerequisite wording (ProgressionRules.FeatPrerequisiteErrors, without the leading feat name); the generic "requires X." is a feat.</summary>
    static readonly (Regex Pattern, string Chinese)[] FeatTable =
    [
        R(@"^requires base attack bonus \+(\d+)\.$", "需要基本攻击加值 +{0}"),
        R(@"^requires (STR|DEX|CON|INT|WIS|CHA) (\d+)\.$", "需要{0} {1}"),
        R(@"^requires the ability to cast level (\d+) spells\.$", "需要能施放 {0} 级法术"),
        R(@"^requires one of (.+)\.$", "需要以下任一专长：{0}"),
        R(@"^requires (\d+) ranks in (.+)\.$", "需要技能{1} {0} 级"),
        R(@"^requires access to (.+)\.$", "需要能学习技能：{0}"),
        R(@"^requires character level (\d+)\.$", "需要角色等级 {0}"),
        R(@"^requires (.+) level (\d+)\.$", "需要{0} {1} 级"),
        R(@"^only available up to level (\d+)\.$", "只有 {0} 级以下才能选"),
        R(@"^requires a base Fortitude save of (\d+)\.$", "需要基础强韧豁免 {0}"),
        R(@"^requires an epic level\.$", "需要史诗等级"),
        R(@"^only under the PnP rules\.$", "只有 PnP 规则能选"),
        R(@"^only under the classic rules\.$", "只有经典规则能选"),
        R(@"^requires (.+)\.$", "需要专长：{0}"),
    ];

    /// <summary>The reasons a feat is locked, one per line, in Chinese (a line with no pattern stays as it came).</summary>
    public static string FeatChinese(string reasons) =>
        string.Join("\n", reasons.Split('\n').Select(line =>
        {
            foreach (var (pattern, chinese) in FeatTable)
            {
                var m = pattern.Match(line);
                if (m.Success) return string.Format(chinese, m.Groups.Cast<Group>().Skip(1).Select(g => (object)g.Value).ToArray());
            }
            return line;
        }));

    public static string Chinese(string reason)
    {
        foreach (var (pattern, chinese) in Table)
        {
            var m = pattern.Match(reason);
            if (!m.Success) continue;
            var args = m.Groups.Cast<Group>().Skip(1)
                .Select(g => g.Value switch { "Fortitude" => "强韧", "Reflex" => "反射", "Will" => "意志", var v => Words(v) })
                .ToArray<object>();
            return string.Format(chinese, args);
        }
        return reason;
    }

    /// <summary>The fixed words the server puts in a reason: spell descriptors, genders, and what a group's member is.</summary>
    static readonly Dictionary<string, string> Fixed = new()
    {
        ["Acid"] = "强酸", ["Air"] = "气", ["Chaotic"] = "混乱", ["Cold"] = "寒冷", ["Darkness"] = "黑暗", ["Death"] = "死亡",
        ["Earth"] = "土", ["Electricity"] = "闪电", ["Evil"] = "邪恶", ["Fear"] = "恐惧", ["Fire"] = "火焰", ["Force"] = "力场",
        ["Good"] = "善良", ["Language-Dependent"] = "语言", ["Lawful"] = "守序", ["Light"] = "光亮", ["Mind-Affecting"] = "影响心灵",
        ["Sonic"] = "音波", ["Water"] = "水", ["Male"] = "男性", ["Female"] = "女性",
        ["LG"] = "守序善良", ["LN"] = "守序中立", ["LE"] = "守序邪恶", ["NG"] = "中立善良", ["N"] = "绝对中立", ["NE"] = "中立邪恶",
        ["CG"] = "混乱善良", ["CN"] = "混乱中立", ["CE"] = "混乱邪恶",
        ["STR"] = "力量", ["DEX"] = "敏捷", ["CON"] = "体质", ["INT"] = "智力", ["WIS"] = "感知", ["CHA"] = "魅力", ["magic"] = "魔法",
    };

    static string Words(string value) =>
        string.Join(" 或 ", value.Split(" or ").Select(part => Fixed.GetValueOrDefault(part, part)))
            .Replace(" (class)", "（职业）").Replace(" (race)", "（种族）").Replace(" (domain)", "（领域）")
            // the rows of a numbered group that name no feat, class or skill (接口 194)
            .Replace("base attack bonus +", "基础攻击加值 +").Replace("spells of level ", "法术环级 ")
            .Replace("Fortitude save +", "强韧豁免 +").Replace("Reflex save +", "反射豁免 +").Replace("Will save +", "意志豁免 +");

    /// <summary>
    /// One line of a level-up plan's errors (接口 265): a class reason in Chinese by the table, or else the whole line
    /// through <paramref name="translate"/> (the UI's own sentences, such as the step errors).
    /// </summary>
    public static string Line(string reason, Func<string, string> translate)
    {
        string zh = Chinese(reason);
        return zh != reason ? zh : translate(reason);
    }

    public static bool HasChinese(string s) => s.Any(c => c is >= '一' and <= '鿿');
}
