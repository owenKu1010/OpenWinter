using System.Numerics;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Damage reduction: what overcomes it by the book, and the classic game's powers left as they were.</summary>
public class ForkReductionTests
{
    const int Fighter = 4, Monk = 5, Paladin = 6;
    const int Longsword = 1, Longbow = 8, Arrow = 20, Warhammer = 5, Greataxe = 18, CreatureSlash = 69, CreatureHide = 73;
    const int IpEnhancement = 6, IpDamageVsGroup = 17, IpReduction = 22, IpExtraMelee = 33, IpHolyAvenger = 36, IpMaterial = 85;
    const BlowTraits None = BlowTraits.None, Magic = BlowTraits.Magic, Epic = BlowTraits.Epic, Good = BlowTraits.Good, Silver = BlowTraits.Silver,
        Cold = BlowTraits.ColdIron, Adamantine = BlowTraits.Adamantine, Slash = BlowTraits.Slashing, Pierce = BlowTraits.Piercing, Blunt = BlowTraits.Bludgeoning;

    static (World W, Area Area) Make(bool classic = false)
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame();
        var w = new World(rm);
        w.Register(w.Module);
        if (classic) w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        var area = new Area { ResRef = "reduction", Tag = "reduction" };
        w.Register(area);
        w.Areas.Add(area);
        return (w, area);
    }

    static Creature Human(World w, Area area, float x, int cls = Fighter, int level = 1, params int[] feats)
    {
        var c = w.Creatures.FromTemplate(new GffStruct());
        c.Classes.Add(new CreatureClass { Class = cls, Level = level });
        c.Race = 6;
        c.MaxHitPoints = c.CurrentHitPoints = 100;
        c.Faction = FactionTable.Merchant;
        c.Feats.AddRange(new[] { 44, 45, 46 });
        c.Feats.AddRange(feats);
        w.Register(c);
        CreatureRules.EnsureInit(w, c);
        c.Size = 3;
        w.AddToArea(c, area, new Vector3(x, 2, 0), 0);
        return c;
    }

    static ItemProperty Ip(int type, int subType = 0, int cost = 0) => new() { Type = type, SubType = subType, CostTableValue = cost };

    static Item Give(World w, Creature c, int baseItem, int slot, params ItemProperty[] props)
    {
        var item = new Item { BaseItem = baseItem, StackSize = 1, ResRef = "r" + baseItem, Tag = "r" + baseItem, Identified = true };
        item.Properties.AddRange(props);
        w.Register(item);
        if (slot != 0) c.Equipment[slot] = item; else c.Inventory.Add(item);
        item.Possessor = c.Id;
        return item;
    }

    static Effect Reduction(World w, int amount, int power, string bypass = "")
    {
        var e = new Effect { Type = EffectConstants.Of(w).DamageReduction, DurationType = 2 };
        e.Ints[0] = amount;
        e.Ints[1] = power;
        e.Strings[ForkReduction.BypassString] = bypass;
        return e;
    }

    static BlowTraits? Traits(World w, Creature c, Creature target, Item? weapon)
    {
        var rules = (CreatureCombatRules)w.System<CombatSystem>().Rules;
        return ForkReduction.Traits(w, rules, rules.Context(c, target, weapon, false, w.System<CombatSystem>().Dice), rules.Stats(weapon));
    }

    static int Through(World w, Creature target, int power, BlowTraits? traits, int type = CombatK.DamageSlashing) =>
        HitPoints.Defend(w, target, GameObject.InvalidId, new Dictionary<int, int> { [type] = 20 }, power, false, false, null, null, false, traits).GetValueOrDefault(type);

    [Fact]
    public void AConditionIsAnyOfItsAlternativesAndAllOfEach()
    {
        var either = ReductionBypass.Parse("silver | coldiron")!;
        Assert.True(either.OvercomeBy(Silver));
        Assert.True(either.OvercomeBy(Cold | Slash));
        Assert.False(either.OvercomeBy(Magic | Adamantine));
        var both = ReductionBypass.Parse("Good+Silver")!;
        Assert.False(both.OvercomeBy(Good));
        Assert.False(both.OvercomeBy(Silver));
        Assert.True(both.OvercomeBy(Silver | Good | Slash));
        Assert.False(ReductionBypass.Parse("-")!.OvercomeBy((BlowTraits)~0));
        foreach (var bad in new[] { "", "3", "steel", "silver|", "silver+", "none", "good,evil" }) Assert.Null(ReductionBypass.Parse(bad));
    }

    [Fact]
    public void APlusBecomesMagicAndSixOrMoreEpic()
    {
        Assert.True(ForkReduction.FromPower(0).OvercomeBy(None));
        for (int power = 1; power <= 5; power++)
        {
            Assert.False(ForkReduction.FromPower(power).OvercomeBy(Slash | Adamantine));
            Assert.True(ForkReduction.FromPower(power).OvercomeBy(Magic));
        }
        for (int power = 6; power <= 21; power++)
        {
            Assert.False(ForkReduction.FromPower(power).OvercomeBy(Magic));
            Assert.True(ForkReduction.FromPower(power).OvercomeBy(Magic | Epic));
        }
    }

    [DataFact]
    public void TheClassicGameStillComparesPowersOnly()
    {
        var (w, area) = Make(classic: true);
        var t = Human(w, area, 6);
        var e = Reduction(w, 5, 0, "silver");                                   // the condition means nothing here
        t.Effects.Add(e);
        for (int wanted = 0; wanted <= 21; wanted++)
        {
            e.Ints[1] = wanted;
            for (int power = 0; power <= 21; power++)
            {
                Assert.Equal(power < wanted ? 15 : 20, Through(w, t, power, null));
                Assert.Equal(power < wanted ? 15 : 20, Through(w, t, power, (BlowTraits)~0));
            }
        }
        t.Effects.Clear();
        var property = Ip(IpReduction, cost: 1);
        Give(w, t, CreatureHide, EquipSlot.CreatureArmour, property);
        for (int row = 0; row < 20; row++)
        {
            property.SubType = row;
            for (int power = 0; power <= 21; power++)
                Assert.Equal(power < ItemPropertyRules.ProtectionPower(row) ? 5 : 0, ItemPropertyRules.ItemDamageReduction(w, t, power));
        }
        var c = Human(w, area, 2);
        Assert.Null(Traits(w, c, t, Give(w, c, Longsword, EquipSlot.RightHand, Ip(IpEnhancement, cost: 3))));
    }

    [DataFact]
    public void ByTheBookTheTraitsDecide()
    {
        var (w, area) = Make();
        var t = Human(w, area, 6);
        var e = Reduction(w, 5, 3);
        t.Effects.Add(e);
        Assert.Equal(15, Through(w, t, 0, Slash));
        Assert.Equal(20, Through(w, t, 0, Slash | Magic));                      // +3 is just magic
        Assert.Equal(20, Through(w, t, 1, null));                               // a script's power alone
        Assert.Equal(15, Through(w, t, 0, null));
        e.Strings[ForkReduction.BypassString] = "bludgeoning";
        Assert.Equal(15, Through(w, t, 20, null));                              // no power makes a cut a blow
        Assert.Equal(20, Through(w, t, 0, null, CombatK.DamageBludgeoning));
        e.Strings[ForkReduction.BypassString] = "-";
        Assert.Equal(15, Through(w, t, 20, (BlowTraits)~0));
        Assert.Equal(20, Through(w, t, 0, null, CombatK.DamageFire));           // energy isn't reduced
        e.Strings[ForkReduction.BypassString] = "no such thing";
        Assert.Equal(20, Through(w, t, 0, Slash | Magic));                      // falls back to the power
        var better = Reduction(w, 8, 1, "adamantine");                          // the best that applies, no stacking
        t.Effects.Add(better);
        Assert.Equal(12, Through(w, t, 0, Slash | Magic));
    }

    [DataFact]
    public void AConditionOutlivesASave()
    {
        var (w, _) = Make();
        var read = NativeEffects.Read(w, NativeEffects.Write(w, Reduction(w, 10, 5, "good+silver")), out _);
        Assert.Equal("good+silver", read!.Strings[ForkReduction.BypassString]);
        Assert.False(ForkReduction.Of(read).OvercomeBy(Silver | Magic));
        Assert.True(ForkReduction.Of(read).OvercomeBy(Silver | Good));
        var old = NativeEffects.Read(w, NativeEffects.Write(w, Reduction(w, 10, 5)), out _);
        Assert.Equal(5, old!.Ints[1]);
        Assert.True(ForkReduction.Of(old).OvercomeBy(Magic));
    }

    [DataFact]
    public void AWeaponIsWhatItIsMadeOfAndHowItIsEnchanted()
    {
        var (w, area) = Make();
        var c = Human(w, area, 2);
        var t = Human(w, area, 6);
        BlowTraits? Of(int baseItem, params ItemProperty[] props) => Traits(w, c, t, Give(w, c, baseItem, EquipSlot.RightHand, props));
        Assert.Equal(Slash, Of(Longsword));
        Assert.Equal(Blunt, Of(Warhammer));
        Assert.Equal(Slash | Magic, Of(Longsword, Ip(IpEnhancement, cost: 1)));
        Assert.Equal(Slash | Magic, Of(Longsword, Ip(IpEnhancement, cost: 5)));
        Assert.Equal(Slash | Magic | Epic, Of(Longsword, Ip(IpEnhancement, cost: 6)));
        Assert.Equal(Slash | Pierce, Of(Longsword, Ip(IpExtraMelee, 1)));
        Assert.Equal(Slash | Adamantine, Of(Longsword, Ip(IpMaterial, cost: 1)));
        Assert.Equal(Slash | Cold, Of(Longsword, Ip(IpMaterial, cost: 5)));
        Assert.Equal(Slash | Silver, Of(Longsword, Ip(IpMaterial, cost: 13)));
        Assert.Equal(Slash | Silver, Of(Longsword, Ip(IpMaterial, cost: 14)));
        Assert.Equal(Slash, Of(Longsword, Ip(IpMaterial, cost: 11)));           // mithral is no silver
        Assert.Equal(Slash | BlowTraits.Chaotic, Of(Longsword, Ip(IpDamageVsGroup, 2, 1)));
        Assert.Equal(Slash | BlowTraits.Lawful, Of(Longsword, Ip(IpDamageVsGroup, 3, 1)));
        Assert.Equal(Slash | BlowTraits.Evil, Of(Longsword, Ip(IpDamageVsGroup, 4, 1)));
        Assert.Equal(Slash | Good, Of(Longsword, Ip(IpDamageVsGroup, 5, 1)));
        Assert.Equal(Slash, Of(Longsword, Ip(IpDamageVsGroup, 1, 1)));          // against neutrals: no side
        Assert.Equal(Slash, Of(Longsword, Ip(IpHolyAvenger)));
        var paladin = Human(w, area, 4, Paladin, 5);
        Assert.Equal(Slash | Good, Traits(w, paladin, t, Give(w, paladin, Longsword, EquipSlot.RightHand, Ip(IpHolyAvenger))));
    }

    [DataFact]
    public void AnArrowHasItsBowsMagicAndAlignmentButItsOwnMaterial()
    {
        var (w, area) = Make();
        var c = Human(w, area, 2);
        var t = Human(w, area, 6);
        var bow = Give(w, c, Longbow, EquipSlot.RightHand, Ip(IpEnhancement, cost: 2), Ip(IpDamageVsGroup, 5, 1), Ip(IpMaterial, cost: 1));
        var arrow = Give(w, c, Arrow, EquipSlot.Arrows, Ip(IpMaterial, cost: 5));
        Assert.Equal(Pierce | Magic | Good | Cold, Traits(w, c, t, bow));
        bow.Properties.Clear();
        Assert.Equal(Pierce | Cold, Traits(w, c, t, bow));
        arrow.Properties.Add(Ip(IpEnhancement, cost: 1));
        Assert.Equal(Pierce | Cold | Magic, Traits(w, c, t, bow));
    }

    [DataFact]
    public void AMonksFistsAreMagicThenLawfulThenAdamantine()
    {
        var (w, area) = Make();
        var t = Human(w, area, 9);
        BlowTraits? Fists(int level, params int[] feats) => Traits(w, Human(w, area, 2, Monk, level, feats), t, null);
        Assert.Equal(Blunt, Fists(3));
        Assert.Equal(Blunt | Magic, Fists(4));
        Assert.Equal(Blunt | Magic, Fists(9));
        Assert.Equal(Blunt | Magic | BlowTraits.Lawful, Fists(10));
        Assert.Equal(Blunt | Magic | BlowTraits.Lawful, Fists(15));
        Assert.Equal(Blunt | Magic | BlowTraits.Lawful | Adamantine, Fists(16));
        Assert.Equal(Blunt | Magic | BlowTraits.Lawful | Adamantine | Epic, Fists(21, CombatK.FeatEpicKiStrike4));
        Assert.Equal(Blunt | Magic, Traits(w, Human(w, area, 4, Fighter, 1, CombatK.FeatKiStrike), t, null));
        var armed = Human(w, area, 5, Monk, 16);
        Assert.Equal(Slash, Traits(w, armed, t, Give(w, armed, Longsword, EquipSlot.RightHand)));   // only her fists
    }

    [DataFact]
    public void NaturalWeaponsShareTheirOwnersOwnReduction()
    {
        var (w, area) = Make();
        var t = Human(w, area, 9);
        var c = Human(w, area, 2);
        var claw = Give(w, c, CreatureSlash, EquipSlot.CreatureRight);
        Assert.Equal(None, Traits(w, c, t, claw) & (Magic | Epic));
        c.Effects.Add(Reduction(w, 10, 5));                                     // a spell doesn't make them magic
        Assert.Equal(None, Traits(w, c, t, claw) & (Magic | Epic));
        var property = Ip(IpReduction, 2, 1);
        Give(w, c, CreatureHide, EquipSlot.CreatureArmour, property);
        Assert.Equal(Magic, Traits(w, c, t, claw) & (Magic | Epic));
        property.SubType = 5;                                                   // +6
        Assert.Equal(Magic | Epic, Traits(w, c, t, claw) & (Magic | Epic));
        Assert.Equal(Slash, Traits(w, c, t, Give(w, c, Longsword, EquipSlot.RightHand)));           // not a held weapon
    }

    [DataFact]
    public void TheWeaponPickedAndTheWeaponThatWorksFollowTheSameRule()
    {
        var (w, area) = Make();
        var c = Human(w, area, 2);
        var silver = Give(w, c, Longsword, 0, Ip(IpMaterial, cost: 14));
        var axe = Give(w, c, Greataxe, 0, Ip(IpEnhancement, cost: 1));
        var t = Human(w, area, 6);
        t.Effects.Add(Reduction(w, 10, 1, "silver"));
        Assert.Equal(silver, Assert.Single(MostDamagingWeapon.Melee(w, c, t, false)).Item);
        Assert.True(ForkReduction.WeaponEffective(w, c, silver, t, false));
        Assert.False(ForkReduction.WeaponEffective(w, c, axe, t, false));
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.Equal(axe, Assert.Single(MostDamagingWeapon.Melee(w, c, t, false)).Item);
    }

    [DataFact]
    public void AHitInCombatCarriesItsTraitsToTheTarget()
    {
        var (w, area) = Make();
        var combat = w.System<CombatSystem>();
        var c = Human(w, area, 2);
        var t = Human(w, area, 3);
        var sword = Give(w, c, Longsword, EquipSlot.RightHand, Ip(IpMaterial, cost: 5));
        var e = Reduction(w, 50, 1, "coldiron");
        t.Effects.Add(e);
        int Dealt()
        {
            combat.Dice = new ScriptedDice(7, 15, 6);
            return combat.Resolve(combat.Rules is CreatureCombatRules r ? r.Context(c, t, sword, false, combat.Dice) : null!).Dealt;
        }
        Assert.True(Dealt() > 0);
        e.Strings[ForkReduction.BypassString] = "silver";
        Assert.Equal(0, Dealt());
    }
}
