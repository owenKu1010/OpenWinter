using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// The Tome of Battle prestige classes ask about maneuvers through variables PRC8's script sets from its own
/// counts, which maneuvers learnt at level-up never reach: the known maneuvers answer instead.
/// </summary>
public class MartialPrestigeTests
{
    const int Warblade = 236;

    static (World W, Creature C) Scene(string variable, int barredArcane = 0, params int[] spells)
    {
        var rm = new ResMan(new GamePaths("", ""));
        var src = new MemorySource("martial prestige fixture");
        void Set(string name, string text) => src.Set(ResKey.Of(name, ResType.TwoDA), Encoding.UTF8.GetBytes(text));
        var classes = new StringBuilder("2DA V2.0\n\n    Label FeatsTable PreReqTable\n");
        for (int i = 0; i <= Warblade; i++)
            classes.Append(i).Append(i == Warblade ? " Warblade CLS_FEAT_WARBLD ****\n" : i == 192 ? " Prestige **** cls_pres_x\n" : " **** **** ****\n");
        Set("classes", classes.ToString());
        Set("cls_pres_x", $"2DA V2.0\n\n  LABEL ReqType ReqParam1 ReqParam2\n0 V VAR {variable} 0\n1 V VAR PRC_AllowX 0\n");
        Set("baseitems", "2DA V2.0\n\n  label WeaponFocusFeat\n0 sword 103\n");
        // spell 1x Stone Dragon, 2x Tiger Claw, 3x Devoted Spirit, 4x Diamond Mind, 5x Setting Sun, 6x Shadow Hand; x0 a stance; x2 second level
        var t = new StringBuilder("2DA V2.0\n\n    Label Level FeatID IPFeatID SpellID RealSpellID Prereqs Discipline Type\n");
        int row = 0;
        foreach (var (tens, discipline) in new[] { (1, 64), (2, 128), (3, 2), (4, 4), (5, 16), (6, 32), (7, 1), (8, 8) })
            for (int k = 0; k < 3; k++)
                t.Append($"{row++} M{tens}{k} {(k == 2 ? 2 : 1)} {9000 + tens * 10 + k} **** {tens * 10 + k} {tens * 10 + k} 0 {discipline} {(k == 0 ? 1 : 2)}\n");
        Set("cls_move_warbld", t.ToString());
        Set("cls_mvkn_warbld", "2DA V2.0\n\n  ManeuverKnown ManeuversReadied StancesKnown\n0 3 3 1\n1 4 3 1\n2 5 3 1\n3 6 4 1\n");
        rm.Add(src);
        var c = new Creature();
        var cc = new CreatureClass { Class = Warblade, Level = 4 };
        cc.KnownSpells[1].AddRange(spells);
        c.Classes.Add(cc);
        c.Locals.Ints[variable] = 1; // what the script leaves
        c.Locals.Ints["PRC_ArcSpell2"] = barredArcane;
        return (new World(rm), c);
    }

    static bool Open(string variable, int barredArcane, Creature? with, params int[] spells)
    {
        var (w, c) = Scene(variable, barredArcane, spells);
        if (with != null) { c.Race = with.Race; c.Feats.AddRange(with.Feats); for (int i = 0; i < with.Skills.Length && i < c.Skills.Length; i++) c.Skills[i] = with.Skills[i]; }
        return ProgressionRules.PrerequisiteErrors(w, c, 192).Count == 0;
    }

    [Theory]
    [InlineData(0, true, 10, 11, 21)]   // two maneuvers and a stance
    [InlineData(1, false, 10, 11, 21)]  // no second-level arcane spells
    [InlineData(0, false, 10, 11)]      // one maneuver
    [InlineData(0, false, 11, 21)]      // no stance
    [InlineData(0, false)]
    public void JadePhoenixMage(int barredArcane, bool open, params int[] spells) => Assert.Equal(open, Open("PRC_PrereqJPM", barredArcane, null, spells));

    [Theory]
    [InlineData("PRC_PrereqDeepSt", true, 10, 11, 12)]
    [InlineData("PRC_PrereqDeepSt", false, 20, 11, 12)]
    [InlineData("PRC_PrereqBloodclaw", true, 20, 21, 22)]
    [InlineData("PRC_PrereqBloodclaw", false, 20, 21, 11)]
    [InlineData("PRC_PrereqRubyKnight", true, 30, 31)]
    [InlineData("PRC_PrereqRubyKnight", false, 31, 32)]
    [InlineData("PRC_PrereqSSN", true, 51, 52, 61)]
    [InlineData("PRC_PrereqSSN", false, 51, 50, 61)]     // none of second level
    [InlineData("PRC_PrereqSSN", false, 51, 52, 50)]     // no Shadow Hand
    [InlineData("PRC_PrereqETBL", false, 31, 41)]        // no weapon focus
    [InlineData("PRC_PrereqMoNine", false, 11, 21, 31, 41, 51, 61)] // no skills
    [InlineData("PRC_AllowX", false, 10, 11, 21)]        // a closed class stays closed
    [InlineData("X1_AllowShadow", false, 10, 11, 21)]
    public void TheOtherMartialClasses(string variable, bool open, params int[] spells) => Assert.Equal(open, Open(variable, 0, null, spells));

    [Fact]
    public void EternalBladeAndMasterOfNineAskForMore()
    {
        var focused = new Creature();
        focused.Feats.Add(103);
        Assert.True(Open("PRC_PrereqETBL", 0, focused, 31, 41));
        Assert.False(Open("PRC_PrereqETBL", 0, focused, 31));

        var skilled = new Creature();
        if (skilled.Skills.Length < 40) skilled.Skills = new int[40];
        foreach (int s in new[] { 21, 24, 1, 32 }) skilled.Skills[s] = 10;
        var (w, c) = Scene("PRC_PrereqMoNine", 0, 11, 21, 31, 41, 51, 61);
        c.Skills = skilled.Skills;
        Assert.Empty(ProgressionRules.PrerequisiteErrors(w, c, 192));
        c.Classes[0].KnownSpells[1].Remove(61);
        Assert.NotEmpty(ProgressionRules.PrerequisiteErrors(w, c, 192));
    }

    /// <summary>
    /// Player report: a wizard 3 taking warblade was offered second-level maneuvers, and at warblade 3 third-level
    /// ones. The level being planned is already on the creature; counting it again raised the initiator level.
    /// </summary>
    [Theory]
    [InlineData(1, 1)] // initiator level 1 + 3/2 = 2
    [InlineData(3, 2)] // 3 + 3/2 = 4
    [InlineData(4, 3)] // 4 + 3/2 = 5
    public void ManeuverLevelFollowsTheInitiatorLevelAfterTheLevel(int warbladeAfter, int cap)
    {
        var (w, s) = Scene("PRC_PrereqJPM");
        s.Classes.Insert(0, new CreatureClass { Class = 10, Level = 3 });
        var cc = s.Classes[1];
        cc.Level = warbladeAfter;
        cc.KnownSpells[1].Clear();
        var plan = new LevelPlan { Class = Warblade };
        ManeuverPlanner.Plan(w, s, new LevelChoice { Class = Warblade }, plan, Warblade, cc);
        Assert.Equal(cap, plan.Spells.Single().MaxLevel);
    }

    /// <summary>A warblade 4 knowing its table's six maneuvers and one stance, plus Jade Phoenix Mage levels.</summary>
    static (World W, Creature S) WithJadePhoenix(int jpm)
    {
        var (w, s) = Scene("PRC_PrereqJPM", 0, 10, 11, 12, 21, 22, 41, 42);
        s.Classes.Add(new CreatureClass { Class = 192, Level = jpm });
        return (w, s);
    }

    /// <summary>
    /// Player report: Jade Phoenix Mage levels never gave a maneuver. They add to the warblade's list (PRC8
    /// tob_jadephoenix: (level+1)/2 maneuvers, a stance from 5th), from Desert Wind and Devoted Spirit only.
    /// </summary>
    [Fact]
    public void JadePhoenixLevelsTeachTheWarbladeManeuvers()
    {
        var (w, s) = WithJadePhoenix(1);
        var plan = new LevelPlan { Class = 192 };
        Assert.True(ManeuverPlanner.PlanPrestige(w, s, new LevelChoice { Class = 192 }, plan, 192));
        Assert.Equal((1, 0), (plan.ManeuverSlots, plan.StanceSlots));
        var pick = plan.Spells.Single();
        Assert.Equal((192, Warblade), (pick.Class, pick.LearnInto));
        Assert.Equal(new[] { 30, 31, 32, 70, 71, 72 }, pick.Choices.Values.SelectMany(x => x).Order());

        var learnt = new LevelChoice { Class = 192 };
        learnt.Spells[1] = [71];
        plan = new LevelPlan { Class = 192 };
        ManeuverPlanner.PlanPrestige(w, s, learnt, plan, 192);
        Assert.Empty(plan.Errors);
        Assert.Contains(71, s.Classes[0].KnownSpells[1]);
    }

    [Fact]
    public void PrestigeManeuversNotYetLearntAreOwed()
    {
        // Five Jade Phoenix levels taken without a maneuver: three maneuvers and the stance are still to learn.
        var (w, s) = WithJadePhoenix(5);
        var plan = new LevelPlan { Class = 192 };
        ManeuverPlanner.PlanPrestige(w, s, new LevelChoice { Class = 192 }, plan, 192);
        Assert.Equal((3, 1), (plan.ManeuverSlots, plan.StanceSlots));
        // A warblade level owes them too.
        var (w2, s2) = WithJadePhoenix(5);
        plan = new LevelPlan { Class = Warblade };
        ManeuverPlanner.Plan(w2, s2, new LevelChoice { Class = Warblade }, plan, Warblade, s2.Classes[0]);
        Assert.Equal((3, 1), (plan.ManeuverSlots, plan.StanceSlots));
    }

    [Fact]
    public void PrestigeManeuversAreNotTrimmed()
    {
        var (w, c) = WithJadePhoenix(3);
        c.Classes[0].KnownSpells[1].AddRange([31, 71]);
        OpenWinter.Game.Rules.ManeuverLearning.TrimKnown(w, c, Warblade);
        Assert.Contains(31, c.Classes[0].KnownSpells[1]);
        Assert.Contains(71, c.Classes[0].KnownSpells[1]);
        c.Classes[0].KnownSpells[1].Add(32);
        OpenWinter.Game.Rules.ManeuverLearning.TrimKnown(w, c, Warblade);
        Assert.DoesNotContain(32, c.Classes[0].KnownSpells[1]);
    }

    [Theory]
    [InlineData(192, 10, 5, 1, 3)]
    [InlineData(195, 5, 8, 2, 5)]
    [InlineData(194, 6, 3, 2, 1)]
    [InlineData(196, 9, 5, 1, 3)]
    [InlineData(197, 5, 2, 1, 1)]
    public void PrestigeGrantsFollowPrc8(int cls, int level, int maneuvers, int stances, int readied) =>
        Assert.Equal((maneuvers, stances, readied), MartialPrestige.Grants(cls, level));

    /// <summary>
    /// Player report: a level 18 character had eleven Jade Phoenix Mage levels. classes.2da MaxLevel 40 let it on, but
    /// EpicLevel 10 makes the eleventh an epic level, which waits for character level 21.
    /// </summary>
    [Theory]
    [InlineData(7, 10, false)]  // level 18: the eleventh would be epic
    [InlineData(10, 10, true)]  // level 21 after it
    [InlineData(7, 9, true)]    // the tenth is not epic
    public void PrestigeLevelsPastTheEpicLevelWaitForLevel21(int fighter, int prestige, bool open)
    {
        var rm = new ResMan(new GamePaths("", ""));
        var src = new MemorySource("epic level fixture");
        src.Set(ResKey.Of("classes", ResType.TwoDA), Encoding.UTF8.GetBytes(
            "2DA V2.0\n\n    Label Name PlayerClass MaxLevel EpicLevel PreReqTable\n0 Fighter 1 1 0 -1 ****\n1 Phoenix 2 1 40 10 ****\n"));
        rm.Add(src);
        var c = new Creature();
        c.Classes.Add(new CreatureClass { Class = 0, Level = fighter });
        c.Classes.Add(new CreatureClass { Class = 1, Level = prestige });
        Assert.Equal(open, ProgressionRules.ClassErrors(new World(rm), c, 1, player: false, checkVariables: false).Count == 0);
    }
}
