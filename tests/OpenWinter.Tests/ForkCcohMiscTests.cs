using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>The small Customize Character requests (request 459, second batch).</summary>
public class ForkCcohMiscTests
{
    [DataFact]
    public void ADeityEffectsAndSheathAreSetOnTheOwnCreatureOnly()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (s1, _) = f.Join("Mine");
        var (s2, _) = f.Join("Other");
        var w = f.Server.World; var a = s1.Creature!; var b = s2.Creature!;

        // a lasting visual effect (Type_FD D): the others only flash and are not kept on the creature
        var table = w.Resources.TwoDA("visualeffects");
        var lasting = Enumerable.Range(1, table.RowCount - 1).Where(r => table.Get(r, "Type_FD") == "D").Take(2).ToList();
        Assert.Equal(2, lasting.Count);
        int one = lasting[0], two = lasting[1];

        Assert.True(ForkCcohMisc.SetDeity(w, a, a, "Pelor"));
        Assert.Equal("Pelor", a.Deity);
        Assert.False(ForkCcohMisc.SetDeity(w, a, b, "Pelor"));                              // somebody else's creature
        Assert.False(ForkCcohMisc.SetDeity(w, a, a, new string('x', 65)));

        Assert.Equal(1, ForkCcohMisc.ToggleVfx(w, a, a, one, false));
        Assert.Equal([one], ForkCcohMisc.Vfx(a));
        Assert.Equal(0, ForkCcohMisc.ToggleVfx(w, a, a, one, false));                       // again: it comes off
        Assert.Empty(ForkCcohMisc.Vfx(a));
        ForkCcohMisc.ToggleVfx(w, a, a, one, true); ForkCcohMisc.ToggleVfx(w, a, a, two, false);
        Assert.Equal(2, ForkCcohMisc.ClearVfx(w, a, a));
        Assert.Equal(-1, ForkCcohMisc.ToggleVfx(w, a, b, one, false));

        Assert.True(ForkCcohMisc.SetScabbard(w, a, a, 1, new(5, 6, 7, 8), false));
        Assert.Equal(new ForkCcohMisc.Scabbard(5, 6, 7, 8), ForkCcohMisc.ScabbardOf(a, 1));
        Assert.True(ForkCcohMisc.SetScabbard(w, a, a, 1, default, true));
        Assert.Null(ForkCcohMisc.ScabbardOf(a, 1));

        Assert.False(ForkCcohMisc.AutoIdentify(w, a));
        ForkCcohMisc.SetAutoIdentify(a, true);
        Assert.True(ForkCcohMisc.AutoIdentify(w, a));
        Assert.False(ForkCcohMisc.AutoIdentify(w, b));
    }
}
