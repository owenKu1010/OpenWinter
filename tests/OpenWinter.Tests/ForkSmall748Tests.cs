using OpenWinter.Game.Combat;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using Xunit;
using Scene = OpenWinter.Tests.ForkManeuversTests.Scene;

namespace OpenWinter.Tests;

/// <summary>Requests 748-1, 762, 765, 766.</summary>
public class ForkSmall748Tests
{
    [Fact]
    public void AHoldKeptByConcentrationLetsGoWithIt()
    {
        using var s = new Scene();
        var foe = s.Foe(1, 0);
        var combat = s.W.System<CombatSystem>();
        Assert.True(ForkConcentration.Begin(s.W, s.Pc, "TK", -1, 5));
        Assert.Equal(1, combat.ForceGrapple(s.Pc, foe, 20, "sure;concentration"));
        ForkConcentration.End(s.W, s.Pc);
        Assert.False(combat.ForceRelease(foe));
    }

    [Fact]
    public void ABreathMeetsTheEnergyDice()
    {
        using var s = new Scene();
        s.W.System<EffectSystem>().Apply(ForkEnergyDice.Make(s.W, -2, 0), EffectConstants.Of(s.W).Temporary, s.Pc, 60);
        Assert.Equal(10, ForkEnergyDice.Breath(s.W, s.Pc, 256, 20, 4, 6));
        Assert.Equal(20, ForkEnergyDice.Breath(s.W, s.Pc, 256, 20, 4, 6));   // the effect was used up
    }

    [Fact]
    public void AFalseAuraReadsAsItSays()
    {
        using var s = new Scene();
        var item = s.Make(0);
        Assert.Null(ForkFakeAura.Of(s.W, item));
        item.Locals.Strings[ForkFakeAura.Local] = "none";
        Assert.False(ForkFakeAura.Of(s.W, item)!.Magic);
        item.Locals.Strings[ForkFakeAura.Local] = "6,2";
        Assert.Equal(new ForkFakeAura.Reading(true, 6, 2), ForkFakeAura.Of(s.W, item));
        item.Locals.Ints[ForkFakeAura.DcLocal] = 200;
        item.Locals.Ints[ForkFakeAura.SeenLocal + s.Pc.Id] = 1;
        Assert.False(ForkFakeAura.Study(s.W, s.Pc, item));
    }

    [Fact]
    public void AGuardEndsAtTheFirstSave()   // request 768
    {
        using var s = new Scene();
        s.Pc.Effects.Add(new Effect { Type = NwRules.EffectAcIncrease, UniqueId = 9001, Tag = CreatureRules.AttackOrSaveTag, Ints = { [0] = 3, [1] = NwRules.AcDeflection } });
        s.W.System<CombatSystem>().SavingThrow(s.Pc, NwRules.SaveWill, 10, NwRules.SaveTypeAll, null);
        Assert.DoesNotContain(s.Pc.Effects, e => e.Tag == CreatureRules.AttackOrSaveTag);
    }
}
