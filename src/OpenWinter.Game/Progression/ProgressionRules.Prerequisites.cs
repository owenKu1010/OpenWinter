using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Progression;

/// <summary>Who decides a condition: the engine reads it off the character, a script keeps a variable, or nobody asks.</summary>
public enum PrerequisiteCheck { Engine = 0, Script = 1, None = 2 }

/// <summary>
/// One condition for a level in a class, measured on a creature: a row of the class's prerequisite table, or one of the
/// rules every class has (<see cref="Row"/> -1). Rows of a group ("one of", "N of") share <see cref="Group"/> and the
/// group's count; the group, not the row, is what blocks.
/// </summary>
public sealed class ClassPrerequisite
{
    /// <summary>The row of the prerequisite table, or -1 for a rule of the class itself.</summary>
    public int Row = -1;
    /// <summary>The table's ReqType in capitals, or EXISTS, PLAYERCLASS, LEVELCAP, FIRSTLEVEL, CLASSCOUNT, CLASSMAX, MONSTERCLASS, ALIGNMENT, OATH.</summary>
    public string Type = "";
    public string Param1 = "", Param2 = "", Param3 = "";
    /// <summary>The name of what is asked for (the feat, the skill, the class...), as the refusals print it.</summary>
    public string Name = "";
    /// <summary>How much is asked and how much the creature has, in the condition's own unit (ranks, bonus, spell level, 1 or 0 for a yes or no).</summary>
    public int Need, Have;
    /// <summary>This condition alone holds.</summary>
    public bool Met;
    /// <summary>Not held against this creature in this call: variables left out, an NPC not asked, a rule that doesn't apply.</summary>
    public bool Waived;
    public PrerequisiteCheck Check;
    /// <summary>"" outside a group; FEATOR, RACE, CLASSOR, GENDER, DEITY for the kind's one group; "G" and a number for a numbered group.</summary>
    public string Group = "";
    /// <summary>How many of the group must hold, and how many do.</summary>
    public int GroupNeed, GroupHave;
    public bool GroupMet;
    /// <summary>"class" for a rule of the class; "table" for a row; "character" or "module" for a variable a script keeps there.</summary>
    public string Source = "table";
    /// <summary>The refusal's code (class, alignment, prereq) and its words; the same words for every row of a group.</summary>
    public string Code = "prereq", Text = "";

    /// <summary>Whether this is what keeps the level away.</summary>
    public bool Blocks => !Waived && Check != PrerequisiteCheck.None && !(Group.Length > 0 ? GroupMet : Met);
}

public static partial class ProgressionRules
{
    /// <summary>The spell descriptors of prc_spells.2da Descriptor, by bit.</summary>
    static readonly string[] DescriptorNames =
    [
        "Acid", "Air", "Chaotic", "Cold", "Darkness", "Death", "Earth", "Electricity", "Evil", "Fear", "Fire", "Force",
        "Good", "Language-Dependent", "Lawful", "Light", "Mind-Affecting", "Sonic", "Water",
    ];

    static string DescriptorName(int bits)
    {
        var names = new List<string>();
        for (int b = 0; b < 31; b++)
            if ((bits & (1 << b)) != 0) names.Add(b < DescriptorNames.Length ? DescriptorNames[b] : $"#{b}");
        return string.Join(" or ", names);
    }

    static string DomainName(World w, int domain) =>
        Tlk(w, "domains", domain, "Name") is { Length: > 0 } n ? n : w.Resources.TwoDA("domains").Get(domain, "Label");
    static string GenderName(int gender) => gender switch { 0 => "Male", 1 => "Female", _ => $"#{gender}" };

    static string NeedsDescriptor(int bits, int count, int level) => level > 0
        ? $"Requires {count} spells of the descriptor {DescriptorName(bits)}, one of them of level {level} or higher."
        : $"Requires {count} spells of the descriptor {DescriptorName(bits)}.";
    static string NotRace(World w, int race) => $"Cannot be taken by the race {RaceName(w, race)}.";
    static string NeedsModule(string variable) => $"This class is not allowed in this module ({variable}).";
    static string SizeName(int size) => size switch { 1 => "Tiny", 2 => "Small", 3 => "Medium", 4 => "Large", 5 => "Huge", _ => $"#{size}" };
    static string NeedsCasterLevel(int level, int kind) =>
        kind == 1 ? $"Requires arcane caster level {level}." : kind == 2 ? $"Requires divine caster level {level}." : $"Requires caster level {level}.";

    /// <summary>Request 759: the best caster level of the creature's spellcasting classes (kind 1 arcane only, 2 divine only, else either); 0 none.</summary>
    static int HighestCasterLevel(World w, Creature c, int kind) => c.Classes
        .Where(k => k.Level > 0 && CreatureRules.IsSpellCaster(w, k.Class) && !ForkPsionics.IsManifester(w, k.Class)
            && (kind is not (1 or 2) || ForkVariantEffects.IsArcane(w, c, k.Class) == (kind == 1)))
        .Select(k => Spells.SpellSlots.ClassCasterLevel(w, c, k.Class)).DefaultIfEmpty(0).Max();

    static string NeedsDomain(World w, int domain) => $"Requires the domain {DomainName(w, domain)}.";
    static string NeedsGender(IEnumerable<string> names) => $"Requires the gender: {string.Join(" or ", names)}.";
    static string NeedsDeity(IEnumerable<string> names) => $"Requires the patron deity: {string.Join(" or ", names)}.";
    static string NeedsSome(int need, IReadOnlyCollection<string> names) =>
        need <= 1 ? $"Requires one of: {string.Join(", ", names)}." : $"Requires {need} of: {string.Join(", ", names)}.";

    /// <summary>The names a DEITY row accepts: ReqParam1 split at |, an underscore for a space.</summary>
    static List<string> DeityNames(string cell) =>
        cell.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(n => n.Replace('_', ' ').Trim()).Where(n => n.Length > 0).ToList();

    /// <summary>Whether the creature's deity field is one of a DEITY row's names (case and outer blanks don't count).</summary>
    public static bool HasDeity(Creature c, string cell)
    {
        string own = c.Deity.Trim();
        return own.Length > 0 && DeityNames(cell).Any(n => string.Equals(n, own, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>What a numbered group's member is called in the group's line.</summary>
    static string MemberName(World w, string type, int i1, int i3) => type switch
    {
        "FEATGRP" => FeatName(w, i1),
        "CLASSGRP" => $"{ClassName(w, i1)} (class)",
        "RACEGRP" => $"{RaceName(w, i1)} (race)",
        "DOMAINGRP" => $"{DomainName(w, i1)} (domain)",
        "BABGRP" => $"base attack bonus +{i1}",
        "SAVEGRP" => $"{SaveName(i1)} save +{i3}",
        "SPELLGRP" => $"spells of level {i1}",
        "CASTGRP" => SpellName(w, i1),
        _ => $"{SkillName(w, i1)} {i3}",
    };

    /// <summary>
    /// The spells a creature holds, each with the highest level it holds it at: the spells it knows or has in its
    /// book, the whole list of a class that prepares from its list at the levels it has slots for, and its domains'
    /// spells at those levels.
    /// </summary>
    public static Dictionary<int, int> SpellsHeld(World w, Creature c)
    {
        var held = new Dictionary<int, int>();
        void Add(int spell, int level) { if (spell >= 0 && (!held.TryGetValue(spell, out int at) || at < level)) held[spell] = level; }
        foreach (var cc in c.Classes)
        {
            if (cc.Level <= 0 || !CreatureRules.IsSpellCaster(w, cc.Class)) continue;
            bool picks = HasKnownTable(w, cc.Class) || HasSpellbook(w, cc.Class);
            for (int level = 0; level <= 9; level++)
            {
                foreach (int spell in cc.KnownSpells[level]) Add(spell, level);
                if (CreatureRules.SpellSlots(w, c, cc.Class, level) <= 0) continue;
                if (!picks) foreach (int spell in CreatureRules.ClassSpellsFor(w, c, cc.Class, level, cc.School)) Add(spell, level);
                if (level >= 1)
                {
                    Add(Spells.ForkDomainSpells.Raw(w, cc.Domain1, level), level);
                    Add(Spells.ForkDomainSpells.Raw(w, cc.Domain2, level), level);
                    foreach (int extra in ForkVariantEffects.ExtraDomains(w, c, cc.Class)) Add(Spells.ForkDomainSpells.Raw(w, extra, level), level);
                }
            }
        }
        return held;
    }

    /// <summary>How many held spells carry one of the descriptor bits (prc_spells.2da Descriptor), and the highest level among them (-1 for none).</summary>
    public static (int Count, int Highest) SpellsOfDescriptor(World w, Creature c, int bits)
    {
        var table = w.Resources.TwoDA("prc_spells");
        int count = 0, highest = -1;
        foreach (var (spell, level) in SpellsHeld(w, c))
        {
            if (spell >= table.RowCount || (CreatureRules.Hex(table.Get(spell, "Descriptor")) & bits) == 0) continue;
            count++;
            highest = Math.Max(highest, level);
        }
        return (count, highest);
    }

    /// <summary>
    /// Everything a level in the class asks of the creature, met or not: the rules of the class itself (it exists, is
    /// open to players, the level cap, first level, the number of classes, the class's own maximum, alignment) and then
    /// every row of its prerequisite table in the table's order. <see cref="ClassErrors"/> is made from this list.
    /// </summary>
    public static List<ClassPrerequisite> Prerequisites(World w, Creature c, int cls, bool player = true, bool checkVariables = true)
    {
        var list = new List<ClassPrerequisite>();
        ClassPrerequisite Rule(string type, int need, int have, bool met, string text, string code = "class", bool waived = false)
        {
            var p = new ClassPrerequisite { Type = type, Need = need, Have = have, Met = met, Text = text, Code = code, Source = "class", Waived = waived };
            list.Add(p);
            return p;
        }
        if (!ClassExists(w, cls)) { Rule("EXISTS", 1, 0, false, "That class does not exist."); return list; }
        string name = ClassName(w, cls);
        bool open = IsPlayerClass(w, cls);
        // Forced racial Hit Dice: the race's own class is open while its Hit Dice are owed, whatever its table says.
        bool racialDice = Rules.ForkRacialHitDice.Taking(w, c, cls) || player && checkVariables && RacialClassOwed(w, c, cls);
        Rule("PLAYERCLASS", 1, open ? 1 : 0, open, $"{name} is not available to players.", waived: !player || racialDice);
        int total = c.TotalLevel, current = CreatureRules.ClassLevel(c, cls);
        Rule("LEVELCAP", CreatureRules.MaxLevel, total, total < CreatureRules.MaxLevel, "The maximum level has been reached.");
        bool prestige = IsPrestige(w, cls);
        Rule("FIRSTLEVEL", 1, total, !(total == 0 && prestige), $"{name} is a prestige class and cannot be taken at first level.", waived: !prestige || racialDice);
        // A player's own multiclass limit (NWNX_Creature_SetMulticlassLimit) lowers the server's for classes not yet taken.
        int maxClasses = MaxClasses(w);
        if (c.IsPC && c.Overrides is { MulticlassLimit: > 0 } mc) maxClasses = Math.Min(maxClasses, mc.MulticlassLimit);
        int taken = Rules.ForkRaceCast.Count(c);
        Rule("CLASSCOUNT", maxClasses, taken, !(current == 0 && taken >= maxClasses), $"A character can have at most {maxClasses} classes.", waived: current > 0);
        int max = Classes(w).GetInt(cls, "MaxLevel");
        // A class open to the original's highest character level has no limit of its own.
        bool capped = max is > 0 and < CreatureRules.StandardMaxLevel;
        // Request 252 (DMG ch.6, CAr): under the tabletop rules a ten-level prestige class goes on past 10 once the
        // character is epic: the level taken must bring it to 21 or more.
        const int FirstEpicLevel = 21;
        if (capped && max == 10 && current >= max && prestige && !Rules.ForkMetaMagic.Classic(w))
            Rule("CLASSMAX", FirstEpicLevel, total + 1, total + 1 >= FirstEpicLevel, $"{name} levels past {max} need an epic character (level {FirstEpicLevel} or higher).");
        else
            Rule("CLASSMAX", capped ? max : 0, current, !(capped && current >= max), $"{name} has a maximum of {max} levels.", waived: !capped);
        // classes.2da EpicLevel: a class whose table goes past it (the blade prestige classes: MaxLevel above 10) opens
        // those levels only to a character past level 20.
        int epic = Classes(w).GetInt(cls, "EpicLevel", -1);
        if (epic > 0 && current >= epic && !(capped && max == 10))
            Rule("CLASSEPIC", FirstEpicLevel, total + 1, total + 1 >= FirstEpicLevel, $"{name} levels past {epic} need an epic character (level {FirstEpicLevel} or higher).");
        string? racialHd = Rules.ForkRacialHitDice.Refusal(w, c, cls);
        Rule("RACIALHD", 1, racialHd == null ? 1 : 0, racialHd == null, racialHd ?? "", waived: racialHd == null);
        // The class's own conditions kept in rules code: a monster class's, or the Baelnorn's phylactery stage.
        string? monster = Rules.ForkMonsterClass.Refusal(w, c, cls) ?? Rules.BaelnornRules.Refusal(w, c, cls) ?? Rules.ForkTemplateClass.Refusal(w, c, cls) ?? Rules.ForkTemplates.ClassRefusal(w, c, cls);
        Rule("MONSTERCLASS", 1, monster == null ? 1 : 0, monster == null, monster ?? "", waived: monster == null);
        // A class whose levels aren't all built yet: listed only when it refuses.
        if (Rules.BaelnornRules.Refusal(w, c, cls) is { } unbuilt) Rule("UNBUILT", 1, 0, false, unbuilt);
        bool aligned = AlignmentAllowed(w, cls, c.LawfulChaotic, c.GoodEvil) && !Rules.ForkFallen.OutOfAlignment(w, c, cls);
        Rule("ALIGNMENT", 1, aligned ? 1 : 0, aligned, $"Your alignment does not allow {name} levels.", "alignment");
        bool oath = Combat.KensaiRules.BarsLevel(w, c, cls);
        Rule("OATH", 1, oath ? 0 : 1, !oath, $"You have broken your oath and need an atonement before taking {name} levels.", "alignment", waived: !oath);
        // A fallen class (request 420): listed only when it refuses.
        if (Rules.ForkFallen.Is(w, c, cls) && !(!aligned && Rules.ForkFallen.Lapsed(w, c, cls))) Rule("FALLEN", 1, 0, false, $"You have fallen from {name} and need an atonement before taking more levels.", "alignment");
        list.AddRange(TablePrerequisites(w, c, cls, checkVariables && !racialDice));
        return list;
    }

    /// <summary>The refusals in a list of conditions: the single ones in order, then each unmet group once.</summary>
    static List<RuleError> Refusals(IEnumerable<ClassPrerequisite> conditions)
    {
        var errors = new List<RuleError>();
        var groups = new List<ClassPrerequisite>();
        foreach (var p in conditions)
        {
            if (p.Group.Length == 0) { if (p.Blocks) errors.Add(new(p.Code, p.Text)); }
            else if (p.Blocks && !groups.Any(g => g.Group == p.Group)) groups.Add(p);
        }
        foreach (var g in groups) errors.Add(new(g.Code, g.Text));
        return errors;
    }

    /// <summary>The rows of the class's prerequisite table, each measured on the creature.</summary>
    static List<ClassPrerequisite> TablePrerequisites(World w, Creature c, int cls, bool checkVariables)
    {
        var list = new List<ClassPrerequisite>();
        var t = Sub(w, ForkPnpClassTables.PreReqTable(w, cls));   // tabletop rules: ForkPnpPreReq when filled
        var needs = new Dictionary<string, int>();
        // In a group that counts its rows, a feat that counts as others (ForkCountsAs) fills one of them only.
        var aliased = new Dictionary<string, HashSet<int>>();
        bool CountedFeat(string group, int feat)
        {
            if (HasFeatItself(w, c, feat)) return true;
            if (!aliased.TryGetValue(group, out var used)) aliased[group] = used = new HashSet<int>();
            int from = AliasOf(w, c, feat, used);
            return from >= 0 && used.Add(from);
        }
        var order = new List<string>();
        for (int r = 0; r < t.RowCount; r++)
        {
            string type = t.Get(r, "ReqType").ToUpperInvariant();
            string p1 = t.Get(r, "ReqParam1"), p2 = t.Get(r, "ReqParam2"), p3 = t.Get(r, "ReqParam3");
            int i1 = t.GetInt(r, "ReqParam1", -1), i2 = t.GetInt(r, "ReqParam2", 0), i3 = t.GetInt(r, "ReqParam3", 0);
            var p = new ClassPrerequisite { Row = r, Type = type, Param1 = p1, Param2 = p2, Param3 = p3, Need = 1 };
            void Yes(bool met, string text, string name = "") { p.Met = met; p.Have = met ? 1 : 0; p.Text = text; p.Name = name; }
            void Amount(int need, int have, string text, string name = "") { p.Need = need; p.Have = have; p.Met = have >= need; p.Text = text; p.Name = name; }
            void In(string group) { p.Group = group; if (!order.Contains(group)) order.Add(group); }
            switch (type)
            {
                case "FEAT": Yes(HasPrerequisiteFeat(w, c, i1), NeedsFeat(w, i1), FeatName(w, i1)); break;
                case "SKILL": Amount(i2, CreatureRules.SkillRankBase(c, i1), NeedsSkill(w, i1, i2), SkillName(w, i1)); break;
                case "CHARLEVEL": Amount(i1, c.TotalLevel, $"Requires character level {i1}."); break;   // request 693
                case "BAB": Amount(i1, Math.Max(CreatureRules.BaseAttackBonus(w, c), ForkDragons.HitDiceAttack(w, c)), NeedsAttack(i1)); break;
                case "VAR":
                {
                    int have = c.Locals.Ints.GetValueOrDefault(p1);
                    // Blade prestige classes: PRC8 counts maneuvers it taught itself, so the ones known here answer too.
                    p.Need = i2; p.Have = have; p.Met = have == i2 || MartialPrestige.Met(w, c, p1); p.Name = p1;
                    p.Text = $"This class is not allowed here ({p1}).";
                    p.Check = PrerequisiteCheck.Script; p.Source = "character";
                    // PRC8 closes a racial class at the race's starting Hit Dice; a true dragon ages by going on in it.
                    // A henchman goes on in a class it has: PRC8 closes those too (a goblin's own humanoid levels).
                    p.Waived = !checkVariables || (cls == ForkDragons.DragonClass && ForkDragons.IsTrueDragon(w, c))
                        || HenchmanChoice.GoesOn(c, cls);
                    break;
                }
                case "MODVAR":
                {
                    int have = w.Module.Locals.Ints.GetValueOrDefault(p1);
                    p.Need = i2; p.Have = have; p.Met = have == i2; p.Name = p1;
                    p.Text = NeedsModule(p1);
                    p.Check = PrerequisiteCheck.Script; p.Source = "module";
                    p.Waived = !checkVariables;
                    break;
                }
                case "ARCSPELL": Amount(i1, HighestSpellLevel(w, c, arcaneOnly: true), NeedsArcane(i1)); break;
                case "SPELL": Amount(i1, HighestSpellLevel(w, c, arcaneOnly: false), NeedsSpells(i1)); break;
                case "DIVSPELL": Amount(i1, HighestSpellLevel(w, c, arcaneOnly: false, divineOnly: true), NeedsDivine(i1)); break;
                case "SPELLDESC":
                {
                    int bits = CreatureRules.Hex(p1), count = Math.Max(1, i2);
                    var (have, highest) = SpellsOfDescriptor(w, c, bits);
                    p.Need = count; p.Have = have; p.Met = have >= count && (i3 <= 0 || highest >= i3);
                    p.Text = NeedsDescriptor(bits, count, i3); p.Name = DescriptorName(bits);
                    break;
                }
                case "NOBARRED": Yes(!ForkIncantatrix.GaveUp(w, c, i1), NeedsSchool); break;
                case "LANG":
                    // tabletop rules: the language (fork_language.2da row ReqParam1) must have been learnt; NPCs aren't asked
                    Yes(!ForkLanguages.Missing(w, c, i1), NeedsLanguage(w, i1), ForkLanguages.Name(w, i1));
                    p.Waived = !c.IsPC;
                    break;
                case "UNLIFESCAR":
                    // Hunter of the Dead: drained by an undead once; NPCs aren't asked
                    Yes(Combat.HunterOfTheDeadRules.Scarred(w, c), NeedsScar);
                    p.Waived = !c.IsPC;
                    break;
                // deeds done once (Combat.ForkDeeds); NPCs aren't asked
                case "BLADEDUEL": Yes(Combat.ForkDeeds.Has(c, Combat.ForkDeeds.Duel), NeedsDuel); p.Waived = !c.IsPC; break;
                case "ILLITHIDSLAIN": Yes(Combat.ForkDeeds.Has(c, Combat.ForkDeeds.Illithid), NeedsIllithid); p.Waived = !c.IsPC; break;
                case "DEED": Yes(Combat.ForkDeedTable.Has(w, c, p1), Combat.ForkDeedTable.Needs(w, p1), p1); p.Waived = !c.IsPC; break;   // request 551: fork_deed
                // request 569: ReqParam1 a deity's name (empty = the character's own): the alignment is the deity's or one step from it (fork_deity); NPCs aren't asked
                case "DEITY_NEAR":
                    { string god = string.IsNullOrWhiteSpace(p1) ? c.Deity : p1; Yes(ForkDeity.Near(w, c, god), "Your alignment must be within one step of your deity's.", p1); p.Waived = !c.IsPC; break; }
                case "UNDERGROUND": Yes(Combat.ForkDeeds.Has(c, Combat.ForkDeeds.Ordeal), NeedsOrdeal); p.Waived = !c.IsPC; break;
                // psionics of the fork's own, which the classic rules don't have
                case "PSIPOINT":
                    Amount(1, ForkPsionics.MaxPoints(w, c), NeedsPsiPoint);
                    p.Waived = !ForkPsionics.On(w);
                    break;
                // request 472: POWER, ReqParam1 a spells.2da row (a psionic power): some manifesting class of the creature has it (learnt, given or lent)
                case "POWER":
                    Yes(ClassesWithPowers(w, c).Any(k => ForkPsionics.PowerLevel(w, c, k, i1) >= 0), NeedsPower(w, i1), SpellName(w, i1));
                    p.Waived = !ForkPsionics.On(w);
                    break;
                case "PSILEVEL":
                    Amount(i1, c.Classes.Count == 0 ? -1 : c.Classes.Max(k => ForkPsionics.MaxPowerLevel(w, c, k.Class)), NeedsPowers(i1));
                    p.Waived = !ForkPsionics.On(w);
                    break;
                // incarnum (request 461): ESSENTIA N (the essentia pool), MELDS N (soulmelds the creature can have shaped, best class), CHAKRA name or
                // bit (a chakra a soulmeld may be bound to: Crown Feet Palm Arm Brow Shoulder Throat Waist Heart Soul Totem, or the number)
                case "ESSENTIA":
                    Amount(i1, ForkIncarnum.EssentiaPool(w, c), NeedsEssentia(i1));
                    p.Waived = !ForkIncarnum.Enabled(w);
                    break;
                case "MELDS":
                    Amount(i1, ForkIncarnum.ClassesOf(w, c).Select(k => ForkIncarnum.MaxMelds(w, c, k)).DefaultIfEmpty(0).Max(), NeedsMelds(i1));
                    p.Waived = !ForkIncarnum.Enabled(w);
                    break;
                case "CHAKRA":
                {
                    var chakra = Enum.TryParse<ForkIncarnum.Chakra>(p1, true, out var named) && named != 0 ? named : (ForkIncarnum.Chakra)i1;
                    var open = ForkIncarnum.Chakra.None;
                    foreach (int k in ForkIncarnum.ClassesOf(w, c)) open |= ForkIncarnum.LinkableChakras(w, c, k);
                    Yes((open & chakra) != 0, NeedsChakra(chakra), chakra.ToString());
                    p.Waived = !ForkIncarnum.Enabled(w);
                    break;
                }
                // fork additions: ALIGNMENT (ReqParam1 the alignments allowed, "LG;NG" or bits LG LN LE NG N NE CG CN CE),
                // DR (ReqParam1 the amount, ReqParam2 the power it must hold against: 0 "/magic"), ABILITY (ReqParam1 0-5, ReqParam2 the base score).
                case "ALIGNMENT":
                {
                    int cells = AlignmentCells(p1);
                    Yes((cells & (1 << AlignmentCell(c))) != 0, NeedsAlignment(cells));
                    break;
                }
                case "DR": Amount(i1, ForkFeatGifts.Reduction(w, c, Math.Max(0, i2)), NeedsReduction(i1, i2)); break;
                case "ABILITY" when i1 is >= 0 and <= 5:
                    Amount(i2, CreatureRules.AbilityScore(w, c, i1, baseOnly: true), NeedsAbility(i1, i2), AbilityColumns[i1].ToUpperInvariant());
                    break;
                case "LANGPICK":
                    var among = ForkLanguages.Among(p1);
                    Amount(i2, among.Count(l => ForkLanguages.HasLearnt(c, l)), NeedsLanguages(w, among, i2));
                    p.Met = !ForkLanguages.TooFew(w, c, among, i2);
                    p.Waived = !c.IsPC;
                    break;
                case "CLASSNOT":
                    p.Need = 0; p.Have = CreatureRules.ClassLevel(c, i1); p.Met = p.Have == 0; p.Text = NotClass(w, i1); p.Name = ClassName(w, i1);
                    break;
                case "NOTRACE":
                    p.Need = 0; p.Have = c.IsRace(i1) ? 1 : 0; p.Met = p.Have == 0; p.Text = NotRace(w, i1); p.Name = RaceName(w, i1);
                    break;
                case "DOMAIN": Yes(HasDomain(w, c, i1), NeedsDomain(w, i1), DomainName(w, i1)); break;
                case "FEATOR": Yes(HasPrerequisiteFeat(w, c, i1), "", FeatName(w, i1)); In(type); break;
                case "SPELLOR": Yes(ForkSummoning.CanCast(w, c, i1), "", SpellName(w, i1)); In(type); break;
                case "RACE": Yes(c.IsRace(i1), "", RaceName(w, i1)); In(type); break; // an elf subrace counts as an elf
                case "CLASSOR": Yes(CreatureRules.ClassLevel(c, i1) > 0, "", ClassName(w, i1)); In(type); break;
                case "GENDER": Yes(c.Gender == i1, "", GenderName(i1)); In(type); break;
                case "DEITY":
                    // the deity field of the character sheet
                    Yes(HasDeity(c, p1), "", string.Join(" or ", DeityNames(p1)));
                    In(type);
                    break;
                case "FEATGRP": Yes(CountedFeat($"G{i2}", i1), "", MemberName(w, type, i1, i3)); In($"G{i2}"); break;
                case "CLASSGRP": Yes(CreatureRules.ClassLevel(c, i1) > 0, "", MemberName(w, type, i1, i3)); In($"G{i2}"); break;
                case "RACEGRP": Yes(c.IsRace(i1), "", MemberName(w, type, i1, i3)); In($"G{i2}"); break;
                case "DOMAINGRP": Yes(HasDomain(w, c, i1), "", MemberName(w, type, i1, i3)); In($"G{i2}"); break;
                case "SKILLGRP": Amount(i3, CreatureRules.SkillRankBase(c, i1), "", MemberName(w, type, i1, i3)); In($"G{i2}"); break;
                // 194 (rest): a basic attack bonus (P1), a saving throw (P1 which 1-3, P3 the score) or the highest spell level (P1) as one of the rows of group P2
                case "BABGRP": Amount(i1, Math.Max(CreatureRules.BaseAttackBonus(w, c), ForkDragons.HitDiceAttack(w, c)), "", MemberName(w, type, i1, i3)); In($"G{i2}"); break;
                case "SAVEGRP" when i1 is >= 1 and <= 3: Amount(i3, CreatureRules.PrerequisiteSave(w, c, i1), "", MemberName(w, type, i1, i3)); In($"G{i2}"); break;
                case "SPELLGRP": Amount(i1, HighestSpellLevel(w, c, arcaneOnly: false), "", MemberName(w, type, i1, i3)); In($"G{i2}"); break;
                // Request 759.
                case "CASTGRP": Yes(ForkSummoning.CanCast(w, c, i1), "", SpellName(w, i1)); In($"G{i2}"); break;
                case "SIZE": Amount(i1, c.Size - c.SizeShift, $"Requires size {SizeName(i1)} or larger.", SizeName(i1)); break;
                case "CASTERLEVEL": Amount(i1, HighestCasterLevel(w, c, i2), NeedsCasterLevel(i1, i2)); break;
                case "NODEITY": Yes(c.Deity.Trim().Length == 0, "Cannot be taken by a character with a patron deity."); break;
                case "DARKVISION":
                    Yes(CreatureRules.HasFeat(w, c, CreatureRules.FeatDarkvision, ignoreUses: true) || ForkSenses.Darkvision(w, c, 0) > 0 || ForkSenses.Stage(w, c).Dark > 0,
                        "Requires darkvision.");
                    break;
                case "FLY": Yes(ForkFlight.HasWings(w, c), "Requires a fly speed."); break;
                case "NOTTYPE": Yes(!CreatureRules.CreatureType(w, c).Equals(p1.Replace('_', ' '), StringComparison.OrdinalIgnoreCase), $"Cannot be taken by a creature of the type {p1.Replace('_', ' ')}.", p1); break;
                case "GRPNEED":
                    // how many of numbered group ReqParam1 must hold; says nothing by itself
                    needs[$"G{i1}"] = Math.Max(1, i2);
                    p.Need = Math.Max(1, i2); p.Met = true; p.Check = PrerequisiteCheck.None; p.Group = $"G{i1}";
                    break;
                // ReqParam3 of the SKILLOF rows, ReqParam2 of the FEATOF rows: how many of the rows must hold
                case "SKILLOF":
                {
                    string g = $"SKILLOF:{i2}:{t.GetInt(r, "ReqParam3", 1)}";
                    needs[g] = t.GetInt(r, "ReqParam3", 1);
                    Amount(i2, CreatureRules.SkillRankBase(c, i1), "", SkillName(w, i1));
                    In(g);
                    break;
                }
                case "FEATOF":
                    needs[$"FEATOF:{i2}"] = i2;
                    Yes(CountedFeat($"FEATOF:{i2}", i1), "", FeatName(w, i1));
                    In($"FEATOF:{i2}");
                    break;
                case "SCHOOLSPELLS":
                {
                    var (known, highest) = ForkFeatTables.SchoolSpells(w, c, i1);
                    p.Need = i2; p.Have = known; p.Met = known >= i2 && highest >= i3;
                    p.Text = NeedsSchoolSpells(w, i1, i2, i3); p.Name = SchoolName(w, i1);
                    break;
                }
                case "SAVE" when i1 is >= 1 and <= 3:
                    Amount(i2, CreatureRules.PrerequisiteSave(w, c, i1), NeedsSave(i1, i2), SaveName(i1));
                    break;
                default:
                    // ALIGN: met (prog_prereq); any other type: ignored.
                    p.Met = true; p.Check = PrerequisiteCheck.None;
                    break;
            }
            list.Add(p);
        }
        foreach (string group in order)
        {
            var members = list.Where(p => p.Group == group && p.Type != "GRPNEED").ToList();
            int need = needs.GetValueOrDefault(group, 1), have = members.Count(p => p.Met);
            var names = members.Select(p => p.Name).ToList();
            string text = group switch
            {
                "FEATOR" or "RACE" or "CLASSOR" => NeedsOne(group, names),
                "SPELLOR" => NeedsOne(group, names.Distinct().ToList()),
                "GENDER" => NeedsGender(names.Distinct()),
                "DEITY" => NeedsDeity(names.Distinct()),
                _ when group.StartsWith("SKILLOF:", StringComparison.Ordinal) => NeedsSome("SKILLOF", int.Parse(group.Split(':')[1]), need, names),
                _ when group.StartsWith("FEATOF:", StringComparison.Ordinal) => NeedsSome("FEATOF", 0, need, names),
                _ => NeedsSome(need, names),
            };
            foreach (var p in list.Where(p => p.Group == group))
                (p.GroupNeed, p.GroupHave, p.GroupMet, p.Text) = (need, have, have >= need, text);
        }
        // A count for a group no row belongs to asks nothing.
        foreach (var p in list.Where(p => p.Type == "GRPNEED" && !order.Contains(p.Group))) p.GroupMet = true;
        return list;
    }

    /// <summary>One of the creature's classes has the domain.</summary>
    static bool HasDomain(World w, Creature c, int domain) => domain >= 0 && c.Classes.Any(cc => cc.Level > 0 && (cc.Domain1 == domain || cc.Domain2 == domain || ForkVariantEffects.ExtraDomains(w, c, cc.Class).Contains(domain)));
}
