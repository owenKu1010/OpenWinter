using System.Text.RegularExpressions;

namespace OpenWinter.Client.Gameplay;

/// <summary>
/// The reasons the server gives for a class that can't be taken (ProgressionRules.ClassErrors and PrerequisiteErrors) in
/// the interface's language. Each pattern's English template rebuilds the server's sentence and is looked up in
/// localization/cn.tsv; where the language has no entry the reason is shown as it came. Names inside them (feats,
/// skills, classes, races) already come translated from the tlk.
/// </summary>
public static class ClassReasonText
{
    static readonly (Regex Pattern, string Template)[] Table =
    [
        R(@"^That class does not exist\.$", "That class does not exist."),
        R(@"^Not in the version of its system this game plays\.$", "Not in the version of its system this game plays."),
        R(@"^the character's levels are in the new version of (.+); this game plays PRC8's\.$", "the character's levels are in the new version of {0}; this game plays PRC8's."),
        R(@"^the character's levels are in PRC8's version of (.+); this game plays the new one\.$", "the character's levels are in PRC8's version of {0}; this game plays the new one."),
        R(@"^(.+) is not available to players\.$", "{0} is not available to players."),
        R(@"^The maximum level has been reached\.$", "The maximum level has been reached."),
        R(@"^(.+) is a prestige class and cannot be taken at first level\.$", "{0} is a prestige class and cannot be taken at first level."),
        R(@"^A character can have at most (\d+) classes\.$", "A character can have at most {0} classes."),
        R(@"^(.+) has a maximum of (\d+) levels\.$", "{0} has a maximum of {1} levels."),
        R(@"^(.+) levels past (\d+) need an epic character \(level (\d+) or higher\)\.$", "{0} levels past {1} need an epic character (level {2} or higher)."),
        R(@"^You have broken your oath and need an atonement before taking (.+) levels\.$", "You have broken your oath and need an atonement before taking {0} levels."),
        R(@"^Requires a power point reserve of at least 1\.$", "Requires a power point reserve of at least 1."),
        R(@"^Requires having once lost a level or ability points to an undead's draining\.$", "Requires having once lost a level or ability points to an undead's draining."),
        R(@"^Requires having beaten a worthy opponent in single combat with nothing but daggers, kukris or punching daggers\.$", "Requires having beaten a worthy opponent in single combat with nothing but daggers, kukris or punching daggers."),
        R(@"^Requires having slain an illithid, alone or in a party of no more than six\.$", "Requires having slain an illithid, alone or in a party of no more than six."),
        R(@"^Requires having explored underground alone and earned half a level's experience within a week, or having gone a year without sunlight\.$", "Requires having explored underground alone and earned half a level's experience within a week, or having gone a year without sunlight."),
        R(@"^Requires the alignment: (.+)\.$", "Requires the alignment: {0}."),
        R(@"^Requires damage reduction (\d+)/(.+)\.$", "Requires damage reduction {0}/{1}."),
        R(@"^Requires (STR|DEX|CON|INT|WIS|CHA) (\d+)\.$", "Requires {0} {1}."),
        R(@"^That class is for another race\.$", "That class is for another race."),
        R(@"^The levels of your race's class must be finished first\.$", "The levels of your race's class must be finished first."),
        R(@"^A race's class is begun at first level\.$", "A race's class is begun at first level."),
        R(@"^Your race begins in its own class\.$", "Your race begins in its own class."),
        R(@"^Your race's Hit Dice come first: (\d+) more level\(s\) of (.+)\.$", "Your race's Hit Dice come first: {0} more level(s) of {1}."),
        R(@"^Racial Hit Dice are forced: the race's Hit Dice are taken whole, not as a monster class\.$", "Racial Hit Dice are forced: the race's Hit Dice are taken whole, not as a monster class."),
        R(@"^(.+) levels past (\d+) are epic: they need character level 21\.$", "{0} levels past {1} are epic: they need character level 21."),
        R(@"^Your alignment does not allow (.+) levels\.$", "Your alignment does not allow {0} levels."),
        R(@"^Requires the feat (.+)\.$", "Requires the feat {0}."),
        R(@"^Requires (\d+) ranks in (\d+) of these skills: (.+)\.$", "Requires {0} ranks in {1} of these skills: {2}."),
        R(@"^Requires (\d+) of these feats: (.+)\.$", "Requires {0} of these feats: {1}."),
        R(@"^Requires (\d+) different spells of the school (.+), one of them of level (\d+) or higher\.$", "Requires {0} different spells of the school {1}, one of them of level {2} or higher."),
        R(@"^Requires (\d+) ranks in (.+)\.$", "Requires {0} ranks in {1}."),
        R(@"^Requires a base attack bonus of \+(\d+)\.$", "Requires a base attack bonus of +{0}."),
        R(@"^This class is not allowed here \((.+)\)\.$", "This class is not allowed here ({0})."),
        R(@"^Requires the ability to cast level (\d+) arcane spells\.$", "Requires the ability to cast level {0} arcane spells."),
        R(@"^Requires the ability to cast level (\d+) spells\.$", "Requires the ability to cast level {0} spells."),
        R(@"^Requires the ability to cast level (\d+) divine spells\.$", "Requires the ability to cast level {0} divine spells."),
        R(@"^Requires the ability to cast (?!level \d)(.+)\.$", "Requires the ability to cast {0}."),
        R(@"^Requires the ability to manifest level (\d+) powers\.$", "Requires the ability to manifest level {0} powers."),
        R(@"^Requires sneak attack \+(\d+)d6\.$", "Requires sneak attack +{0}d6."),
        R(@"^Has more conditions of its own: see the class's description\.$", "Has more conditions of its own: see the class's description."),
        R(@"^Cannot be taken by a (.+)\.$", "Cannot be taken by a {0}."),
        R(@"^Requires a base (Fortitude|Reflex|Will) save of (\d+)\.$", "Requires a base {0} save of {1}."),
        R(@"^Requires one of the feats: (.+)\.$", "Requires one of the feats: {0}."),
        R(@"^Requires the race: (.+)\.$", "Requires the race: {0}."),
        R(@"^Requires a level in: (.+)\.$", "Requires a level in: {0}."),
        R(@"^Requires the language (.+)\.$", "Requires the language {0}."),
        R(@"^Requires (\d+) of these languages: (.+)\.$", "Requires {0} of these languages: {1}."),
        R(@"^Cannot have given up that school of magic\.$", "Cannot have given up that school of magic."),
        R(@"^Requires (\d+) spells of the descriptor (.+), one of them of level (\d+) or higher\.$", "Requires {0} spells of the descriptor {1}, one of them of level {2} or higher."),
        R(@"^Requires (\d+) spells of the descriptor (.+)\.$", "Requires {0} spells of the descriptor {1}."),
        R(@"^Cannot be taken by the race (.+)\.$", "Cannot be taken by the race {0}."),
        R(@"^This class is not allowed in this module \((.+)\)\.$", "This class is not allowed in this module ({0})."),
        R(@"^Requires the domain (.+)\.$", "Requires the domain {0}."),
        R(@"^Requires the gender: (.+)\.$", "Requires the gender: {0}."),
        R(@"^Requires the patron deity: (.+)\.$", "Requires the patron deity: {0}."),
        R(@"^Requires one of: (.+)\.$", "Requires one of: {0}."),
        R(@"^Requires (\d+) of: (.+)\.$", "Requires {0} of: {1}."),
        R(@"^Expanded Knowledge gives (\d+) of these powers: only they may come from another list, and they must be below your highest power level\.$", "Expanded Knowledge gives {0} of these powers: only they may come from another list, and they must be below your highest power level."),
    ];

    static (Regex, string) R(string pattern, string template) => (new Regex(pattern, RegexOptions.CultureInvariant), template);

    /// <summary>Feat prerequisite wording (ProgressionRules.FeatPrerequisiteErrors, without the leading feat name); the generic "requires X." is a feat.</summary>
    static readonly (Regex Pattern, string Template)[] FeatTable =
    [
        R(@"^requires a Draconic Heritage feat\.$", "requires a Draconic Heritage feat."),        // F8-79: PRC's draconic feats
        R(@"^allows only one Draconic Heritage\.$", "allows only one Draconic Heritage."),
        R(@"^can't be taken with (.+): only one of that kind\.$", "can't be taken with {0}: only one of that kind."),   // request 637
        R(@"^requires a level of (.+) or (.+)\.$", "requires a level of {0} or {1}."),
        R(@"^requires base attack bonus \+(\d+)\.$", "requires base attack bonus +{0}."),
        R(@"^requires the power (.+)\.$", "requires the power {0}."),
        R(@"^requires (STR|DEX|CON|INT|WIS|CHA) (\d+)\.$", "requires {0} {1}."),
        R(@"^requires the ability to cast level (\d+) spells\.$", "requires the ability to cast level {0} spells."),
        R(@"^requires one of (.+)\.$", "requires one of {0}."),
        R(@"^requires (\d+) ranks in (.+)\.$", "requires {0} ranks in {1}."),
        R(@"^requires access to (.+)\.$", "requires access to {0}."),
        R(@"^requires character level (\d+)\.$", "requires character level {0}."),
        R(@"^requires (.+) level (\d+)\.$", "requires {0} level {1}."),
        R(@"^only available up to level (\d+)\.$", "only available up to level {0}."),
        R(@"^requires a base Fortitude save of (\d+)\.$", "requires a base Fortitude save of {0}."),
        R(@"^requires an epic level\.$", "requires an epic level."),
        R(@"^only under the PnP rules\.$", "only under the PnP rules."),
        R(@"^only under the classic rules\.$", "only under the classic rules."),
        R(@"^requires (.+)\.$", "requires {0}."),
    ];

    /// <summary>The reasons a feat is locked, one per line, in the interface's language (a line with no pattern stays as it came).</summary>
    public static string FeatChinese(string reasons) => FeatChinese(reasons, Lookup);

    /// <summary>As <see cref="FeatChinese(string)"/>, with the given table instead of the interface's.</summary>
    public static string FeatChinese(string reasons, Func<string, string> lookup) =>
        string.Join("\n", reasons.Split('\n').Select(line => Translate(FeatTable, line, lookup)));

    /// <summary>A class reason in the interface's language; as it came when no pattern or no translation has it.</summary>
    public static string Chinese(string reason) => Translate(Table, reason, Lookup);

    /// <summary>As <see cref="Chinese(string)"/>, with the given table instead of the interface's.</summary>
    public static string Chinese(string reason, Func<string, string> lookup) => Translate(Table, reason, lookup);

    /// <summary>
    /// The table's entries are "ClassReason: " and the template, so that the general templates ("Requires {0} {1}.") are
    /// never taken for a chat or conversation line (ChatPhrases matches the table's templates against those).
    /// </summary>
    public const string Prefix = "ClassReason: ";

    /// <summary>The interface's translation of a table key, or the key itself (UiLanguage.Install sets it; Godot-free here).</summary>
    public static Func<string, string> Lookup = key => key;

    // The first pattern that matches: its template's translation (localization/cn.tsv) with the captured parts. An English
    // interface finds no translation and keeps the server's sentence, its English words included, as it is.
    static string Translate((Regex Pattern, string Template)[] table, string reason, Func<string, string> lookup)
    {
        foreach (var (pattern, template) in table)
        {
            var m = pattern.Match(reason);
            if (!m.Success) continue;
            string key = Prefix + template, local = lookup(key);
            if (local == key) return reason;
            var args = m.Groups.Cast<Group>().Skip(1)
                .Select(g => g.Value switch { "Fortitude" => "强韧", "Reflex" => "反射", "Will" => "意志", var v => Words(v) })
                .ToArray<object>();
            return string.Format(local, args);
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
