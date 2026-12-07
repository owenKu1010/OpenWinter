using OpenWinter.Client.Preferences;
using OpenWinter.Game;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>The rules page's presets (<see cref="RulesPreset"/>) and the direction of its switches (<see cref="RuleKinds"/>).</summary>
public class RulesPresetTests
{
    [Fact]
    public void APresetCarriesTheChoicesToAnotherPlayer()
    {
        var mine = new GameSettings();
        var g = mine.Gameplay;
        (g.PnpOff, g.PnpOff2, g.PnpOff3) = World.PnpWith3(0, 0, 0, PnpRule.MassiveDamage, leftOut: false);
        (g.PnpOff, g.PnpOff2, g.PnpOff3) = World.PnpWith3(g.PnpOff, g.PnpOff2, g.PnpOff3, PnpRule.PlaneTraits, leftOut: true);
        g.PnpPowerAttack = true;
        g.ChoosePrcSwitch("PRC_BIOWARE_HEAL", 1);
        mine.Convenience.UnlimitedCantrips = true;
        mine.Interface.LooseManeuverRecovery = true;

        var theirs = new GameSettings();
        Assert.True(RulesPreset.Read(RulesPreset.Write(mine), theirs));
        var t = theirs.Gameplay;
        Assert.False(World.PnpLeftOut(t.PnpOff, t.PnpOff2, PnpRule.MassiveDamage, t.PnpOff3));
        Assert.True(World.PnpLeftOut(t.PnpOff, t.PnpOff2, PnpRule.PlaneTraits, t.PnpOff3));
        Assert.True(t.PnpPowerAttack);
        Assert.Equal(1, t.PrcSwitchChoices()["PRC_BIOWARE_HEAL"]);
        Assert.True(theirs.Convenience.UnlimitedCantrips);
        Assert.True(theirs.Interface.LooseManeuverRecovery);
    }

    [Fact]
    public void AnOlderPresetLeavesWhatItDoesNotName()
    {
        var s = new GameSettings();
        s.Gameplay.PnpOff3 = 4;
        s.Convenience.FiveESpellPrep = true;
        Assert.True(RulesPreset.Read("""{"format":"openwinter-ruleset","version":1,"powerAttack":true,"pnpOff":1}""", s));
        Assert.True(s.Gameplay.PnpPowerAttack);
        Assert.Equal(1, s.Gameplay.PnpOff);
        Assert.Equal(4, s.Gameplay.PnpOff3);
        Assert.True(s.Convenience.FiveESpellPrep);
    }

    [Theory]
    [InlineData("")]
    [InlineData("hello")]
    [InlineData("[1,2]")]
    [InlineData("""{"format":"something else","powerAttack":true}""")]
    public void OtherTextChangesNothing(string text)
    {
        var s = new GameSettings();
        Assert.False(RulesPreset.Read(text, s));
        Assert.False(s.Gameplay.PnpPowerAttack);
    }

    [Fact]
    public void EveryTurnedRuleIsAShownOnOffSwitch()
    {
        foreach (var name in RuleKinds.TurnedNames)
        {
            var e = PrcSwitchCatalog.Find(name);
            Assert.True(e is { Shown: true, IsToggle: true }, name);
            Assert.Equal(RuleKind.Pnp, RuleKinds.Of(e!));
            Assert.Equal(1, RuleKinds.Shown(e!, 0));
            Assert.Equal(0, RuleKinds.Shown(e!, RuleKinds.Shown(e!, 0)));
        }
    }
}
