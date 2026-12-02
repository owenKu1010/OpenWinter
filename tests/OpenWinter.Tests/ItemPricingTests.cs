using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 132: the market price of item properties by the 3.5 DMG (pp.282–285).</summary>
public class ItemPricingTests
{
    const int Longsword = 1, Arrow = 20, Armor = 16, Potion = 49, Ring = 52, Scroll = 75, Cloak = 80, Wand = 46;
    const int IpAbility = 0, IpAc = 1, IpEnhancement = 6, IpCastSpell = 15, IpDamage = 16, IpResist = 23, IpSave = 40, IpKeen = 43, IpRegeneration = 51;
    const int FireballCl5 = 108, CureLightCl2 = 66, Fire = 10, D6 = 7;
    const int FlameStrike = 61, Fireball = 58, ShieldOfFaith = 450;

    static World Make()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame();
        var w = new World(rm);
        w.Register(w.Module);
        return w;
    }

    static ItemProperty P(int type, int cost, int sub = 0) => new() { Type = type, SubType = sub, CostTableValue = cost, DurationType = 2 };

    [Fact]
    public void AWeaponCostsTwoThousandTimesItsBonusSquared()
    {
        var w = Make();
        var e = ItemPricing.Price(w, Longsword, [P(IpEnhancement, 1)]);
        Assert.Equal(2000, e.Gold);
        Assert.Equal(1, e.Plus);
        Assert.Equal(3, e.CasterLevel);
        Assert.Equal(1000, e.CraftGold);
        Assert.Equal(80, e.CraftXp);
        Assert.Equal(18000, ItemPricing.PropertyPrice(w, Longsword, [P(IpEnhancement, 3)]));
    }

    [Fact]
    public void ASpecialAbilityAddsToTheBonusAndNeedsItsSpells()
    {
        var w = Make();
        var e = ItemPricing.Price(w, Longsword, [P(IpEnhancement, 1), P(IpDamage, D6, Fire)]);
        Assert.Equal(8000, e.Gold);   // +1 flaming = +2
        Assert.Equal(2, e.Plus);
        Assert.Equal(10, e.CasterLevel);
        Assert.Contains(e.Spells, any => any.Contains(FlameStrike) && any.Contains(Fireball));
        Assert.False(e.NeedsEnhancement);

        var keen = ItemPricing.Price(w, Longsword, [P(IpKeen, 0)]);
        Assert.True(keen.NeedsEnhancement);
        Assert.Equal(2000, keen.Gold);
    }

    [Fact]
    public void AddingToAnItemCostsTheDifference()
    {
        var w = Make();
        var sword = new Item { BaseItem = Longsword, StackSize = 1 };
        sword.Properties.Add(P(IpEnhancement, 1));
        Assert.Equal(6000, ItemPricing.PropertyPrice(w, sword, [P(IpDamage, D6, Fire)]));
    }

    [Fact]
    public void ArmourCostsAThousandTimesItsBonusSquaredAndFlatAbilitiesAdd()
    {
        var w = Make();
        Assert.Equal(1000, ItemPricing.PropertyPrice(w, Armor, [P(IpAc, 1)]));
        var e = ItemPricing.Price(w, Armor, [P(IpAc, 2), P(IpResist, 2, Fire)]);   // resist 10
        Assert.Equal(4000 + 18000, e.Gold);
    }

    [Fact]
    public void RingsAndCloaksGoByTheirBonusTable()
    {
        var w = Make();
        var ring = ItemPricing.Price(w, Ring, [P(IpAc, 3)]);
        Assert.Equal(18000, ring.Gold);
        Assert.Contains(ring.Spells, any => any.Contains(ShieldOfFaith));
        Assert.Equal(25000, ItemPricing.PropertyPrice(w, Cloak, [P(IpSave, 5)]));
        Assert.Equal(16000, ItemPricing.PropertyPrice(w, Cloak, [P(IpAbility, 4, 0)]));
    }

    [Fact]
    public void ASecondAbilityOnAWornItemCostsHalfAsMuchAgain()
    {
        var w = Make();
        Assert.Equal(2000 + 1500, ItemPricing.PropertyPrice(w, Ring, [P(IpAc, 1), P(IpSave, 1)]));
    }

    [Fact]
    public void SpellsInItemsGoBySpellLevelAndCasterLevel()
    {
        var w = Make();
        var wand = ItemPricing.Price(w, Wand, [P(IpCastSpell, 6, FireballCl5)]);
        Assert.Equal(750 * 3 * 5, wand.Gold);
        Assert.Equal(5, wand.CasterLevel);
        Assert.Contains(wand.Spells, any => any.Contains(Fireball));
        Assert.Equal(2250, ItemPricing.Price(w, Wand, [P(IpCastSpell, 6, FireballCl5)], charges: 10).Gold);
        Assert.Equal(100, ItemPricing.PropertyPrice(w, Potion, [P(IpCastSpell, 1, CureLightCl2)]));
        Assert.Equal(375, ItemPricing.PropertyPrice(w, Scroll, [P(IpCastSpell, 1, FireballCl5)]));
        Assert.Equal(1800 * 15 * 3 / 5, ItemPricing.PropertyPrice(w, Ring, [P(IpCastSpell, 10, FireballCl5)]));   // 3/day
    }

    [Fact]
    public void WhatTheTableDoesNotPriceIsReported()
    {
        var w = Make();
        var regen = P(IpRegeneration, 1);
        var e = ItemPricing.Price(w, Ring, [regen, P(IpAc, 1)]);
        Assert.Equal(2000, e.Gold);
        Assert.Same(regen, Assert.Single(e.Unpriced));
    }

    [Fact]
    public void AmmunitionIsPricedByFifty()
    {
        var w = Make();
        Assert.Equal(ItemPricing.ItemKind.Ammo, ItemPricing.KindOf(w, Arrow));
        Assert.Equal(2000, ItemPricing.PropertyPrice(w, Arrow, [P(IpEnhancement, 1)]));
    }
}
