using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// The armour kinds of the rulebook and its supplements. The original engine knows an armour only by its AC, so hide,
/// scale mail, breastplate and banded mail have no way to exist and two armours of one AC cannot differ; this table gives
/// a kind a name, and an item that names none keeps the old AC-indexed numbers.
/// </summary>
public class ForkArmorTests
{
    /// <summary>
    /// Two pairs of armours that share an AC but not their numbers, one the original does have, and five from the
    /// supplements (mud, bark, mountain plate, hooked, clockwork gear) including the two flags the supplements need.
    /// </summary>
    const string Kinds = """
2DA V2.0

   Label Name AC MaxDex CheckPenalty SpellFailure Weight Cost Kind Druid Exotic Part
0 chain_shirt Chain_Shirt 4 4 -2 20 250 100 light 0 0 ****
1 scale Scale_Mail 4 3 -4 25 300 50 medium 0 0 ****
2 hide Hide 3 4 -3 20 250 15 medium 1 0 ****
3 breastplate Breastplate 5 3 -4 25 300 200 medium 0 0 ****
4 chainmail Chainmail 5 2 -5 30 400 150 medium 0 0 ****
5 banded 條帶甲 6 1 -6 35 350 250 heavy 0 0 ****
6 full_plate Full_Plate 8 1 -6 35 500 1500 heavy 0 0 ****
7 mud 泥甲 1 5 -1 0 80 0 light 1 0 ****
8 bark 樹皮甲 2 5 -2 15 150 5 light 1 1 ****
9 mountain_plate 山脈全身甲 10 0 -9 60 2250 3250 heavy 0 1 ****
10 hooked 鉤甲 3 4 -2 15 200 65 light 0 1 ****
11 mechanus_gear 機械齒輪甲 10 0 -10 50 750 1750 heavy 0 1 ****
""";

    /// <summary>A table written before the two flags existed: no Druid or Exotic column at all.</summary>
    const string OldKinds = """
2DA V2.0

   Label Name AC MaxDex CheckPenalty SpellFailure Weight Cost Kind Part
0 chain_shirt Chain_Shirt 4 4 -2 20 250 100 light ****
1 bark 樹皮甲 2 5 -2 15 150 5 light ****
""";

    /// <summary>The torso part an armour is built from: part 14 is the original's eight-point armour.</summary>
    const string PartsChest = """
2DA V2.0

   COSTMODIFIER ACBONUS
0 0 ****
1 0 0.00
2 0 ****
3 0 0.00
4 0 4.00
5 0 0.00
6 0 0.00
7 0 0.00
8 0 0.00
9 0 0.00
10 0 2.00
11 0 6.00
12 0 0.00
13 0 0.00
14 1.0 8
""";

    /// <summary>What the original reads an armour's numbers out of, by the AC of its torso part.</summary>
    const string ArmorTable = """
2DA V2.0

   ACBONUS DEXBONUS ACCHECK ARCANEFAILURE% WEIGHT COST DESCRIPTIONS BASEITEMSTATREF
0 0 100 0 0 10 1 **** ****
1 1 8 0 5 50 5 **** ****
2 2 6 0 10 100 10 **** ****
3 3 4 -1 20 150 15 **** ****
4 4 4 -2 20 300 100 **** ****
5 5 2 -5 30 400 150 **** ****
6 6 1 -7 40 450 200 **** ****
7 7 1 -7 40 500 600 **** ****
8 8 1 -8 45 500 1500 **** ****
""";

    /// <summary>A world of loose tables only: no game data, and the armour table is the one under test.</summary>
    static World Make(bool withTable = true, string kinds = Kinds)
    {
        string root = Path.GetTempPath();
        var rm = new ResMan(new GamePaths(root, root, "en"));
        var source = new MemorySource("armour kinds");
        source.Set(ResKey.Of("parts_chest", ResType.TwoDA), Encoding.UTF8.GetBytes(PartsChest));
        source.Set(ResKey.Of("armor", ResType.TwoDA), Encoding.UTF8.GetBytes(ArmorTable));
        if (withTable) source.Set(ResKey.Of(ForkArmor.Table, ResType.TwoDA), Encoding.UTF8.GetBytes(kinds));
        rm.AddFirst(source);
        return new World(rm);
    }

    /// <summary>An armour made from some torso part, optionally saying which rulebook kind it is.</summary>
    static Item Armour(string? kind, int torso = 14)
    {
        var template = new GffStruct(0).SetByte("ArmorPart_Torso", torso);
        if (kind != null) template.SetString(ForkArmor.KindField, kind);
        return new Item { BaseItem = 16, Template = template };
    }

    [Fact]
    public void TwoArmoursThatShareAnAcKeepTheirOwnNumbers()
    {
        var w = Make();
        var shirt = Armour("chain_shirt");
        var scale = Armour("scale");

        // Same base AC, which is all the original had to tell them apart.
        Assert.Equal(4, CreatureRules.ArmourItemAC(w, shirt));
        Assert.Equal(4, CreatureRules.ArmourItemAC(w, scale));

        // And yet they differ where the book says they do.
        Assert.Equal(-2, CreatureRules.ArmourCheckPenaltyOf(w, shirt));
        Assert.Equal(-4, CreatureRules.ArmourCheckPenaltyOf(w, scale));
        Assert.Equal(4, ForkArmor.MaxDex(w, shirt));
        Assert.Equal(3, ForkArmor.MaxDex(w, scale));
        Assert.Equal(20, ForkArmor.SpellFailure(w, shirt));
        Assert.Equal(25, ForkArmor.SpellFailure(w, scale));
        Assert.Equal("light", ForkArmor.Kind(w, shirt));
        Assert.Equal("medium", ForkArmor.Kind(w, scale));
    }

    [Fact]
    public void TheArmoursTheOriginalLeftOutAreThere()
    {
        var w = Make();
        Assert.Equal(3, CreatureRules.ArmourItemAC(w, Armour("hide")));
        Assert.Equal(5, CreatureRules.ArmourItemAC(w, Armour("breastplate")));
        Assert.Equal(6, CreatureRules.ArmourItemAC(w, Armour("banded")));
        Assert.Equal(-6, CreatureRules.ArmourCheckPenaltyOf(w, Armour("banded")));
        Assert.Equal("條帶甲", ForkArmor.Name(w, Armour("banded")));
    }

    [Fact]
    public void TheSupplementsArmoursAreInTheTable()
    {
        var w = Make();

        // Mud armour is AC +1 for nothing at all; a bark suit is +2 and a mountain plate is +10, the highest in the books.
        Assert.Equal(1, CreatureRules.ArmourItemAC(w, Armour("mud")));
        Assert.Equal(0, ForkArmor.Cost(w, Armour("mud")));
        Assert.Equal(2, CreatureRules.ArmourItemAC(w, Armour("bark")));
        Assert.Equal(10, CreatureRules.ArmourItemAC(w, Armour("mountain_plate")));
        Assert.Equal(-9, CreatureRules.ArmourCheckPenaltyOf(w, Armour("mountain_plate")));
        Assert.Equal("山脈全身甲", ForkArmor.Name(w, Armour("mountain_plate")));
    }

    [Fact]
    public void TwoArmoursOfOneAcFromDifferentBooksKeepTheirOwnNumbers()
    {
        var w = Make();

        // A hooked armour and a light sectioned one are both +3, and a mountain plate and clockwork gear are both +10,
        // which the original's AC-indexed table could never tell apart.
        Assert.Equal(3, CreatureRules.ArmourItemAC(w, Armour("hooked")));
        Assert.Equal(-2, CreatureRules.ArmourCheckPenaltyOf(w, Armour("hooked")));
        Assert.Equal(4, ForkArmor.MaxDex(w, Armour("hooked")));
        Assert.Equal(15, ForkArmor.SpellFailure(w, Armour("hooked")));
        Assert.Equal("light", ForkArmor.Kind(w, Armour("hooked")));

        Assert.Equal(10, CreatureRules.ArmourItemAC(w, Armour("mechanus_gear")));
        Assert.Equal(-10, CreatureRules.ArmourCheckPenaltyOf(w, Armour("mechanus_gear")));
        Assert.Equal(50, ForkArmor.SpellFailure(w, Armour("mechanus_gear")));
        Assert.Equal(750, ForkArmor.WeightTenths(w, Armour("mechanus_gear")));

        // The book armour and the clockwork one are the same +10, and the plate is the dearer and the heavier of the two.
        Assert.Equal(10, CreatureRules.ArmourItemAC(w, Armour("mountain_plate")));
        Assert.Equal(-9, CreatureRules.ArmourCheckPenaltyOf(w, Armour("mountain_plate")));
        Assert.Equal("機械齒輪甲", ForkArmor.Name(w, Armour("mechanus_gear")));
    }

    [Fact]
    public void DruidAndExoticAreReadFromTheTable()
    {
        var w = Make();

        // A druid may wear bark (and hide, which is the original's own), but not a mountain plate.
        Assert.True(ForkArmor.Druid(w, Armour("bark")));
        Assert.True(ForkArmor.Druid(w, Armour("hide")));
        Assert.False(ForkArmor.Druid(w, Armour("mountain_plate")));
        Assert.False(ForkArmor.Druid(w, Armour("chain_shirt")));

        // Both bark and mountain plate are exotic; neither of the original's own kinds is.
        Assert.True(ForkArmor.Exotic(w, Armour("bark")));
        Assert.True(ForkArmor.Exotic(w, Armour("mountain_plate")));
        Assert.False(ForkArmor.Exotic(w, Armour("chain_shirt")));
        Assert.False(ForkArmor.Exotic(w, Armour(null)));
    }

    [Fact]
    public void ATableWithoutTheFlagColumnsSaysNoRatherThanFailing()
    {
        var w = Make(kinds: OldKinds);

        // The old two columns are read as before.
        Assert.Equal(4, CreatureRules.ArmourItemAC(w, Armour("chain_shirt")));
        Assert.Equal(2, CreatureRules.ArmourItemAC(w, Armour("bark")));

        // And the two it never had answer no instead of throwing.
        Assert.False(ForkArmor.Druid(w, Armour("bark")));
        Assert.False(ForkArmor.Exotic(w, Armour("bark")));
    }

    [Fact]
    public void AnArmourThatNamesNoKindIsStillReadByItsAc()
    {
        var w = Make();
        var plain = Armour(null);

        // No row, and the AC still comes from the torso part, as before.
        Assert.Equal(ForkArmor.Unknown, ForkArmor.Row(w, plain));
        Assert.Equal(8, CreatureRules.ArmourItemAC(w, plain));

        // So does the check penalty, out of armor.2da by that AC.
        Assert.Equal(-8, CreatureRules.ArmourCheckPenaltyOf(w, plain));
        Assert.Equal(ForkArmor.Unknown, ForkArmor.MaxDex(w, plain));
    }

    [Fact]
    public void AWorldWithoutTheTableChangesNothing()
    {
        var w = Make(withTable: false);
        var shirt = Armour("chain_shirt");

        Assert.Null(ForkArmor.Sheet(w));
        Assert.Equal(ForkArmor.Unknown, ForkArmor.Row(w, shirt));
        Assert.Equal(8, CreatureRules.ArmourItemAC(w, shirt));
    }

    [Fact]
    public void TheKindMayBeGivenAsARowNumber()
    {
        var w = Make();
        var armour = new Item { BaseItem = 16, Template = new GffStruct(0).SetInt(ForkArmor.KindField, 5) };

        Assert.Equal(5, ForkArmor.Row(w, armour));
        Assert.Equal("banded", ForkArmor.Label(w, 5));
        Assert.Equal(6, CreatureRules.ArmourItemAC(w, armour));
    }

    [Fact]
    public void TheDruidColumnDecidesWhetherArmourIsMetal()
    {
        var w = Make();
        // Bark and hide are not metal even where their AC would call them so; mountain plate and a chain shirt are.
        Assert.False(ForkArmor.Metal(w, Armour("bark")));
        Assert.False(ForkArmor.Metal(w, Armour("hide")));
        Assert.True(ForkArmor.Metal(w, Armour("mountain_plate")));
        Assert.True(ForkArmor.Metal(w, Armour("chain_shirt")));
        Assert.False(OpenWinter.Game.Combat.ForkStack.IsMetalBody(w, Armour("bark")));
        Assert.True(OpenWinter.Game.Combat.ForkStack.IsMetalBody(w, Armour("mountain_plate")));
        // Silent where the table is: an armour naming no kind keeps the old AC-based guess.
        Assert.Null(ForkArmor.Metal(w, Armour(null)));
    }

    [Fact]
    public void BoltOnGearCostsWhatThePlayersHandbookSays()
    {
        var w = Make();
        var armoured = Armour("chain_shirt");
        armoured.Template.SetInt(ForkGear.SpikesField, 1).SetInt("BaseItem", 16);
        Assert.Equal(100, ForkGear.ExtraWeightTenths(w, armoured.Template));   // armour spikes: 10 lb
        Assert.Equal(50, ForkGear.ExtraCost(w, armoured.Template));            // 50 gp
        var gauntlet = new GffStruct(0).SetInt(ForkGear.LockedField, 1);
        Assert.Equal(ForkGear.LockedTenths, ForkGear.ExtraWeightTenths(w, gauntlet));
        Assert.Equal(ForkGear.LockedCost, ForkGear.ExtraCost(w, gauntlet));
    }
}
