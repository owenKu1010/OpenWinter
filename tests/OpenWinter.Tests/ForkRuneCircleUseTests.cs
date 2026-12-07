using OpenWinter.Game;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 669: the abilities of the circles of charm and of words.</summary>
public class ForkRuneCircleUseTests
{
    [DataFact]
    public void AnAbilityNeedsItsCircle()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Runer");
        var w = f.Server.World;
        var pc = session.Creature!;
        ForkBeholderTests.Table(w, ForkRuneCircle.Table, "  Label Name Radius\n0 goliathword Words 5\n1 gnomecharm Charm 20\n");
        Assert.NotNull(ForkRuneCircleUse.Use(w, pc, ForkRuneCircleUse.Word, null, "hello"));
        Assert.NotNull(ForkRuneCircle.Create(w, pc.Location, ForkRuneCircleUse.Word, null));
        Assert.Empty(ForkRuneCircleUse.Listeners(w, pc));
        var state = System.Text.Json.JsonSerializer.Serialize(ForkRuneCircleUse.State(w, pc));
        Assert.Contains(ForkRuneCircleUse.Word, state);
        Assert.DoesNotContain(ForkRuneCircleUse.Charm, state);
        Assert.NotNull(ForkRuneCircleUse.Use(w, pc, ForkRuneCircleUse.Reply, null, "hello"));   // nobody to answer
    }
}
