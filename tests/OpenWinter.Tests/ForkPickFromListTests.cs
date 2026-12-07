using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 578 item 2: a list the script made up, picked from by the player.</summary>
public class ForkPickFromListTests
{
    [DataFact]
    public void ThePlayerPicksARowAndTheKeyAndNumberAreKept()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Picker").Item1.Creature!;
        var w = f.Server.World;
        Assert.Equal(3, ForkPrompt.PickFromList(w, pc, "Steal which feat?", "1234|Power Attack\nCleave\n\n99|Dodge", ""));
        Assert.True(ForkPrompt.AnswerChoice(pc, ForkPrompt.LastId, 2, false));
        Assert.Equal("99", pc.Locals.Strings[ForkPrompt.PickedKeyLocal]);
        Assert.Equal(2, pc.Locals.Ints[ForkPrompt.PickedIndexLocal]);
        Assert.Equal(1, pc.Locals.Ints[ForkPrompt.OkLocal]);
        // a row without a key is known by its number
        Assert.Equal(2, ForkPrompt.PickFromList(w, pc, "x", "Alpha\nBeta", ""));
        Assert.True(ForkPrompt.AnswerChoice(pc, ForkPrompt.LastId, 1, false));
        Assert.Equal("1", pc.Locals.Strings[ForkPrompt.PickedKeyLocal]);
    }

    [DataFact]
    public void CancellingGivesNothingAndNoRowsCannotAsk()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Picker").Item1.Creature!;
        var w = f.Server.World;
        Assert.Equal(-1, ForkPrompt.PickFromList(w, pc, "x", "  \n", ""));
        Assert.Equal(1, ForkPrompt.PickFromList(w, pc, "x", "a|A", ""));
        Assert.True(ForkPrompt.AnswerChoice(pc, ForkPrompt.LastId, -1, true));
        Assert.Equal("", pc.Locals.Strings[ForkPrompt.PickedKeyLocal]);
        Assert.Equal(-1, pc.Locals.Ints[ForkPrompt.PickedIndexLocal]);
        Assert.Equal(0, pc.Locals.Ints[ForkPrompt.OkLocal]);
    }
}
