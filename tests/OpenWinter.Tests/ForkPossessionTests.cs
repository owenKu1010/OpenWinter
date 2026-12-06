using System.Numerics;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.WorldObjects;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Players;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Skills;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 98: one creature's soul in another's body (magic jar, a ghost's malevolence) and exorcism.</summary>
public class ForkPossessionTests
{
    static (World W, Area Area) Make()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame();
        var w = new World(rm);
        w.Register(w.Module);
        var area = new Area { ResRef = "possess", Tag = "possess", Width = 4, Height = 4 };
        w.Register(area);
        w.Areas.Add(area);
        float s = 4 * Area.TileSize;
        area.Walkmesh.Add(new(0, 0, 0), new(s, 0, 0), new(s, s, 0), 4, true);
        area.Walkmesh.Add(new(0, 0, 0), new(s, s, 0), new(0, s, 0), 4, true);
        return (w, area);
    }

    static Creature Spawn(World w, Area area, Vector3 at, int faction)
    {
        var c = w.Creatures.FromTemplate(new GffStruct());
        c.AppearanceType = 6;
        c.Faction = faction;
        w.Register(c);
        w.AddToArea(c, area, at, 0);
        return c;
    }

    [Fact]
    public void AGhostTakesACreatureOverToItsSideAndGivesItBack()
    {
        var (w, area) = Make();
        var rule = w.System<ForkPossession>();
        var ghost = Spawn(w, area, new(5, 5, 0), FactionTable.Hostile);
        var host = Spawn(w, area, new(20, 20, 0), FactionTable.Commoner);

        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        Assert.Equal(ForkPossession.Classic, rule.Begin(ghost, host));
        w.Module.Locals.Ints.Remove(SkillSystem.ClassicRulesVariable);
        Assert.Equal(ForkPossession.BadPair, rule.Begin(ghost, ghost));

        Assert.Equal(ForkPossession.Done, rule.Begin(ghost, host));
        Assert.Same(ghost, ForkPossession.Possessor(w, host));
        Assert.Same(host, ForkPossession.Host(w, ghost));
        Assert.Equal(FactionTable.Hostile, host.Faction);
        Assert.Contains(ghost.Effects, e => e.Tag == ForkPossession.BodyTag);
        Assert.Equal(ForkPossession.BadPair, rule.Begin(ghost, host));

        // Still holds while both live and nothing ends it.
        rule.Step(1f);
        Assert.True(ForkPossession.IsPossessed(host));

        // Exorcised: back to its own side, the ghost comes out beside it and can't come back for a day.
        Assert.True(rule.End(host, 24));
        Assert.False(ForkPossession.IsPossessed(host));
        Assert.False(ForkPossession.IsPossessing(ghost));
        Assert.Equal(FactionTable.Commoner, host.Faction);
        Assert.DoesNotContain(ghost.Effects, e => e.Tag == ForkPossession.BodyTag);
        Assert.Equal(ForkPossession.Barred, rule.Begin(ghost, host));
        Assert.False(rule.End(host));

        rule.Bar(host, ghost, 0);
        Assert.Equal(ForkPossession.Done, rule.Begin(ghost, host));
        host.IsDead = true;
        rule.Step(1f);
        Assert.False(ForkPossession.IsPossessing(ghost));
    }

    [Fact]
    public void AHostWithABonusAgainstPossessionGetsARoundlySaveToThrowItOut()
    {
        var (w, area) = Make();
        var rule = w.System<ForkPossession>();
        var ghost = Spawn(w, area, new(5, 5, 0), FactionTable.Hostile);
        var other = Spawn(w, area, new(6, 6, 0), FactionTable.Hostile);
        var plain = Spawn(w, area, new(8, 8, 0), FactionTable.Commoner);
        var host = Spawn(w, area, new(12, 12, 0), FactionTable.Commoner);
        Assert.Equal(ForkPossession.Done, rule.Begin(ghost, plain, leaves: false));
        Assert.Equal(ForkPossession.Done, rule.Begin(other, host, leaves: false));
        plain.Locals.Ints[ForkPossession.DcLocal] = 20;                                      // no bonus: no save to break free
        host.Locals.Ints[ForkPossession.DcLocal] = 20;
        host.Locals.Ints[CreatureRules.PossessionSaveLocal] = 1000;                          // the feat, in effect
        for (int i = 0; i < 30 && ForkPossession.IsPossessed(host); i++) w.Step(6.5f);
        Assert.False(ForkPossession.IsPossessed(host));
        Assert.True(ForkPossession.IsPossessed(plain));
    }

    [Fact]
    public void ItHangsOnItsEffectAndAWillSaveKeepsItOut()
    {
        var (w, area) = Make();
        var rule = w.System<ForkPossession>();
        var ghost = Spawn(w, area, new(5, 5, 0), FactionTable.Hostile);
        var host = Spawn(w, area, new(8, 8, 0), FactionTable.Commoner);

        // The effect it hangs on is not there: the next look ends it.
        Assert.Equal(ForkPossession.Done, rule.Begin(ghost, host, tag: "OW_TEST_JAR", leaves: false));
        rule.Step(1f);
        Assert.False(ForkPossession.IsPossessed(host));
        Assert.Equal(FactionTable.Commoner, host.Faction);

        // A strong will throws it off and bars that ghost (a natural 1 still fails, so try again).
        host.Locals.Ints[CreatureRules.PossessionSaveLocal] = 1000;
        Assert.Equal(1000, CreatureRules.ForkPossessionBonus(w, host));
        int result = 0;
        for (int i = 0; i < 20 && result != ForkPossession.Resisted; i++)
        {
            result = rule.Begin(ghost, host, dc: 30, barHours: 24);
            if (result == ForkPossession.Done) rule.End(host);
        }
        Assert.Equal(ForkPossession.Resisted, result);
        Assert.True(rule.IsBarred(host, ghost));
        var other = Spawn(w, area, new(10, 10, 0), FactionTable.Hostile);
        Assert.False(rule.IsBarred(host, other));
        rule.Bar(host, null, 1);
        Assert.True(rule.IsBarred(host, other));
    }
}
