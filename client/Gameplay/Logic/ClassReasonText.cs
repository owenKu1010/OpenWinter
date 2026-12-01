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
        R(@"^(.+) is not available to players\.$", "玩家不能选择{0}。"),
        R(@"^The maximum level has been reached\.$", "已达到最高等级。"),
        R(@"^(.+) is a prestige class and cannot be taken at first level\.$", "{0}是进阶职业，1 级时不能选择。"),
        R(@"^A character can have at most (\d+) classes\.$", "一个角色最多只能兼 {0} 个职业。"),
        R(@"^(.+) has a maximum of (\d+) levels\.$", "{0}最多 {1} 级。"),
        R(@"^Your alignment does not allow (.+) levels\.$", "你的阵营不能选择{0}。"),
        R(@"^Requires the feat (.+)\.$", "需要专长：{0}"),
        R(@"^Requires (\d+) ranks in (.+)\.$", "需要技能{1} {0} 级"),
        R(@"^Requires a base attack bonus of \+(\d+)\.$", "需要基本攻击加值 +{0}"),
        R(@"^This class is not allowed here \((.+)\)\.$", "需满足脚本条件，见职业说明（{0}）"),
        R(@"^Requires the ability to cast level (\d+) arcane spells\.$", "需要能施放 {0} 级奥术"),
        R(@"^Requires the ability to cast level (\d+) spells\.$", "需要能施放 {0} 级法术"),
        R(@"^Requires the ability to cast level (\d+) divine spells\.$", "需要能施放 {0} 级神术"),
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
    ];

    static (Regex, string) R(string pattern, string chinese) => (new Regex(pattern, RegexOptions.CultureInvariant), chinese);

    public static string Chinese(string reason)
    {
        foreach (var (pattern, chinese) in Table)
        {
            var m = pattern.Match(reason);
            if (!m.Success) continue;
            var args = m.Groups.Cast<Group>().Skip(1)
                .Select(g => g.Value switch { "Fortitude" => "强韧", "Reflex" => "反射", "Will" => "意志", var v => v.Replace(" or ", " 或 ") })
                .ToArray<object>();
            return string.Format(chinese, args);
        }
        return reason;
    }

    public static bool HasChinese(string s) => s.Any(c => c is >= '一' and <= '鿿');
}
