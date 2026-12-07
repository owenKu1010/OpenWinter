using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 678: the rest of the "choose one" step (spell lists, late milestones, barred options, PRC8's earlier answers).</summary>
public class ForkRequest678Tests
{
    const int Fighter = 4, Vow = 0;

    static (World W, Creature C) Stage(int levels = 0)
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame();
        var src = new MemorySource("forkchoice678");
        void Put(string name, string body) => src.Set(ResKey.Of(name, ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n" + body));
        Put(ForkChoice.Table,
            "   Label Name Trigger Options Count Result Repick Script System Unless Repeat\n" +
            "0 Dabble **** class:4:2 spells:Wiz_Sorc:fork_ch_cap class:4:2|4|7|9|12|14|17|20 **** rest **** **** **** ****\n" +
            "1 Late **** level:0:7|11:all abilities:* 1 **** **** **** **** **** 1\n" +
            "2 Early **** level:0:7|11 abilities:* 1 **** **** **** **** **** 1\n" +
            "3 Barred **** local:HasBarred table:fork_ch_not 1 **** **** **** **** **** ****\n" +
            "4 Boost **** each:4 abilities:* 1 **** **** **** **** token:ForsakerBoost# 1\n" +
            "5 War **** local:HasWar abilities:* 1 **** **** **** **** token:WarDomainWeaponPersistent ****\n");
        Put("fork_ch_cap", "   Level Max Top\n0 2 0 1\n1 3 1 1\n2 5 2 1\n3 8 3 1\n4 10 4 1\n5 13 5 1\n6 15 6 1\n7 18 7 1\n");
        Put("fork_ch_not", "   Value Name Not\n0 1 One 0\n1 2 Two ****\n");
        rm.AddFirst(src);
        rm.ClearCaches();
        var w = new World(rm);
        w.Register(w.Module);
        var c = w.Creatures.FromTemplate(new GffStruct());
        w.Register(c);
        if (levels > 0) Level(c, levels);
        return (w, c);
    }

    static void Level(Creature c, int levels)
    {
        c.Classes.Clear();
        c.Classes.Add(new CreatureClass { Class = Fighter, Level = levels });
    }

    static List<ForkChoice.Option> Open(World w, Creature c) => ForkChoice.Options(w, c, 0);

    [DataFact]
    public void ASpellChoiceGrowsWithTheClassAndTakesOnlyOneOfTheHighestLevel()
    {
        var (w, c) = Stage(2);
        var two = Open(w, c);
        Assert.NotEmpty(two);
        Assert.All(two, o => Assert.Equal(0, o.Group));
        Assert.All(two, o => Assert.Equal(0, SpellTable.ComponentXp(w, o.Value)));
        Assert.False(ForkChoice.Pick(w, c, "Dabble", [two[0].Value, two[1].Value]));
        Assert.True(ForkChoice.Pick(w, c, "Dabble", [two[0].Value]));
        Assert.DoesNotContain(0, ForkChoice.Pending(w, c));
        ForkChoice.Rested(w, c);
        Assert.Contains(0, ForkChoice.Pending(w, c));   // asked again after a rest

        Level(c, 5);
        var five = Open(w, c);
        Assert.Equal(2, five.Max(o => o.Group));
        var second = five.Where(o => o.Group == 2).Take(2).Select(o => o.Value).ToList();
        Assert.False(ForkChoice.Pick(w, c, "Dabble", second));
        Assert.True(ForkChoice.Pick(w, c, "Dabble", [second[0], five.First(o => o.Group == 0).Value]));

        ForkChoice.Rested(w, c);
        Level(c, 20);
        var twenty = Open(w, c);
        var eight = twenty.Where(o => o.Group == 7).Take(1).Concat(twenty.Where(o => o.Group < 7).Take(7)).Select(o => o.Value).ToList();
        Assert.True(ForkChoice.Pick(w, c, "Dabble", eight));
        Assert.Equal(8, ForkChoice.Values(c, "Dabble").Count);
    }

    [DataFact]
    public void MilestonesBeforeTheFeatCountOnlyWithAll()
    {
        var (w, c) = Stage(10);
        c.Feats.Add(Vow);
        // taken at the tenth level: the level history says so
        var history = Enumerable.Range(1, 10).Select(l => new GffStruct().SetList("FeatList", l == 10 ? new List<GffStruct> { new GffStruct().SetWord("Feat", Vow) } : new List<GffStruct>())).ToList();
        c.Template.SetList("LvlStatList", history);
        Assert.Equal(1, ForkChoice.Slots(w, c, 1));     // level 7, reached before the vow
        Assert.Equal(0, ForkChoice.Slots(w, c, 2));
    }

    [DataFact]
    public void AnOptionBarredByAFeatIsNotOffered()
    {
        var (w, c) = Stage();
        c.Locals.Ints["HasBarred"] = 1;
        Assert.Equal(new[] { 1, 2 }, ForkChoice.Options(w, c, 3).Select(o => o.Value));
        c.Feats.Add(0);
        Assert.Equal(new[] { 2 }, ForkChoice.Options(w, c, 3, listAll: true).Select(o => o.Value));
    }

    [DataFact]
    public void PrcsEarlierAnswersAreNotAskedAgain()
    {
        var (w, c) = Stage(2);
        Assert.Equal(2, ForkChoice.Slots(w, c, 4));
        c.Locals.Ints["ForsakerBoost1"] = 3;
        Assert.Equal(1, ForkChoice.Slots(w, c, 4));
        c.Locals.Ints["HasWar"] = 1;
        Assert.Equal(1, ForkChoice.Slots(w, c, 5));
        c.Locals.Ints["WarDomainWeaponPersistent"] = 12;
        Assert.Equal(0, ForkChoice.Slots(w, c, 5));
    }

    [DataFact]
    public void PrcsAnswersAreReadFromAPlayersCharacterToo()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Forsaker").Item1.Creature!;
        var w = f.Server.World;
        PrcPsionics.Write(w, pc, "ForsakerBoost1", 2);
        Assert.Equal(2, PrcPsionics.Read(w, pc, "ForsakerBoost1"));
    }
}
