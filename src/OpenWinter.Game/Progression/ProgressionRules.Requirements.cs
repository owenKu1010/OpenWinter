using System.Text.RegularExpressions;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Progression;

/// <summary>What a class asks for, whoever wants it (the class step's starred classes), in the words its refusals use.</summary>
public static partial class ProgressionRules
{
    static string NeedsFeat(World w, int feat) => $"Requires the feat {FeatName(w, feat)}.";
    static string NeedsSkill(World w, int skill, int ranks) => $"Requires {ranks} ranks in {SkillName(w, skill)}.";
    static string NeedsAttack(int bonus) => $"Requires a base attack bonus of +{bonus}.";
    static string NeedsArcane(int level) => $"Requires the ability to cast level {level} arcane spells.";
    static string NeedsDivine(int level) => $"Requires the ability to cast level {level} divine spells.";
    static string NeedsSpells(int level) => $"Requires the ability to cast level {level} spells.";
    const string NeedsScar = "Requires having once lost a level or ability points to an undead's draining.";
    const string NeedsDuel = "Requires having beaten a worthy opponent in single combat with nothing but daggers, kukris or punching daggers.";
    const string NeedsIllithid = "Requires having slain an illithid, alone or in a party of no more than six.";
    const string NeedsOrdeal = "Requires having explored underground alone and earned half a level's experience within a week, or having gone a year without sunlight.";
    const string NeedsPsiPoint = "Requires a power point reserve of at least 1.";
    static string NeedsPowers(int level) => $"Requires the ability to manifest level {level} powers.";
    static string NeedsPower(World w, int spell) => $"Requires the ability to manifest {SpellName(w, spell)}.";
    static IEnumerable<int> ClassesWithPowers(World w, Creature c) => Rules.ForkPsionics.ClassesOf(w, c);
    static string NeedsEssentia(int n) => $"Requires an essentia pool of at least {n}.";
    static string NeedsMelds(int n) => $"Requires the ability to shape {n} soulmelds.";
    static string NeedsChakra(Rules.ForkIncarnum.Chakra chakra) => $"Requires being able to bind a soulmeld to the {chakra} chakra.";
    const string NeedsSchool = "Cannot have given up that school of magic.";
    static string NeedsLanguage(World w, int language) => $"Requires the language {ForkLanguages.Name(w, language)}.";
    static string NeedsLanguages(World w, IReadOnlyList<int> among, int count) =>
        $"Requires {count} of these languages: {string.Join(", ", among.Select(l => ForkLanguages.Name(w, l)))}.";
    static string NotClass(World w, int cls) => $"Cannot be taken by a {ClassName(w, cls)}.";
    static string NeedsSave(int save, int value) => $"Requires a base {SaveName(save)} save of {value}.";
    static string NeedsAlignment(int cells) =>
        $"Requires the alignment: {string.Join(" or ", Enumerable.Range(0, 9).Where(b => (cells & (1 << b)) != 0).Select(b => AlignmentNames[b]))}.";
    static string NeedsReduction(int amount, int power) => $"Requires damage reduction {amount}/{(power <= 0 ? "magic" : $"+{power + 1}")}.";
    static string NeedsAbility(int ability, int score) => $"Requires {AbilityColumns[ability].ToUpperInvariant()} {score}.";

    /// <summary>The nine alignments in the order an ALIGNMENT row's bits count them (bit 0 lawful good ... bit 8 chaotic evil).</summary>
    static readonly string[] AlignmentNames = { "LG", "LN", "LE", "NG", "N", "NE", "CG", "CN", "CE" };

    /// <summary>An ALIGNMENT row's ReqParam1: the bits as a number, or the alignments by name ("LG;NG").</summary>
    static int AlignmentCells(string text)
    {
        if (int.TryParse(text, out int bits)) return bits & 0x1FF;
        int cells = 0;
        foreach (var part in text.Split(';', ',', '|').Select(s => s.Trim().ToUpperInvariant()))
            if (Array.IndexOf(AlignmentNames, part == "TN" ? "N" : part) is >= 0 and var i) cells |= 1 << i;
        return cells;
    }

    /// <summary>The creature's cell among the nine (bit index of <see cref="AlignmentNames"/>).</summary>
    static int AlignmentCell(Creature c) =>
        (c.LawfulChaotic >= 70 ? 0 : c.LawfulChaotic <= 30 ? 2 : 1) * 3 + (c.GoodEvil >= 70 ? 0 : c.GoodEvil <= 30 ? 2 : 1);

    static string NeedsOne(string type, IReadOnlyCollection<string> names) => type switch
    {
        "FEATOR" => $"Requires one of the feats: {string.Join(", ", names.Take(6))}{(names.Count > 6 ? ", ..." : "")}.",
        "SPELLOR" => $"Requires the ability to cast {string.Join(" or ", names)}.",
        "RACE" => $"Requires the race: {string.Join(" or ", names)}.",
        _ => $"Requires a level in: {string.Join(" or ", names)}.",
    };

    static string NeedsSome(string type, int ranks, int need, IReadOnlyCollection<string> names)
    {
        string list = string.Join(", ", names.Take(12)) + (names.Count > 12 ? ", ..." : "");
        return type == "SKILLOF" ? $"Requires {ranks} ranks in {need} of these skills: {list}." : $"Requires {need} of these feats: {list}.";
    }

    static string NeedsSchoolSpells(World w, int school, int count, int top) =>
        $"Requires {count} different spells of the school {SchoolName(w, school)}, one of them of level {top} or higher.";

    /// <summary>One requirement: what it is about (<paramref name="Key"/> the same in every class), how much of it, and the words.</summary>
    public readonly record struct ClassRequirement(string Kind, string Key, int Value, string Text);

    /// <summary>Every row of the class's prerequisite table. Conditions only a script knows come as one line.</summary>
    public static List<ClassRequirement> Requirements(World w, int cls)
    {
        var list = new List<ClassRequirement>();
        var groups = new Dictionary<string, List<string>>();
        var numbered = new Dictionary<int, List<string>>();
        var counts = new Dictionary<int, int>();
        var counted = new Dictionary<(string Type, int Ranks, int Need), List<string>>();
        bool scripted = false;
        void Add(string kind, string key, int value, string text)
        {
            if (!list.Any(x => x.Kind == kind && x.Key == key && x.Value == value)) list.Add(new(kind, key, value, text));
        }
        var t = Sub(w, ForkPnpClassTables.PreReqTable(w, cls));   // tabletop rules: ForkPnpPreReq when filled
        for (int r = 0; r < t.RowCount; r++)
        {
            string type = t.Get(r, "ReqType").ToUpperInvariant(), p1 = t.Get(r, "ReqParam1");
            int i1 = t.GetInt(r, "ReqParam1", -1), i2 = t.GetInt(r, "ReqParam2", 0), i3 = t.GetInt(r, "ReqParam3", 0);
            switch (type)
            {
                case "SPELLDESC": Add("spelldesc", p1, Math.Max(1, i2), NeedsDescriptor(CreatureRules.Hex(p1), Math.Max(1, i2), i3)); break;
                case "NOTRACE": Add("notrace", $"{i1}", 0, NotRace(w, i1)); break;
                case "MODVAR": Add("modvar", p1, i2, NeedsModule(p1)); break;
                case "DOMAIN": Add("domain", $"{i1}", 0, NeedsDomain(w, i1)); break;
                case "FEATGRP" or "CLASSGRP" or "RACEGRP" or "DOMAINGRP" or "SKILLGRP" or "BABGRP" or "SAVEGRP" or "SPELLGRP":
                {
                    var names = numbered.TryGetValue(i2, out var found) ? found : numbered[i2] = [];
                    names.Add(MemberName(w, type, i1, i3));
                    break;
                }
                case "GRPNEED": counts[i1] = Math.Max(1, i2); break;
                case "FEAT": Add("feat", $"{i1}", 0, NeedsFeat(w, i1)); break;
                case "SKILL": Add("skill", $"{i1}", i2, NeedsSkill(w, i1, i2)); break;
                case "BAB": Add("bab", "", i1, NeedsAttack(i1)); break;
                case "CHARLEVEL": Add("charlevel", "", i1, $"Requires character level {i1}."); break;
                case "ARCSPELL": Add("arcane", "", i1, NeedsArcane(i1)); break;
                case "SPELL": Add("spell", "", i1, NeedsSpells(i1)); break;
                case "DIVSPELL": Add("divine", "", i1, NeedsDivine(i1)); break;
                case "NOBARRED": Add("school", $"{i1}", 0, NeedsSchool); break;
                case "UNLIFESCAR": Add("scar", "", 0, NeedsScar); break;
                case "BLADEDUEL": Add("duel", "", 0, NeedsDuel); break;
                case "ILLITHIDSLAIN": Add("illithid", "", 0, NeedsIllithid); break;
                case "DEITY_NEAR": Add("deity", p1, 0, "Your alignment must be within one step of your deity's."); break;
                case "DEED": Add("deed", p1, 0, Combat.ForkDeedTable.Needs(w, p1)); break;
                case "UNDERGROUND": Add("underground", "", 0, NeedsOrdeal); break;
                case "PSIPOINT": if (Rules.ForkPsionics.On(w)) Add("psipoint", "", 0, NeedsPsiPoint); break;
                case "POWER": if (Rules.ForkPsionics.On(w)) Add("power", $"{i1}", 0, NeedsPower(w, i1)); break;
                case "PSILEVEL": if (Rules.ForkPsionics.On(w)) Add("psilevel", "", i1, NeedsPowers(i1)); break;
                case "ESSENTIA": if (Rules.ForkIncarnum.Enabled(w)) Add("essentia", "", i1, NeedsEssentia(i1)); break;
                case "MELDS": if (Rules.ForkIncarnum.Enabled(w)) Add("melds", "", i1, NeedsMelds(i1)); break;
                case "CHAKRA": if (Rules.ForkIncarnum.Enabled(w)) Add("chakra", p1, i1, NeedsChakra(Enum.TryParse<Rules.ForkIncarnum.Chakra>(p1, true, out var ck) && ck != 0 ? ck : (Rules.ForkIncarnum.Chakra)i1)); break;
                case "LANG": Add("language", $"{i1}", 0, NeedsLanguage(w, i1)); break;
                case "LANGPICK": Add("languages", p1.Contains(';') ? p1 : $"{i1}", i2, NeedsLanguages(w, ForkLanguages.Among(p1), i2)); break;
                case "CLASSNOT": Add("notclass", $"{i1}", 0, NotClass(w, i1)); break;
                case "SAVE" when i1 is >= 1 and <= 3: Add("save", $"{i1}", i2, NeedsSave(i1, i2)); break;
                case "ALIGNMENT": Add("alignment", "", AlignmentCells(p1), NeedsAlignment(AlignmentCells(p1))); break;
                case "DR": Add("reduction", $"{i2}", i1, NeedsReduction(i1, i2)); break;
                case "ABILITY" when i1 is >= 0 and <= 5: Add("ability", $"{i1}", i2, NeedsAbility(i1, i2)); break;
                case "FEATOR" or "SPELLOR" or "RACE" or "CLASSOR" or "GENDER" or "DEITY":
                {
                    var names = groups.TryGetValue(type, out var found) ? found : groups[type] = [];
                    string what = type switch
                    {
                        "FEATOR" => FeatName(w, i1), "SPELLOR" => SpellName(w, i1), "RACE" => RaceName(w, i1), "GENDER" => GenderName(i1),
                        "DEITY" => string.Join(" or ", DeityNames(p1)), _ => ClassName(w, i1),
                    };
                    if (!names.Contains(what)) names.Add(what);
                    break;
                }
                case "SKILLOF" or "FEATOF":
                {
                    bool skill = type == "SKILLOF";
                    var key = (type, skill ? i2 : 0, skill ? t.GetInt(r, "ReqParam3", 1) : i2);
                    var names = counted.TryGetValue(key, out var found) ? found : counted[key] = [];
                    names.Add(skill ? SkillName(w, i1) : FeatName(w, i1));
                    break;
                }
                case "SCHOOLSPELLS": Add("schoolspells", $"{i1}:{t.GetInt(r, "ReqParam3", 0)}", i2, NeedsSchoolSpells(w, i1, i2, t.GetInt(r, "ReqParam3", 0))); break;
                // PRC's scripts keep these 0 for a character that meets the condition; ..._Allow... only opens or closes a class.
                case "VAR" when p1.StartsWith("PRC_", StringComparison.OrdinalIgnoreCase) && !p1.StartsWith("PRC_Allow", StringComparison.OrdinalIgnoreCase):
                    var m = PrcVariable().Match(p1);
                    int level = m.Success ? int.Parse(m.Groups[2].Value) : 0;
                    switch (m.Success ? m.Groups[1].Value.ToUpperInvariant() : "")
                    {
                        case "ARCSPELL": Add("arcane", "", level, NeedsArcane(level)); break;
                        case "DIVSPELL": Add("divine", "", level, NeedsDivine(level)); break;
                        case "ALLSPELL": Add("spell", "", level, NeedsSpells(level)); break;
                        case "PSIPOWER": Add("power", "", level, $"Requires the ability to manifest level {level} powers."); break;
                        case "SNEAKLEVEL": Add("sneak", "", level, $"Requires sneak attack +{level}d6."); break;
                        default: scripted = true; break;
                    }
                    break;
            }
        }
        foreach (var (type, names) in groups)
            Add(type, string.Join("|", names), 0, type switch { "GENDER" => NeedsGender(names), "DEITY" => NeedsDeity(names), _ => NeedsOne(type, names) });
        foreach (var (group, names) in numbered)
            Add("group", $"{group}|{string.Join("|", names)}", counts.GetValueOrDefault(group, 1), NeedsSome(counts.GetValueOrDefault(group, 1), names));
        foreach (var ((type, ranks, need), names) in counted) Add(type, $"{need}:{string.Join("|", names)}", ranks, NeedsSome(type, ranks, need, names));
        if (scripted) Add("script", $"{cls}", 0, "Has more conditions of its own: see the class's description.");
        return list;
    }

    [GeneratedRegex(@"^PRC_(ArcSpell|DivSpell|AllSpell|PsiPower|SneakLevel)(\d)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PrcVariable();
}
