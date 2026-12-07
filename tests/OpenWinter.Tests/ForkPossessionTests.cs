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
    public void ASoulMayLeaveItsHostByAStandardActionOnlyWhenItsPowerAllowsIt()
    {
        var (w, area) = Make();
        var rule = w.System<ForkPossession>();
        var soul = Spawn(w, area, new(5, 5, 0), FactionTable.Hostile);
        var host = Spawn(w, area, new(20, 20, 0), FactionTable.Commoner);
        Assert.Equal(ForkPossession.Done, rule.Begin(soul, host));
        Assert.False(OpenWinter.Game.Requests.PossessionRequests.CanLeave(w, host));       // not allowed: the power did not say so
        OpenWinter.Game.Requests.ClientRequests.Handle(w, host, "possession-leave", "{}");
        Assert.True(ForkPossession.IsPossessed(host));
        soul.Locals.Ints[OpenWinter.Game.Requests.PossessionRequests.LeaveLocal] = 1;
        Assert.True(OpenWinter.Game.Requests.PossessionRequests.CanLeave(w, host));
        OpenWinter.Game.Requests.ClientRequests.Handle(w, host, "possession-leave", "{}");
        Assert.False(ForkPossession.IsPossessed(host));                                      // it left
    }

    [Fact]
    public void AMagicJarPossessorKeepsItsOwnMindScoresInTheHostsBodyAndTheHostsSoulIsInTheJar()
    {
        var (w, area) = Make();
        var rule = w.System<ForkPossession>();
        var wizard = Spawn(w, area, new(5, 5, 0), FactionTable.Hostile);
        var host = Spawn(w, area, new(20, 20, 0), FactionTable.Commoner);
        Array.Fill(wizard.Abilities, 10); Array.Fill(host.Abilities, 10);
        wizard.Abilities[NwRules.AbilityInt] = 18; wizard.Abilities[NwRules.AbilityWis] = 14; wizard.Abilities[NwRules.AbilityCha] = 8; wizard.Abilities[NwRules.AbilityStr] = 6;
        host.Abilities[NwRules.AbilityStr] = 16;
        host.Abilities[NwRules.AbilityInt] = 7;

        Assert.Equal(ForkPossession.Done, rule.Begin(wizard, host));                         // no mark: a plain possession keeps the host's own scores
        Assert.Equal(7, CreatureRules.AbilityScore(w, host, NwRules.AbilityInt));
        Assert.DoesNotContain(ForkPossession.JarLocal, host.Locals.Ints.Keys);
        Assert.True(rule.End(host));

        wizard.Locals.Ints[ForkPossession.MindLocal] = 1;                                    // a magic jar
        Assert.Equal(ForkPossession.Done, rule.Begin(wizard, host));
        Assert.Equal(1, host.Locals.Ints[ForkPossession.JarLocal]);                          // its soul is in the jar
        foreach (int a in new[] { NwRules.AbilityInt, NwRules.AbilityWis, NwRules.AbilityCha })
            Assert.Equal(CreatureRules.AbilityScore(w, wizard, a), CreatureRules.AbilityScore(w, host, a));   // the wizard's mind, race and gear counted...
        Assert.True(CreatureRules.AbilityScore(w, host, NwRules.AbilityInt) >= 18);
        Assert.Equal(16, CreatureRules.AbilityScore(w, host, NwRules.AbilityStr));           // ...in the host's body
        Assert.True(rule.End(host));
        Assert.DoesNotContain(ForkPossession.JarLocal, host.Locals.Ints.Keys);
        Assert.Equal(7, CreatureRules.AbilityScore(w, host, NwRules.AbilityInt));            // the soul is back
    }

    [Fact]
    public void AMagicJarPossessorKeepsItsOwnBaseAttackBonusAndBaseSavesInTheHostsBody()
    {
        var (w, area) = Make();
        var rule = w.System<ForkPossession>();
        var wizard = Spawn(w, area, new(5, 5, 0), FactionTable.Hostile);
        var host = Spawn(w, area, new(20, 20, 0), FactionTable.Commoner);
        wizard.Classes.Add(new CreatureClass { Class = 10, Level = 10 });      // a wizard: low attack bonus, good Will
        host.Classes.Add(new CreatureClass { Class = 4, Level = 10 });         // a fighter: high attack bonus, good Fortitude
        int wizBab = CreatureRules.BaseAttackBonus(w, wizard), hostBab = CreatureRules.BaseAttackBonus(w, host);
        var wizSaves = new[] { 1, 2, 3 }.Select(i => CreatureRules.BaseSave(w, wizard, i)).ToArray();
        var hostSaves = new[] { 1, 2, 3 }.Select(i => CreatureRules.BaseSave(w, host, i)).ToArray();
        Assert.True(hostBab > wizBab);
        Assert.NotEqual(wizSaves, hostSaves);

        wizard.Locals.Ints[ForkPossession.MindLocal] = 1;                        // a magic jar
        Assert.Equal(ForkPossession.Done, rule.Begin(wizard, host));
        Assert.Equal(wizBab, CreatureRules.BaseAttackBonus(w, host));            // the wizard keeps its own...
        Assert.Equal(wizSaves, new[] { 1, 2, 3 }.Select(i => CreatureRules.BaseSave(w, host, i)).ToArray());
        Assert.Equal(CreatureRules.BaseAttackBonus(w, wizard), CreatureRules.BaseAttackBonus(w, host));
        Assert.True(rule.End(host));
        Assert.Equal(hostBab, CreatureRules.BaseAttackBonus(w, host));           // ...and the host gets its own back
        Assert.Equal(hostSaves, new[] { 1, 2, 3 }.Select(i => CreatureRules.BaseSave(w, host, i)).ToArray());

        rule.Begin(wizard, host);                                                // a plain possession (no mark) changes neither
        wizard.Locals.Ints.Remove(ForkPossession.MindLocal);
        Assert.True(rule.End(host));
        Assert.Equal(ForkPossession.Done, rule.Begin(wizard, host));
        Assert.Equal(hostBab, CreatureRules.BaseAttackBonus(w, host));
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
