using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 748 (3): a size change reaches gargantuan and colossal.</summary>
public class ForkSize748RaceTests
{
    [DataFact]
    public void ASizeChangeReachesColossal()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var pc = f.Join("Vermin").Item1.Creature!;
        CreatureRules.EnsureInit(w, pc);
        int own = pc.Size;
        Assert.Equal(ForkSizeChange.Done, ForkSizeChange.Change(w, pc, 7 - own, 60f));
        Assert.Equal(ForkSizeChange.Colossal, pc.Size);
        Assert.Equal(-8, CreatureRules.SizeACModifier(w, pc.Size));
        Assert.Equal(-4, CreatureRules.SizeACModifier(w, 6));
        ForkSizeChange.End(w, pc);
        Assert.Equal(own, pc.Size);
    }
}
