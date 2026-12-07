using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 549: template classes lay a template a stage at a time, give no Hit Die, and don't count the template's level adjustment twice.</summary>
public class ForkTemplateClassTests
{
    const string Templates = """
2DA V2.0

   Label Name Desc LA Kind Races Types Excludes Str
0 Tcl1 **** **** 1 4 **** **** **** 2
1 Tcl2 **** **** 1 4 **** **** **** 4
2 TclFull **** **** 2 1 **** **** **** 6
3 HdBlue1 **** **** 1 4 **** **** **** 2
4 HdBlue2 **** **** 1 4 **** **** **** 4
5 HalfDragonBlue **** **** 2 1 **** **** **** 6
6 WerNat1 **** **** 1 4 **** **** **** 2
7 WerNat2 **** **** 1 4 **** **** **** 2
8 WerNat3 **** **** 1 4 **** **** **** 2
9 WerAcq1 **** **** 1 4 **** **** **** 2
10 WerAcq2 **** **** 1 4 **** **** **** 2
11 LycanNatBear **** **** 3 1 **** **** **** 6
12 LycanAcqBear **** **** 2 2 **** **** **** 4
""";

    const string Classes = """
2DA V2.0

   Class Template Levels Stage Empty GateLocal GateFrom Variants
0 900 TclFull 3 Tcl 1 GATE 2 ****
1 901 HalfDragon 2 Hd 1 **** 2 Black;Blue
2 902 Lycan*Bear 3 Wer 1 **** 2 Nat;Acq:2
""";

    static (World W, Creature C) Stage()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame();
        var source = new MemorySource("tclass");
        source.Set(ResKey.Of(ForkTemplates.Table, ResType.TwoDA), Encoding.UTF8.GetBytes(Templates));
        source.Set(ResKey.Of(ForkTemplateClass.Table, ResType.TwoDA), Encoding.UTF8.GetBytes(Classes));
        rm.AddFirst(source);
        rm.ClearCaches();
        var w = new World(rm);
        w.Register(w.Module);
        var c = w.Creatures.FromTemplate(new GffStruct());
        c.AppearanceType = 6;
        w.Register(c);
        return (w, c);
    }

    [Fact]
    public void LevelsLayStagesThenTheWholeTemplateAndItsAdjustmentIsNotCountedTwice()
    {
        var (w, c) = Stage();
        c.Classes.Add(new CreatureClass { Class = 900, Level = 1 });
        ForkTemplateClass.Sync(w, c);
        Assert.True(ForkTemplates.Has(c, "Tcl1"));
        Assert.Equal(0, ForkTemplates.TemplateLA(w, c));
        Assert.True(ForkTemplateClass.EmptyLevel(w, 900));
        Assert.Equal(1, ForkTemplateClass.EmptyDice(w, c));

        c.Classes[0].Level = 2;
        ForkTemplateClass.Sync(w, c);
        Assert.False(ForkTemplates.Has(c, "Tcl1"));
        Assert.True(ForkTemplates.Has(c, "Tcl2"));

        c.Classes[0].Level = 3;
        ForkTemplateClass.Sync(w, c);
        Assert.False(ForkTemplates.Has(c, "Tcl2"));
        Assert.True(ForkTemplates.Has(c, "TclFull"));

        c.Classes[0].Level = 1;                      // a level lost goes back a stage
        ForkTemplateClass.Sync(w, c);
        Assert.False(ForkTemplates.Has(c, "TclFull"));
        Assert.True(ForkTemplates.Has(c, "Tcl1"));
        c.Classes.Clear();
        ForkTemplateClass.Sync(w, c);
        Assert.Empty(ForkTemplates.Of(c));
    }

    [Fact]
    public void AStageIsNotOfferedAndAGateHoldsTheNextLevel()
    {
        var (w, c) = Stage();
        Assert.DoesNotContain("Tcl1", ForkTemplates.Available(w, c));
        Assert.Contains("TclFull", ForkTemplates.Available(w, c));
        Assert.Null(ForkTemplateClass.Refusal(w, c, 900));
        c.Classes.Add(new CreatureClass { Class = 900, Level = 1 });
        Assert.NotNull(ForkTemplateClass.Refusal(w, c, 900));
        c.Locals.Ints["GATE"] = 1;
        Assert.Null(ForkTemplateClass.Refusal(w, c, 900));
    }

    [Fact]
    public void AKindIsChosenFirstAndSitsBetweenThePrefixAndTheLevel()
    {
        var (w, c) = Stage();
        Assert.Equal(["Black", "Blue"], ForkTemplateClass.Choices(w, 901));
        Assert.NotNull(ForkTemplateClass.Refusal(w, c, 901));                 // no colour yet
        Assert.False(ForkTemplateClass.Choose(w, c, 901, "Green"));
        Assert.True(ForkTemplateClass.Choose(w, c, 901, "blue"));
        Assert.Null(ForkTemplateClass.Refusal(w, c, 901));
        c.Classes.Add(new CreatureClass { Class = 901, Level = 1 });
        ForkTemplateClass.Sync(w, c);
        Assert.True(ForkTemplates.Has(c, "HdBlue1"));
        Assert.False(ForkTemplateClass.Choose(w, c, 901, "Black"));            // a level is taken
        c.Classes[0].Level = 2;
        ForkTemplateClass.Sync(w, c);
        Assert.True(ForkTemplates.Has(c, "HalfDragonBlue"));
        Assert.False(ForkTemplates.Has(c, "HdBlue1"));
    }

    [Fact]
    public void AStarTakesTheKindAndAKindMayStopEarlierAtItsWholeTemplate()
    {
        var (w, c) = Stage();
        Assert.Equal(["Nat", "Acq"], ForkTemplateClass.Choices(w, 902));
        Assert.True(ForkTemplateClass.Choose(w, c, 902, "Acq"));
        c.Classes.Add(new CreatureClass { Class = 902, Level = 1 });
        ForkTemplateClass.Sync(w, c);
        Assert.True(ForkTemplates.Has(c, "WerAcq1"));
        Assert.Null(ForkTemplateClass.Refusal(w, c, 902));
        c.Classes[0].Level = 2;                                                  // its last level: the whole template, with the kind in the star
        ForkTemplateClass.Sync(w, c);
        Assert.True(ForkTemplates.Has(c, "LycanAcqBear"));
        Assert.False(ForkTemplates.Has(c, "WerAcq1"));
        Assert.NotNull(ForkTemplateClass.Refusal(w, c, 902));                    // the third level is not for it

        var (w2, c2) = Stage();
        Assert.True(ForkTemplateClass.Choose(w2, c2, 902, "Nat"));
        c2.Classes.Add(new CreatureClass { Class = 902, Level = 2 });
        ForkTemplateClass.Sync(w2, c2);
        Assert.True(ForkTemplates.Has(c2, "WerNat2"));
        Assert.Null(ForkTemplateClass.Refusal(w2, c2, 902));
        c2.Classes[0].Level = 3;
        ForkTemplateClass.Sync(w2, c2);
        Assert.True(ForkTemplates.Has(c2, "LycanNatBear"));
    }

    [Fact]
    public void TheBaelnornIsATemplateClassWithoutATable()
    {
        var (w, c) = Stage();
        Assert.True(ForkTemplateClass.EmptyLevel(w, BaelnornRules.Class));
        c.Classes.Add(new CreatureClass { Class = BaelnornRules.Class, Level = 2 });
        Assert.Equal(2, ForkTemplateClass.EmptyDice(w, c));
        Assert.NotNull(ForkTemplateClass.Refusal(w, c, BaelnornRules.Class));    // the phylactery's second stage isn't built
        c.Locals.Ints[BaelnornRules.PhylacteryLocal] = 2;
        Assert.Null(ForkTemplateClass.Refusal(w, c, BaelnornRules.Class));
    }
}
