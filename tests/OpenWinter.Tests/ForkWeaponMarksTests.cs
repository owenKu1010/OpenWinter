using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Weapon marks (requests 563 items 4 to 7, 564 item 9, 565 item 4): the small rules that need no module.</summary>
public class ForkWeaponMarksTests
{
    sealed class Fixed(int value) : IDice { public int Roll(int sides) => Math.Min(value, sides); }

    [Fact]
    public void ARollTextIsDiceOrAFlatNumberAndBadTextIsNothing()
    {
        Assert.Equal(3, ForkWeaponMarks.Roll("1d6", new Fixed(3)));
        Assert.Equal(7, ForkWeaponMarks.Roll("2d4+1", new Fixed(3)));
        Assert.Equal(0, ForkWeaponMarks.Roll("2d4-9", new Fixed(1)));
        Assert.Equal(4, ForkWeaponMarks.Roll("4", new Fixed(1)));
        Assert.Equal(0, ForkWeaponMarks.Roll("lots", new Fixed(1)));
    }

    [Fact]
    public void PsionicIsABypassTraitAReductionCanNameAndOnlyAPsionicBlowOvercomesIt()
    {
        var bypass = ReductionBypass.Parse("psionic")!;
        Assert.False(bypass.OvercomeBy(BlowTraits.Magic));
        Assert.True(bypass.OvercomeBy(BlowTraits.Psionic | BlowTraits.Magic));
        Assert.True(ReductionBypass.Parse("magic|psionic")!.OvercomeBy(BlowTraits.Psionic));
    }

    [Fact]
    public void AnItemMarkedMagicOrPsionicSaysSo()
    {
        var item = new Item { BaseItem = 1 };
        Assert.False(ForkWeaponMarks.Magic(item));
        item.Locals.Ints[ForkWeaponMarks.MagicLocal] = 1;
        item.Locals.Ints[ForkWeaponMarks.PsionicLocal] = 1;
        Assert.True(ForkWeaponMarks.Magic(item));
        Assert.True(ForkWeaponMarks.Psionic(item));
        Assert.False(ForkWeaponMarks.Magic(null));
    }

    [Fact]
    public void ExtraMoveAndStandardActionsAreSpentAfterTheRoundsOwnAndClearedAtItsEnd()
    {
        var w = new World(new OpenWinter.Aurora.Resources.ResMan(TestData.Paths));
        var c = w.Creatures.FromTemplate(new OpenWinter.Aurora.Formats.GffStruct());
        TurnEconomy.Note(w, c, TurnEconomy.Move);
        Assert.True(TurnEconomy.Used(c, TurnEconomy.Move));
        c.Locals.Ints[TurnEconomy.ExtraMove] = 1;
        Assert.Null(TurnEconomy.Check(w, c, TurnEconomy.Move, pnp: true));
        TurnEconomy.Note(w, c, TurnEconomy.Move);
        Assert.False(c.Locals.Ints.ContainsKey(TurnEconomy.ExtraMove));
        Assert.Equal(1, c.Locals.Ints.GetValueOrDefault(TurnEconomy.ExtraMoveUsed));
        Assert.False(c.Locals.Ints.ContainsKey(TurnEconomy.ExtraSwiftUsed));   // a spent extra move is not a spent extra swift
        TurnEconomy.Note(w, c, TurnEconomy.Standard);
        c.Locals.Ints[TurnEconomy.ExtraStandard] = 1;
        TurnEconomy.Note(w, c, TurnEconomy.Standard);
        Assert.Equal(1, c.Locals.Ints.GetValueOrDefault(TurnEconomy.ExtraStandardUsed));
        Assert.False(c.Locals.Ints.ContainsKey(TurnEconomy.ExtraSwiftUsed));
        TurnEconomy.NewRound(c);
        Assert.False(TurnEconomy.Used(c, TurnEconomy.Move));
        Assert.False(c.Locals.Ints.ContainsKey(TurnEconomy.ExtraMoveUsed));
        Assert.False(c.Locals.Ints.ContainsKey(TurnEconomy.ExtraStandardUsed));
    }
}

public class ForkDonningTests
{
    [Fact]
    public void ArmourWithNoTableTakesTheMediumAndHeavyTimeAndAHastyOneIsOneLessAcAndOneMoreCheck()
    {
        var w = new World(new OpenWinter.Aurora.Resources.ResMan(TestData.Paths));
        var armour = new Item { BaseItem = 16 };
        Assert.Equal(40, ForkDonning.Rounds(w, armour, hasty: false));
        Assert.Equal(10, ForkDonning.Rounds(w, armour, hasty: true));
        Assert.False(ForkDonning.Hasty(armour));
        Assert.Equal(0, ForkDonning.CheckAdd(w, armour));
        armour.Locals.Ints[ForkDonning.HastyMark] = 1;
        Assert.True(ForkDonning.Hasty(armour));
        Assert.Equal(1, ForkDonning.CheckAdd(w, armour));
    }

    [Fact]
    public void RemovalAndHelpFollowTheBooksTable()
    {
        var w = new World(new OpenWinter.Aurora.Resources.ResMan(TestData.Paths));
        var armour = new Item { BaseItem = 16 };
        Assert.True(ForkDonning.NeedsHelp(w, armour));                     // no table: not light, so it needs help
        Assert.Equal(10, ForkDonning.RemoveRounds(w, armour, () => 1));   // not said heavy: a minute
        Assert.Equal(PnpRule.ArmourDonning, (PnpRule)66);
    }

    [Fact]
    public void ACreatureWithoutAPlayerPutsArmourOnAtOnce()
    {
        var w = new World(new OpenWinter.Aurora.Resources.ResMan(TestData.Paths));
        var c = new Creature();
        var armour = new Item { BaseItem = 16 };
        Assert.False(ForkDonning.Begin(w, null!, c, armour, 1));
        Assert.False(ForkDonning.BeginRemoval(w, null!, c, armour));
    }
}

public class ForkDamageTypeMarkTests
{
    [Fact]
    public void ADamageTypeMarkSetsThePhysicalTypeOfAWeapon()
    {
        var w = new World(new OpenWinter.Aurora.Resources.ResMan(TestData.Paths));
        var item = new Item { BaseItem = 1 };
        Assert.Equal(0, ForkWeaponMarks.ForcedPhysicalType(w, item));
        item.Locals.Ints[ForkWeaponMarks.DamageTypeLocal] = 1;
        Assert.Equal(CombatK.DamageBludgeoning, ForkWeaponMarks.ForcedPhysicalType(w, item));
    }
}
