using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Scripting.Compiler;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>The standing bonuses scripts give (ForkBonuses): how they stack, what they count to, how long they last.</summary>
public class ForkBonusesTests
{
    const string Session = "Session";

    static (World, Creature) Make()
    {
        var w = new World(ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm")));
        w.Register(w.Module);
        var c = w.Creatures.FromTemplate(new OpenWinter.Aurora.Formats.GffStruct());
        w.Register(c);
        c.Race = 6;                                               // human
        c.Classes.Clear();
        c.Classes.Add(new CreatureClass { Class = 4, Level = 4 });
        CreatureRules.EnsureInit(w, c);
        for (int i = 0; i < 6; i++) c.Abilities[i] = 10;
        c.MaxHitPoints = c.CurrentHitPoints = 1;
        CreatureRules.SyncHitPoints(w, c);
        return (w, c);
    }

    static void Give(World w, Creature c, string source, string item, string type, int value, string lasts = Session) =>
        Assert.Equal(ForkBonuses.Result.Done, ForkBonuses.Grant(w, c, source, item, type, value, lasts));

    static int Str(World w, Creature c) => CreatureRules.AbilityScore(w, c, NwRules.AbilityStr);

    [DataFact]
    public void AnImmunityFollowsThePsionicFocusAndAGrantEndsAtItsGiversNextTurn()
    {
        // request 455 (1), (2)
        var (w, c) = Make(); using var _ = w.Resources;
        Give(w, c, "corrupt", "Immune:confusion", "untyped", 1, Session + ";Focus");
        Assert.False(CreatureRules.IsImmune(w, c, 16));
        Assert.Equal(ForkBonuses.Result.BadItem, ForkBonuses.Grant(w, c, "x", "Immune:Nonsense", "untyped", 1, Session));
        c.Locals.Ints[OpenWinter.Game.Combat.ForkClassRules.PsionicFocusLocal] = 1;
        Assert.True(CreatureRules.IsImmune(w, c, 16));
        Assert.False(CreatureRules.IsImmune(w, c, 4));             // fear is another thing
        Assert.True(PsionicFocus.Expend(w, c));
        Assert.False(CreatureRules.IsImmune(w, c, 16));            // the focus went, so did the immunity

        var giver = w.Creatures.FromTemplate(new OpenWinter.Aurora.Formats.GffStruct());
        w.Register(giver);
        Give(w, c, "aura", "Str", "untyped", 2, Session + ";Until:NextTurn:" + giver.Id.ToString("X"));
        Assert.Equal(12, Str(w, c));
        ForkBonuses.TurnBegan(giver);                              // the giver's next turn begins
        Assert.Equal(10, Str(w, c));
        Give(w, c, "aura", "Str", "untyped", 2, Session + ";Until:NextTurn:" + giver.Id.ToString("X"));
        Assert.Equal(12, Str(w, c));
        w.Step(7f);                                                // real time: its round was six seconds
        Assert.Equal(10, Str(w, c));
    }

    sealed class Mid : OpenWinter.Game.Combat.IDice { public int Roll(int sides) => (sides + 1) / 2; }

    [DataFact]
    public void TheHooksOfTheIncarnumFeatsCountWhereTheyBelong()
    {
        // request 630
        var (w, c) = Make(); using var _ = w.Resources;
        foreach (var item in ForkBonuses.FeatHookItems) Give(w, c, "all", item, "insight", 2);
        foreach (var item in ForkBonuses.FeatHookItems) Assert.Equal(2, ForkBonuses.Extra(w, c, item));

        var foe = w.Creatures.FromTemplate(new OpenWinter.Aurora.Formats.GffStruct());
        w.Register(foe);
        CreatureRules.EnsureInit(w, foe);
        var rules = w.System<OpenWinter.Game.Combat.CombatSystem>().Rules;
        int Hit(bool critical) => rules.Damage(rules.Context(c, foe, null, false, new Mid()), critical).Total;
        int plain = Hit(false), crit = Hit(true);
        Give(w, c, "edge", "CritDamage|Melee", "insight", 3);
        Assert.Equal(plain, Hit(false));
        Assert.Equal(crit + 3 * 2, Hit(true));                     // added before the doubling
        Give(w, c, "far", "CritConfirm|Ranged,Within30", "insight", 3);
        Assert.Equal(0, ForkBonuses.ToBlow(w, ForkBonuses.CritConfirmItem, rules.Context(c, foe, null, false, new Mid())));

        Give(w, c, "fury", "Will", "insight", 4, Session + ";Rage");
        Assert.Equal(0, ForkBonuses.ToSave(w, c, NwRules.SaveWill));
    }

    [DataFact]
    public void TimedFatigueGoesByItselfAndImmunityToExhaustionStopsAtFatigue()
    {
        // request 633
        var (w, c) = Make(); using var _ = w.Resources;
        ForkFatigue.Tire(w, c);
        ForkFatigue.TireFor(w, c, 600);
        Assert.Equal(ForkFatigue.Exhausted, ForkFatigue.Level(w, c));
        w.Step(601f);
        ForkFatigue.Step(w, c);
        Assert.Equal(ForkFatigue.Fatigued, ForkFatigue.Level(w, c));        // what came from elsewhere stays
        ForkFatigue.Cure(w, c);
        ForkFatigue.TireFor(w, c, 600);
        Assert.Equal(ForkFatigue.Fatigued, ForkFatigue.Level(w, c));
        ForkFatigue.Cure(w, c);
        Assert.Equal(0, ForkFatigue.Level(w, c));

        Give(w, c, "ward", "Immune:Exhaustion", "untyped", 1);
        ForkFatigue.Exhaust(w, c);
        Assert.Equal(ForkFatigue.Fatigued, ForkFatigue.Level(w, c));
        ForkFatigue.Tire(w, c);
        ForkFatigue.TireFor(w, c, 600);
        Assert.Equal(ForkFatigue.Fatigued, ForkFatigue.Level(w, c));
    }

    [DataFact]
    public void ALegalCharacterReplayCountsWhatTemplatesRaise()
    {
        var (w, c) = Make(); using var _ = w.Resources;
        Assert.Equal(0, ForkTemplates.AbilityBonus(w, c, NwRules.AbilityStr));
        c.Locals.Ints[ForkTemplates.ReplayAbilityPrefix + NwRules.AbilityStr] = 4;
        Assert.Equal(4, ForkTemplates.AbilityBonus(w, c, NwRules.AbilityStr));
        c.Locals.Ints[ForkTemplates.AbilityMinPrefix + NwRules.AbilityInt] = 3;
        Assert.Equal(3, ForkTemplates.Floored(c, NwRules.AbilityInt, 1));
        Assert.Equal(12, ForkTemplates.Floored(c, NwRules.AbilityInt, 12));
    }

    [DataFact]
    public void OfOneTypeTheBestCountsAndDifferentTypesAdd()
    {
        var (w, c) = Make(); using var _ = w.Resources;
        Give(w, c, "a", "Str", "morale", 2);
        Give(w, c, "b", "Str", "morale", 4);
        Assert.Equal(14, Str(w, c));
        Give(w, c, "c", "str", "LUCK", 1);                        // spelling doesn't matter
        Assert.Equal(15, Str(w, c));
        Assert.Equal(5, ForkBonuses.Total(w, c, "Str"));
        Assert.True(ForkBonuses.Revoke(w, c, "b"));
        Assert.Equal(13, Str(w, c));
    }

    [DataFact]
    public void DodgeCircumstanceAndUntypedAddOverDifferentSources()
    {
        var (w, c) = Make(); using var _ = w.Resources;
        foreach (var type in new[] { "dodge", "circumstance", "untyped" })
        {
            Give(w, c, "a", "Str", type, 1);
            Give(w, c, "b", "Str", type, 2);
            Assert.Equal(13, Str(w, c));
            Assert.True(ForkBonuses.Revoke(w, c, "a"));
            Assert.True(ForkBonuses.Revoke(w, c, "b"));
        }
        Assert.Equal(10, Str(w, c));
    }

    [DataFact]
    public void PenaltiesAddAndAScoreStaysAtThree()
    {
        var (w, c) = Make(); using var _ = w.Resources;
        Give(w, c, "a", "Str", "untyped", -2);
        Give(w, c, "b", "Str", "morale", -2);
        Give(w, c, "d", "Str", "morale", 3);
        Assert.Equal(9, Str(w, c));
        Give(w, c, "e", "Str", "untyped", -50);
        Assert.Equal(3, Str(w, c));
    }

    [DataFact]
    public void GivingAgainReplacesAndZeroTakesBack()
    {
        var (w, c) = Make(); using var _ = w.Resources;
        for (int i = 0; i < 5; i++) Give(w, c, "cls/str", "Str", "untyped", 2);
        Assert.Equal(12, Str(w, c));
        Give(w, c, "cls/str", "Str", "inherent", 3);              // another type from the same source replaces it too
        Assert.Equal(13, Str(w, c));
        Give(w, c, "cls/dex", "Dex", "untyped", 2);
        Give(w, c, "other", "Dex", "untyped", 2);
        Give(w, c, "cls/str", "Str", "inherent", 0);
        Assert.Equal((10, 14), (Str(w, c), CreatureRules.AbilityScore(w, c, NwRules.AbilityDex)));
        Give(w, c, "cls/str", "Str", "inherent", 3);
        Assert.True(ForkBonuses.Revoke(w, c, "cls/"));
        Assert.Equal((10, 12), (Str(w, c), CreatureRules.AbilityScore(w, c, NwRules.AbilityDex)));
        Assert.False(ForkBonuses.Revoke(w, c, "cls/"));
    }

    [DataFact]
    public void TheEnginesLimitsDontCountThem()
    {
        var (w, c) = Make(); using var _ = w.Resources;
        int hide = NwRulesSkill(w, "Hide"), rank = CreatureRules.SkillRank(w, c, hide);
        Give(w, c, "a", "Str", "untyped", 30);
        Give(w, c, "a", $"Skill:{hide}", "competence", 80);
        Assert.Equal(40, Str(w, c));
        Assert.Equal(rank + 80, CreatureRules.SkillRank(w, c, hide));
    }

    [DataFact]
    public void SavesAndSkillsCountTheOnesToAllOfThem()
    {
        var (w, c) = Make(); using var _ = w.Resources;
        int Save(int s) => CreatureRules.SavingThrow(w, c, s);
        var (fort, reflex, will) = (Save(1), Save(2), Save(3));
        Give(w, c, "a", "AllSaves", "resistance", 2);
        Give(w, c, "b", "Will", "resistance", 3);                 // one type: the better
        Assert.Equal((fort + 2, reflex + 2, will + 3), (Save(1), Save(2), Save(3)));
        Give(w, c, "c", "Will", "untyped", 1);
        Give(w, c, "c2", "AllSaves", "untyped", 1);
        Assert.Equal((fort + 3, will + 5), (Save(1), Save(3)));
        Give(w, c, "c", "AllSaves", "untyped", 1);                // the same source, twice for Will
        Assert.Equal((fort + 4, will + 5), (Save(1), Save(3)));

        int hide = NwRulesSkill(w, "Hide"), jump = CreatureRules.SkillRank(w, c, hide);
        Give(w, c, "a", "AllSkills", "luck", 1);
        Give(w, c, "a", $"Skill:{hide}", "competence", 4);
        Assert.Equal(jump + 5, CreatureRules.SkillRank(w, c, hide));
        Assert.Equal(5, ForkBonuses.Total(w, c, $"Skill:{hide}"));
    }

    static int NwRulesSkill(World w, string label)
    {
        var t = w.Resources.TwoDA("skills");
        return Enumerable.Range(0, t.RowCount).First(i => t.Get(i, "Label") == label);
    }

    [DataFact]
    public void ConstitutionMovesHitPointsAtOnce()
    {
        var (w, c) = Make(); using var _ = w.Resources;
        int max = c.MaxHitPoints;
        Give(w, c, "a", "Con", "inherent", 4);
        Assert.Equal(max + 8, c.MaxHitPoints);
        Assert.True(ForkBonuses.Revoke(w, c, "a"));
        Assert.Equal(max, c.MaxHitPoints);
    }

    [DataFact]
    public void EnhancementDoesntStackWithWornItemsButDoesWithTheSkin()
    {
        var (w, c) = Make(); using var _ = w.Resources;
        Item Wear(int slot)
        {
            var item = new Item();
            item.Properties.Add(new ItemProperty { Type = NwRules.IpAbilityBonus, SubType = NwRules.AbilityStr, CostTable = 1, CostTableValue = 3 });
            c.Equipment[slot] = item;
            return item;
        }
        Wear(EquipSlot.Neck);
        Assert.Equal(13, Str(w, c));
        Give(w, c, "a", "Str", "enhancement", 2);
        Assert.Equal(13, Str(w, c));
        Give(w, c, "a", "Str", "enhancement", 5);
        Assert.Equal(15, Str(w, c));
        c.Equipment.Remove(EquipSlot.Neck);
        Wear(EquipSlot.CreatureArmour);
        Assert.Equal(18, Str(w, c));
    }

    [DataFact]
    public void ClassicRulesHaveNoneAndRefuseNewOnes()
    {
        var (w, c) = Make(); using var _ = w.Resources;
        Give(w, c, "a", "Str", "untyped", 2);
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.Equal(10, Str(w, c));
        Assert.Equal(0, ForkBonuses.Total(w, c, "Str"));
        Assert.Equal(ForkBonuses.Result.NotApplicable, ForkBonuses.Grant(w, c, "a", "Str", "untyped", 2, Session));
        // a script told no uses its old way: the bonus doesn't come back with the rules
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 0;
        Assert.Equal(10, Str(w, c));
    }

    [DataFact]
    public void ASkillIsNamedByItsLabelToo()
    {
        // request 226: Skill:Balance, Skill:Climb, Skill:SenseMotive (rows a module adds) need no row number
        var (w, c) = Make(); using var _ = w.Resources;
        int hide = NwRulesSkill(w, "Hide"), rank = CreatureRules.SkillRank(w, c, hide);
        Give(w, c, "a", "Skill:hide", "competence", 4);                    // any case
        Assert.Equal(rank + 4, CreatureRules.SkillRank(w, c, hide));
        Assert.Equal(4, ForkBonuses.Total(w, c, $"Skill:{hide}"));         // the same item as the row number
        Assert.Equal(4, ForkBonuses.Total(w, c, "Skill:Hide"));
        Assert.Equal(hide, ForkBonuses.SkillRowOf(w, "Hide"));
        Assert.Equal(hide, ForkBonuses.SkillRowOf(w, hide.ToString()));
        Assert.Equal(-1, ForkBonuses.SkillRowOf(w, "NoSuchSkill"));
        // a label the module's skills.2da has no row for yet is told apart from a mistake
        Assert.Equal(ForkBonuses.Result.NoSkill, ForkBonuses.Grant(w, c, "b", "Skill:Balance", "competence", 4, Session));
        Assert.Equal(ForkBonuses.Result.NoSkill, ForkBonuses.Grant(w, c, "b", "Trained:SenseMotive", "untyped", 1, Session));
        Assert.Equal(ForkBonuses.Result.BadItem, ForkBonuses.Grant(w, c, "b", "Skill:-1", "competence", 4, Session));
        Assert.Equal(ForkBonuses.Result.BadItem, ForkBonuses.Grant(w, c, "b", "Skill:", "competence", 4, Session));
        // once A's rows are there (here a skills.2da of its own) the same call is done, and the skill is the row found by label
        var src = new MemorySource("skills");
        var text = new System.Text.StringBuilder("2DA V2.0" + Environment.NewLine + Environment.NewLine + "   Label" + Environment.NewLine);
        for (int i = 0; i < 41; i++) text.Append(i + " " + (i == 39 ? "Balance" : i == 40 ? "SenseMotive" : "Row" + i) + Environment.NewLine);
        src.Set(ResKey.Of("skills", ResType.TwoDA), System.Text.Encoding.UTF8.GetBytes(text.ToString()));
        w.Resources.AddFirst(src);
        w.Resources.ClearCaches();
        Assert.Equal(39, ForkBonuses.SkillRowOf(w, "balance"));
        Give(w, c, "b", "Skill:Balance", "competence", 4);
        Give(w, c, "b2", "Trained:SenseMotive", "untyped", 1);
        Assert.Equal(4, ForkBonuses.Total(w, c, "Skill:39"));
        Assert.True(ForkBonuses.Revoke(w, c, "b"));
        Assert.Equal(0, ForkBonuses.Total(w, c, "Skill:39") ?? 0);
    }

    [DataFact]
    public void BadArgumentsAreToldApart()
    {
        var (w, c) = Make(); using var _ = w.Resources;
        ForkBonuses.Result Try(string source, string item, string type, string lasts = Session) => ForkBonuses.Grant(w, c, source, item, type, 1, lasts);
        Assert.Equal(ForkBonuses.Result.BadItem, Try("a", "Strength", "luck"));
        Assert.Equal(ForkBonuses.Result.BadItem, Try("a", "Skill:99999", "luck"));
        Assert.Equal(ForkBonuses.Result.BadItem, Try("a", "Skill:-1", "luck"));
        Assert.Equal(ForkBonuses.Result.BadType, Try("a", "Str", "lucky"));
        Assert.Equal(ForkBonuses.Result.BadSource, Try("", "Str", "luck"));
        Assert.Equal(ForkBonuses.Result.BadSource, Try("a/", "Str", "luck"));
        Assert.Equal(ForkBonuses.Result.BadSource, Try("a\tb", "Str", "luck"));
        Assert.Equal(ForkBonuses.Result.BadSource, Try(new string('a', 65), "Str", "luck"));
        Assert.Equal(ForkBonuses.Result.BadDuration, Try("a", "Str", "luck", "0"));
        Assert.Equal(10, Str(w, c));
        Assert.Null(c.SessionBonuses);
    }

    [DataFact]
    public void RestAndTheCharacterFileKeepOnlyTheirOwn()
    {
        var (w, c) = Make(); using var _ = w.Resources;
        Give(w, c, "s", "Str", "untyped", 1);
        Give(w, c, "r", "Str", "untyped", 2, "Rest");
        Give(w, c, "k", "Str", "untyped", 4, "Keep");
        Assert.Equal(17, Str(w, c));
        CreatureRules.Rest(w, c);
        Assert.Equal(15, Str(w, c));
        // the character's file: only what is kept with it
        var read = w.Creatures.FromTemplate(ObjectSerializer.CreatureGff(w, c, 0xFFFFFFFF, asCharacter: true));
        w.Register(read);
        Assert.Null(read.SessionBonuses);
        Assert.Equal(4, ForkBonuses.Total(w, read, "Str"));
        // from kept to session by the same source: not both
        Give(w, c, "k", "Str", "untyped", 3);
        Assert.Equal(14, Str(w, c));
        Assert.False(c.Locals.Strings.ContainsKey(ForkBonuses.KeptLocal));
    }

    [DataFact]
    public void ConditionsCountOnlyWhileTheCreatureMeetsThem()
    {
        var (w, c) = Make(); using var _ = w.Resources;
        const int feat = 0;                                       // Alertness
        Give(w, c, "f", "Str", "untyped", 1, $"session;feat:{feat}");
        Give(w, c, "c", "Str", "untyped", 2, "Session;Class:4:4");
        Give(w, c, "k", "Str", "untyped", 4, $"Keep;Feat:{feat};Class:4");
        Give(w, c, "r", "Con", "untyped", 4, "Rest;Class:4:5");
        Assert.Equal(12, Str(w, c));                              // a level 4 fighter without the feat
        Assert.Equal(10, CreatureRules.AbilityScore(w, c, NwRules.AbilityCon));
        c.Feats.Add(feat);
        Assert.Equal(17, Str(w, c));
        var kept = w.Creatures.FromTemplate(ObjectSerializer.CreatureGff(w, c, 0xFFFFFFFF, asCharacter: true));
        Assert.Equal(4, ForkBonuses.Total(w, kept, "Str"));
        c.Classes[0].Level = 3;
        Assert.Equal(15, Str(w, c));
        c.Classes[0].Level = 5;
        Assert.Equal((17, 14), (Str(w, c), CreatureRules.AbilityScore(w, c, NwRules.AbilityCon)));
        c.Feats.Remove(feat);
        Assert.Equal(12, Str(w, c));
        CreatureRules.Rest(w, c);
        Assert.Equal(10, CreatureRules.AbilityScore(w, c, NwRules.AbilityCon));
        c.Classes[0].Class = 5;                                   // no level of the class at all
        Assert.Equal(10, Str(w, c));
    }

    [DataFact]
    public void BadConditionsAreRefused()
    {
        var (w, c) = Make(); using var _ = w.Resources;
        foreach (var bad in new[] { "Session;", "Session;Feat", "Session;Feat:", "Session;Feat:x", "Session;Feat:-1", "Session;Feat:999999", "Session;Feat:1:2",
            "Session;Class:9999", "Session;Class:4:5:6", "Session;Race:6", "Feat:1", "Session;Feat:0;Feat:1;Feat:2;Feat:3;Feat:4" })
            Assert.Equal((bad, ForkBonuses.Result.BadDuration), (bad, ForkBonuses.Grant(w, c, "a", "Str", "luck", 1, bad)));
        // and one a hand wrote into the character: it doesn't count
        c.Locals.Strings[ForkBonuses.KeptLocal] = "a\tStr\tluck\t5\t\tNonsense\nb\tStr\tluck\t5\t\tClass:4\nc\tDex\tluck\t2";
        Assert.Equal((0, 2), (ForkBonuses.Total(w, c, "Str"), ForkBonuses.Total(w, c, "Dex")));
    }

    [DataFact]
    public void TheIncludeGivesAsksAndTakesBack()
    {
        var (w, c) = Make(); using var _ = w.Resources;
        w.EnableScripts();
        w.Module.Locals.Objects["c"] = c.Id;
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(dir!.FullName, "OpenWinter.slnx"))) dir = dir.Parent;
        string include = File.ReadAllText(Path.Combine(dir.FullName, "tools", "nwscript", "ow_inc.nss"));
        var code = NssCompiler.Compile("""
            #include "ow_inc"
            void main()
            {
                object o = GetModule(); object c = GetLocalObject(o, "c");
                SetLocalInt(o, "give", OW_Grant(c, "cls/a", "Str", "luck", 3, OW_LASTS_SESSION + ";Class:4"));
                SetLocalInt(o, "keep", OW_Grant(c, "cls/b", "Will", "morale", -2, OW_LASTS_KEEP));
                SetLocalInt(o, "bad", OW_Grant(c, "cls/c", "Str", "nonsense", 3));
                SetLocalInt(o, "module", OW_Grant(o, "cls/c", "Str", "luck", 3));
                SetLocalInt(o, "str", OW_Granted(c, "Str", -9));
                SetLocalInt(o, "will", OW_Granted(c, "Will", -9));
                SetLocalInt(o, "what", OW_Granted(c, "Nonsense", -9));
                SetLocalInt(o, "score", GetAbilityScore(c, ABILITY_STRENGTH));
                SetLocalInt(o, "take", OW_Revoke(c, "cls/"));
                SetLocalInt(o, "again", OW_Revoke(c, "cls/"));
                SetLocalInt(o, "after", GetAbilityScore(c, ABILITY_STRENGTH));
            }
            """, "ow_test", w.Scripts!.Definitions, n => n == "ow_inc" ? include : null, out var error);
        Assert.True(code != null, error);
        w.Scripts.Register("ow_test", new NcsProgram("ow_test", code!));
        w.Scripts.Run("ow_test", w.Module.Id);
        var i = w.Module.Locals.Ints;
        Assert.Equal((1, 1, -2, 2), (i["give"], i["keep"], i["bad"], i["module"]));
        Assert.Equal((3, -2, -9, 13), (i["str"], i["will"], i["what"], i["score"]));
        Assert.Equal((1, 2, 10), (i["take"], i["again"], i["after"]));
    }

    [DataFact]
    public void AbilityChecksGoThroughOneDoor()
    {
        var (w, c) = Make(); using var _ = w.Resources;
        int Check(int ability, bool rolled = false) => OpenWinter.Game.Combat.ForkClassRules.AbilityCheck(w, c, ability, rolled);
        Assert.Equal(0, Check(NwRules.AbilityStr));
        Give(w, c, "sigil/str", "Check:Str", "racial", 2);
        Give(w, c, "favor/all", "check:all", "luck", 1);
        Assert.Equal(3, Check(NwRules.AbilityStr));
        Assert.Equal(1, Check(NwRules.AbilityDex));
        Assert.Equal(3, ForkBonuses.Total(w, c, "Check:Str"));
        Assert.Equal(1, ForkBonuses.Total(w, c, "Check:Cha"));
        // The ability itself is not raised by a bonus to its checks.
        Assert.Equal(10, Str(w, c));
        // Initiative is a Dexterity check.
        var combat = w.System<OpenWinter.Game.Combat.CombatSystem>();
        int before = combat.Initiative(c);
        Give(w, c, "quick/dex", "Check:Dex", "competence", 4);
        Assert.Equal(before + 4, combat.Initiative(c));

        // What is declared for one roll waits for a roll of one of its abilities, and is spent by it.
        c.Locals.Ints[ForkOnceBonus.CheckBonus] = 5;
        c.Locals.Strings[ForkOnceBonus.CheckList] = "2";
        Assert.Equal(3, Check(NwRules.AbilityStr, rolled: true));
        Assert.Equal(1, Check(NwRules.AbilityCon));
        Assert.Equal(5, c.Locals.Ints[ForkOnceBonus.CheckBonus]);
        Assert.Equal(6, Check(NwRules.AbilityCon, rolled: true));
        Assert.False(c.Locals.Ints.ContainsKey(ForkOnceBonus.CheckBonus));
        Assert.Equal(ForkOnceBonus.Check, c.Locals.Ints[ForkOnceBonus.Used]);
        Assert.Equal(1, Check(NwRules.AbilityCon, rolled: true));
        // Devil's Favor on "the next check" goes to an ability check too.
        c.Locals.Ints[ForkRaceFeats.FavorLocal] = ForkRaceFeats.FavorCheck;
        Assert.Equal(3, Check(NwRules.AbilityCon, rolled: true));
        Assert.Equal(1, Check(NwRules.AbilityCon, rolled: true));

        // Scripts read the same number.
        var registry = w.System<OpenWinter.Game.Nwnx.NwnxRegistry>();
        int Ask(GameObject? o, int ability)
        {
            registry.Stack.Push(OpenWinter.Game.Nwnx.NwnxValue.Object(o?.Id ?? GameObject.InvalidId));
            registry.Stack.Push(OpenWinter.Game.Nwnx.NwnxValue.Int(ability));
            registry.Stack.Push(OpenWinter.Game.Nwnx.NwnxValue.Int(0));
            Assert.True(registry.Call("OpenWinter", "AbilityCheckBonus"));
            return (int)registry.Stack.Pop()!.Value.Value!;
        }
        Assert.Equal(3, Ask(c, NwRules.AbilityStr));
        Assert.Equal(0, Ask(c, 9));
        Assert.Equal(0, Ask(null, NwRules.AbilityStr));
    }

    [DataFact]
    public void AnArmorClassItemWithConditionsCountsOnlyAgainstSuchAnAttacker()
    {
        var (w, c) = Make();
        var (_, foe) = Make();
        int Ac(Creature? from) => CreatureRules.ArmorClass(w, c, from).Total;
        int plain = Ac(null);
        Give(w, c, "seal", "AC|Align:Evil", "sacred", 2);
        Assert.Equal(plain, Ac(null));
        foe.GoodEvil = 50;
        Assert.Equal(plain, Ac(foe));
        foe.GoodEvil = 0;
        Assert.Equal(plain + 2, Ac(foe));
        Assert.Equal(ForkBonuses.Result.BadItem, ForkBonuses.Grant(w, c, "x", "AC|Melee", "sacred", 1, Session));
    }
}
