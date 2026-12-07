using OpenWinter.Game.Requests;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 652: gaining psionic focus from the client.</summary>
public class ForkRequest652Tests
{
    [DataFact]
    public void OnlyAnUnfocusedPsionicCreatureMeditates()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Sitter").Item1.Creature!;
        var w = f.Server.World;
        Assert.Equal(PsiFocusRequest.NotPsionic, PsiFocusRequest.Meditate(w, pc));
        Assert.True(PsionicFocus.Gain(w, pc));
        Assert.Equal(PsiFocusRequest.Focused, PsiFocusRequest.Meditate(w, pc));
    }
}
