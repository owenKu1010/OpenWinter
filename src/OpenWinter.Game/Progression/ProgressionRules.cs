using System.Runtime.CompilerServices;
using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Progression;

/// <summary>
/// Character creation and level-up rules, read entirely from the module's 2DAs (haks first):
/// classes.2da (PlayerClass, prerequisites, alignment restrictions, tables), racialtypes.2da
/// (point buy, extra feats and skill points), cls_feat_* / cls_bfeat_* / cls_skill_* /
/// cls_spkn_* / cls_spgn_* / cls_pres_* / cls_stat_*, feat.2da prerequisites, skills.2da,
/// spells.2da, domains.2da, spellschools.2da and the CHARGEN_* rows of ruleset.2da.
/// Everything here is pure: it reads a creature and returns answers without changing it.
/// </summary>
public static partial class ProgressionRules
{
    /// <summary>How many classes a character may have: ruleset.2da MULTICLASS_LIMIT (EE allows 1 to 8; 3 without the row).</summary>
    public static int MaxClasses(World w) => Math.Clamp(Ruleset.Int(w, "MULTICLASS_LIMIT", 3), 1, 8);

    static readonly string[] AbilityColumns = { "Str", "Dex", "Con", "Int", "Wis", "Cha" };
    static readonly string[] FeatAbilityColumns = { "MINSTR", "MINDEX", "MINCON", "MININT", "MINWIS", "MINCHA" };

    static TwoDA Classes(World w) => w.Resources.TwoDA("classes");
    static TwoDA Races(World w) => w.Resources.TwoDA("racialtypes");
    static TwoDA FeatTable(World w) => w.Resources.TwoDA("feat");
    static TwoDA SkillTable(World w) => w.Resources.TwoDA("skills");

    static TwoDA Sub(World w, string name) => name.Length == 0 ? TwoDA.Empty : w.Resources.TwoDA(name.ToLowerInvariant());

    // ------------------------------------------------------------------ classes

    public static bool ClassExists(World w, int cls) => cls >= 0 && cls < Classes(w).RowCount && Classes(w).Get(cls, "Label").Length > 0 && Classes(w).Get(cls, "Name").Length > 0;
    public static bool IsPlayerClass(World w, int cls) => ClassExists(w, cls) && Classes(w).GetInt(cls, "PlayerClass") == 1;
    /// <summary>
    /// A prestige class is never available at first level: one with a prerequisite table, unless classes.2da EpicLevel
    /// -1 marks it a base class (PRC gives its base classes tables holding a script switch). A table-less class with
    /// another EpicLevel is a base class as before, except this fork's own rows (256 on): their EpicLevel alone decides,
    /// some prestige classes having no prerequisite a table can hold.
    /// </summary>
    public static bool IsPrestige(World w, int cls)
    {
        int epic = Classes(w).GetInt(cls, "EpicLevel", 0);
        return epic != -1 && (ForkPnpClassTables.PreReqTable(w, cls).Length > 0 || (cls >= 256 && epic > 0));
    }
    public static int HitDie(World w, int cls) => Math.Max(1, Classes(w).GetInt(cls, "HitDie", 8));

    /// <summary>The same for one level of the class: 0 for a monster class level that gives no Hit Die.</summary>
    public static int HitDie(World w, int cls, int classLevel) => Rules.ForkMonsterClass.EmptyLevel(w, cls, classLevel) ? 0 : HitDie(w, cls);

    /// <summary>
    /// classes.2da AlignRestrict (0x01 neutral, 0x02 lawful, 0x04 chaotic, 0x08 good, 0x10 evil),
    /// AlignRstrctType (0x1 law/chaos axis, 0x2 good/evil axis) and InvertRestrict (the flags list
    /// the allowed alignments instead of the forbidden ones).
    /// </summary>
    public static bool AlignmentAllowed(World w, int cls, int lawChaos, int goodEvil)
    {
        var t = Classes(w);
        var (restrict, type) = ForkPnpClassTables.Alignment(w, cls);   // tabletop rules: ForkPnpAlign* when filled
        if (restrict == 0 || type == 0) return true;
        bool invert = t.GetInt(cls, "InvertRestrict") != 0;
        int lc = CreatureRules.LawChaos(lawChaos), ge = CreatureRules.GoodEvil(goodEvil);
        int lcFlag = lc == NwRules.AlignLawful ? 0x02 : lc == NwRules.AlignChaotic ? 0x04 : 0x01;
        int geFlag = ge == NwRules.AlignGood ? 0x08 : ge == NwRules.AlignEvil ? 0x10 : 0x01;
        // PRC refuses an incarnate of two neutral axes (IncarnateAlignment), which the columns can't say.
        if (cls == PrcRecommend.Incarnate && lcFlag == 0x01 && geFlag == 0x01 && PrcRecommend.Applies(w)) return false;
        bool match = ((type & 1) != 0 && (restrict & lcFlag) != 0) || ((type & 2) != 0 && (restrict & geFlag) != 0);
        return invert ? match : !match;
    }

    /// <summary>
    /// Why a creature can't take its next level in a class (empty when it can). Players may only take
    /// classes.2da PlayerClass rows; first-level characters only base classes.
    /// </summary>
    public static List<RuleError> ClassErrors(World w, Creature c, int cls, bool player, bool checkVariables = true)
    {
        if (c.Locals.Ints.GetValueOrDefault(Rules.ForkCheat.NoPrereqLocal) != 0 && ClassExists(w, cls)) return new();   // request 687: a test character
        // The table's rows aren't asked of a first-level character that wants a prestige class: the one refusal is enough.
        bool rows = ClassExists(w, cls) && (c.TotalLevel > 0 || !IsPrestige(w, cls));
        var errors = Refusals(Prerequisites(w, c, cls, player, checkVariables).Where(p => p.Row < 0 || rows));
        // 接口 285: the class of a replaced system.
        if (ClassExists(w, cls) && !Rules.ForkSystems.Offers(w, "classes", cls)) errors.Add(new("class", "Not in the version of its system this game plays."));
        if (Rules.ForkSystems.Refusal(w, c, cls) is { } why) errors.Add(new("class", why));
        if (player && checkVariables && RacialHitDiceOwed(w, c, cls) is { } owed) errors.Add(new("class", owed));
        return errors;
    }

    /// <summary>
    /// Request 347: a race with racial Hit Dice (ecl.2da RaceHD levels of RaceClass) takes those levels before any other
    /// class, as PRC8's prc_enforce_feat RacialHD() sees to after the fact. The refusal, or null when the level may go
    /// in <paramref name="cls"/>.
    /// </summary>
    public static string? RacialHitDiceOwed(World w, Creature c, int cls)
    {
        var ecl = w.Resources.TwoDA("ecl");
        if (c.Race < 0 || c.Race >= ecl.RowCount) return null;
        int hd = ecl.GetInt(c.Race, "RaceHD", 0), rc = ecl.GetInt(c.Race, "RaceClass", -1);
        if (hd <= 0 || rc < 0 || cls == rc) return null;
        int left = hd - CreatureRules.ClassLevel(c, rc);
        return left > 0 ? $"Your race's Hit Dice come first: {left} more level(s) of {ClassName(w, rc)}." : null;
    }

    /// <summary>
    /// Whether <paramref name="cls"/> is the race's own class with racial Hit Dice still owed (request 347). Such a class is
    /// open to a player whatever its table says, as with forced racial Hit Dice: Monstrous, Humanoid and the other racial
    /// classes aren't player classes, and an Arkamoi (4 Hit Dice of Monstrous) was refused every class at its second level.
    /// </summary>
    public static bool RacialClassOwed(World w, Creature c, int cls)
    {
        var ecl = w.Resources.TwoDA("ecl");
        if (c.Race < 0 || c.Race >= ecl.RowCount) return false;
        int hd = ecl.GetInt(c.Race, "RaceHD", 0), rc = ecl.GetInt(c.Race, "RaceClass", -1);
        return hd > 0 && cls == rc && CreatureRules.ClassLevel(c, rc) < hd;
    }

    /// <summary>
    /// cls_pres_* prerequisites: FEAT, FEATOR (any one; <see cref="HasPrerequisiteFeat"/>), SKILL (ranks), RACE (any one), BAB, VAR
    /// (local int on the character equals the value; modules set e.g. X1_AllowShadow to bar a class),
    /// ARCSPELL / SPELL (highest castable arcane / any spell level), CLASSOR (any one), CLASSNOT, and
    /// EE's SAVE (ReqParam1 1 Fortitude, 2 Reflex, 3 Will; ReqParam2 the least class save plus feat save
    /// bonuses, without ability modifiers or effects; other save types are met). Measured on nwserver
    /// (parity suite prog_prereq); ALIGN rows block nothing there (ReqParam1 1, ReqParam2 0 under any
    /// alignment), so they are met here too.
    /// This fork adds SPELLDESC, NOTRACE, MODVAR, DOMAIN, GENDER, DEITY and the numbered groups FEATGRP, CLASSGRP,
    /// RACEGRP, DOMAINGRP, SKILLGRP with GRPNEED, and SKILLOF (skill, ranks, ReqParam3 how many of the rows), FEATOF (feat,
    /// how many of the rows), SCHOOLSPELLS (school, how many different spells, ReqParam3 the level one of them needs)
    /// (docs/FORK_API.md); <see cref="Prerequisites"/> gives every row measured.
    /// </summary>
    public static List<RuleError> PrerequisiteErrors(World w, Creature c, int cls, bool checkVariables = true) =>
        Refusals(TablePrerequisites(w, c, cls, checkVariables));

    /// <summary>
    /// A feat a class requires: the creature's own, or for a player one on its creature skin, where PRC8 puts the feats its
    /// classes give (a swordsage's Discipline Focus). Worn items and effects don't count, nor does the skin on a server
    /// that enforces legal characters: its check replays the levels without it and would refuse the character later.
    /// </summary>
    static bool HasPrerequisiteFeat(World w, Creature c, int feat)
    {
        return HasFeatItself(w, c, feat) || AliasOf(w, c, feat, null) >= 0;
    }

    static bool HasFeatItself(World w, Creature c, int feat) =>
        c.Feats.Contains(feat) || ManeuverFeats.Known(w, c, feat) || SkinFeats(w, c).Contains(feat) || Rules.ForkFeatTables.StandsFor(w, c.Feats, feat);

    /// <summary>A feat of the creature that counts as <paramref name="feat"/> (feat.2da ForkCountsAs) and isn't in <paramref name="used"/>, or -1.</summary>
    static int AliasOf(World w, Creature c, int feat, ICollection<int>? used)
    {
        foreach (int from in Rules.ForkFeatAlias.Sources(w, feat))
            if (used?.Contains(from) != true && HasFeatItself(w, c, from)) return from;
        return -1;
    }

    /// <summary>
    /// What a player's creature skin (template, race, class) adds to an ability: counted as the character's own score for
    /// skill points and feat requirements, as the character sheet shows it white. None on a server that enforces legal characters.
    /// A fork template's ability adjustment counts too (3.5: it is part of the score, as a race's is), as the sheet shows it white.
    /// </summary>
    static int SkinAbility(World w, Creature c, int ability) =>
        ForkTemplates.AbilityBonus(w, c, ability)
        + (!c.IsPC || w.System<ProgressionSystem>().EnforceLegalCharacters ? 0 : CreatureRules.SkinAbility(w, c, ability));

    /// <summary>
    /// The feats on a player's creature skin. They meet other feats' and classes' requirements and aren't offered again
    /// at a level-up. None on a server that enforces legal characters (see <see cref="HasPrerequisiteFeat"/>).
    /// </summary>
    static HashSet<int> SkinFeats(World w, Creature c)
    {
        if (!c.IsPC || w.System<ProgressionSystem>().EnforceLegalCharacters) return new();
        var table = w.Resources.TwoDA("iprp_feats");
        return CreatureRules.EquippedProperties(c)
            .Where(e => e.Slot == EquipSlot.CreatureArmour && e.Prop.Type == NwRules.IpBonusFeat)
            .Select(e => table.GetInt(e.Prop.SubType, "FeatIndex", -1)).Where(f => f >= 0).ToHashSet();
    }

    static string SchoolName(World w, int school) =>
        w.Resources.TwoDA("spellschools").GetInt(school, "StringRef", -1) is >= 0 and var strref ? w.Resources.TlkString((uint)strref) : $"#{school}";

    static string SaveName(int save) => save switch { 1 => "Fortitude", 2 => "Reflex", _ => "Will" };

    /// <summary>The highest spell level the creature can cast (has a slot for), or -1.</summary>
    public static int HighestSpellLevel(World w, Creature c, bool arcaneOnly, bool divineOnly = false)
    {
        int best = -1;
        foreach (var cc in c.Classes)
        {
            if (!CreatureRules.IsSpellCaster(w, cc.Class)) continue;
            if (arcaneOnly && Classes(w).GetInt(cc.Class, "Arcane") == 0) continue;
            if (divineOnly && Classes(w).GetInt(cc.Class, "Arcane") != 0) continue;
            for (int lvl = 9; lvl > best; lvl--)
                if (CreatureRules.SpellSlots(w, c, cc.Class, lvl) > 0 || (lvl == 0 && CasterTableValue(w, c, cc.Class, 0) >= 0)) { best = lvl; break; }
        }
        return best;
    }

    static int CasterTableValue(World w, Creature c, int cls, int level)
    {
        var t = ForkVariantEffects.CastTable(w, c, cls, "SpellGainTable");   // a class variant may replace the progression (request 367)
        int cl = Math.Min(CreatureRules.CasterLevel(w, c, cls), t.RowCount);
        if (cl <= 0) return -1;
        var raw = t.Get(cl - 1, $"SpellLevel{level}");
        return raw.Length == 0 ? -1 : t.GetInt(cl - 1, $"SpellLevel{level}");
    }

    // ------------------------------------------------------------------ abilities

    public static int PointBuyBudget(World w, int race) => Races(w).GetInt(race, "AbilitiesPointBuyNumber", 30);
    public static int AbilityMin(World w) => Ruleset.Int(w, "CHARGEN_BASE_ABILITY_MIN", 8);
    public static int AbilityMax(World w) => Ruleset.Int(w, "CHARGEN_BASE_ABILITY_MAX", 18);

    /// <summary>Point-buy cost of one base score: 1 per point up to CHARGEN_ABILITY_COST_INCREMENT2, then 2, then 3 (ruleset.2da).</summary>
    public static int PointBuyCost(World w, int score)
    {
        int min = AbilityMin(w);
        int inc2 = Ruleset.Int(w, "CHARGEN_ABILITY_COST_INCREMENT2", 14);
        int inc3 = Ruleset.Int(w, "CHARGEN_ABILITY_COST_INCREMENT3", 16);
        int inc4 = Ruleset.Int(w, "CHARGEN_ABILITY_COST_INCREMENT4", 255);
        int cost = 0;
        for (int s = min; s < score; s++) cost += s < inc2 ? 1 : s < inc3 ? 2 : s < inc4 ? 3 : 4;
        return cost;
    }

    public static int PointBuyTotal(World w, int[] scores) => scores.Sum(s => PointBuyCost(w, s));

    public static int RacialAdjustment(World w, int race, int ability) =>
        Rules.ForkRacePnp.RaceInt(w, race, AbilityColumns[ability] + "Adjust", "ForkPnp" + AbilityColumns[ability] + "Adjust");

    // ------------------------------------------------------------------ skills

    /// <summary>A class's skills table (cls_skill_*): skill → class skill.</summary>
    public static IReadOnlyDictionary<int, bool> ClassSkills(World w, int cls) =>
        SkillCache.GetValue(Sub(w, Classes(w).Get(cls, "SkillsTable")), t =>
        {
            var map = new Dictionary<int, bool>();
            for (int r = 0; r < t.RowCount; r++)
            {
                int s = t.GetInt(r, "SkillIndex", -1);
                if (s < 0) continue;
                map[s] = map.GetValueOrDefault(s) || t.GetInt(r, "ClassSkill") == 1;
            }
            return map;
        });
    static readonly ConditionalWeakTable<TwoDA, IReadOnlyDictionary<int, bool>> SkillCache = new();

    public static bool SkillExists(World w, int skill) => skill >= 0 && skill < SkillTable(w).RowCount && SkillTable(w).Get(skill, "Label").Length > 0 && SkillTable(w).Get(skill, "Name").Length > 0;

    /// <summary>Ranks can be bought in a skill when levelling a class: skills.2da AllClassesCanUse, or the class's skill table lists it.</summary>
    public static bool CanBuySkill(World w, int cls, int skill) =>
        SkillExists(w, skill) && (SkillTable(w).GetInt(skill, "AllClassesCanUse") == 1 && (skill != Skills.SkillIds.AnimalEmpathy || Combat.ForkClassRules.Pnp(w)) || ClassSkills(w, cls).ContainsKey(skill));

    public static bool IsClassSkill(World w, int cls, int skill) => ClassSkills(w, cls).GetValueOrDefault(skill);

    /// <summary>A class skill of the class, or of the creature's race whatever the class.</summary>
    public static bool IsClassSkill(World w, Creature c, int cls, int skill) =>
        (ForkVariantEffects.ClassSkill(w, c, cls, skill) ?? IsClassSkill(w, cls, skill)) || Rules.ForkRaceGaps.ClassSkill(w, Rules.ForkRaceOverlay.TraitRace(c), skill) || Rules.ForkFeatSkills.ClassSkill(w, c, cls, skill) || Rules.ForkTemplates.SkillAsClassSkill(w, c, skill);

    /// <summary>A class skill for any of the creature's classes (sets the level + 3 rank cap instead of half).</summary>
    public static bool IsClassSkillForAny(World w, Creature c, int skill) => c.Classes.Any(cc => IsClassSkill(w, c, cc.Class, skill));

    /// <summary>A character file keeps a skill's ranks in a signed byte.</summary>
    const int MaxStoredRanks = 127;

    public static int MaxRanks(World w, Creature after, int skill)
    {
        int cap = after.TotalLevel + Ruleset.Int(w, "CHARGEN_SKILL_MAX_LEVEL_1_BONUS", 3);
        return Math.Min(MaxStoredRanks, IsClassSkillForAny(w, after, skill) ? cap : cap / 2);
    }

    /// <summary>
    /// Skill points gained taking a level in a class: max(1, SkillPointBase + ability modifier) plus the
    /// race's ExtraSkillPointsPerLevel, times FirstLevelSkillPointsMultiplier at first level. The
    /// ability (SkillPointModifierAbility, normally INT) is the score after this level's increase.
    /// </summary>
    public static int SkillPointsGained(World w, Creature after, int cls, Creature? before = null)
    {
        var races = Races(w);
        int ability = NwRules.AbilityFromLabel(races.Get(Rules.ForkRaceOverlay.TraitRace(after), "SkillPointModifierAbility") is { Length: > 0 } a ? a : "INT");
        if (ability < 0) ability = NwRules.AbilityInt;
        int mod = CreatureRules.Modifier(ForkTemplates.Floored(before ?? after, ability, CreatureRules.AbilityScore(w, after, ability, baseOnly: true) + SkinAbility(w, before ?? after, ability)));
        int basePoints = Classes(w).GetInt(cls, "SkillPointBase");
        // request 416 (8): a variant of the class gives its own skill points a level (fork_variant SkillPoints)
        if (ForkVariantEffects.SkillPointBase(w, after, cls, after.Classes.FirstOrDefault(k => k.Class == cls)?.Level ?? 0) is > 0 and var variantBase) basePoints = variantBase;
        int pts = Math.Max(1, basePoints + mod) + races.GetInt(Rules.ForkRaceOverlay.TraitRace(after), "ExtraSkillPointsPerLevel");
        if (after.TotalLevel == 1) pts *= races.GetInt(after.Race, "FirstLevelSkillPointsMultiplier", 4);
        return Math.Max(0, pts);
    }

    // ------------------------------------------------------------------ feats

    /// <summary>A class's feat table (cls_feat_*): feat → (bit per List value 0..3, GrantedOnLevel or -1).</summary>
    public static IReadOnlyDictionary<int, (int Lists, int Granted)> ClassFeats(World w, int cls) =>
        (Combat.ForkClassRules.Pnp(w) ? FeatCache : FeatCacheClassic).GetValue(Sub(w, Classes(w).Get(cls, "FeatsTable")), t =>
        {
            bool pnp = Combat.ForkClassRules.Pnp(w);
            var map = new Dictionary<int, (int Lists, int Granted)>();
            for (int r = 0; r < t.RowCount; r++)
            {
                int f = t.GetInt(r, "FeatIndex", -1);
                if (f < 0 || t.Get(r, "List").Length == 0 || !RowApplies(t, r, pnp)) continue;
                int list = t.GetInt(r, "List"), granted = t.GetInt(r, "GrantedOnLevel", -1);
                var old = map.GetValueOrDefault(f, (0, -1));
                map[f] = (old.Item1 | (1 << Math.Clamp(list, 0, 3)), old.Item2 > 0 ? old.Item2 : granted);
            }
            return map;
        });
    // One cache per rule set: the same world can be switched between them (request 473, ForkRules).
    static readonly ConditionalWeakTable<TwoDA, IReadOnlyDictionary<int, (int, int)>> FeatCache = new(), FeatCacheClassic = new();

    /// <summary>
    /// Request 473: a feat table row (cls_feat_*, or fork_pick's) can say which rules it is for in the optional column ForkRules:
    /// CLASSIC (the classic rules only), PNP (tabletop only); empty, **** or no column: both. Case does not matter.
    /// </summary>
    public static bool RowApplies(TwoDA t, int row, bool pnp)
    {
        string rules = t.Get(row, "ForkRules").Trim();
        if (rules.Length == 0 || rules == "****") return true;
        if (rules.Equals("CLASSIC", StringComparison.OrdinalIgnoreCase)) return !pnp;
        if (rules.Equals("PNP", StringComparison.OrdinalIgnoreCase)) return pnp;
        return true;
    }

    /// <summary>The same for a row of a class's feat table read directly (the world picks the rule set).</summary>
    public static bool RowApplies(World w, TwoDA t, int row) => RowApplies(t, row, Combat.ForkClassRules.Pnp(w));

    sealed record Universal(IReadOnlyDictionary<int, (int Lists, int Granted)> Rogue, HashSet<int> Feats);
    static readonly ConditionalWeakTable<IReadOnlyDictionary<int, (int Lists, int Granted)>, Universal> UniversalCache = new();

    /// <summary>
    /// Request 477: a feat PRC puts in every class's feat table (the mount menu 1089, 2285, 2468, 2884, combat stances...) is not an
    /// ability of any one class: both the fighter's (4) and the rogue's (8) table grant it (the granted list or a granted-on level, as
    /// <see cref="ClassFeats"/> reads it). Worked out once per pair of tables, until the resources change.
    /// </summary>
    public static bool IsUniversalClassFeat(World w, int feat)
    {
        var fighter = ClassFeats(w, NwRules.ClassFighter);
        var rogue = ClassFeats(w, NwRules.ClassRogue);
        if (!UniversalCache.TryGetValue(fighter, out var cached) || !ReferenceEquals(cached.Rogue, rogue))
        {
            static bool Gives(IReadOnlyDictionary<int, (int Lists, int Granted)> t, int f) => t.TryGetValue(f, out var g) && ((g.Lists & 8) != 0 || g.Granted > 0);
            var both = new HashSet<int>(fighter.Keys.Where(f => Gives(fighter, f) && Gives(rogue, f)));
            UniversalCache.Remove(fighter);
            UniversalCache.Add(fighter, cached = new Universal(rogue, both));
        }
        return cached.Feats.Contains(feat);
    }

    public static bool FeatExists(World w, int feat) =>
        feat >= 0 && feat < FeatTable(w).RowCount && FeatTable(w).Get(feat, "LABEL").Length > 0 && FeatTable(w).Get(feat, "FEAT").Length > 0;

    /// <summary>General feat slots for a new character level: 1 + ExtraFeatsAtFirstLevel at level 1, then NumberNormalFeatsEveryNthLevel every NormalFeatEveryNthLevel levels.</summary>
    public static int GeneralFeatSlots(World w, int race, int newCharacterLevel)
    {
        var r = Races(w);
        if (newCharacterLevel == 1) return 1 + r.GetInt(race, "ExtraFeatsAtFirstLevel");
        int every = r.GetInt(race, "NormalFeatEveryNthLevel", 3);
        return every > 0 && newCharacterLevel % every == 0 ? r.GetInt(race, "NumberNormalFeatsEveryNthLevel", 1) : 0;
    }

    /// <summary>Class bonus feats at a class level (cls_bfeat_* Bonus; under tabletop rules classes.2da ForkPnpBonusFeats if filled).</summary>
    public static int BonusFeatSlots(World w, int cls, int newClassLevel)
    {
        var table = Rules.ForkPnpClassTables.BonusFeatsTable(w, cls);
        var t = table.Length == 0 ? TwoDA.Empty : w.Resources.TwoDA(table.ToLowerInvariant());
        if (newClassLevel < 1 || t.RowCount == 0) return 0;
        int At(int level) => Math.Max(0, t.GetInt(level - 1, "Bonus"));
        if (newClassLevel <= t.RowCount) return At(newClassLevel);
        if (t.RowCount <= CreatureRules.LastTableLevel) return 0;
        // Past the table's end its last two feats give the interval to go on with.
        int last = t.RowCount;
        while (last > 0 && At(last) == 0) last--;
        int before = last - 1;
        while (before > 0 && At(before) == 0) before--;
        return before > 0 && (newClassLevel - last) % (last - before) == 0 ? At(last) : 0;
    }

    /// <summary>
    /// Feats granted automatically: class feats of List 3 at their GrantedOnLevel, racial feats at first level, domain
    /// feats. A GrantedOnLevel on another List is only the class level from which the feat can be picked (parity suite
    /// prog_feats: a wizard 3 who had no feat to pick doesn't have Brew Potion, List 1 level 3).
    /// </summary>
    public static List<int> GrantedFeats(World w, int race, int cls, int newClassLevel, bool firstCharacterLevel, int domain1 = -1, int domain2 = -1)
    {
        var list = new List<int>();
        foreach (var (f, (lists, granted)) in ClassFeats(w, cls))
            if (granted == newClassLevel && (lists & 0b1000) != 0 && FeatExists(w, f)) list.Add(f);
        if (firstCharacterLevel)
        {
            list.AddRange(RaceFeats(w, race));
        }
        var domains = w.Resources.TwoDA("domains");
        foreach (var d in new[] { domain1, domain2 })
            if (d >= 0 && domains.GetInt(d, "GrantedFeat", -1) is int f and >= 0 && FeatExists(w, f)) list.Add(f);
        return list.Where(f => Rules.ForkSystems.Offers(w, "feat", f)).Distinct().OrderBy(f => f).ToList();
    }

    /// <summary>The feats a race gives a new character (its FeatsTable, as fork_race_pnp.2da changes it).</summary>
    public static List<int> RaceFeats(World w, int race)
    {
        var rt = Sub(w, Races(w).Get(race, "FeatsTable"));
        var own = new List<int>();
        for (int r = 0; r < rt.RowCount; r++)
            if (rt.GetInt(r, "FeatIndex", -1) is int f and >= 0) own.Add(f);
        Rules.ForkRacePnp.AdjustRaceFeats(w, race, own);
        return own.Where(f => FeatExists(w, f) && Rules.ForkSystems.Offers(w, "feat", f)).ToList();
    }

    /// <summary>
    /// A feat can be picked with a general feat slot: ALLCLASSESCANUSE, or List 0/1 in one of the creature's class feat
    /// tables once that class has reached the row's GrantedOnLevel (a first-level wizard isn't offered Brew Potion,
    /// List 1 level 3: menu capture c27; a wizard 4 takes no Craft Wand, level 5, with a general feat: prog_feats).
    /// </summary>
    public static bool IsGeneralFeat(World w, Creature after, int feat) =>
        !Combat.ForkFavoredEnemy.Hidden(w, feat) && (FeatTable(w).GetInt(feat, "ALLCLASSESCANUSE") == 1
        || after.Classes.Any(cc => ClassFeats(w, cc.Class).GetValueOrDefault(feat, (Lists: 0, Granted: -1)) is var e && (e.Lists & 0b011) != 0 && (e.Granted <= 0 || cc.Level >= e.Granted)));

    /// <summary>A feat can be picked with a class bonus feat slot: List 1/2 in the class's feat table, from its GrantedOnLevel.</summary>
    public static bool IsBonusFeat(World w, int cls, int feat, int classLevel = int.MaxValue) =>
        !Combat.ForkFavoredEnemy.Hidden(w, feat) && ClassFeats(w, cls).GetValueOrDefault(feat, (Lists: 0, Granted: -1)) is var e && (e.Lists & 0b110) != 0 && (e.Granted <= 0 || classLevel >= e.Granted);

    /// <summary>The MinLevel feat.2da marks feats with that no level-up gives (the DM and player tools, the horse menu).</summary>
    public const int NeverLevel = 99;

    /// <summary>feat.2da OW_RulesOnly: 'P' (PNP), 'C' (CLASSIC) or ' ' (blank or anything else: both). Taken feats stay.</summary>
    public const string RulesOnlyColumn = "OW_RulesOnly";
    public static char RulesOnly(World w, int feat) => FeatTable(w).Get(feat, RulesOnlyColumn).Trim().ToUpperInvariant() switch
    {
        "PNP" => 'P',
        "CLASSIC" => 'C',
        _ => ' ',
    };

    /// <summary>Whether the rule set in force lets the feat be picked (OW_RulesOnly).</summary>
    public static bool RulesAllow(World w, int feat) => RulesOnly(w, feat) switch
    {
        'P' => !Rules.ForkMetaMagic.Classic(w),
        'C' => Rules.ForkMetaMagic.Classic(w),
        _ => true,
    };

    const int FeatRebukeDragons = 28808;

    /// <summary>PRC8's Draconic Heritage feats, one per dragon (Races of the Dragon; prc_feat_const FEAT_DRACONIC_HERITAGE_BK..SR).</summary>
    public const int FirstDraconicHeritage = 3872, LastDraconicHeritage = 3886, FeatDragontouched = 3889;

    /// <summary>The draconic feats that need a heritage first (prc_enforce_feat DraconicFeats: skin, knowledge, vigor, armor, persuasion, claw, presence, power, resistance, arcane grace, breath).</summary>
    internal static readonly HashSet<int> NeedHeritage = [3887, 3888, 3890, 3891, 3892, 3893, 3894, 3895, 3896, 3898, 3899];

    /// <summary>
    /// F8-79 (a gold dragon refused its second level with "You must take a Dragon Heritage first."): what PRC8's level-up
    /// check (prc_enforce_feat DraconicFeats) asks of the draconic feats, which feat.2da doesn't say, so that creation and the
    /// level-up offer only what PRC will let stand. A draconic feat needs a heritage; a heritage needs a sorcerer level or
    /// Dragontouched, and only one is allowed (Races of the Dragon p.103). Only where the game carries PRC8.
    /// </summary>
    static void DraconicErrors(World w, Creature after, int feat, ICollection<int> have, Action<string> fail)
    {
        bool isHeritage = feat is >= FirstDraconicHeritage and <= LastDraconicHeritage;
        // F8-81: the engine's own draconic feats (Draconic Toughness, Draconic Flight) ask for a heritage whatever the scripts.
        bool own = !isHeritage && Rules.ForkDraconicFeats.IsOwn(w, feat);
        if (!own && (!isHeritage && !NeedHeritage.Contains(feat) || !PrcRecommend.Applies(w))) return;
        bool HasHeritage(bool other) => have.Any(f => f is >= FirstDraconicHeritage and <= LastDraconicHeritage && (!other || f != feat));
        if (!isHeritage)
        {
            if (!HasHeritage(false)) fail("requires a Draconic Heritage feat.");
            return;
        }
        if (HasHeritage(true)) fail("allows only one Draconic Heritage.");
        if (CreatureRules.ClassLevel(after, NwRules.ClassSorcerer) <= 0 && !have.Contains(FeatDragontouched))
            fail($"requires a level of {ClassName(w, NwRules.ClassSorcerer)} or {FeatName(w, FeatDragontouched)}.");
    }

    /// <summary>
    /// PRC8's sudden metamagic (2830 Empower, 2831 Extend, 2832 Maximize, 2833 Widen), which the war mage is given, and our
    /// rows for the same feats: where a feat asks for ours (Sudden Quicken's six), PRC8's counts.
    /// </summary>
    static bool HasPrcTwin(ICollection<int> have, int ours) => ours switch
    {
        27440 => have.Contains(2830),
        27442 => have.Contains(2831),
        27441 => have.Contains(2832),
        27447 => have.Contains(2833),
        _ => false,
    };

    /// <summary>feat.2da column ForkExclusive (request 637 item 1): a group name; a creature may have only one feat of a group (CM heritage feats). Feats that ask for one of them are taken as usual.</summary>
    public const string ExclusiveColumn = "ForkExclusive";

    /// <summary>Another feat the creature has from the same exclusive group as <paramref name="feat"/>, or -1.</summary>
    public static int ExclusiveClash(World w, int feat, ICollection<int> have)
    {
        var t = FeatTable(w);
        string group = t.Get(feat, ExclusiveColumn).Trim();
        if (group.Length == 0 || group == "****") return -1;
        foreach (int other in have)
            if (other != feat && t.Get(other, ExclusiveColumn).Trim().Equals(group, StringComparison.OrdinalIgnoreCase)) return other;
        return -1;
    }

    public static bool NeverTaken(World w, int feat) => FeatTable(w).GetInt(feat, "MinLevel") >= NeverLevel;

    /// <summary>
    /// feat.2da prerequisites against the creature as it will be after this level: MINATTACKBONUS,
    /// MINSTR..MINCHA (base scores), MINSPELLLVL, PREREQFEAT1/2, OrReqFeat0-4, REQSKILL(2) with
    /// ReqSkillMinRanks(2), MinLevel/MinLevelClass, MaxLevel, MinFortSave (and the fork's MinRefSave, MinWillSave, ForkAnyFeats with ForkAnyCount,
    /// ForkReqSkillAny with ForkReqSkillAnyRanks), PreReqEpic.
    /// </summary>
    /// <param name="before">The creature before the level, when planning a later level: MINSPELLLVL is checked against
    /// it (a fighter's first wizard level can't take Combat Casting, "ability to cast 1st-level spells": prog_feats).</param>
    /// <param name="learning">Powers chosen at this level, which meet ForkReqPower as those already known do.</param>
    public static List<RuleError> FeatPrerequisiteErrors(World w, Creature after, int feat, ICollection<int> have, Creature? before = null,
        ICollection<int>? learning = null)
    {
        var errors = new List<RuleError>();
        var t = FeatTable(w);
        string name = FeatName(w, feat);
        void Fail(string why) => errors.Add(new("feat-prereq", $"{name}: {why}", Feat: feat));
        // 接口 232: a feat that works under one rule set only (OW_RulesOnly PNP or CLASSIC) isn't offered under the other.
        if (!RulesAllow(w, feat)) Fail(RulesOnly(w, feat) == 'P' ? "only under the PnP rules." : "only under the classic rules.");
        if (!Rules.ForkSystems.Offers(w, "feat", feat)) Fail("not in the version of its system this game plays.");
        if (after.Locals.Ints.GetValueOrDefault(Rules.ForkCheat.NoPrereqLocal) != 0) return errors;   // request 687
        if (t.Get(feat, "MINATTACKBONUS").Length > 0 && CreatureRules.BaseAttackBonus(w, after) < t.GetInt(feat, "MINATTACKBONUS"))
            Fail($"requires base attack bonus +{t.GetInt(feat, "MINATTACKBONUS")}.");
        for (int a = 0; a < 6; a++)
            if (t.Get(feat, FeatAbilityColumns[a]).Length > 0 && ForkTemplates.Floored(before ?? after, a, CreatureRules.AbilityScore(w, after, a, baseOnly: true) + SkinAbility(w, before ?? after, a)) < t.GetInt(feat, FeatAbilityColumns[a]))
                Fail($"requires {AbilityColumns[a].ToUpperInvariant()} {t.GetInt(feat, FeatAbilityColumns[a])}.");
        if (t.Get(feat, "MINSPELLLVL").Length > 0 && HighestSpellLevel(w, before ?? after, arcaneOnly: false) < t.GetInt(feat, "MINSPELLLVL"))
            Fail($"requires the ability to cast level {t.GetInt(feat, "MINSPELLLVL")} spells.");
        // Epic Spellcasting by the book also asks for 9th-level spells; PRC8's feat row only has the skill ranks.
        if (feat == ClassResources.FeatEpicSpellcasting && ForkEpicSpells.Enabled(w) && HighestSpellLevel(w, before ?? after, arcaneOnly: false) < 9)
            Fail("requires the ability to cast level 9 spells.");
        // Rebuke Dragons (Dragon Magic, 28808) is a turning of its own: it stands for Turn Undead in other feats' prerequisites (Divine Might).
        if (have.Contains(FeatRebukeDragons) && !have.Contains(NwRules.FeatTurnUndead)) have = new HashSet<int>(have) { NwRules.FeatTurnUndead };
        // request 630: an incarnum feat may stand for another (fork_inc_feat Arg "AS:row")
        if (ForkIncarnum.CountsAsFeats(w, after).ToList() is { Count: > 0 } stands) have = new HashSet<int>(have.Concat(stands));
        // fork_variant Counts (request 428): a variant that took a feat away may say the creature still counts as having it for prerequisites (the Soulborn cleric's Turn Undead).
        if (ForkVariantEffects.CountsAs(w, after) is { Count: > 0 } counted && !counted.IsSubsetOf(have)) have = new HashSet<int>(have.Concat(counted));
        // feat.2da ForkCountsAs (request 778): a held feat that counts as others meets their requirements.
        have = Rules.ForkFeatAlias.Expand(w, have);
        foreach (var col in new[] { "PREREQFEAT1", "PREREQFEAT2" })
            if (t.GetInt(feat, col, -1) is int p and >= 0 && !have.Contains(p) && !Rules.ForkFeatTables.StandsFor(w, have, p)) Fail($"requires {FeatName(w, p)}.");
        // A fork column for feats that need more than two others (Sudden Quicken needs six): "29;27440;...", every one of them.
        foreach (var part in t.Get(feat, "ForkAllFeats").Split(';', StringSplitOptions.RemoveEmptyEntries))
            if (int.TryParse(part, out int need) && !have.Contains(need) && !Rules.ForkFeatTables.StandsFor(w, have, need) && !HasPrcTwin(have, need)) Fail($"requires {FeatName(w, need)}.");
        var or = Enumerable.Range(0, 5).Select(i => t.GetInt(feat, $"OrReqFeat{i}", -1)).Where(f => f >= 0).ToList();
        if (or.Count > 0 && !or.Any(f => have.Contains(f) || Rules.ForkFeatTables.StandsFor(w, have, f))) Fail($"requires one of {string.Join(", ", or.Select(f => FeatName(w, f)))}.");
        // request 736: fork columns for "any N of these feats" ("29;27440;..."; ForkAnyCount, 1 when empty), more than OrReqFeat's five.
        var any = t.Get(feat, "ForkAnyFeats").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(part => int.TryParse(part, out int f) ? f : -1).Where(f => f >= 0).Distinct().ToList();
        int wanted = Math.Max(1, t.GetInt(feat, "ForkAnyCount", 1));
        if (any.Count > 0 && any.Count(f => have.Contains(f) || Rules.ForkFeatTables.StandsFor(w, have, f)) < wanted)
        {
            string names = string.Join(", ", any.Select(f => FeatName(w, f)));
            Fail(wanted == 1 ? $"requires one of {names}." : $"requires {wanted} of these feats: {names}.");
        }
        // request 731: a feat of the tainted asks for corruption or depravity of at least this stage (1 mild .. 3 severe)
        if (t.GetInt(feat, "ForkReqCorruption", 0) is > 0 and var corrupt && Rules.ForkTaint.Stage(w, after, Rules.ForkTaint.Corruption) < corrupt) Fail($"requires corruption of stage {corrupt}.");
        if (t.GetInt(feat, "ForkReqDepravity", 0) is > 0 and var depraved && Rules.ForkTaint.Stage(w, after, Rules.ForkTaint.Depravity) < depraved) Fail($"requires depravity of stage {depraved}.");
        DraconicErrors(w, after, feat, have, Fail);
        if (ExclusiveClash(w, feat, have) is >= 0 and var clash) Fail($"can't be taken with {FeatName(w, clash)}: only one of that kind.");
        foreach (var (skillCol, rankCol) in new[] { ("REQSKILL", "ReqSkillMinRanks"), ("REQSKILL2", "ReqSkillMinRanks2") })
        {
            int skill = t.GetInt(feat, skillCol, -1);
            if (skill < 0) continue;
            if (t.Get(feat, rankCol).Length > 0)
            {
                if (CreatureRules.SkillRankBase(after, skill) < t.GetInt(feat, rankCol)) Fail($"requires {t.GetInt(feat, rankCol)} ranks in {SkillName(w, skill)}.");
            }
            else if (!after.Classes.Any(cc => CanBuySkill(w, cc.Class, skill))) Fail($"requires access to {SkillName(w, skill)}.");
        }
        // request 739: fork columns for "any one of these skills" ("49;50;51") at ForkReqSkillAnyRanks ranks (Epic Spellcasting's knowledge).
        var anySkill = t.Get(feat, "ForkReqSkillAny").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(part => int.TryParse(part, out int s) ? s : -1).Where(s => s >= 0).ToList();
        if (anySkill.Count > 0)
        {
            int ranks = Math.Max(1, t.GetInt(feat, "ForkReqSkillAnyRanks", 1));
            if (!anySkill.Any(s => CreatureRules.SkillRankBase(after, s) >= ranks))
                Fail($"requires {ranks} ranks in one of these skills: {string.Join(", ", anySkill.Select(s => SkillName(w, s)))}.");
        }
        if (t.Get(feat, "MinLevel").Length > 0)
        {
            int min = t.GetInt(feat, "MinLevel");
            int cls = t.GetInt(feat, "MinLevelClass", -1);
            if (min >= NeverLevel) Fail(cls >= 0 ? $"requires {ClassName(w, cls)} level {min}." : $"requires character level {min}.");
            else if (cls >= 0 ? CreatureRules.ClassLevel(after, cls) + Rules.ForkMartial.FighterLevelsFor(w, after, cls) < min : after.TotalLevel < min)
                Fail(cls >= 0 ? $"requires {ClassName(w, cls)} level {min}." : $"requires character level {min}.");
        }
        if (t.Get(feat, "MaxLevel").Length > 0 && after.TotalLevel > t.GetInt(feat, "MaxLevel")) Fail($"only available up to level {t.GetInt(feat, "MaxLevel")}.");
        if (t.Get(feat, "MinFortSave").Length > 0 && CreatureRules.BaseSave(w, after, 1) < t.GetInt(feat, "MinFortSave")) Fail($"requires a base Fortitude save of {t.GetInt(feat, "MinFortSave")}.");
        // request 727: fork columns for the other two saves, read the same way
        if (t.Get(feat, "MinRefSave").Length > 0 && CreatureRules.BaseSave(w, after, 2) < t.GetInt(feat, "MinRefSave")) Fail($"requires a base Reflex save of {t.GetInt(feat, "MinRefSave")}.");
        if (t.Get(feat, "MinWillSave").Length > 0 && CreatureRules.BaseSave(w, after, 3) < t.GetInt(feat, "MinWillSave")) Fail($"requires a base Will save of {t.GetInt(feat, "MinWillSave")}.");
        if (t.GetInt(feat, "PreReqEpic") == 1 && after.TotalLevel < 21) Fail("requires an epic level.");
        // A fork column, tabletop rules only (the classic rules have no manifesters): "manifester level Nth", any class.
        if (t.GetInt(feat, "ForkMinManifester") is > 0 and var ml && Rules.ForkPsionics.On(w) && Rules.ForkPsionics.HighestManifesterLevel(w, after) < ml)
            Fail($"requires manifester level {ml}.");
        // A fork column (request 774): powers the creature must know, spells.2da rows "N;M", every one; PnP, new psionics.
        if (t.Get(feat, "ForkReqPower") is { Length: > 0 } powers && Rules.ForkPsionics.On(w))
            foreach (var part in powers.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                if (int.TryParse(part, out int power) && learning?.Contains(power) != true && !Rules.ForkPsionics.KnowsPower(w, after, power))
                    Fail($"requires the power {SpellName(w, power)}.");
        // Request 456 item 34, two fork columns (both rule sets): ForkRace, ";" racialtypes rows (a subrace or one of several races
        // counts the way a class variant's Races does), and ForkMinCasterLevel, the caster level of the best of its casting classes.
        if (t.Get(feat, "ForkRace") is { Length: > 0 } races)
        {
            var rows = races.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(x => int.TryParse(x, out int r) ? r : -1).Where(r => r >= 0).ToList();
            if (rows.Count > 0 && !rows.Contains(Rules.ForkRaceOverlay.TraitRace(after)) && !rows.Any(r => Rules.ForkRaceOverlay.Is(after, r)))
                Fail($"requires one of the races: {string.Join(", ", rows.Select(r => w.Resources.TwoDA("racialtypes").Get(r, "Label")))}.");
        }
        if (t.GetInt(feat, "ForkMinCasterLevel") is > 0 and var casterMin
            && !after.Classes.Any(cc => CreatureRules.IsSpellCaster(w, cc.Class) && CreatureRules.CasterLevel(w, after, cc.Class) >= casterMin))
            Fail($"requires caster level {casterMin}.");
        // Request 686, both rule sets: ForkMinArcaneCasterLevel, the same for the arcane casting classes only.
        if (t.GetInt(feat, "ForkMinArcaneCasterLevel") is > 0 and var arcaneMin
            && !after.Classes.Any(cc => CreatureRules.IsSpellCaster(w, cc.Class) && ForkVariantEffects.IsArcane(w, after, cc.Class) && CreatureRules.CasterLevel(w, after, cc.Class) >= arcaneMin))
            Fail($"requires arcane caster level {arcaneMin}.");
        // Request 634, both rule sets: ForkMinSlaLevel, a spell-like ability of at least that caster level.
        if (t.GetInt(feat, "ForkMinSlaLevel") is > 0 and var slaMin && Rules.ForkSpellLikeAbility.HighestLevel(w, after) < slaMin)
            Fail($"requires a spell-like ability of caster level {slaMin}.");
        // A fork column: the creature types the feat is for ("Dragon", or "Dragon;MagicalBeast"; CreatureRules.TypeNames).
        if (t.Get(feat, "ForkCreatureType") is { Length: > 0 } types
            && !types.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Contains(CreatureRules.CreatureType(w, after), StringComparer.OrdinalIgnoreCase))
            Fail($"requires the creature type {types.Replace(";", " or ")}.");
        // Request 780, tabletop rules only: a template's FeatBan.
        if (Combat.ForkClassRules.Pnp(w) && Rules.ForkTemplates.FeatBanned(w, after, feat)) Fail("barred by a template.");
        // Request 776, tabletop rules only: ForkNotSubtype, subtypes that can't take the feat ("Air;Aquatic").
        if (t.Get(feat, "ForkNotSubtype") is { Length: > 0 } barred && Combat.ForkClassRules.Pnp(w)
            && barred.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Any(s => Rules.ForkRaceGaps.HasSubtype(w, after, s)))
            Fail($"not for the {barred.Replace(";", " or ")} subtype.");
        // Request 576, tabletop rules only: ForkAlign, the alignments that may take the feat (";" between, any of them; ForkDeity.AlignmentAllowed).
        // Checked when it is taken; a creature whose alignment changes later keeps it.
        if (t.Get(feat, "ForkAlign") is { Length: > 0 } aligns && Combat.ForkClassRules.Pnp(w) && !Rules.ForkDeity.AlignmentAllowed(after, aligns))
            Fail($"requires an alignment of {aligns.Replace(";", " or ")}.");
        return errors;
    }

    // ------------------------------------------------------------------ spells

    /// <summary>Spells known count at a class level (cls_spkn_*), 0 if none.</summary>
    public static int KnownCount(World w, int cls, int classLevel, int spellLevel, Creature? c = null)
    {
        var t = ForkVariantEffects.CastTable(w, c, cls, "SpellKnownTable");   // c: its class variants may replace the table (request 367)
        if (classLevel <= 0 || t.RowCount == 0) return 0;
        int known = t.GetInt(Math.Min(classLevel, t.RowCount) - 1, $"SpellLevel{spellLevel}");
        if (c != null) known -= ForkVariants.Loss(w, c, cls, classLevel, spellLevel, known: true);   // request 453
        return Math.Max(0, known);
    }

    public static bool HasKnownTable(World w, int cls) => Classes(w).Get(cls, "SpellKnownTable").Length > 0;

    /// <summary>classes.2da ForkSpellbookSpont 1: a spontaneous caster whose spells known are a spellbook without a limit (no SpellKnownTable).</summary>
    public static bool SpontaneousBook(World w, int cls) =>
        cls >= 0 && Classes(w).GetInt(cls, "ForkSpellbookSpont") == 1 && !HasKnownTable(w, cls) && !CreatureRules.MemorizesSpells(w, cls);

    /// <summary>A spellbook class (wizard, Archivist): memorises spells and is limited to the spells it has learnt.</summary>
    public static bool HasSpellbook(World w, int cls) =>
        !HasKnownTable(w, cls) && CreatureRules.IsSpellCaster(w, cls)
        && ((Classes(w).GetInt(cls, "MemorizesSpells") == 1 && Classes(w).GetInt(cls, "SpellbookRestricted") == 1)
            // classes.2da ForkSpellbookSpont 1: learns like a wizard, casts its book like a sorcerer (Beholder Mage).
            || SpontaneousBook(w, cls)
            // PRC 的卷宗学者没有 SpellbookRestricted=1，靠 PRC 法术表逐个学；只认卷宗（190），
            // 不能推广到所有有 PRC 法术表的准备型职业——牧师/治疗师/黑卫等要拿整张职业表，
            // 否则 Preparable 会去读空的 KnownSpells，建角/升级还会要求逐个选法术。
            || (cls == Rules.ArchvSpellbook.ClassArchivist
                && Rules.PrcSpellLists.Exists(w, cls) && CreatureRules.MemorizesSpells(w, cls)));

    /// <summary>The highest spell level a class's gain table gives at a class level (NumSpellLevels - 1, or the last non-empty column).</summary>
    public static int MaxSpellLevel(World w, int cls, int classLevel, Creature? c = null)
    {
        var t = ForkVariantEffects.CastTable(w, c, cls, "SpellGainTable");
        if (classLevel <= 0 || t.RowCount == 0) return -1;
        int row = Math.Min(classLevel, t.RowCount) - 1;
        if (t.Get(row, "NumSpellLevels").Length > 0) return t.GetInt(row, "NumSpellLevels") - 1;
        for (int l = 9; l >= 0; l--) if (t.Get(row, $"SpellLevel{l}").Length > 0) return l;
        return -1;
    }

    /// <summary>Spells of a level on a class's list (spells.2da class column), minus the opposition school of a specialist.</summary>
    public static IEnumerable<int> ClassSpells(World w, int cls, int level, int school = -1) =>
        ListedSpells(w, cls, level, school).Where(s => Rules.ForkSystems.Offers(w, "spells", s) && Rules.ForkBooks.SpellOpen(w, s));

    static IEnumerable<int> ListedSpells(World w, int cls, int level, int school)
    {
        var col = CreatureRules.SpellColumn(w, cls);
        if (col.Length == 0)
        {
            // PRC classes carry their list in cls_spell_<class>.2da (no spells.2da column): use it.
            // Archivist's table also holds the Advanced Learning pool (AL=1, mixed arcane spells);
            // the normal level-up list is the AL=0 part only, as in PRC's own level-up UI.
            if (cls == ArchvSpellbook.ClassArchivist)
            {
                foreach (int archv in ArchvSpellbook.LevelUpSpellsOfLevel(w, level)) yield return archv;
                yield break;
            }
            var differs = Spells.ForkSpellLevels.ForClass(w, cls);
            foreach (int prc in PrcSpellLists.SpellsOfLevel(w, cls, level)) if (differs == null || !differs.ContainsKey(prc)) yield return prc;
            if (differs != null) foreach (var (added, at) in differs) if (at == level) yield return added;
            yield break;
        }
        var spells = w.Resources.TwoDA("spells");
        int ci = spells.ColumnIndex(col);
        string banned = "";
        if (school > 0)
        {
            var schools = w.Resources.TwoDA("spellschools");
            int opp = schools.GetInt(school, "Opposition", -1);
            if (opp >= 0) banned = schools.Get(opp, "Letter");
        }
        var pnp = Spells.ForkSpellLevels.ForClass(w, cls);
        for (int s = 0; s < spells.RowCount; s++)
        {
            if (pnp != null && pnp.TryGetValue(s, out int l)) { if (l != level) continue; }
            else if (!int.TryParse(spells.Get(s, ci), out l) || l != level) continue;
            if (spells.Get(s, "Label").Length == 0) continue;
            if (banned.Length > 0 && string.Equals(spells.Get(s, "School"), banned, StringComparison.OrdinalIgnoreCase)) continue;
            yield return s;
        }
    }

    // ------------------------------------------------------------------ names

    internal static string Tlk(World w, string table, int row, string column) =>
        w.Resources.TwoDA(table).GetInt(row, column, -1) is var strref and >= 0 ? StripColors(w.Resources.TlkString(unchecked((uint)strref))) : "";

    static readonly System.Text.RegularExpressions.Regex ColorTokens = new(@"<c[\s\S]{3}>|</c>", System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>Removes NWN colour tokens (&lt;cRGB&gt;...&lt;/c&gt;) from a string.</summary>
    public static string StripColors(string s) => s.Contains("<c") || s.Contains("</c>") ? ColorTokens.Replace(s, "") : s;
    public static string ClassName(World w, int cls) => Tlk(w, "classes", cls, "Name") is { Length: > 0 } n ? n : Classes(w).Get(cls, "Label");
    public static string RaceName(World w, int race) => Tlk(w, "racialtypes", race, "Name") is { Length: > 0 } n ? n : Races(w).Get(race, "Label");
    public static string FeatName(World w, int feat) => Tlk(w, "feat", feat, "FEAT") is { Length: > 0 } n ? n : FeatTable(w).Get(feat, "LABEL");
    public static string SkillName(World w, int skill) => Tlk(w, "skills", skill, "Name") is { Length: > 0 } n ? n : SkillTable(w).Get(skill, "Label");
    public static string SpellName(World w, int spell) =>
        Rules.PrcKnownLearning.NameRef(w, spell) is var own and >= 0 && StripColors(w.Resources.TlkString(unchecked((uint)own))) is { Length: > 0 } fixedName ? fixedName
        : Tlk(w, "spells", spell, "Name") is { Length: > 0 } n ? n : w.Resources.TwoDA("spells").Get(spell, "Label");
}
