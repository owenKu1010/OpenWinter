using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 767 items 1, 2: what a template asks for, and a Hit Die that changes only the racial ones.</summary>
public class ForkTemplateReq767RaceTests
{
    [DataFact]
    public void RequirementsAndHitDice()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Req");
        var w = f.Server.World;
        var src = new MemorySource("template req 767");
        src.Set(ResKey.Of(ForkTemplates.Table, ResType.TwoDA), System.Text.Encoding.UTF8.GetBytes(
            "2DA V2.0\n\n  Label LA Kind Req HitDie HitDieRacial\n0 Smart 0 2 int:99 **** ****\n1 Either 0 2 wis|cha:3 **** ****\n2 Deadly 0 2 **** 12 ****\n3 Sandy 0 2 **** 6 1\n\n"));
        w.Resources.AddFirst(src);
        w.Resources.ClearCaches();
        var pc = session.Creature!;
        CreatureRules.EnsureInit(w, pc);
        Assert.Equal(ForkTemplates.NotMet, ForkTemplates.CanTake(w, pc, "Smart"));
        Assert.Equal(ForkTemplates.Done, ForkTemplates.CanTake(w, pc, "Either"));

        int hp = pc.BaseHitPoints;
        Assert.Equal(ForkTemplates.Done, ForkTemplates.Apply(w, pc, "Sandy"));     // class levels only: nothing changes
        Assert.Equal(hp, pc.BaseHitPoints);
        Assert.Equal(0, ForkTemplates.HitDieOver(w, pc, pc.Classes[0].Class));
        Assert.Equal(ForkTemplates.Done, ForkTemplates.Apply(w, pc, "Deadly"));
        Assert.True(pc.BaseHitPoints >= hp);
        Assert.Equal(12, ForkTemplates.HitDieOver(w, pc, pc.Classes[0].Class));
        ForkTemplates.Remove(w, pc, "Deadly");
        Assert.Equal(hp, pc.BaseHitPoints);
    }
}
