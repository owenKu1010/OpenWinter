using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 551: deeds by data (fork_deed.2da) and the DEED prerequisite.</summary>
public class ForkDeedTableTests
{
    const string Deeds = """
2DA V2.0

   Deed Event Param Count Party Area Text
0 SCRIPTED Script **** 1 0 1 Rescue_a_captive.
1 EVILKILL KillType evil;tag:fiend 2 0 1 ****
2 FEARED SaveFail fear 1 0 1 ****
3 BIGKILL KillCR 10 1 0 1 ****
4 HOARD HoardValue 500 1 0 1 ****
5 FOUGHT FightType tag:witch 1 0 1 ****
""";

    static (ModuleTransitionTests.Fixture F, World W, Creature Pc) Setup()
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Deedy");
        var w = f.Server.World;
        var src = new MemorySource("deeds551");
        src.Set(ResKey.Of(ForkDeedTable.Table, ResType.TwoDA), Encoding.UTF8.GetBytes(Deeds));
        w.Resources.AddFirst(src); w.Resources.ClearCaches();
        return (f, w, session.Creature!);
    }

    static Creature Monster(World w, string tag, int goodEvil, float cr)
    {
        var m = w.Creatures.FromTemplate(new GffStruct());
        m.Tag = tag; m.GoodEvil = goodEvil; m.ChallengeRating = cr;
        w.Register(m);
        return m;
    }

    [DataFact]
    public void DeedsAreKeptByTheirEventsAndTheirCounts()
    {
        var (f, w, pc) = Setup(); using var fx = f;
        Assert.False(ForkDeedTable.Has(w, pc, "SCRIPTED"));
        Assert.True(ForkDeedTable.Mark(w, pc, "scripted"));
        Assert.True(ForkDeedTable.Has(w, pc, "SCRIPTED"));
        Assert.False(ForkDeedTable.Mark(w, pc, "NOSUCH"));

        ForkDeedTable.Killed(w, Monster(w, "fiend_1", 0, 3), pc);
        Assert.False(ForkDeedTable.Has(w, pc, "EVILKILL"));          // twice
        ForkDeedTable.Killed(w, Monster(w, "good_one", 100, 3), pc);   // not evil, not a fiend
        ForkDeedTable.Killed(w, Monster(w, "fiend_2", 0, 3), pc);
        Assert.True(ForkDeedTable.Has(w, pc, "EVILKILL"));

        Assert.False(ForkDeedTable.Has(w, pc, "BIGKILL"));
        ForkDeedTable.Killed(w, Monster(w, "ogre", 50, 9), pc);
        Assert.False(ForkDeedTable.Has(w, pc, "BIGKILL"));
        ForkDeedTable.Killed(w, Monster(w, "dragon", 50, 12), pc);
        Assert.True(ForkDeedTable.Has(w, pc, "BIGKILL"));

        ForkDeedTable.SaveFailed(w, pc, NwRules.SaveTypePoison);
        Assert.False(ForkDeedTable.Has(w, pc, "FEARED"));
        ForkDeedTable.SaveFailed(w, pc, NwRules.SaveTypeFear);
        Assert.True(ForkDeedTable.Has(w, pc, "FEARED"));

        ForkDeedTable.Fought(w, Monster(w, "bystander", 50, 1), pc);
        Assert.False(ForkDeedTable.Has(w, pc, "FOUGHT"));
        ForkDeedTable.Fought(w, pc, Monster(w, "witch_hunter_foe", 50, 1));   // a witch hurts the player
        Assert.True(ForkDeedTable.Has(w, pc, "FOUGHT"));

        pc.Gold = 100;
        Assert.False(ForkDeedTable.Has(w, pc, "HOARD"));
        pc.Gold = 600;
        Assert.True(ForkDeedTable.Has(w, pc, "HOARD"));
    }
}
