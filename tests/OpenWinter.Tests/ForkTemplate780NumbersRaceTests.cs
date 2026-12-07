using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 780 (4): template numbers with conditions.</summary>
public class ForkTemplate780NumbersRaceTests
{
    static (ModuleTransitionTests.Fixture F, World W, Creature Pc) Setup(string table)
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Numbers");
        var w = f.Server.World;
        var src = new MemorySource("template numbers 780");
        src.Set(ResKey.Of(ForkTemplates.Table, ResType.TwoDA), System.Text.Encoding.UTF8.GetBytes("2DA V2.0\n\n" + table));
        w.Resources.AddFirst(src);
        w.Resources.ClearCaches();
        var pc = session.Creature!;
        CreatureRules.EnsureInit(w, pc);
        return (f, w, pc);
    }

    [DataFact]
    public void AbilityModifiersNeedAScoreAndEnhancementBonusesGoWithTheTemplate()
    {
        var (f, w, pc) = Setup("  Label LA Kind Int AbilityNeed AbilityEnh SRPerCR SR\n0 Odd 0 2 2 Int:3 Con:10 1 13\n\n");
        using var _ = f;
        pc.Abilities[NwRules.AbilityInt] = 2;
        pc.ChallengeRating = 4;
        int intel = CreatureRules.AbilityScore(w, pc, NwRules.AbilityInt), con = CreatureRules.AbilityScore(w, pc, NwRules.AbilityCon);

        Assert.Equal(ForkTemplates.Done, ForkTemplates.Apply(w, pc, "Odd"));
        Assert.Equal(intel, CreatureRules.AbilityScore(w, pc, NwRules.AbilityInt));          // its own score is under 3
        Assert.Equal(con + 10, CreatureRules.AbilityScore(w, pc, NwRules.AbilityCon));
        var k = EffectConstants.Of(w);
        Assert.Contains(pc.Effects, e => e.Type == k["EFFECT_TYPE_SPELL_RESISTANCE_INCREASE"] && e.Ints[0] == 17);

        ForkTemplates.Remove(w, pc, "Odd");
        Assert.Equal(con, CreatureRules.AbilityScore(w, pc, NwRules.AbilityCon));
    }

    [DataFact]
    public void SpeedForOneWayFlightCapAndShortOrders()
    {
        var (f, w, pc) = Setup("  Label LA Kind SpeedAdd SpeedAddOne FlySpeedMul FlyMax GrabBonus\n0 Fast 0 2 10 1 200 120 4\n\n");
        using var _ = f;
        Assert.Equal(ForkTemplates.Done, ForkTemplates.Apply(w, pc, "Fast"));
        ForkTemplates.Sync(w, pc);
        Assert.Equal(10, ForkTemplates.SpeedAdd(pc));
        Assert.Equal(0, ForkTemplates.SpeedAdd(pc, flying: true));
        Assert.Equal(120, ForkTemplates.FlySpeedMul(pc, 80));
        Assert.Equal(60, ForkTemplates.FlySpeedMul(pc, 30));
        Assert.Equal(150, ForkTemplates.FlySpeedMul(pc, 150));      // a faster speed of its own stays
        Assert.Equal(4, pc.Locals.Ints[ForkTemplates.GrabBonusLocal]);
    }
}
