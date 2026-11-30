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
                SetLocalInt(o, "give", OW_Grant(c, "cls/a", "Str", "luck", 3));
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
}
