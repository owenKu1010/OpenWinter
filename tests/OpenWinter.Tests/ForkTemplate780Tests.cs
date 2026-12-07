using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Skills;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 780: auras held back and the other template effects of groups 7 and 8.</summary>
public class ForkTemplate780Tests
{
    [DataFact]
    public void AnAuraSparesItsKindAndTheImmuneAndHoldingItBackCostsStrength()
    {
        using var s = new ForkManeuversTests.Scene(false);
        var source = new MemorySource("aura 780");
        source.Set(ResKey.Of(ForkAuraTable.Table, ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(
            "2DA V2.0\r\n\r\n  Label Local Radius Target Effect Param Period Suppress SuppressCost\r\n0 Entropy OW_TEST_AURA 10 notkind;notimmune negative 1 round 1 Str:1\r\n"));
        s.W.Resources.AddFirst(source);
        s.W.Resources.ClearCaches();
        var auras = s.W.System<ForkAuraTable>();
        var other = s.Spawn(1, 0);
        s.Pc.Locals.Ints["OW_TEST_AURA"] = 1;
        string[] words = ["notkind", "notimmune"];
        Assert.True(auras.Qualifies(s.Pc, other, words, 0, "negative"));
        other.Locals.Ints["OW_TEST_AURA"] = 1;
        Assert.False(auras.Qualifies(s.Pc, other, words, 0, "negative"));

        var table = s.W.Resources.TwoDA(ForkAuraTable.Table);
        Assert.False(auras.Suppressed(table, 0, s.Pc));
        Assert.True(auras.SetSuppressed(s.Pc, "entropy", true));
        Assert.True(auras.Suppressed(table, 0, s.Pc));
        var k = EffectConstants.Of(s.W);
        int Damage() => s.Pc.Effects.Count(e => e.Type == k["EFFECT_TYPE_ABILITY_DECREASE"] && e.Ints[0] == 0);
        int before = Damage();
        for (int i = 0; i < 70; i++) s.F.Server.Tick(1f);
        Assert.Equal(before + 1, Damage());
        Assert.True(auras.SetSuppressed(s.Pc, "Entropy", false));
        Assert.False(auras.Suppressed(table, 0, s.Pc));
    }

    [DataFact]
    public void DrinkingIsCappedByTheHourAndSomeEffectsOutlastARest()
    {
        using var s = new ForkManeuversTests.Scene(false);
        CreatureRules.EnsureInit(s.W, s.Pc);
        int most = Math.Max(0, CreatureRules.AbilityModifier(s.W, s.Pc, NwRules.AbilityCon));
        Assert.Equal(most, ForkTemplateVampire.TakeFromHour(s.W, s.Pc, 100));
        Assert.Equal(0, ForkTemplateVampire.TakeFromHour(s.W, s.Pc, 100));
        s.W.Clock.AddHours(1);
        Assert.Equal(most, ForkTemplateVampire.TakeFromHour(s.W, s.Pc, 100));

        var k = EffectConstants.Of(s.W);
        var effects = s.W.System<EffectSystem>();
        foreach (string tag in new[] { CreatureRules.KeepThroughRestTag + "_curse", "gone" })
            effects.Apply(new Effect { Type = k["EFFECT_TYPE_AC_DECREASE"], SubType = k["SUBTYPE_MAGICAL"], SpellId = -1, Tag = tag }, k.Permanent, s.Pc, 0);
        CreatureRules.Rest(s.W, s.Pc);
        Assert.Contains(s.Pc.Effects, e => e.Tag.StartsWith(CreatureRules.KeepThroughRestTag));
        Assert.DoesNotContain(s.Pc.Effects, e => e.Tag == "gone");
    }

    [DataFact]
    public void AWatcherKnowsHowItsWardFaresAndADeadSoulGuardsItself()
    {
        using var s = new ForkManeuversTests.Scene(false);
        var watch = s.W.System<ForkWatchOver>();
        var ward = s.Spawn(1, 0);
        Assert.Equal(-1, watch.Look(s.Pc));
        s.Pc.Locals.Objects[ForkWatchOver.Local] = ward.Id;
        Assert.Equal(ForkWatchOver.Whole, watch.Look(s.Pc));
        ward.CurrentHitPoints -= 5;
        Assert.Equal(ForkWatchOver.Wounded, watch.Look(s.Pc));
        ward.CurrentHitPoints = 0;
        Assert.NotEqual(ForkWatchOver.Wounded, watch.Look(s.Pc));

        Assert.Equal(0, ForkIncarnum.SoulDefenseMost(s.Pc));
        s.Pc.Locals.Ints[ForkIncarnum.SoulDefenseLocal] = 1;
        int most = 1 + s.Pc.TotalLevel / 6;
        Assert.Equal(most, ForkIncarnum.SoulDefenseMost(s.Pc));
        s.Pc.Locals.Ints[ForkIncarnum.OtherPrefix + ForkIncarnum.SoulDefense] = 9;
        Assert.Equal(most, ForkIncarnum.SoulDefensePoints(s.Pc));
    }
}
