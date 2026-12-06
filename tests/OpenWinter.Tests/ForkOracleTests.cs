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
    public void AnEncounterLevelFollowsTable31OfTheBook()
    {
        var w = Make(); using var _ = w.Resources;
        int El(params float[] crs) => ForkEncounterBudget.EncounterLevel(w, crs);
        Assert.Equal(0, El());
        Assert.Equal(5, El(5));                                          // one: its CR
        Assert.Equal(7, El(5, 5));                                       // a pair: the CR and 2
        Assert.Equal(8, El(5, 5, 5));
        Assert.Equal(9, El(5, 5, 5, 5));
        Assert.Equal(10, El(5, 5, 5, 5, 5));                             // five or six: +5
        Assert.Equal(11, El(5, 5, 5, 5, 5, 5, 5, 5));                    // seven to nine: +6 (the book: eight CR 5 are EL 11)
        Assert.Equal(12, El(Enumerable.Repeat(5f, 12).ToArray()));       // ten to twelve: +7
        Assert.Equal(11, El(9, 9));                                      // the book's two frost giants
        Assert.Equal(11, El(7, 7, 7, 7));                                // and four CR 7
        Assert.Equal(6, El(2, 2, 2, 2));                                 // four ogres for a party of 6 (the book's example)
        Assert.Equal(3, El(1, 1));                                       // the rows overlap at the low levels; the book's own pair rule
        Assert.Equal(1, El(.5f, .5f));
        Assert.Equal(1, El(.25f, .25f, .25f, .25f));
        Assert.Equal(3, El(.5f, .5f, .5f, .5f));
        Assert.Equal(6, El(5, 3));                                       // the book's mixed column: a CR 7 with a CR 5 make EL 8
        Assert.Equal(8, El(7, 5));
        Assert.Equal(16, El(Enumerable.Repeat(8f, 16).ToArray()));       // past the table's counts: the CR and 2 per doubling (8 + 8)
        var own = Make("fork_el", "   Level Two" + Environment.NewLine + "0 6 5" + Environment.NewLine + ""); using var _2 = own.Resources;
        Assert.Equal(6, ForkEncounterBudget.EncounterLevel(own, new float[] { 5, 5 }));   // a module's own table wins
    }

    [DataFact]
    public void ABudgetIsTheAverageLevelAndTheBooksDifficultyBands()
    {
        var w = Make(); using var _ = w.Resources;
        var four = ForkEncounterBudget.Budget(w, new[] { 4, 5, 5, 6 });
        Assert.Equal((4, 5, 5, 4, 5, 9), (four.PartySize, four.AverageLevel, four.Adjusted, four.Easy, four.Fair, four.Hard));
        Assert.Equal(EncounterDifficulty.Easy, four.Classify(4));
        Assert.Equal(EncounterDifficulty.Challenging, four.Classify(5));
        Assert.Equal(EncounterDifficulty.VeryDifficult, four.Classify(6));
        Assert.Equal(EncounterDifficulty.VeryDifficult, four.Classify(9));
        Assert.Equal(EncounterDifficulty.Overpowering, four.Classify(10));
        Assert.True(four.Allows(9) && !four.Allows(10));
        Assert.Equal((5, 5), (ForkEncounterBudget.Budget(w, new[] { 5 }).Adjusted, ForkEncounterBudget.Budget(w, new[] { 5, 5, 5, 5, 5, 5 }).Adjusted));   // the book has no number for the party's size
        var own = Make("fork_party", "   Count Adjust" + Environment.NewLine + "0 1 -1" + Environment.NewLine + "1 6 1" + Environment.NewLine + ""); using var _2 = own.Resources;
        Assert.Equal((4, 4, 6), (ForkEncounterBudget.Budget(own, new[] { 5 }).Adjusted, ForkEncounterBudget.Budget(own, new[] { 5, 5, 5, 5 }).Adjusted, ForkEncounterBudget.Budget(own, new[] { 5, 5, 5, 5, 5, 5 }).Adjusted));   // the row with the highest Count not over the party's
        Assert.Equal(0, ForkEncounterBudget.Budget(w, Array.Empty<int>()).Adjusted);
    }

    [DataFact]
    public void TheTreasureOfAnEncounterIsTable33()
    {
        var w = Make(); using var _ = w.Resources;
        Assert.Equal((0, 300, 2000, 5800, 80000, 80000), (ForkEncounterBudget.TreasureCap(w, 0), ForkEncounterBudget.TreasureCap(w, 1), ForkEncounterBudget.TreasureCap(w, 6),
            ForkEncounterBudget.TreasureCap(w, 10), ForkEncounterBudget.TreasureCap(w, 20), ForkEncounterBudget.TreasureCap(w, 25)));
    }
}
