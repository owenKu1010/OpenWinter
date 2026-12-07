using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Progression;

/// <summary>A skill as offered for one level: whether ranks can be bought, their cost and the rank cap after the level.</summary>
public sealed record SkillOption(int Skill, int Cost, int MaxRanks, int Current, bool ClassSkill);

/// <summary>New spells a casting class learns this level.</summary>
public sealed class SpellPick
{
    public int Class;
    /// <summary>Spells to pick per spell level (spontaneous casters, a wizard's first level).</summary>
    public readonly Dictionary<int, int> PerLevel = new();
    /// <summary>Spells to pick from any level up to <see cref="MaxLevel"/> (a wizard's later levels).</summary>
    public int AnyLevel;
    /// <summary>Of those, how many Expanded Knowledge gives: these may come from another list, below the highest power level.</summary>
    public int Expanded;
    /// <summary>The class that learns the picks, when it isn't the one levelling (a prestige class raising a manifester); -1 for the levelling class.</summary>
    public int LearnInto = -1;
    public int MaxLevel = -1;
    /// <summary>The any-level picks are Advanced Learning (warmage, beguiler, dread necromancer), not a spellbook.</summary>
    public bool AdvancedLearning;
    /// <summary>PRC8 psionic powers: learnt into PRC8's own lists (PrcPsionicLearning), not the class's spells.</summary>
    public bool PrcPowers;
    /// <summary>
    /// PRC8 invocations, utterances or mysteries (PrcKnownLearning): learnt into PRC8's own lists. Utterances are picked per
    /// lexicon: <see cref="PerLevel"/> and <see cref="Choices"/> are then keyed by lexicon (1-3), not level.
    /// </summary>
    public Rules.PrcKnownSystem? PrcKnown;
    /// <summary>Learnable spells per level (not yet known, on the class list, not of an opposed school).</summary>
    public readonly Dictionary<int, List<int>> Choices = new();
    /// <summary>Spells learnt automatically (a wizard's cantrips).</summary>
    public readonly Dictionary<int, List<int>> Granted = new();
}

/// <summary>Extra spells known a level grants from a filtered list (fork_spellpick.2da row <see cref="Row"/>).</summary>
public sealed class ExtraSpellPick
{
    public int Row;
    /// <summary>The casting class that learns them.</summary>
    public int LearnInto;
    public int Count;
    public int MaxLevel;
    /// <summary>fork_spellpick AsSchool: the school letter what is chosen counts as for this character (request 456, 11); empty for none.</summary>
    public string AsSchool = "";
    /// <summary>Learnable spells by the level they are learnt at.</summary>
    public readonly Dictionary<int, List<int>> Choices = new();
}

/// <summary>Extra spell slots a level grants, placed at levels the player picks (fork_extraslot.2da).</summary>
public sealed class ExtraSlotPick
{
    /// <summary>The casting class that gets them (-1: not chosen yet); <see cref="Targets"/> the ones it could be.</summary>
    public int Target = -1;
    public readonly List<int> Targets = new();
    /// <summary>The target was fixed by an earlier level of the class.</summary>
    public bool Fixed;
    public int Count;
    public int MaxLevel = -1;
    /// <summary>At most one extra slot at the target's highest spell level.</summary>
    public bool HighestOnce;
}

/// <summary>
/// The options and the outcome of one level for a creature: what can be chosen (skills, feats,
/// spells, domains, school, associate) and, for a given choice, the broken rules and the state after.
/// </summary>
public sealed class LevelPlan
{
    public int Class = -1, NewCharacterLevel, NewClassLevel;
    /// <summary>When a companion is picked: the master's companion level after this level, nothing taken off (request 280).</summary>
    public int CompanionLevel;
    public int HitDie;
    /// <summary>Request 198: the hit points the level is expected to give (<see cref="LevelApplier.ExpectedHitPoints"/>); <see cref="After"/> has them added to its base hit points.</summary>
    public int HitPointsExpected;
    public bool AbilityIncrease;
    public int SkillPointsCarried, SkillPointsGained, SkillPointsSpent;
    public int SkillPointsAvailable => SkillPointsCarried + SkillPointsGained;
    public int SkillPointsLeft => SkillPointsAvailable - SkillPointsSpent;
    public readonly List<SkillOption> Skills = new();
    public int GeneralFeatSlots, BonusFeatSlots;
    /// <summary>Of <see cref="BonusFeatSlots"/>, those owed from levels before (fork_classextend), and the bonus slots the choice uses.</summary>
    public int OwedBonusFeats, BonusFeatsUsed;
    public readonly List<int> GrantedFeats = new();
    /// <summary>Every feat the class grants at the level, with those the creature already has.</summary>
    public readonly List<int> AllGrantedFeats = new();
    /// <summary>武术（ToB）这一级能新学的招式 / 架势名额（来自 cls_mvkn 的累计差）。</summary>
    public int ManeuverSlots, StanceSlots;
    /// <summary>可选招式专长 id（已排除会了的、超武术家等级上限的、同流派前置不够的）。</summary>
    public readonly List<int> ManeuverChoices = new();
    /// <summary>可选架势专长 id。</summary>
    public readonly List<int> StanceChoices = new();
    /// <summary>已知招式（供「换招式」界面）：法术 id、环位、是否架势。</summary>
    public readonly List<(int Spell, int Level, bool Stance)> KnownManeuvers = new();
    /// <summary>这个职业这一级能不能换招式（军道 236 / 剑圣 235）。</summary>
    public bool CanSwapManeuvers;
    /// <summary>The spellcasting class this level raises by choice (-1 none), and the classes it could raise.</summary>
    public int CastAdvance = -1;
    public readonly List<int> CastAdvanceChoices = new();
    /// <summary>The class whose features this level raises and those it could (ForkClassAdvance, request 693).</summary>
    public int ClassAdvance = -1;
    public readonly List<int> ClassAdvanceChoices = new();
    /// <summary>For a class raising one class of each kind: the divine class it raises and those it could (CastAdvance is then the arcane one).</summary>
    public int CastAdvanceDivine = -1;
    public readonly List<int> CastAdvanceDivineChoices = new();
    /// <summary>Request 671: this dragon level raises only the level adjustment (no Hit Die, nothing to choose).</summary>
    public bool LaOnly;
    /// <summary>自发施法（术士等）这一级能不能换一个已知法术；换的是哪个职业的、被换的最高环（新旧同环）。</summary>
    public bool CanSwapSpells;
    public int SpellSwapClass = -1, SpellSwapMaxLevel = -1;
    /// <summary>This level lets a primary and a secondary mantle trade places (request 356): the class and the mantles that can.</summary>
    public bool CanSwapMantles;
    public int MantleSwapClass = -1;
    public readonly List<int> MantlePrimary = new(), MantleSecondary = new();
    /// <summary>可被换掉的已知法术（法术 id、环）。</summary>
    public readonly List<(int Spell, int Level)> SwappableSpells = new();
    /// <summary>换进来的候选：每环还没学会的职业法术。</summary>
    public readonly Dictionary<int, List<int>> SwapChoices = new();
    /// <summary>招式表全量条目（界面全列出来，不满足条件的置灰）：招式法术 id、环位、是否架势、可选、原因。</summary>
    public readonly List<(int Spell, int Level, bool Stance, bool Enabled, string Why)> ManeuverEntries = new();
    public readonly List<int> GeneralFeatChoices = new();
    /// <summary>Feats this level's slots could take if their prerequisites were met, with why not (the feat list's "show locked" switch).</summary>
    public readonly List<(int Feat, bool Bonus, string Why)> LockedFeatChoices = new();
    public readonly List<int> BonusFeatChoices = new();
    /// <summary>The class's other groups of feat picks (fork_pick), those without a pick at this level included.</summary>
    public readonly List<PickGroup> PickGroups = new();
    /// <summary>Request 699: the chosen feats that are picks of one already held (or taken twice at this level).</summary>
    public readonly List<int> RepeatPicks = new();
    /// <summary>The class variants and substitution levels this level can take (fork_variant), for the choice screen.</summary>
    public readonly List<ForkVariants.VariantOffer> Variants = new();
    public readonly List<SpellPick> Spells = new();
    /// <summary>Extra spells known chosen from a filtered list (fork_spellpick), in <see cref="LevelChoice.ExtraSpells"/>'s order.</summary>
    public readonly List<ExtraSpellPick> ExtraSpellPicks = new();
    /// <summary>Extra spell slots placed at chosen levels (fork_extraslot), or null.</summary>
    public ExtraSlotPick? ExtraSlots;
    /// <summary>Feat-only extra slots this level gives (fork_extraslot OnlyFeatSpells): class, spell level, feat.</summary>
    public readonly List<(int Class, int Level, int Feat)> FeatSlots = new();
    public bool PickDomains, PickSchool, PickFamiliar, PickCompanion;
    /// <summary>The animal companion row a taken variant fixes the pick to (request 379, fork_variant CompanionRow); -1 none.</summary>
    public int CompanionRow = -1;
    /// <summary>The rows a taken variant limits the companion to (request 380, fork_variant CompanionList); empty none.</summary>
    public List<int> CompanionList = new();
    /// <summary>Without such a variant: the rows that come only with one (<see cref="ForkVariantEffects.VariantOnlyCompanions"/>), not offered.</summary>
    public List<int> CompanionHidden = new();
    /// <summary>Whether this companion row may be picked at this level, by the variant limits above.</summary>
    public bool CompanionOffered(int row) =>
        CompanionRow >= 0 ? row == CompanionRow : CompanionList.Count > 0 ? CompanionList.Contains(row) : !CompanionHidden.Contains(row);
    /// <summary>How many domains <see cref="PickDomains"/> asks for: 2, or 1 for a class whose list is one domain.</summary>
    public int DomainCount = 2;
    /// <summary>How many schools a specialist of the chosen school must give up at this level (0: none).</summary>
    public int BarredSchools;
    /// <summary>The languages a new character has and may choose from (null: not asked).</summary>
    public LanguagePick? Languages;
    public readonly List<RuleError> Errors = new();
    /// <summary>A copy of the creature after the level (not part of the world).</summary>
    public Creature After = new();
    public bool Ok => Errors.Count == 0;
}

public static partial class ProgressionRules
{
    /// <summary>
    /// Works out a level for a creature: options, and every rule the choice breaks. A partial choice
    /// (only the class, or class and ability) gives the options for the later steps; validation of
    /// the unfilled parts reports them as missing.
    /// </summary>
    /// <param name="player">Player rules (PlayerClass only; prerequisite variables checked).</param>
    /// <param name="carriedSkillPoints">Unspent skill points from earlier levels (-1: read the creature's SkillPoints).</param>
    public static LevelPlan Plan(World w, Creature c, LevelChoice ch, bool player = true, int carriedSkillPoints = -1, bool checkVariables = true)
    {
        CreatureRules.EnsureInit(w, c);
        var plan = new LevelPlan { Class = ch.Class };
        if (!ClassExists(w, ch.Class)) { plan.Errors.Add(new("class", "Choose a class.")); return plan; }
        // One level picks each skill, feat or spell at most once, so no list can be longer than its rules table.
        if (ch.Skills.Count > SkillTable(w).RowCount || ch.Feats.Count > w.Resources.TwoDA("feat").RowCount
            || ch.Spells.Values.Sum(l => l.Count) > w.Resources.TwoDA("spells").RowCount)
        {
            plan.Errors.Add(new("choices", "Too many choices for one level."));
            return plan;
        }
        plan.Errors.AddRange(ClassErrors(w, c, ch.Class, player, checkVariables));
        int cls = ch.Class;
        var s = Snapshot(c);
        if (!s.Template.Has(PlanOfPlayer)) CreatureRules.LevelHistory(w, s);
        plan.After = s;
        if (cls == Rules.ForkDragons.DragonClass && Rules.ForkDragons.NextIsStar(w, c))
        {
            plan.LaOnly = true;
            plan.NewClassLevel = CreatureRules.ClassLevel(c, cls);
            plan.NewCharacterLevel = c.TotalLevel;
            return plan;
        }
        var cc = s.Classes.FirstOrDefault(x => x.Class == cls);
        if (cc == null) s.Classes.Add(cc = new CreatureClass { Class = cls });
        cc.Level++;
        ForkExtraCasterLevels.MoveToSorcerer(w, s);
        plan.NewClassLevel = cc.Level;
        plan.NewCharacterLevel = s.TotalLevel;
        plan.Variants.AddRange(ForkVariants.Offer(w, c, cls, ch.Domain1, ch.Domain2));     // what the choice screen offers (before this level)
        if (ch.SubLevel.Length > 0 || ch.Variants.Count > 0)
        {
            // variants and a substitution level are chosen as this class level is taken (fork_variant); the snapshot has taken it already
            cc.Level--;
            string? refused = ForkVariants.TakeChosen(w, s, cls, ch);
            cc.Level++;
            if (refused != null) plan.Errors.Add(new("sublevel", refused));
        }
        plan.HitDie = ForkVariants.HitDieAt(w, s, cls, cc.Level) is > 0 and var subDie ? subDie : HitDie(w, cls, cc.Level);
        if (plan.HitDie > 0 && Rules.ForkTemplates.HitDieOver(w, c, plan.Class) is > 0 and var templateDie) plan.HitDie = templateDie;   // request 533a: a template makes every new Hit Die that die
        // A monster class level without a Hit Die gives nothing that goes by Hit Dice, and the others count the dice.
        bool empty = plan.HitDie == 0;
        // request 198: the hit points this level is expected to give (the planner does not roll): the full die where the game gives it, else the middle of what it rolls
        plan.HitPointsExpected = LevelApplier.ExpectedHitPoints(w, plan.NewCharacterLevel, plan.HitDie);
        s.BaseHitPoints += plan.HitPointsExpected;
        int dice = Rules.ForkMonsterClass.HitDice(w, s);
        bool firstClassLevel = cc.Level == 1;

        // Ability increase every fourth character level.
        plan.AbilityIncrease = !empty && dice % 4 == 0;
        if (plan.AbilityIncrease)
        {
            if (ch.Ability is >= 0 and <= 5) s.Abilities[ch.Ability]++;
            else plan.Errors.Add(new("ability", "Choose an ability score to increase."));
        }
        else if (ch.Ability != -1) plan.Errors.Add(new("ability", "No ability increase at this level."));
        ApplyStatGain(w, s, cls, cc.Level);
        // The copy's level history goes on as LevelApplier.Apply writes it, so what reads it (the twenty levels before
        // the epic ones: attack bonus and saves) answers for the copy as for the creature after the real level.
        var history = s.Template.GetList("LvlStatList");
        if (!s.Template.Has("LvlStatList")) s.Template.SetList("LvlStatList", history);
        if (history.Count == s.TotalLevel - 1)
        {
            var entry = new Aurora.Formats.GffStruct();
            if (plan.AbilityIncrease && ch.Ability is >= 0 and <= 5) entry.SetByte("LvlStatAbility", ch.Ability);
            entry.SetRowId("LvlStatClass", cls);
            entry.SetByte("EpicLevel", s.TotalLevel > 20 ? 1 : 0);
            history.Add(entry);
        }

        // First-level class options.
        var domains = w.Resources.TwoDA("domains");
        bool variantDomain = firstClassLevel && Classes(w).GetInt(cls, "PickDomains") != 1 && ForkVariantEffects.DomainSlot(w, s, cls) > 0;   // E37: a variant's domain slot
        bool knownDomain = ForkSpellLists.KnowsDomain(w, cls);   // request 717
        if (firstClassLevel && (Classes(w).GetInt(cls, "PickDomains") == 1 || variantDomain || knownDomain))
        {
            plan.PickDomains = true;
            bool Valid(int d) => d >= 0 && d < domains.RowCount && domains.Get(d, "Label").Length > 0 && domains.Get(d, "Name").Length > 0 && Rules.ForkBooks.DomainOpen(w, d);
            // A class whose spell list is one domain (classes.2da ForkDomainList 1: the Divine Crusader) picks one.
            if (variantDomain || knownDomain || ForkSpellLists.DomainCount(w, cls) == 1)
            {
                plan.DomainCount = 1;
                if (!Valid(ch.Domain1)) plan.Errors.Add(new("domains", "Choose a domain."));
                cc.Domain1 = ch.Domain1;
                cc.Domain2 = -1;
            }
            else
            {
                if (!Valid(ch.Domain1) || !Valid(ch.Domain2)) plan.Errors.Add(new("domains", "Choose two domains."));
                else if (ch.Domain1 == ch.Domain2) plan.Errors.Add(new("domains", "Choose two different domains."));
                else if (!ch.AnyDomains && Rules.ForkRaceDomain.Error(w, s, ch.Domain1, ch.Domain2) is { } wrong) plan.Errors.Add(new("domains", wrong));
                cc.Domain1 = ch.Domain1;
                cc.Domain2 = ch.Domain2;
            }
        }
        if (firstClassLevel && Classes(w).GetInt(cls, "PickSchool") == 1)
        {
            plan.PickSchool = true;
            var schools = w.Resources.TwoDA("spellschools");
            if (ch.School < 0 || ch.School >= schools.RowCount || schools.Get(ch.School, "Label").Length == 0) plan.Errors.Add(new("school", "Choose a school of magic."));
            else cc.School = ch.School;
            if (cc.School > 0 && ForkVariants.Mine(w, s, cls).Any(v => v.NoSpecialist)) plan.Errors.Add(new("school", "This variant can't be a school specialist."));
            plan.BarredSchools = ch.NoBarred ? 0 : ForkSchools.BarredNeeded(w, cc.School, s, cls);
            if (plan.BarredSchools > 0)
            {
                if (ForkSchools.BarredError(w, cc.School, ch.Barred, plan.BarredSchools) is { } why) plan.Errors.Add(new("school", why));
                else cc.Barred.AddRange(ch.Barred);
            }
        }

        PlanClassAdvance(w, s, ch, plan, cc);
        PlanSkills(w, c, s, ch, plan, carriedSkillPoints);
        PlanFeats(w, c, s, ch, plan, cc);
        GreatAbilities.Gain(s, s.Feats.Except(c.Feats));
        PlanCastAdvance(w, c, s, ch, plan, cc);
        PlanSpells(w, c, s, ch, plan, cc, player);
        PlanExtraSpells(w, s, ch, plan, cc);
        PlanExtraSlots(w, s, ch, plan, cc);
        // What is left carries to the copy's next level, as the real level stores it.
        s.Template.SetWord("SkillPoints", Math.Max(0, plan.SkillPointsLeft));

        // Familiar and animal companion types come with the feats that summon them, and can be chosen again at every
        // level of a class that grants the feat (the original's level-up offers a wizard 2 the familiar again: menu
        // capture; a cleric level of the same character doesn't).
        plan.PickFamiliar = AssociatePick(w, c, s, cls, cc.Level, NwRules.FeatSummonFamiliar);
        plan.PickCompanion = AssociatePick(w, c, s, cls, cc.Level, NwRules.FeatAnimalCompanion);
        string familiarTable = FamiliarTables.Resolve(w, FamiliarTables.Rule(w, c, ch));
        if (plan.PickFamiliar && ch.Familiar >= 0 && (ch.Familiar >= w.Resources.TwoDA(familiarTable).RowCount || w.Resources.TwoDA(familiarTable).Get(ch.Familiar, "BASERESREF").Length == 0))
            plan.Errors.Add(new("familiar", "That familiar is not available."));
        if (plan.PickCompanion) plan.CompanionLevel = Rules.CreatureRules.MasterLevel(w, s, NwRules.AssociateCompanion);
        if (plan.PickCompanion && ForkVariantEffects.CompanionRow(w, s) is >= 0 and var fixedRow && Rules.ForkCompanionTables.Valid(w, fixedRow))
        {
            plan.CompanionRow = fixedRow;
            if (ch.Companion >= 0 && ch.Companion != fixedRow) plan.Errors.Add(new("companion", "Its variant fixes the animal companion."));
            else if (!Rules.ForkCompanionTables.Allowed(w, fixedRow, plan.CompanionLevel)) plan.Errors.Add(new("companion", Rules.CreatureRules.CompanionTooStrong));
        }
        else if (plan.PickCompanion && ForkVariantEffects.CompanionList(w, s) is { Count: > 0 } kinds)
        {
            plan.CompanionList = kinds.Union(ForkVariantEffects.CompanionsAdded(w, s)).Where(k => Rules.ForkCompanionTables.Valid(w, k)).ToList();
            if (ch.Companion >= 0 && !plan.CompanionList.Contains(ch.Companion)) plan.Errors.Add(new("companion", "Its variant limits the animal companion to a few kinds."));
            else if (ch.Companion >= 0 && !Rules.ForkCompanionTables.Allowed(w, ch.Companion, plan.CompanionLevel)) plan.Errors.Add(new("companion", Rules.CreatureRules.CompanionTooStrong));
        }
        else if (plan.PickCompanion)
        {
            // F8-74: a variant's own companions (the druid's elementals) are not for a master without that variant
            // (request 507: a variant's added companions are offered to whoever took it)
            var added = ForkVariantEffects.CompanionsAdded(w, s);
            plan.CompanionHidden = ForkVariantEffects.VariantOnlyCompanions(w).Where(k => !added.Contains(k)).OrderBy(k => k).ToList();
            if (ch.Companion < 0) { }
            else if (plan.CompanionHidden.Contains(ch.Companion))
                plan.Errors.Add(new("companion", "That animal companion comes only with a class variant."));
            else if (!Rules.ForkCompanionTables.Valid(w, ch.Companion))
                plan.Errors.Add(new("companion", "That animal companion is not available."));
            else if (!Rules.ForkCompanionTables.Allowed(w, ch.Companion, plan.CompanionLevel))
                plan.Errors.Add(new("companion", Rules.CreatureRules.CompanionTooStrong));
        }
        return plan;
    }

    static bool AssociatePick(World w, Creature before, Creature after, int cls, int classLevel, int feat)
    {
        if (!after.Feats.Contains(feat)) return false;
        if (!before.Feats.Contains(feat)) return true;
        return ClassFeats(w, cls).TryGetValue(feat, out var f) && f.Granted > 0 && f.Granted <= classLevel;
    }

    /// <summary>Validates a whole level choice (<see cref="Plan"/> with every step filled in).</summary>
    public static List<RuleError> Validate(World w, Creature c, LevelChoice ch, bool player = true) => Plan(w, c, ch, player).Errors;

    /// <summary>cls_stat_* (classes.2da StatGainTable): ability and natural armour gains at a class level.</summary>
    internal static void ApplyStatGain(World w, Creature c, int cls, int classLevel)
    {
        var t = CreatureRules.ClassTable(w, cls, "StatGainTable");
        if (classLevel < 1 || classLevel > t.RowCount) return;
        for (int a = 0; a < 6; a++) c.Abilities[a] += t.GetInt(classLevel - 1, AbilityColumns[a]);
        c.NaturalAC += t.GetInt(classLevel - 1, "NaturalAC");
    }

    static void PlanSkills(World w, Creature before, Creature s, LevelChoice ch, LevelPlan plan, int carried)
    {
        int cls = ch.Class;
        int rows = SkillTable(w).RowCount;
        if (s.Skills.Length < rows) Array.Resize(ref s.Skills, rows);
        plan.SkillPointsCarried = carried >= 0 ? carried : before.TotalLevel == 0 ? 0 : (int)before.Template.GetInt("SkillPoints");
        plan.SkillPointsGained = plan.HitDie == 0 ? 0 : SkillPointsGained(w, s, cls, before);
        for (int sk = 0; sk < rows; sk++)
        {
            if (!SkillExists(w, sk)) continue;
            bool classSkill = IsClassSkill(w, s, cls, sk);
            bool canBuy = classSkill || (ForkVariantEffects.Buyable(w, s, cls, sk) ?? CanBuySkill(w, cls, sk));
            if (canBuy) plan.Skills.Add(new SkillOption(sk, classSkill ? 1 : 2, MaxRanks(w, s, sk), s.Skills[sk], classSkill));
        }
        int spent = 0;
        foreach (var (sk, ranks) in ch.Skills.OrderBy(k => k.Key))
        {
            if (ranks == 0) continue;
            var opt = plan.Skills.FirstOrDefault(o => o.Skill == sk);
            if (ranks < 0) { plan.Errors.Add(new("skills", $"Skill ranks can't be removed ({SkillName(w, sk)}).")); continue; }
            if (opt == null) { plan.Errors.Add(new("skills", $"{SkillName(w, sk)} can't be learnt by a {ClassName(w, cls)}.")); continue; }
            // Compared without adding, so an oversized request cannot wrap around the limit or the points spent.
            if (ranks > opt.MaxRanks - opt.Current) { plan.Errors.Add(new("skills", $"{SkillName(w, sk)}: at most {opt.MaxRanks} ranks at this level.")); continue; }
            spent += ranks * opt.Cost;
            s.Skills[sk] += ranks;
        }
        plan.SkillPointsSpent = spent;
        if (spent > plan.SkillPointsAvailable) plan.Errors.Add(new("skills", $"{spent} skill points spent but only {plan.SkillPointsAvailable} available."));
    }

    static void PlanFeats(World w, Creature before, Creature s, LevelChoice ch, LevelPlan plan, CreatureClass cc)
    {
        int cls = ch.Class;
        bool firstLevel = s.TotalLevel == 1;
        var suppressed = ForkVariants.SuppressedFeats(w, s, cls);
        foreach (var f in GrantedFeats(w, s.Race, cls, cc.Level, firstLevel, plan.PickDomains ? cc.Domain1 : -1, plan.PickDomains ? cc.Domain2 : -1))
        {
            if (suppressed.Contains(f)) continue;                      // a class variant takes this feature's place
            plan.AllGrantedFeats.Add(f);
            if (!s.Feats.Contains(f)) { plan.GrantedFeats.Add(f); s.Feats.Add(f); }
        }
        foreach (int f in ForkVariants.GrantedFeats(w, s, cls, cc.Level))   // what the variants give instead (fork_variant)
        {
            plan.AllGrantedFeats.Add(f);
            if (!s.Feats.Contains(f)) { plan.GrantedFeats.Add(f); s.Feats.Add(f); }
        }
        if (w.Resources.TwoDA(Combat.ForkStack.Table).RowCount > 0)
            foreach (int f in Combat.ForkStack.DueFeats(w, s, cls))      // wild shape by druid + hierophant level
            {
                plan.AllGrantedFeats.Add(f);
                plan.GrantedFeats.Add(f);
                s.Feats.Add(f);
            }
        // Request 693: the class raised gives what its next level would of feats and bonus feats.
        int raised = plan.ClassAdvance, raisedLevel = raised >= 0 ? CreatureRules.EffectiveClassLevel(s, raised) : 0, raisedSlots = 0;
        if (raised >= 0)
        {
            var kept = ForkVariants.SuppressedFeats(w, s, raised);
            foreach (int f in GrantedFeats(w, s.Race, raised, raisedLevel, false).Where(f => !kept.Contains(f))
                         .Concat(ForkVariants.GrantedFeats(w, s, raised, raisedLevel)).Concat(ForkClassExtend.DueFeats(w, s, raised, raisedLevel)).ToList())
            {
                if (s.Feats.Contains(f)) continue;
                plan.AllGrantedFeats.Add(f);
                plan.GrantedFeats.Add(f);
                s.Feats.Add(f);
            }
            raisedSlots = Math.Max(0, (ForkClassExtend.BonusFeatSlots(w, s, raised, raisedLevel) ?? BonusFeatSlots(w, raised, raisedLevel)) - ForkVariants.BonusFeatsLost(w, s, raised, raisedLevel));
        }
        bool BonusPick(int f) => IsBonusFeat(w, cls, f, cc.Level) || raisedSlots > 0 && IsBonusFeat(w, raised, f, raisedLevel);
        plan.GeneralFeatSlots = (plan.HitDie == 0 ? 0 : GeneralFeatSlots(w, s.Race, Rules.ForkMonsterClass.HitDice(w, s)) + Rules.ForkDraconicRepair.OwedTo(before))
            + ForkFeatTables.ExtraFeats(w, ch.Feats.Where(f => !s.Feats.Contains(f) && IsBonusFeat(w, cls, f, cc.Level) && ForkIncantatrix.PickAllowed(w, s, cls, cc.Level, f)));
        foreach (int f in ForkClassExtend.DueFeats(w, s, cls, cc.Level))   // features past the class's table (fork_classextend)
        {
            plan.AllGrantedFeats.Add(f);
            plan.GrantedFeats.Add(f);
            s.Feats.Add(f);
        }
        plan.BonusFeatSlots = Math.Max(0, (ForkClassExtend.BonusFeatSlots(w, s, cls, cc.Level) ?? BonusFeatSlots(w, cls, cc.Level)) - ForkVariants.BonusFeatsLost(w, s, cls, cc.Level));
        plan.BonusFeatSlots += raisedSlots;
        plan.OwedBonusFeats = ForkClassExtend.OwedBonusFeats(w, s, cls);
        plan.BonusFeatSlots += plan.OwedBonusFeats;
        plan.PickGroups.AddRange(ForkPickGroups.For(w, s, cls, cc.Level));
        var reserved = ForkPickGroups.Reserved(plan.PickGroups);
        int groupSlots = plan.PickGroups.Sum(g => g.Slots);

        var feats = FeatTable(w);
        var have = new HashSet<int>(s.Feats);
        have.UnionWith(SkinFeats(w, before));   // the copy wears no skin, so read it off the character
        // Spell-level requirements look at the character before a later level (prog_feats: a fighter's first wizard
        // level takes no Combat Casting), at a new character as it will be (a first-level wizard can: menu capture c27).
        var spellsFrom = before.TotalLevel > 0 ? before : null;
        // powers learnt at this level count for a feat that needs them (PHB p.87: gained the same level)
        var learning = ch.Spells.Values.SelectMany(l => l).ToHashSet();
        var chosen = new List<int>();
        // 招式不走进专长（PRC 用专长只是没别的办法）；这里按「已知法术」的模型处理，见下方 SpellPick。
        var maneuverFeats = new List<int>();
        bool Repeatable(int f) => feats.GetInt(f, "GAINMULTIPLE") != 1 && plan.PickGroups.Any(g => g.Repeat > 0 && g.Offers(f, cc.Level));   // request 699
        foreach (var f in ch.Feats)
        {
            if (chosen.Contains(f) && !(FeatExists(w, f) && Repeatable(f))) { plan.Errors.Add(new("feats", $"{FeatName(w, f)} chosen twice.")); continue; }
            chosen.Add(f);
        }
        var withChosen = new HashSet<int>(have);
        withChosen.UnionWith(chosen);

        // A level that asks for one of a group (the incantatrix's prohibited school): once one is chosen the others aren't offered.
        var group = ForkIncantatrix.PickOne(w, cls, cc.Level);
        bool groupChosen = chosen.Any(group.Contains);

        // Options (prerequisites may be met by feats picked in the same level).
        if (plan.GeneralFeatSlots + plan.BonusFeatSlots + groupSlots > 0)
            for (int f = 0; f < feats.RowCount; f++)
            {
                if (!FeatExists(w, f) || NeverTaken(w, f) || !RulesAllow(w, f) || !Rules.ForkSystems.Offers(w, "feat", f) || (have.Contains(f) && feats.GetInt(f, "GAINMULTIPLE") != 1 && !Repeatable(f))) continue;
                if (have.Contains(f) && feats.GetInt(f, "GAINMULTIPLE") != 1)
                {
                    // Held already: only the groups that take it again offer it, and nothing is asked of it a second time.
                    foreach (var g in plan.PickGroups.Where(g => g.Repeat > 0 && g.Offers(f, cc.Level))) g.Choices.Add(f);
                    continue;
                }
                bool asGeneral = plan.GeneralFeatSlots > 0 && IsGeneralFeat(w, s, f);
                bool asBonus = plan.BonusFeatSlots > 0 && !reserved.Contains(f) && BonusPick(f);
                var asGroups = plan.PickGroups.Where(g => g.Offers(f, cc.Level)).ToList();
                if (!asGeneral && !asBonus && asGroups.Count == 0) continue;
                if (!ForkIncantatrix.PickAllowed(w, s, cls, cc.Level, f) || !Rules.ForkPsionics.DisciplineAllowed(w, cls, f, have)) continue;
                if (groupChosen && group.Contains(f) && !chosen.Contains(f)) continue;
                var others = new HashSet<int>(withChosen);
                others.Remove(f);
                var unmet = !asGeneral && !asBonus && asGroups.All(g => g.NoPrereq) ? new List<RuleError>() : FeatPrerequisiteErrors(w, s, f, others, spellsFrom, learning);     // 380: PickFree
                if (unmet.Count > 0)
                {
                    string prefix = FeatName(w, f) + ": ";
                    plan.LockedFeatChoices.Add((f, !asGeneral, string.Join("\n", unmet.Select(e => e.Message.StartsWith(prefix, StringComparison.Ordinal) ? e.Message[prefix.Length..] : e.Message))));
                    continue;
                }
                if (asGeneral) plan.GeneralFeatChoices.Add(f);
                if (asBonus) plan.BonusFeatChoices.Add(f);
                foreach (var g in asGroups) g.Choices.Add(f);
            }

        int onlyGeneral = 0, onlyBonus = 0, either = 0;
        var grouped = new List<(int Feat, bool General)>();
        var taken = new HashSet<int>();
        foreach (var f in chosen)
        {
            if (!FeatExists(w, f)) { plan.Errors.Add(new("feats", $"Feat {f} does not exist.")); continue; }
            bool again = !taken.Add(f) || have.Contains(f);
            if (again && Repeatable(f))
            {
                plan.RepeatPicks.Add(f);
                grouped.Add((f, false));
                continue;
            }
            if (have.Contains(f) && feats.GetInt(f, "GAINMULTIPLE") != 1) { plan.Errors.Add(new("feats", $"You already have {FeatName(w, f)}.")); continue; }
            bool isGeneral = IsGeneralFeat(w, s, f), isBonus = !reserved.Contains(f) && BonusPick(f);
            bool isGrouped = plan.PickGroups.Any(g => g.Offers(f, cc.Level));
            if (!ForkIncantatrix.PickAllowed(w, s, cls, cc.Level, f) || !Rules.ForkPsionics.DisciplineAllowed(w, cls, f, have)) { plan.Errors.Add(new("feats", $"{FeatName(w, f)} can't be chosen here.")); continue; }
            if (!isGeneral && !isBonus && !isGrouped) { plan.Errors.Add(new("feats", $"{FeatName(w, f)} can't be chosen by a {ClassName(w, cls)}.")); continue; }
            var others = new HashSet<int>(withChosen);
            others.Remove(f);
            if (!(isGrouped && !isGeneral && !isBonus && plan.PickGroups.Where(g => g.Offers(f, cc.Level)).All(g => g.NoPrereq)))     // 380: PickFree
                plan.Errors.AddRange(FeatPrerequisiteErrors(w, s, f, others, spellsFrom, learning));
            if (isGrouped) grouped.Add((f, isGeneral));
            else if (isGeneral && isBonus) either++;
            else if (isGeneral) onlyGeneral++;
            else onlyBonus++;
            // A feat is held once however often it is taken, as LevelApplier.Apply keeps it.
            if (!s.Feats.Contains(f)) s.Feats.Add(f);
        }
        // The groups' picks are filled first; a general feat that finds its group full takes a general slot.
        foreach (var (f, isGeneral) in ForkPickGroups.Fill(plan.PickGroups, cc.Level, grouped))
        {
            if (isGeneral) { onlyGeneral++; continue; }
            var full = plan.PickGroups.First(g => g.Offers(f, cc.Level));
            plan.Errors.Add(new("feats", $"Only {full.Slots} {full.Name} pick(s) can be chosen at this level."));
        }
        foreach (var g in plan.PickGroups.Where(g => g.Repeat > 0))
        {
            g.Repeats = plan.RepeatPicks.Count(g.Feats.ContainsKey);
            if (g.Repeat != 2) continue;
            int may = g.Slots >= 2 ? 1 : 0;
            if (g.Repeats > may || g.Used - g.Repeats > g.Slots - may)
                plan.Errors.Add(new("feats", may == 0 ? $"The {g.Name} pick of this level must be a new one."
                    : $"Of this level's {g.Name} picks one raises a choice you have, and the other is a new one."));
        }
        foreach (var g in plan.PickGroups)
            if (g.Used < g.Slots && (g.Repeat > 0 ? g.Choices.Count > 0 : g.Choices.Any(f => !withChosen.Contains(f))))
                plan.Errors.Add(new("feats-unspent", $"Choose {g.Slots - g.Used} more {g.Name} pick(s)."));
        // A level that asks for one of a group needs exactly one of it.
        if (group.Count > 0 && group.Any(plan.BonusFeatChoices.Contains) && chosen.Count(group.Contains) != 1)
            plan.Errors.Add(new("feats", ForkIncantatrix.PickIsSchool(w, cls, cc.Level) ? "Choose one school to give up." : "Choose one of this level's class feats."));
        // A psion (the fork's own psionics) takes one discipline with its first level, and never a second.
        var disciplines = Rules.ForkPsionics.Disciplines(w, cls);
        if (chosen.Count(disciplines.Contains) > 1) plan.Errors.Add(new("feats", "Only one discipline can be chosen."));
        else if (cc.Level == 1 && disciplines.Count > 0 && !chosen.Any(disciplines.Contains) && !have.Any(disciplines.Contains))
            plan.Errors.Add(new("feats", "Choose a discipline."));
        int general = plan.GeneralFeatSlots, bonusSlots = plan.BonusFeatSlots;
        if (onlyGeneral > general) plan.Errors.Add(new("feats", $"Only {general} general feat(s) can be chosen at this level."));
        if (onlyBonus > bonusSlots) plan.Errors.Add(new("feats", $"Only {bonusSlots} {ClassName(w, cls)} bonus feat(s) can be chosen at this level."));
        if (onlyGeneral + onlyBonus + either > general + bonusSlots) plan.Errors.Add(new("feats", $"Too many feats: {general + bonusSlots} can be chosen at this level."));

        // 武术：本职业这一级新增的招式/架势名额，候选按 ToB 的「武术家等级/2、同流派前置」过滤。

        if (onlyGeneral + onlyBonus + either <= general + bonusSlots)
        {
            // Unused slots are only allowed when nothing is left to pick for them.
            int bonusUsed = onlyBonus + Math.Min(either, Math.Max(0, bonusSlots - onlyBonus));
            plan.BonusFeatsUsed = bonusUsed;
            int generalUsed = onlyGeneral + (either - Math.Min(either, Math.Max(0, bonusSlots - onlyBonus)));
            bool generalLeft = plan.GeneralFeatChoices.Any(f => !withChosen.Contains(f));
            bool bonusLeft = plan.BonusFeatChoices.Any(f => !withChosen.Contains(f));
            if (generalUsed < general && generalLeft) plan.Errors.Add(new("feats-unspent", $"Choose {general - generalUsed} more general feat(s)."));
            if (bonusUsed < bonusSlots && bonusLeft) plan.Errors.Add(new("feats-unspent", $"Choose {bonusSlots - bonusUsed} more bonus feat(s)."));
        }
    }

    static void PlanSpells(World w, Creature before, Creature s, LevelChoice ch, LevelPlan plan, CreatureClass cc, bool player)
    {
        int cls = ch.Class;
        if (PlanPowers(w, s, ch, plan)) return;
        if (player && PlanPrcPowers(w, before, s, ch, plan)) return;
        if (player && PlanPrcKnown(w, before, s, ch, plan)) return;
        // 武术（ToB）：学招式走「已知法术」那套（术士式），名额/候选来自 cls_mvkn / cls_move。
        if (Rules.ManeuverLearning.Applies(w, cls)) { ManeuverPlanner.Plan(w, s, ch, plan, cls, cc); return; }
        // 自发施法（术士、天佑者、战法师……）与推高它们施法者等级的进阶职业：OW 自己的界面，不走 PRC NUI。
        // (A dragon's Hit Dice that bring an age teach its sorcerer through the innate-caster path below instead.)
        bool innateDragon = cls == ForkExtraCasterLevels.DragonRow && ForkExtraCasterLevels.DragonClass(w, s) is var dragonCls && dragonCls != cls
            && CreatureRules.ClassLevel(s, dragonCls) > 0 && HasKnownTable(w, dragonCls) && ForkExtraCasterLevels.For(w, s, dragonCls) > 0;
        if (player && !innateDragon && SpontaneousPlanner.Plan(w, before, s, ch, plan, cc)) return;
        if (ch.SpellSwapForget >= 0 || ch.SpellSwapLearn >= 0) plan.Errors.Add(new("spell-swap", "No known spell can be exchanged at this level."));
        // The class that learns: the one levelling, or the one this level raises by choice (3.5: the raised class
        // gains spells known as if it had gained the level). A spellbook isn't added to that way.
        if (ManeuverPlanner.PlanPrestige(w, s, ch, plan, cls)) return;
        var levelling = cc;
        // A dragon's Hit Dice raise its innate casting (ForkExtraCasterLevels): its sorcerer or divine class learns
        // the new spells known at once, as the age comes, not at its next level in that class.
        if (cls == ForkExtraCasterLevels.DragonRow && ForkExtraCasterLevels.DragonClass(w, s) is var innate && innate != cls
            && CreatureRules.ClassLevel(s, innate) > 0 && HasKnownTable(w, innate) && ForkExtraCasterLevels.For(w, s, innate) > 0)
        {
            cls = innate;
            cc = s.Classes.First(k => k.Class == cls);
        }
        else if (!CreatureRules.IsSpellCaster(w, cls))
        {
            // Of two raised classes, the first with a spells-known table learns (ponytail: not both).
            int learner = new[] { plan.CastAdvance, plan.CastAdvanceDivine }.FirstOrDefault(k => k >= 0 && HasKnownTable(w, k), -1);
            if (learner < 0) { RejectSpells(w, ch, plan); return; }
            cls = learner;
            cc = s.Classes.First(k => k.Class == cls);
        }
        var pick = new SpellPick { Class = ch.Class, LearnInto = cc == levelling ? -1 : cls };
        if (HasKnownTable(w, cls))
        {
            int knownLevel = CreatureRules.KnownSpellLevel(w, s, cls);
            // Innate caster levels (a true dragon's sorcery: ForkExtraCasterLevels) grow without levels in the class, so
            // such a caster fills up to the table's total instead of learning one row's difference.
            bool fill = !player || ForkExtraCasterLevels.For(w, s, cls) > 0;
            for (int lvl = 0; lvl < 10; lvl++)
            {
                // A player learns the row difference, whatever else it was granted. A creature levelled by its
                // package fills up to the table's total (LevelUpHenchman from a blueprint with none known learns the
                // whole row: parity suite package_spell_picks).
                // A player who knows fewer than the table gave up to the level before (an earlier version emptied
                // the list when the spellbook opened, and the save kept it empty) learns the missing ones as well.
                int givenBefore = KnownCount(w, cls, knownLevel - 1, lvl, s);
                int need = !fill
                    ? KnownCount(w, cls, knownLevel, lvl, s) - Math.Min(givenBefore, cc.KnownSpells[lvl].Count)
                    : KnownCount(w, cls, knownLevel, lvl, s) - cc.KnownSpells[lvl].Count;
                // Request 554: the sect's spell of this level is learnt without a choice and takes one of the known places.
                if (need > 0 && Spells.ForkElementCaster.SectSpell(w, s, cls, lvl) is >= 0 and var sectSpell && !cc.KnownSpells[lvl].Contains(sectSpell))
                {
                    if (!pick.Granted.TryGetValue(lvl, out var gl)) pick.Granted[lvl] = gl = new();
                    gl.Add(sectSpell);
                    need--;
                }
                if (need <= 0) continue;
                var options = CreatureRules.ClassSpellsFor(w, s, cls, lvl).Where(sp => !cc.KnownSpells[lvl].Contains(sp) && !(pick.Granted.GetValueOrDefault(lvl)?.Contains(sp) ?? false) && ForkSchools.MayLearn(w, s, cls, sp)).ToList();
                // Once the picks left are only the ones the preferred element still asks for, nothing else is offered.
                if (Spells.ForkElementCaster.Shortfall(w, s, cls, cc.Level, lvl, cc.KnownSpells[lvl]) is > 0 and var lack && lack >= need
                    // Request 716: only while the list still has that many of the element to give.
                    && options.Count(sp => Spells.ForkElementCaster.ElementOf(w, sp) == Spells.ForkElementCaster.Preferred(s, cls)) >= need)
                {
                    string pref = Spells.ForkElementCaster.Preferred(s, cls);
                    options = options.Where(sp => Spells.ForkElementCaster.ElementOf(w, sp) == pref).ToList();
                }
                pick.PerLevel[lvl] = Math.Min(need, options.Count);
                pick.Choices[lvl] = options;
            }
        }
        else if (HasSpellbook(w, cls))
        {
            // 卷宗学者（Archivist）：1 级学会全部 0 环 + 3+智力调整值 个 1 环法术，之后每级 2 个
            // （PRC 的 prc_nui_lv_inc.nss:1404-1411 也是这个规则）；能学的环受 智力−10 限制。
            bool archivist = cls == Rules.ArchvSpellbook.ClassArchivist;
            int archvIntCap = archivist
                ? CreatureRules.AbilityScore(w, s, NwRules.AbilityInt, baseOnly: true) - 10
                : 9;
            // 升级选法术的环位上限按「施法者等级」算（秘术师等进阶会推高它），
        // 而不是只看本职业等级 —— PnP：能施放哪一环就能学哪一环。
        int casterAfter = Math.Max(cc.Level, CreatureRules.CasterLevel(w, s, cls) - CreatureRules.ClassLevel(s, cls) + cc.Level);
            // A specialist who chose its barred schools learns by those (MayLearn); otherwise the school's fixed opposite.
            int school = ForkSchools.ChoseBarred(w, cc) ? -1 : cc.School;
            if (cc.Level == 1)
            {
                var cantrips = ClassSpells(w, cls, 0, school).Where(sp => !cc.KnownSpells[0].Contains(sp) && ForkSchools.MayLearn(w, s, cls, sp)).ToList();
                if (cantrips.Count > 0) pick.Granted[0] = cantrips;
                // 卷宗的 classes.2da 里 SpellcastingAbil 是空的，但它按智力算（PRC 用 ABILITY_INTELLIGENCE）
                int ability = archivist ? NwRules.AbilityInt : NwRules.AbilityFromLabel(Classes(w).Get(cls, "SpellcastingAbil"));
                int mod = ability >= 0 ? CreatureRules.Modifier(CreatureRules.AbilityScore(w, s, ability, baseOnly: true)) : 0;
                var options = ClassSpells(w, cls, 1, school).Where(sp => !cc.KnownSpells[1].Contains(sp) && ForkSchools.MayLearn(w, s, cls, sp)).ToList();
                // classes.2da ForkBookFirst: a set number of first-level spells (Beholder Mage: 2) instead of 3 + the ability modifier.
                int first = Classes(w).Get(cls, "ForkBookFirst").Length > 0 ? Classes(w).GetInt(cls, "ForkBookFirst") : 3 + mod;
                pick.PerLevel[1] = Math.Min(Math.Max(0, first), options.Count);
                pick.Choices[1] = options;
                BookFree(w, s, cls, cc, pick, 0, 1);
            }
            else
            {
                pick.MaxLevel = Math.Min(MaxSpellLevel(w, cls, casterAfter, s), archvIntCap);
                int available = 0;
                for (int lvl = 0; lvl <= pick.MaxLevel; lvl++)
                {
                    var options = CreatureRules.ClassSpellsFor(w, s, cls, lvl, school).Where(sp => !cc.KnownSpells[lvl].Contains(sp) && ForkSchools.MayLearn(w, s, cls, sp)).ToList();
                    if (options.Count == 0) continue;
                    pick.Choices[lvl] = options;
                    available += options.Count;
                }
                pick.AnyLevel = Math.Min(2, available);
                BookFree(w, s, cls, cc, pick, MaxSpellLevel(w, cls, casterAfter - 1, s), pick.MaxLevel);
            }
        }
        else { RejectSpells(w, ch, plan); return; }
        if (pick.PerLevel.Count == 0 && pick.AnyLevel == 0 && pick.Granted.Count == 0) { RejectSpells(w, ch, plan); return; }
        plan.Spells.Add(pick);

        int anyPicked = 0;
        var seen = new HashSet<int>();
        foreach (var (lvl, list) in ch.Spells)
        {
            var options = pick.Choices.GetValueOrDefault(lvl) ?? new List<int>();
            foreach (var sp in list)
            {
                if (!seen.Add(sp)) { plan.Errors.Add(new("spells", $"{SpellName(w, sp)} chosen twice.")); continue; }
                if (!options.Contains(sp)) plan.Errors.Add(new("spells", $"{SpellName(w, sp)} can't be learnt as a level {lvl} spell now."));
            }
            if (pick.AnyLevel > 0) anyPicked += list.Count;
            else if (list.Count > pick.PerLevel.GetValueOrDefault(lvl)) plan.Errors.Add(new("spells", $"Too many level {lvl} spells: {pick.PerLevel.GetValueOrDefault(lvl)} can be learnt."));
            cc.KnownSpells[lvl].AddRange(list.Where(sp => options.Contains(sp) && !cc.KnownSpells[lvl].Contains(sp)));
        }
        foreach (var (lvl, n) in pick.PerLevel)
        {
            int got = ch.Spells.GetValueOrDefault(lvl)?.Count ?? 0;
            if (got < n) plan.Errors.Add(new("spells", $"Choose {n - got} more level {lvl} spell(s)."));
        }
        foreach (var (lvl, n) in pick.PerLevel)
            // Only where a pick of this level could have been one of the element: a shortage left from before can't be made up here.
            if (Spells.ForkElementCaster.Shortfall(w, s, cls, cc.Level, lvl, cc.KnownSpells[lvl]) is > 0 and var short_
                && Math.Min(short_, Math.Min(
                    (ch.Spells.GetValueOrDefault(lvl) ?? []).Count(sp => Spells.ForkElementCaster.ElementOf(w, sp) != Spells.ForkElementCaster.Preferred(s, cls)),
                    (pick.Choices.GetValueOrDefault(lvl) ?? []).Count(sp => !cc.KnownSpells[lvl].Contains(sp) && Spells.ForkElementCaster.ElementOf(w, sp) == Spells.ForkElementCaster.Preferred(s, cls)))) is > 0 and var lack)
                plan.Errors.Add(new("spells", $"Level {lvl} spells: {lack} more of your preferred element are needed."));
        if (pick.AnyLevel > 0 && anyPicked != pick.AnyLevel)
            plan.Errors.Add(new("spells", anyPicked < pick.AnyLevel ? $"Choose {pick.AnyLevel - anyPicked} more spell(s) for your spellbook." : $"Only {pick.AnyLevel} new spells can be learnt."));
        foreach (var (lvl, list) in pick.Granted) cc.KnownSpells[lvl].AddRange(list);
    }

    /// <summary>
    /// A level of a class that raises one existing spellcasting class (CreatureRules.AdvancesOneClass): which one. The
    /// planned copy counts it from here on, so the slots and the spells learnt below follow.
    /// </summary>
    /// <summary>Request 693: which earlier class's features this level raises; written on the copy's level history so that it counts from here on.</summary>
    static void PlanClassAdvance(World w, Creature s, LevelChoice ch, LevelPlan plan, CreatureClass cc)
    {
        ForkClassAdvance.Forget(s);
        bool raises = ForkClassAdvance.Raises(w, ch.Class, cc.Level) && ch.ClassAdvance != LevelChoice.CastAdvanceOldWay;
        if (raises) plan.ClassAdvanceChoices.AddRange(ForkClassAdvance.Targets(w, s, ch.Class));
        if (plan.ClassAdvanceChoices.Count == 0)
        {
            if (ch.ClassAdvance >= 0) plan.Errors.Add(new("class-advance", "This level raises no class of your choice."));
            return;
        }
        if (ch.ClassAdvance >= 0 && !plan.ClassAdvanceChoices.Contains(ch.ClassAdvance))
        {
            plan.Errors.Add(new("class-advance", $"{ClassName(w, ch.ClassAdvance)} can't be raised by this level."));
            return;
        }
        if (ch.ClassAdvance >= 0 && ch.CastAdvance >= 0 && ch.CastAdvance != ch.ClassAdvance)
            plan.Errors.Add(new("class-advance", "The class features and the spellcasting this level raises must be the same class's."));
        plan.ClassAdvance = ch.ClassAdvance >= 0 ? ch.ClassAdvance
            : plan.ClassAdvanceChoices.Contains(ch.CastAdvance) ? ch.CastAdvance : plan.ClassAdvanceChoices[0];
        var history = s.Template.GetList("LvlStatList");
        if (history.Count > 0 && history.Count == s.TotalLevel) history[^1].SetWord(ForkClassAdvance.Field, plan.ClassAdvance);
        ForkClassAdvance.Forget(s);
    }

    static void PlanCastAdvance(World w, Creature c, Creature s, LevelChoice ch, LevelPlan plan, CreatureClass cc)
    {
        // The copy carries what each class was given so far.
        foreach (var k in s.Classes)
            k.CastAdvance = c.Classes.FirstOrDefault(o => o.Class == k.Class) is { } o ? new(CreatureRules.CastAdvances(c, o)) : new();
        int cls = ch.Class;
        if (CreatureRules.AdvancesTwoKinds(w, cls)) { PlanCastAdvanceTwo(w, s, ch, plan, cc); return; }
        bool advances = CreatureRules.AdvancesOneClass(w, cls)
            && CreatureRules.AdvancingLevels(w, cls, cc.Level) > CreatureRules.AdvancingLevels(w, cls, cc.Level - 1);
        if (!advances || ch.CastAdvance == LevelChoice.CastAdvanceOldWay)
        {
            if (ch.CastAdvance >= 0) plan.Errors.Add(new("cast-advance", "This level raises no spellcasting class of your choice."));
            return;
        }
        plan.CastAdvanceChoices.AddRange(CreatureRules.CastAdvanceTargets(w, s, cls));
        if (plan.CastAdvanceChoices.Count == 0)
        {
            if (ch.CastAdvance >= 0) plan.Errors.Add(new("cast-advance", "You have no spellcasting class this level can raise."));
            return;
        }
        if (ch.CastAdvance >= 0 && !plan.CastAdvanceChoices.Contains(ch.CastAdvance))
        {
            plan.Errors.Add(new("cast-advance", $"{ClassName(w, ch.CastAdvance)} can't be raised by this level."));
            return;
        }
        // ponytail: with nothing chosen the highest caster level gets it (the list's order), so levelling works before
        // the level-up screen asks; 3.5 leaves it to the player.
        // Request 693: one class gives both; when the features went to a class that doesn't cast, no casting is raised.
        if (ch.CastAdvance < 0 && plan.ClassAdvance >= 0 && !plan.CastAdvanceChoices.Contains(plan.ClassAdvance)) return;
        plan.CastAdvance = ch.CastAdvance >= 0 ? ch.CastAdvance : plan.ClassAdvance >= 0 ? plan.ClassAdvance : plan.CastAdvanceChoices[0];
        cc.CastAdvance![plan.CastAdvance] = cc.CastAdvance.GetValueOrDefault(plan.CastAdvance) + 1;
    }

    /// <summary>A level of a class raising one arcane and one divine class: each kind chosen apiece, where the level raises it.</summary>
    static void PlanCastAdvanceTwo(World w, Creature s, LevelChoice ch, LevelPlan plan, CreatureClass cc)
    {
        if (ch.CastAdvance == LevelChoice.CastAdvanceOldWay) return;
        int cls = ch.Class;
        foreach (bool arcane in new[] { true, false })
        {
            int chosen = arcane ? ch.CastAdvance : ch.CastAdvanceDivine;
            bool raises = CreatureRules.CastLevels(w, cls, cc.Level, arcane) > CreatureRules.CastLevels(w, cls, cc.Level - 1, arcane);
            // Ordered by caster level before this level: counted with it, the level not yet given would go the old way.
            cc.Level--;
            var choices = raises ? CreatureRules.CastAdvanceTargets(w, s, cls, arcane) : new List<int>();
            cc.Level++;
            (arcane ? plan.CastAdvanceChoices : plan.CastAdvanceDivineChoices).AddRange(choices);
            string kind = arcane ? "arcane" : "divine";
            if (choices.Count == 0)
            {
                if (chosen >= 0) plan.Errors.Add(new("cast-advance", $"This level raises no {kind} spellcasting class of yours."));
                continue;
            }
            if (chosen >= 0 && !choices.Contains(chosen))
            {
                plan.Errors.Add(new("cast-advance", $"{ClassName(w, chosen)} can't be raised by this level."));
                continue;
            }
            int pick = chosen >= 0 ? chosen : choices[0];
            if (arcane) plan.CastAdvance = pick; else plan.CastAdvanceDivine = pick;
            cc.CastAdvance![pick] = cc.CastAdvance.GetValueOrDefault(pick) + 1;
        }
    }

    /// <summary>
    /// The fork's own psionics (tabletop rules): a manifesting level, or a prestige level raising a manifesting class,
    /// picks new powers of any level it can manifest; they are learnt by that class. False when the level isn't psionic.
    /// </summary>
    static bool PlanPowers(World w, Creature s, LevelChoice ch, LevelPlan plan)
    {
        if (Rules.ForkPsionics.PickFor(w, s, ch.Class) is not { } powers)
        {
            if (!Rules.ForkPsionics.IsManifester(w, ch.Class)) return false;
            RejectSpells(w, ch, plan);
            if (ch.MantleSwapPrimary >= 0 || ch.MantleSwapSecondary >= 0) plan.Errors.Add(new("mantle-swap", "No mantles can be exchanged at this level."));
            return true;
        }
        int extra = Math.Min(Rules.ForkPsionics.ExpandedUnused(w, s), powers.Count);
        var pick = new SpellPick { Class = ch.Class, LearnInto = powers.Target, AnyLevel = powers.Count, MaxLevel = powers.Choices.Keys.Max(), Expanded = extra };
        foreach (var (lvl, list) in powers.Choices) pick.Choices[lvl] = list;
        plan.Spells.Add(pick);
        var into = s.Classes.First(k => k.Class == powers.Target);
        var seen = new HashSet<int>();
        var chosen = new List<(int Spell, int Level)>();
        int picked = 0;
        foreach (var (lvl, list) in ch.Spells)
        {
            var options = pick.Choices.GetValueOrDefault(lvl) ?? new List<int>();
            foreach (var sp in list)
            {
                if (!seen.Add(sp)) { plan.Errors.Add(new("spells", $"{SpellName(w, sp)} chosen twice.")); continue; }
                if (!options.Contains(sp)) { plan.Errors.Add(new("spells", $"{SpellName(w, sp)} can't be learnt as a level {lvl} power now.")); continue; }
                // Secondary mantles (request 356): each pick counts for the next, and a power only the rule keeps out is refused
                // unless nothing else is left to take.
                var knownNow = into.KnownSpells.SelectMany(l => l).Concat(chosen.Select(c => c.Spell)).ToList();
                if (!Rules.ForkMantles.May(w, s, powers.Target, sp, knownNow)
                    && pick.Choices.Values.SelectMany(l => l).Any(o => o != sp && !seen.Contains(o) && Rules.ForkMantles.May(w, s, powers.Target, o, knownNow)))
                { plan.Errors.Add(new("spells", $"{SpellName(w, sp)}: a power of a secondary mantle can only be learnt while each secondary mantle gives fewer powers than any primary one.")); continue; }
                picked++;
                chosen.Add((sp, lvl));
            }
        }
        if (extra > 0 && !Rules.ForkPsionics.PicksFit(w, s, powers.Target, powers.Count, extra, chosen))
            plan.Errors.Add(new("spells", $"Expanded Knowledge gives {extra} of these powers: only they may come from another list, and they must be below your highest power level."));
        foreach (var (sp, lvl) in chosen) into.KnownSpells[lvl].Add(sp);
        PlanMantleSwap(w, s, ch, plan, powers.Target, into.Level);
        if (picked != powers.Count)
            plan.Errors.Add(new("spells", picked < powers.Count ? $"Choose {powers.Count - picked} more power(s)." : $"Only {powers.Count} new powers can be learnt."));
        return true;
    }

    /// <summary>
    /// A primary and a secondary mantle trade places at the class levels fork_psionics MantleSwap names (the ardent's 8 and 15;
    /// request 356). It takes effect after the level's own powers, so the next level's picks follow the new primary mantles.
    /// </summary>
    static void PlanMantleSwap(World w, Creature s, LevelChoice ch, LevelPlan plan, int cls, int classLevel)
    {
        bool chosen = ch.MantleSwapPrimary >= 0 || ch.MantleSwapSecondary >= 0;
        if (!Rules.ForkMantles.CanSwap(w, s, cls, classLevel))
        {
            if (chosen) plan.Errors.Add(new("mantle-swap", "No mantles can be exchanged at this level."));
            return;
        }
        plan.CanSwapMantles = true;
        plan.MantleSwapClass = cls;
        plan.MantlePrimary.AddRange(Rules.ForkMantles.Primary(w, s, cls));
        plan.MantleSecondary.AddRange(Rules.ForkMantles.Secondary(w, s, cls));
        if (!chosen) return;
        if (ch.MantleSwapPrimary < 0 || ch.MantleSwapSecondary < 0) { plan.Errors.Add(new("mantle-swap", "Choose both the primary mantle and the secondary mantle to trade.")); return; }
        if (Rules.ForkMantles.Swap(w, s, cls, ch.MantleSwapPrimary, ch.MantleSwapSecondary) is { } why) plan.Errors.Add(new("mantle-swap", why));
    }

    /// <summary>
    /// PRC8's own psionics: a level of a psionic class picks the powers the character may now learn, any it missed before
    /// included. Only for a character in the world (what it knows is in its own database); a new character learns in the book.
    /// </summary>
    static bool PlanPrcPowers(World w, Creature owner, Creature s, LevelChoice ch, LevelPlan plan)
    {
        if (!owner.IsPC || owner.Area == null || !Rules.PrcPsionics.Active(w, ch.Class)) return false;
        if (Rules.PrcPsionicLearning.Offer(w, owner, s, ch.Class) is not { Count: > 0, Choices.Count: > 0 } offer) return false;
        int count = Math.Min(offer.Count, offer.Choices.Count);
        var pick = new SpellPick { Class = ch.Class, PrcPowers = true, AnyLevel = count, MaxLevel = offer.MaxLevel };
        foreach (var group in offer.Choices.GroupBy(p => p.Level).OrderBy(g => g.Key)) pick.Choices[group.Key] = group.Select(p => p.Spell).ToList();
        plan.Spells.Add(pick);
        var chosen = ch.Spells.Values.SelectMany(l => l).ToList();
        if (chosen.Count > count) plan.Errors.Add(new("spells", $"Only {count} new powers can be learnt."));
        else if (Rules.PrcPsionicLearning.Fit(offer, chosen) == null)
            plan.Errors.Add(new("spells", "These powers don't fit: Expanded Knowledge alone reaches another list, below your highest power level."));
        else if (chosen.Count < count) plan.Errors.Add(new("spells", $"Choose {count - chosen.Count} more power(s)."));
        return true;
    }

    /// <summary>
    /// PRC8's invocations, utterances and mysteries: a level of such a class picks what the character may now learn, any it
    /// missed before included. Only for a character in the world, like PRC8's powers.
    /// </summary>
    internal static bool PlanPrcKnown(World w, Creature owner, Creature s, LevelChoice ch, LevelPlan plan, bool swap = true)
    {
        if (!owner.IsPC || owner.Area == null || !Rules.PrcKnownLearning.Handles(w, ch.Class)) return false;
        if (Rules.PrcKnownLearning.Offer(w, owner, s, ch.Class) is not { Count: > 0, Choices.Count: > 0 } offer) return false;
        var pick = new SpellPick { Class = ch.Class, PrcKnown = offer.System, MaxLevel = offer.MaxLevel };
        int count;
        if (offer.System == Rules.PrcKnownSystem.Utterance)
        {
            count = 0;
            foreach (var group in offer.Choices.GroupBy(p => p.Group).OrderBy(g => g.Key))
            {
                int n = Math.Min(offer.PerGroup.GetValueOrDefault(group.Key), group.Count());
                if (n <= 0) continue;
                pick.PerLevel[group.Key] = n;
                pick.Choices[group.Key] = group.OrderBy(p => p.Level).Select(p => p.Spell).ToList();
                count += n;
            }
        }
        else
        {
            count = Math.Min(offer.Count, offer.Choices.Count);
            pick.AnyLevel = count;
            foreach (var group in offer.Choices.GroupBy(p => p.Level).OrderBy(g => g.Key)) pick.Choices[group.Key] = group.Select(p => p.Spell).ToList();
        }
        if (count <= 0) return false;
        plan.Spells.Add(pick);
        var chosen = ch.Spells.Values.SelectMany(l => l).ToList();
        string what = Rules.PrcKnownLearning.Kind(offer.System);
        // An invoker trades one known invocation for another of its grade or lower (the window's exchange, as a sorcerer's spells).
        if (swap && Rules.PrcKnownLearning.Exchange(w, owner, offer) is { } exchange)
        {
            plan.SpellSwapClass = ch.Class;
            plan.SpellSwapMaxLevel = offer.MaxLevel;
            plan.SwappableSpells.AddRange(exchange.Known);
            foreach (var (grade, options) in exchange.Choices) plan.SwapChoices[grade] = options;
            plan.CanSwapSpells = true;
        }
        if (ch.SpellSwapForget >= 0 || ch.SpellSwapLearn >= 0)
        {
            var forget = plan.SwappableSpells.FirstOrDefault(k => k.Spell == ch.SpellSwapForget, (Spell: -1, Level: -1));
            if (!plan.CanSwapSpells) plan.Errors.Add(new("spell-swap", $"No known {what} can be exchanged at this level."));
            else if (ch.SpellSwapForget < 0 || ch.SpellSwapLearn < 0) plan.Errors.Add(new("spell-swap", $"Choose both the {what} to give up and the one to learn."));
            else if (forget.Spell < 0) plan.Errors.Add(new("spell-swap", $"{ProgressionRules.SpellName(w, ch.SpellSwapForget)} can't be exchanged now."));
            else if (plan.SwapChoices.GetValueOrDefault(forget.Level)?.Contains(ch.SpellSwapLearn) != true || chosen.Contains(ch.SpellSwapLearn))
                plan.Errors.Add(new("spell-swap", $"{ProgressionRules.SpellName(w, ch.SpellSwapLearn)} can't replace {ProgressionRules.SpellName(w, ch.SpellSwapForget)}."));
        }
        if (chosen.Count > count) plan.Errors.Add(new("spells", $"Only {count} new {what}(s) can be learnt."));
        else if (Rules.PrcKnownLearning.Fit(offer, chosen) == null)
            plan.Errors.Add(new("spells", offer.System switch
            {
                Rules.PrcKnownSystem.Invocation => "These invocations don't fit: each new one is of a grade you had when you gained it, and Extra Invocation's are below your highest grade.",
                Rules.PrcKnownSystem.Utterance => "Too many utterances of one lexicon.",
                _ => "These mysteries can't all be learnt now.",
            }));
        else if (chosen.Count < count) plan.Errors.Add(new("spells", $"Choose {count - chosen.Count} more {what}(s)."));
        return true;
    }

    /// <summary>
    /// E13 (fork_variant BookFree): for each spell level opened above <paramref name="openedBefore"/> up to <paramref name="openedNow"/>, the variant's free
    /// spells of its school go in the book (no pick); the pick lists leave them out.
    /// </summary>
    static void BookFree(World w, Creature s, int cls, CreatureClass cc, SpellPick pick, int openedBefore, int openedNow)
    {
        foreach (var (letter, count) in ForkVariantEffects.BookFree(w, s, cls))
            for (int lvl = Math.Max(1, openedBefore + 1); lvl <= openedNow && lvl <= 9; lvl++)
            {
                var free = CreatureRules.ClassSpellsFor(w, s, cls, lvl).Distinct()
                    .Where(sp => !cc.KnownSpells[lvl].Contains(sp) && !(pick.Granted.GetValueOrDefault(lvl)?.Contains(sp) ?? false)
                        && Spells.SpellTable.SchoolLetter(w, sp, s).Equals(letter, StringComparison.OrdinalIgnoreCase) && ForkSchools.MayLearn(w, s, cls, sp))
                    .OrderBy(sp => sp).Take(count).ToList();
                if (free.Count == 0) continue;
                if (!pick.Granted.TryGetValue(lvl, out var granted)) pick.Granted[lvl] = granted = new List<int>();
                granted.AddRange(free);
                if (pick.Choices.TryGetValue(lvl, out var options)) pick.Choices[lvl] = options.Where(sp => !free.Contains(sp)).ToList();
                if (pick.PerLevel.TryGetValue(lvl, out int n)) pick.PerLevel[lvl] = Math.Min(n, pick.Choices.GetValueOrDefault(lvl)?.Count ?? 0);
            }
    }

    static void RejectSpells(World w, LevelChoice ch, LevelPlan plan)
    {
        if (ch.Spells.Values.Any(l => l.Count > 0)) plan.Errors.Add(new("spells", $"No new spells are learnt at this level."));
    }

    /// <summary>Marks a copy made of a player's character (a copy is not one itself).</summary>
    const string PlanOfPlayer = "PlanOfPlayer";

    /// <summary>A detached copy of the rules state the level-up rules read and change.</summary>
    internal static Creature Snapshot(Creature c)
    {
        var s = new Creature
        {
            Race = c.Race, Subrace = c.Subrace, LawfulChaotic = c.LawfulChaotic, GoodEvil = c.GoodEvil,
            NaturalAC = c.NaturalAC, Experience = c.Experience, RulesInitialised = true,
            StartingPackage = c.StartingPackage, FamiliarType = c.FamiliarType, CompanionType = c.CompanionType,
            Gender = c.Gender, Deity = c.Deity, BaseHitPoints = c.BaseHitPoints,
        };
        // The level history and the unspent skill points, so a plan made from the copy goes on where this one stopped.
        // The entries themselves are shared: nothing here changes one.
        if (c.Template.Field("LvlStatList")?.Value is List<Aurora.Formats.GffStruct> history)
            s.Template.SetList("LvlStatList", new List<Aurora.Formats.GffStruct>(history));
        if (c.Template.Has("SkillPoints")) s.Template.SetWord("SkillPoints", (int)c.Template.GetInt("SkillPoints"));
        // A creature that is not a player's gets its first entry when it first takes a level (CreatureRules.LevelHistory).
        bool players = c.IsPC || c.Template.Has(PlanOfPlayer);
        if (players) s.Template.SetByte(PlanOfPlayer, 1);
        Array.Copy(c.Abilities, s.Abilities, 6);
        if (c.Locals.Ints.TryGetValue(Rules.ForkRaceOverlay.Local, out int over)) s.Locals.Ints[Rules.ForkRaceOverlay.Local] = over;   // its racial traits come from there
        foreach (var name in new[] { Rules.ForkReincarnate.RaceLocal, Rules.ForkReincarnate.StrLocal, Rules.ForkReincarnate.DexLocal, Rules.ForkReincarnate.ConLocal })
            if (c.Locals.Ints.TryGetValue(name, out int again)) s.Locals.Ints[name] = again;
        foreach (var cc in c.Classes)
        {
            var copy = new CreatureClass { Class = cc.Class, Level = cc.Level, Domain1 = cc.Domain1, Domain2 = cc.Domain2, School = cc.School };
            copy.Barred.AddRange(cc.Barred);
            for (int l = 0; l < 10; l++) copy.KnownSpells[l].AddRange(cc.KnownSpells[l]);
            s.Classes.Add(copy);
        }
        s.Feats.AddRange(c.Feats);
        foreach (var (name, value) in c.Locals.Ints)
            if (name.StartsWith(Rules.ForkPsionics.LocalAdvance, StringComparison.Ordinal)) s.Locals.Ints[name] = value;
        s.Skills = (int[])c.Skills.Clone();
        foreach (var (k, v) in c.Locals.Ints) s.Locals.Ints[k] = v;
        foreach (var (k, v) in c.Locals.Strings) s.Locals.Strings[k] = v;
        return s;
    }
}
