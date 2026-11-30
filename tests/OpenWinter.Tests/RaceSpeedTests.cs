using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Net;
using Xunit;

namespace OpenWinter.Tests;

public class RaceSpeedTests
{
    static World Make()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var source = new MemorySource("races with speeds");
        // Row 0 a dwarf, row 1 a human (no value), row 2 a thri-kreen, row 3 a row with a junk value.
        source.Set(ResKey.Of("racialtypes", ResType.TwoDA),
            System.Text.Encoding.ASCII.GetBytes("2DA V2.0\n\n Label ForkSpeed\n0 Dwarf 20\n1 Human ****\n2 Kreen 40\n3 Odd 0\n"));
        rm.AddFirst(source);
        return new World(rm);
    }

    [DataFact]
    public void ARaceMovesAtItsOwnSpeedAgainstAHumansThirty()
    {
        var w = Make();
        Assert.Equal(20f / 30f, CreatureRules.RaceSpeedFactor(w, new Creature { Race = 0 }), 4);
        Assert.Equal(1f, CreatureRules.RaceSpeedFactor(w, new Creature { Race = 1 }));
        Assert.Equal(40f / 30f, CreatureRules.RaceSpeedFactor(w, new Creature { Race = 2 }), 4);
        Assert.Equal(1f, CreatureRules.RaceSpeedFactor(w, new Creature { Race = 3 }));
        Assert.Equal(1f, CreatureRules.RaceSpeedFactor(w, new Creature { Race = 200 }));
    }

    [DataFact]
    public void PnpMonkFastMovementAddsTenFeetEveryThreeLevels()
    {
        var w = Make();
        Assert.Equal(0, CreatureRules.MonkFastMovementFeet(w, new Creature { Race = 1 }));
        foreach (var (level, feet) in new[] { (1, 0), (2, 0), (3, 10), (5, 10), (6, 20), (9, 30), (12, 40), (15, 50), (18, 60), (20, 60) })
        {
            var c = new Creature { Race = 1 };
            c.Classes.Add(new CreatureClass { Class = NwRules.ClassMonk, Level = level });
            Assert.Equal(feet, CreatureRules.MonkFastMovementFeet(w, c));
        }
    }

    [DataFact]
    public void PnpMonkLevelTwentyMovesThreeTimesAHuman()
    {
        var w = Make();
        var c = new Creature { Race = 1 };
        c.Classes.Add(new CreatureClass { Class = NwRules.ClassMonk, Level = 20 });
        Assert.Equal(3f, CreatureRules.RaceSpeedFactor(w, c), 4);
    }

    [DataFact]
    public void MonkFastMovementIsLostWithArmourOrAMediumHeavyLoad()
    {
        var w = Make();
        var loaded = new Creature { Race = 1, LoadStage = 1 };
        loaded.Classes.Add(new CreatureClass { Class = NwRules.ClassMonk, Level = 20 });
        Assert.Equal(0, CreatureRules.MonkFastMovementFeet(w, loaded));
    }

    [DataFact]
    public void PnpBarbarianFastMovementAddsTenFeet()
    {
        var w = Make();
        var c = new Creature { Race = 1 };
        c.Classes.Add(new CreatureClass { Class = NwRules.ClassBarbarian, Level = 1 });
        Assert.Equal(10, CreatureRules.BarbarianFastMovementFeet(w, c));
        Assert.Equal(40f / 30f, CreatureRules.RaceSpeedFactor(w, c), 4);
        c.LoadStage = 2;
        Assert.Equal(0, CreatureRules.BarbarianFastMovementFeet(w, c));
    }

    [DataFact]
    public void ClassicAndUniformModesChangeTheRaceBase()
    {
        var w = Make();
        try
        {
            OpenWinter.Game.Combat.RulesToggles.PnpRaceSpeedMode = 0;
            Assert.Equal(1f, CreatureRules.RaceSpeedFactor(w, new Creature { Race = 0 }));
            var pc = new Creature { Race = 0, Player = new PlayerSession { Connection = LoopbackConnection.CreatePair().Server, Creature = new Creature() } };
            Assert.Equal(4f / 3.5f, CreatureRules.RaceSpeedFactor(w, pc), 4);
            OpenWinter.Game.Combat.RulesToggles.PnpRaceSpeedMode = 2;
            Assert.Equal(1f, CreatureRules.RaceSpeedFactor(w, new Creature { Race = 0 }));
            Assert.Equal(1f, CreatureRules.RaceSpeedFactor(w, new Creature { Race = 2 }));
        }
        finally
        {
            OpenWinter.Game.Combat.RulesToggles.PnpRaceSpeedMode = 1;
        }
    }

    [DataFact]
    public void ClassicRulesKeepEveryRaceAtTheSameSpeed()
    {
        var w = Make();
        w.Module.Locals.Ints[OpenWinter.Game.Skills.SkillSystem.ClassicRulesVariable] = 1;
        Assert.Equal(1f, CreatureRules.RaceSpeedFactor(w, new Creature { Race = 0 }));
        Assert.Equal(1f, CreatureRules.RaceSpeedFactor(w, new Creature { Race = 2 }));
    }
}
