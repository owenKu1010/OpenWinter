using OpenWinter.Editor.Commands;
using OpenWinter.Editor.Storage;
using Xunit;

namespace OpenWinter.Editor.Tests;

public sealed class ReckonTests
{
    static readonly Dictionary<(string, int, string), string> Tables = new()
    {
        [("classes", 4, "HitDie")] = "10", [("classes", 4, "Label")] = "Fighter", [("classes", 4, "PlayerClass")] = "1",
        [("classes", 20, "HitDie")] = "4", [("classes", 20, "Label")] = "Commoner", [("classes", 20, "PlayerClass")] = "0",
        [("classes", 24, "HitDie")] = "12", [("classes", 24, "Label")] = "Undead", [("classes", 24, "PlayerClass")] = "0",
        [("racialtypes", 1, "ConAdjust")] = "-2",
        [("baseitems", 1, "Label")] = "longsword", [("baseitems", 1, "BaseCost")] = "10", [("baseitems", 1, "ItemMultiplier")] = "1", [("baseitems", 1, "PropColumn")] = "3",
        [("baseitems", 16, "Label")] = "armor", [("baseitems", 16, "ItemMultiplier")] = "1",
        [("parts_chest", 7, "ACBONUS")] = "4.00", [("armor", 4, "COST")] = "150",
        [("itempropdef", 6, "Cost")] = "1", [("itempropdef", 6, "CostTableResRef")] = "2",
        [("itempropdef", 15, "Cost")] = "", [("itempropdef", 15, "SubTypeResRef")] = "iprp_spells", [("itempropdef", 15, "CostTableResRef")] = "3",
        [("iprp_spells", 1, "Cost")] = "400", [("iprp_spells", 2, "Cost")] = "200", [("iprp_spells", 3, "Cost")] = "100",
        [("iprp_costtable", 2, "Name")] = "iprp_meleecost", [("iprp_meleecost", 2, "Cost")] = "2",
        [("iprp_costtable", 3, "Name")] = "iprp_chargecost", [("iprp_chargecost", 1, "Cost")] = "1",
        [("itemprops", 6, "#3")] = "1",
    };

    static string Cell(string table, int row, string column) => Tables.GetValueOrDefault((table, row, column), "");

    static GffStruct Creature(params (int Class, int Level)[] classes)
    {
        var c = new GffStruct { Id = 0xFFFFFFFF };
        c.Set("Str", GffType.Byte, 10u);
        c.Set("Con", GffType.Byte, 14u);
        c.Set("Race", GffType.Byte, 0u);
        c.Set("HitPoints", GffType.Short, 5u);
        var list = new List<GffStruct>();
        foreach (var (cls, level) in classes)
        {
            var e = new GffStruct { Id = 2 };
            e.Set("Class", GffType.Int, (uint)cls);
            e.Set("ClassLevel", GffType.Short, (uint)level);
            list.Add(e);
        }
        c.Set(CreatureEdit.Classes, GffType.List, list);
        return c;
    }

    static GffStruct Item(int baseItem, params ItemEdit.Property[] props)
    {
        var item = new GffStruct { Id = 0xFFFFFFFF };
        item.Set("BaseItem", GffType.Int, (uint)baseItem);
        item.Set("StackSize", GffType.Word, 1u);
        item.Set("Cost", GffType.Dword, 0u);
        item.Set(ItemEdit.Properties, GffType.List, new List<GffStruct>());
        foreach (var p in props) ItemEdit.Add(item, p, "x")!.Do();
        return item;
    }

    [Fact]
    public void HitPointsTakeTheWholeFirstDieThenTheAverageAndConstitution()
    {
        var fighter = Creature((4, 3));
        Assert.Equal((22, 28), Reckon.HitPoints(fighter, Cell)); // 10 + 6 + 6, and +2 a level
        fighter.Set("Race", GffType.Byte, 1u); // the race takes 2 Constitution
        Assert.Equal((22, 25), Reckon.HitPoints(fighter, Cell));
        fighter.Set("Con", GffType.Byte, 1u);
        Assert.Equal(4 + 1 + 1, Reckon.HitPoints(fighter, Cell).Most); // -6 a level, but at least 1
    }

    [Fact]
    public void ChallengeRatingFollowsTheGuideAndTheMonsterManual()
    {
        Assert.Equal(3f, Reckon.ChallengeRating(Creature((4, 3)), Cell));
        Assert.Equal(0.5f, Reckon.ChallengeRating(Creature((20, 1)), Cell)); // a commoner of level 1
        Assert.Equal(2f, Reckon.ChallengeRating(Creature((20, 3)), Cell));
        Assert.Equal(3f, Reckon.ChallengeRating(Creature((4, 2), (20, 1)), Cell)); // NPC levels add at least 1
        Assert.Equal(2f, Reckon.ChallengeRating(Creature((24, 8)), Cell)); // undead: 1 for every 4 dice
        Assert.Equal(4, Reckon.RacialRate("Undead"));
        Assert.Equal(3, Reckon.RacialRate("Magical Beast"));
        Assert.Equal(2, Reckon.RacialRate("Outsider"));
    }

    [Fact]
    public void ItemCostIsTheGamesPrice()
    {
        var sword = Item(1, new ItemEdit.Property(6, 0, 2, 2, 255, 0));
        Assert.Equal(4010, Reckon.UnitCost(sword, Cell)); // 10 + 1000 × 2²
        sword.Set("AddCost", GffType.Dword, 5u);
        sword.Set("StackSize", GffType.Word, 2u);
        Assert.Equal(8030u, Reckon.ItemCost(sword, Cell));

        var wand = Item(1, new(15, 3, 3, 1, 255, 0), new(15, 1, 3, 1, 255, 0), new(15, 2, 3, 1, 255, 0));
        Assert.Equal(10 + 400 + 150 + 50, Reckon.UnitCost(wand, Cell)); // whole, 3/4, 1/2

        var armour = Item(16);
        armour.Set("ArmorPart_Torso", GffType.Byte, 7u);
        Assert.Equal(150, Reckon.UnitCost(armour, Cell));
    }

    [Fact]
    public void ItempropsSaysWhichPropertiesFit()
    {
        Assert.True(Reckon.PropertyFits(1, 6, Cell));
        Assert.False(Reckon.PropertyFits(1, 7, Cell));
        Assert.True(Reckon.PropertyFits(16, 7, Cell)); // no column named
    }

    [Fact]
    public void ReckoningFollowsTheChangeAndIsTakenBackWithIt()
    {
        var c = Creature((4, 1));
        var history = new CommandStack();
        history.Do(ReckonCommand.After(CreatureEdit.SetLevel(c, 0, 3, "x")!, c, Cell));
        Assert.Equal(22u, c.GetUInt("HitPoints"));
        Assert.Equal(28u, c.GetUInt("MaxHitPoints"));
        Assert.Equal(3f, BitConverter.UInt32BitsToSingle(c.GetUInt("ChallengeRating")));
        history.Undo();
        Assert.Equal(5u, c.GetUInt("HitPoints"));
        Assert.Null(c.Find("MaxHitPoints"));
        history.Redo();
        Assert.Equal(28u, c.GetUInt("CurrentHitPoints"));

        var kept = Creature((4, 2));
        ReckonCommand.After(CreatureEdit.SetLevel(kept, 0, 3, "x")!, kept, Cell, ["HitPoints"]).Do();
        Assert.Equal(5u, kept.GetUInt("HitPoints"));
        Assert.Equal(28u, kept.GetUInt("MaxHitPoints"));
    }
}
