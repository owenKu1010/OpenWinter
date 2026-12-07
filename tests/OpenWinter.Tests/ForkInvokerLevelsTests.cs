using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 624 item 1: which classes' levels count as invoker levels comes from fork_invlevels, with PRC8's own rows when it is not there.</summary>
public class ForkInvokerLevelsTests
{
    static Creature Make(World w, params (int Cls, int Level)[] classes)
    {
        var c = new Creature { Race = 6 };
        foreach (var (cls, level) in classes) c.Classes.Add(new CreatureClass { Class = cls, Level = level });
        for (int a = 0; a < 6; a++) c.Abilities[a] = 10;
        w.Register(c);
        c.MaxHitPoints = c.CurrentHitPoints = 20;
        c.RulesInitialised = true;
        return c;
    }

    [DataFact]
    public void WithoutATableThePrc8RowsCountAndWithOneItsRowsDo()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var w = new World(rm);
        var hellfire = Make(w, (162, 3), (184, 2));
        Assert.Equal(5, PrcKnownLearning.InvocationPrestigeLevels(w, hellfire));              // always: Hellfire Warlock and the like
        var trickster = Make(w, (68, 5));
        trickster.Locals.Ints["INV_Caster"] = 2;
        Assert.Equal(0, PrcKnownLearning.InvocationPrestigeLevels(w, trickster));             // chosen by a feat only
        trickster.Feats.Add(18001);
        Assert.Equal(3, PrcKnownLearning.InvocationPrestigeLevels(w, trickster));             // half, rounded up

        var rm2 = new ResMan(TestData.Paths);                                                   // tables are read once for each ResMan
        rm2.AddBaseGame(includeUserOverride: false);
        var source = new MemorySource("r624");
        source.Set(ResKey.Of(PrcKnownLearning.InvokerLevelsTable, ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n   Class Feats Halved\r\n0  394 **** 0\r\n"));
        rm2.AddFirst(source);
        var w2 = new World(rm2);
        Assert.Equal(4, PrcKnownLearning.InvocationPrestigeLevels(w2, Make(w2, (394, 4), (162, 3))));   // the table's row only: 162 is no longer written into the code
    }
}
