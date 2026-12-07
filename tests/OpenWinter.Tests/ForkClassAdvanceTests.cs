using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 693: a class that raises an earlier class's features.</summary>
public class ForkClassAdvanceTests
{
    [DataFact]
    public void TheHistoryGivesTheLevelsAndLosingItTakesThemBack()
    {
        var c = new Creature();
        c.Classes.Add(new CreatureClass { Class = 8, Level = 5 });
        c.Classes.Add(new CreatureClass { Class = 200, Level = 2 });
        var history = c.Template.GetList("LvlStatList");
        c.Template.SetList("LvlStatList", history);
        history.Add(new GffStruct().SetWord(ForkClassAdvance.Field, 8));
        history.Add(new GffStruct().SetWord(ForkClassAdvance.Field, 4));       // a class it doesn't have
        Assert.Equal(5, CreatureRules.ClassLevel(c, 8));
        Assert.Equal(6, CreatureRules.EffectiveClassLevel(c, 8));
        Assert.Equal(0, CreatureRules.EffectiveClassLevel(c, 4));
        history.Clear();
        ForkClassAdvance.Forget(c);
        Assert.Equal(5, CreatureRules.EffectiveClassLevel(c, 8));
    }

    [DataFact]
    public void OnlyTheListedLevelsRaise()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Champion");
        var w = f.Server.World;
        ForkBeholderTests.Table(w, "classes", "  Label ForkClassAdvance\n0 a ****\n1 b 2,3\n");
        Assert.False(ForkClassAdvance.Raises(w, 1, 1));
        Assert.True(ForkClassAdvance.Raises(w, 1, 3));
        Assert.False(ForkClassAdvance.Raises(w, 0, 2));
    }
}
