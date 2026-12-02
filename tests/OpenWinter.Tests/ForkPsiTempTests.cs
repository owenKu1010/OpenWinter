using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>接口 215: temporary power points that are spent first, don't stack by tag and go when their time is up.</summary>
public class ForkPsiTempTests
{
    const int Psion = 4;

    static (World W, Creature Pc) Make()
    {
        var rm = ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm"));
        var source = new MemorySource("psi temp");
        void Table(string name, string text) => source.Set(ResKey.Of(name, ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\n\n" + text));
        Table("fork_psionics", $" Class Book Powers Ability\n0 {Psion} t_book t_powers INT\n");
        Table("t_book", " PowersKnown MaxPowerLevel PowerPoints\n0 3 1 2\n1 5 1 6\n");
        Table("t_powers", " Label Level FeatID RealSpellID\n0 feedback 1 100 102\n");
        rm.AddFirst(source);
        var w = new World(rm);
        w.Register(w.Module);
        var area = new OpenWinter.Game.Areas.AreaLoader(w).Load("m0q1b");
        w.Areas.Add(area);
        var pc = new Creature { RulesInitialised = true, CurrentHitPoints = 30, MaxHitPoints = 30, BaseHitPoints = 30, Race = 6 };
        for (int i = 0; i < 6; i++) pc.Abilities[i] = 10;
        pc.Classes.Add(new CreatureClass { Class = Psion, Level = 2 });
        w.AddToArea(pc, area, new(30, 15, 0), 0, exact: true, enterEvent: false);
        return (w, pc);
    }

    [DataFact]
    public void TemporaryPointsAreSpentFirstAndGoWhenTheirTimeIsUp()
    {
        var (w, pc) = Make();
        int plain = ForkPsionics.PointsLeft(w, pc);
        Assert.True(plain > 0);
        Assert.True(ForkPsiTemp.Give(w, pc, 5, 600, "feed"));
        Assert.Equal(plain + 5, ForkPsionics.PointsLeft(w, pc));
        Assert.False(ForkPsiTemp.Give(w, pc, 3, 600, "feed"));          // smaller: lost
        Assert.True(ForkPsiTemp.Give(w, pc, 4, 60, "other"));           // another tag stacks
        Assert.Equal(plain + 9, ForkPsionics.PointsLeft(w, pc));
        Assert.True(ForkPsionics.Spend(w, pc, 6));                       // the 4 that go soonest, then 2 of the 5
        Assert.Equal(3, ForkPsiTemp.Left(w, pc));
        Assert.Equal(plain + 3, ForkPsionics.PointsLeft(w, pc));
        Assert.True(ForkPsiTemp.Give(w, pc, 3, 600, "feed"));            // as large as what is left: replaces
        Assert.Single(pc.Effects);
        for (int i = 0; i < 602; i++) w.Step(1f);
        Assert.Equal(0, ForkPsiTemp.Left(w, pc));
        Assert.Equal(plain, ForkPsionics.PointsLeft(w, pc));
    }

    [DataFact]
    public void ClassicGiftsGoInAndOutOfThePrcPool()
    {
        var (w, pc) = Make();
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        pc.Locals.Ints[ForkPsiTemp.PrcPool] = 10;
        Assert.True(ForkPsiTemp.Give(w, pc, 6, 0, "feed"));
        Assert.Equal(16, pc.Locals.Ints[ForkPsiTemp.PrcPool]);
        pc.Locals.Ints[ForkPsiTemp.PrcPool] = 12;                        // PRC spent 4: from the gift first
        var fx = w.System<EffectSystem>();
        fx.Remove(pc, pc.Effects.Single());
        Assert.Equal(10, pc.Locals.Ints[ForkPsiTemp.PrcPool]);           // the 2 left go
    }
}
