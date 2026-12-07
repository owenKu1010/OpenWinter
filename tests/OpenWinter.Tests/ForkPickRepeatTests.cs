using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

public class ForkPickRepeatTests
{
    [Theory]
    [InlineData("1", 7, 1)]
    [InlineData("2", 1, 2)]
    [InlineData("1@1;2@5", 1, 1)]
    [InlineData("1@1;2@5", 4, 1)]
    [InlineData("1@1;2@5", 15, 2)]
    [InlineData("2@5", 1, 0)]
    public void PickCountByLevel(string text, int level, int count) => Assert.Equal(count, ForkPickGroups.CountAt(text, level));   // request 699

    [Fact]
    public void TimesCountsRepeatPicks()
    {
        var c = new Creature();
        Assert.Equal(0, ForkPickGroups.Times(c, 5));
        c.Feats.Add(5);
        Assert.Equal(1, ForkPickGroups.Times(c, 5));
        ForkPickGroups.AddRepeat(c, 5, 2);
        Assert.Equal(3, ForkPickGroups.Times(c, 5));
        ForkPickGroups.AddRepeat(c, 5, -2);
        Assert.Equal(1, ForkPickGroups.Times(c, 5));
        Assert.False(c.Locals.Ints.ContainsKey(ForkPickGroups.RepeatLocal + 5));
    }

    [DataFact]
    public void OneNewAndOneRaisedThenTakenBack()                                       // request 699
    {
        const int Human = 6, Fighter = 4;
        var rm = ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm"));
        var src = new MemorySource("pick repeat");
        void Set(string name, string text) => src.Set(ResKey.Of(name, ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n" + text));
        Set(ForkVariants.SlotTable, $"    Class Slot Name Kind Feats Levels\n0   {Fighter} PLAIN **** FEAT 100 1;2\n");
        Set(ForkVariants.VariantTable, "    Label Name Desc Class Kind Replaces Gives Races Excludes System Level Align Max PickTable PickGroup PickCount Repeat PickFree\n" +
            $"0   Env **** **** {Fighter} ALT PLAIN **** **** **** **** 0 **** 0 vpicks Env 1@1;2@2 BOOST 1\n");
        Set("vpicks", "    Label FeatIndex\n0   A 0\n1   B 1\n2   C 2\n");
        rm.AddFirst(src);
        rm.ClearCaches();
        var w = new World(rm);
        var built = CharacterFactory.Build(w, ProgressionTests.Spec(w, Human, Fighter));
        Assert.True(built.Ok, string.Join("; ", built.Errors));
        var c = w.Creatures.FromTemplate(Gff.Read(Gff.Write(built.Bic!, "BIC ")));
        w.Register(c);
        c.Locals.Strings[ForkVariants.Local + Fighter] = "Env";
        c.Feats.RemoveAll(f => f is 0 or 1 or 2);
        c.Feats.Add(0);                                                                  // the first choice, held

        List<string> Errors(params int[] feats) => ProgressionRules.Plan(w, c, new LevelChoice { Class = Fighter, Feats = feats.ToList() }, player: false, checkVariables: false)
            .Errors.Where(e => e.Code == "feats" && e.Message.Contains("Env")).Select(e => e.Message).ToList();
        Assert.NotEmpty(Errors(1, 2));                                                   // two new ones
        Assert.Empty(Errors(1, 0));                                                      // a new one and the old one raised
        Assert.Empty(Errors(1, 1));                                                      // the new one raised at once

        var ch = new LevelChoice { Class = Fighter, Feats = [1, 0] };
        var plan = ProgressionRules.Plan(w, c, ch, player: false, checkVariables: false);
        Assert.Equal([0], plan.RepeatPicks);
        LevelApplier.Apply(w, c, ch, plan, hitDie: 10);
        Assert.Equal(2, ForkPickGroups.Times(c, 0));
        Assert.Equal(1, ForkPickGroups.Times(c, 1));
        Assert.True(CreatureRules.RemoveLevelAt(w, c, c.TotalLevel - 1));
        Assert.Equal(1, ForkPickGroups.Times(c, 0));
        Assert.Equal(0, ForkPickGroups.Times(c, 1));
    }
}
