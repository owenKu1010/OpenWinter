using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Requests 496 (the oracle) and 497 (encounter budget, encounter level, wealth cap).</summary>
public class ForkOracleTests
{
    static World Make(string? name = null, string? body = null)
    {
        var w = new World(ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm")));
        if (name != null)
        {
            var src = new MemorySource("oracle test");
            src.Set(ResKey.Of(name, ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\r\n\r\n" + body));
            w.Resources.AddFirst(src);
            w.Resources.ClearCaches();
        }
        return w;
    }

    static OracleResult Ask(World w, int likelihood, int roll, params int[] more)
    {
        w.System<CombatSystem>().Dice = new ScriptedDice(1, new[] { roll }.Concat(more).ToArray());
        return w.Oracle.Ask(likelihood, show: false);
    }

    [DataFact]
    public void TheOracleAnswersByTheRollAgainstTheLikelihood()
    {
        var w = Make(); using var _ = w.Resources;
        // EvenOdds: yes up to 50, the top 12 of those (39..50) at a cost; no above, the top 15 (86..100) worse
        Assert.Equal(OracleAnswer.Yes, Ask(w, 4, 38).Answer);
        Assert.Equal(OracleAnswer.YesBut, Ask(w, 4, 39).Answer);
        Assert.Equal(OracleAnswer.YesBut, Ask(w, 4, 50).Answer);
        Assert.Equal(OracleAnswer.No, Ask(w, 4, 51).Answer);
        Assert.Equal(OracleAnswer.No, Ask(w, 4, 85).Answer);
        Assert.Equal(OracleAnswer.NoAnd, Ask(w, 4, 86).Answer);
        Assert.Equal(OracleAnswer.NoAnd, Ask(w, 4, 100).Answer);
        Assert.Equal(OracleAnswer.Yes, Ask(w, 8, 80).Answer);          // nearly certain
        Assert.Equal(OracleAnswer.No, Ask(w, 0, 80).Answer);           // impossible
        Assert.Equal(OracleAnswer.Yes, Ask(w, 99, 80).Answer);         // past the end: the last row
        Assert.Equal(OracleAnswer.No, Ask(w, -3, 80).Answer);          // before the first: the first
    }

    [DataFact]
    public void ADoubleDrawsATwistAndNothingElseDoes()
    {
        var w = Make(); using var _ = w.Resources;
        Assert.Equal(-1, Ask(w, 4, 47).Twist);
        var r = Ask(w, 4, 44, 3);                                       // the second die picks the third word
        Assert.Equal(2, r.Twist);
        Assert.True(r.TwistWord.Length > 0);
        Assert.Equal(-1, Ask(w, 4, 100).Twist);                         // 100 is not a double
    }

    [DataFact]
    public void TheTablesOfAModuleTakeTheirPlace()
    {
        var w = Make("fork_oracle", "   Label Yes Costly Worse\r\n0 Low 10 0 0\r\n1 High 90 0 0\r\n"); using var _ = w.Resources;
        Assert.Equal(2, w.Oracle.Likelihoods);
        Assert.Equal("High", w.Oracle.Label(1));
        Assert.Equal(OracleAnswer.No, Ask(w, 0, 11).Answer);
        Assert.Equal(OracleAnswer.Yes, Ask(w, 1, 90).Answer);
        Assert.Equal(OracleAnswer.No, Ask(w, 1, 100).Answer);           // no Worse column width: just a no
    }

    [DataFact]
    public void TheWealthCapIsTheBooksTableAndPastItTheLastRow()
    {
        var w = Make(); using var _ = w.Resources;
        Assert.Equal(0, ForkEncounterBudget.WealthCap(w, 0));
        Assert.Equal(0, ForkEncounterBudget.WealthCap(w, 1));
        Assert.Equal(900, ForkEncounterBudget.WealthCap(w, 2));
        Assert.Equal(13000, ForkEncounterBudget.WealthCap(w, 6));
        Assert.Equal(760000, ForkEncounterBudget.WealthCap(w, 20));
        Assert.Equal(760000, ForkEncounterBudget.WealthCap(w, 25));
        var own = Make("fork_wealth", "   Level Gold\r\n0 1 100\r\n1 5 1000\r\n"); using var _2 = own.Resources;
        Assert.Equal(100, ForkEncounterBudget.WealthCap(own, 3));
        Assert.Equal(1000, ForkEncounterBudget.WealthCap(own, 9));
    }

    [DataFact]
    public void AnEncounterLevelGrowsTwoForEveryDoublingOfOneRating()
    {
        var w = Make(); using var _ = w.Resources;
        int El(params float[] crs) => ForkEncounterBudget.EncounterLevel(w, crs);
        Assert.Equal(0, El());
        Assert.Equal(5, El(5));
        Assert.Equal(7, El(5, 5));
        Assert.Equal(9, El(5, 5, 5, 5));
        Assert.Equal(11, El(5, 5, 5, 5, 5, 5, 5, 5));
        Assert.True(El(5, 5, 5) is 8);
        Assert.Equal(6, El(5, 3));                                       // a lesser one beside it adds a little
        Assert.True(El(3, 1) <= 4 && El(1, 1) == 3);
        Assert.Equal(1, El(1));
        Assert.Equal(El(1, 1), El(.5f, .5f, .5f, .5f));                  // four of CR 1/2 are two of CR 1
        var own = Make("fork_el", "   Count Plus\r\n0 2 1\r\n"); using var _2 = own.Resources;
        Assert.Equal(6, ForkEncounterBudget.EncounterLevel(own, new float[] { 5, 5 }));   // the book's own number wins
    }

    [DataFact]
    public void ABudgetIsTheAverageLevelAdjustedForThePartysSize()
    {
        var w = Make(); using var _ = w.Resources;
        var four = ForkEncounterBudget.Budget(w, new[] { 4, 5, 5, 6 });
        Assert.Equal((4, 5, 5, 4, 5, 6), (four.PartySize, four.AverageLevel, four.Adjusted, four.Easy, four.Fair, four.Hard));
        var one = ForkEncounterBudget.Budget(w, new[] { 5 });
        Assert.Equal((5, 4), (one.AverageLevel, one.Adjusted));
        Assert.Equal(6, ForkEncounterBudget.Budget(w, new[] { 5, 5, 5, 5, 5, 5 }).Adjusted);
        Assert.True(four.Allows(6) && !four.Allows(7));
        Assert.Equal(0, ForkEncounterBudget.Budget(w, Array.Empty<int>()).Adjusted);
    }
}
