using System.Text;
using OpenWinter.Editor.Commands;
using OpenWinter.Editor.Storage;
using Xunit;

namespace OpenWinter.Editor.Tests;

public sealed class SheetEditTests
{
    static string Decode(byte[] raw) => Encoding.UTF8.GetString(raw);
    static string Name(GffLocString loc) => loc.Texts.Count > 0 ? Decode(loc.Texts[0].Raw) : loc.StrRef == 0xFFFFFFFF ? "" : "talk " + loc.StrRef;

    static GffStruct Creature()
    {
        var c = new GffStruct { Id = 0xFFFFFFFF };
        c.Set("Str", GffType.Byte, 10u);
        c.Set("FirstName", GffType.LocString, new GffLocString { StrRef = 77 });
        var cls = new GffStruct { Id = 2 };
        cls.Set("Class", GffType.Int, 4u);
        cls.Set("ClassLevel", GffType.Short, 3u);
        c.Set(CreatureEdit.Classes, GffType.List, new List<GffStruct> { cls });
        return c;
    }

    static SheetField Box(SheetField[] of, string field) => of.First(f => f.Field == field);

    static IEditCommand? Typed(GffStruct node, SheetField f, string typed) =>
        SheetEdit.Change(node, f, typed, SheetEdit.Shown(node, f, Decode, Name), TextKind.Utf8, Decode, 4, "x");

    [Fact]
    public void A_box_changes_only_what_was_typed_anew_and_makes_the_field_the_file_left_out()
    {
        var c = Creature();
        Assert.True(CreatureEdit.IsCreature(c));
        Assert.False(ItemEdit.IsItem(c));
        var str = Box(CreatureEdit.Fields, "Str");
        Assert.Equal("10", SheetEdit.Shown(c, str, Decode, Name));
        Assert.Null(Typed(c, str, "10"));
        Assert.Throws<FieldEditException>(() => Typed(c, str, "300"));
        var stack = new CommandStack();
        stack.Do(Typed(c, str, "18")!);
        Assert.Equal(18u, c.GetUInt("Str"));

        var will = Box(CreatureEdit.Fields, "willbonus");
        Assert.Equal("0", SheetEdit.Shown(c, will, Decode, Name));
        stack.Do(Typed(c, will, "-2")!);
        Assert.Equal(GffType.Short, c.Find("willbonus")!.Type);
        Assert.Equal("-2", SheetEdit.Shown(c, will, Decode, Name));

        var plot = Box(CreatureEdit.Fields, "Plot");
        stack.Do(Typed(c, plot, "1")!);
        Assert.Equal(1u, c.GetUInt("Plot"));
        var cr = Box(CreatureEdit.Fields, "ChallengeRating");
        stack.Do(Typed(c, cr, "2.5")!);
        Assert.Equal("2.5", SheetEdit.Shown(c, cr, Decode, Name));

        while (stack.Undo()) { }
        Assert.Equal(10u, c.GetUInt("Str"));
        Assert.Null(c.Find("willbonus"));
        Assert.Null(c.Find("Plot"));
    }

    [Fact]
    public void A_name_typed_over_a_talk_table_name_takes_its_place()
    {
        var c = Creature();
        var first = Box(CreatureEdit.Fields, "FirstName");
        Assert.Equal("talk 77", SheetEdit.Shown(c, first, Decode, Name));
        Assert.Null(Typed(c, first, "talk 77"));
        var stack = new CommandStack();
        stack.Do(Typed(c, first, "狼王")!);
        var loc = (GffLocString)c.Find("FirstName")!.Value;
        Assert.Equal(0xFFFFFFFF, loc.StrRef);
        Assert.Equal(4u, loc.Texts.Single().Id);
        Assert.Equal("狼王", SheetEdit.Shown(c, first, Decode, Name));
        stack.Undo();
        Assert.Equal(77u, ((GffLocString)c.Find("FirstName")!.Value).StrRef);

        var last = Box(CreatureEdit.Fields, "LastName");
        stack.Do(Typed(c, last, "Grey")!);
        Assert.Equal("Grey", SheetEdit.Shown(c, last, Decode, Name));
    }

    [Fact]
    public void Classes_feats_and_skill_ranks_come_and_go()
    {
        var c = Creature();
        var stack = new CommandStack();
        Assert.Null(CreatureEdit.AddClass(c, 4, 1, "x")); // has it
        Assert.Null(CreatureEdit.AddClass(c, 5, 0, "x"));
        Assert.Null(CreatureEdit.RemoveClass(c, 0, "x")); // its only class
        stack.Do(CreatureEdit.AddClass(c, 5, 2, "x")!);
        stack.Do(CreatureEdit.SetLevel(c, 1, 7, "x")!);
        Assert.Null(CreatureEdit.SetLevel(c, 1, 7, "x"));
        Assert.Equal((5, 7, 2u), (CreatureEdit.ClassOf(CreatureEdit.ClassesOf(c)[1]), CreatureEdit.LevelOf(CreatureEdit.ClassesOf(c)[1]), CreatureEdit.ClassesOf(c)[1].Id));
        stack.Do(CreatureEdit.RemoveClass(c, 0, "x")!);
        Assert.Single(CreatureEdit.ClassesOf(c));

        stack.Do(CreatureEdit.AddFeat(c, 408, "x")!);
        Assert.Null(CreatureEdit.AddFeat(c, 408, "x"));
        Assert.Equal((408, 1u), (CreatureEdit.FeatOf(CreatureEdit.FeatsOf(c)[0]), CreatureEdit.FeatsOf(c)[0].Id));
        stack.Do(CreatureEdit.RemoveFeat(c, 0, "x")!);
        Assert.Empty(CreatureEdit.FeatsOf(c));

        Assert.Equal(0, CreatureEdit.Rank(c, 3));
        Assert.Null(CreatureEdit.SetRank(c, 3, 0, "x"));
        stack.Do(CreatureEdit.SetRank(c, 3, 9, "x")!);
        Assert.Equal(4, c.GetList(CreatureEdit.Skills).Count);
        Assert.Equal((0, 9), (CreatureEdit.Rank(c, 2), CreatureEdit.Rank(c, 3)));
        stack.Do(CreatureEdit.SetRank(c, 1, 4, "x")!);
        Assert.Equal(4, c.GetList(CreatureEdit.Skills).Count);

        var doc = new GffDocument { FileType = "UTC ", Root = c };
        var read = GffDocument.Load(doc.ToBytes()).Root;
        Assert.Equal((4, 9, 7), (CreatureEdit.Rank(read, 1), CreatureEdit.Rank(read, 3), CreatureEdit.LevelOf(CreatureEdit.ClassesOf(read)[0])));

        while (stack.Undo()) { }
        Assert.Null(c.Find(CreatureEdit.Skills));
        Assert.Null(c.Find(CreatureEdit.Feats));
        Assert.Equal((4, 3), (CreatureEdit.ClassOf(CreatureEdit.ClassesOf(c)[0]), CreatureEdit.LevelOf(CreatureEdit.ClassesOf(c)[0])));
    }

    [Fact]
    public void An_item_takes_a_property_once_and_gives_it_back()
    {
        var item = new GffStruct { Id = 0xFFFFFFFF };
        item.Set("BaseItem", GffType.Int, 1u);
        item.Set("StackSize", GffType.Word, 1u);
        Assert.True(ItemEdit.IsItem(item));
        Assert.False(CreatureEdit.IsCreature(item));
        var p = new ItemEdit.Property(6, 0, 2, 3, 255, 0); // an enhancement bonus of +3, as the tables number it
        var stack = new CommandStack();
        stack.Do(ItemEdit.Add(item, p, "x")!);
        Assert.Null(ItemEdit.Add(item, p, "x"));
        Assert.Null(ItemEdit.Add(item, p with { ParamValue = 300 }, "x"));
        stack.Do(ItemEdit.Add(item, p with { CostValue = 5 }, "x")!);
        var read = GffDocument.Load(new GffDocument { FileType = "UTI ", Root = item }.ToBytes()).Root;
        Assert.Equal([p, p with { CostValue = 5 }], ItemEdit.PropertiesOf(read).Select(ItemEdit.Read));
        Assert.Equal(100u, ItemEdit.PropertiesOf(read)[0].GetUInt("ChanceAppear"));
        stack.Do(ItemEdit.Remove(item, 0, "x")!);
        Assert.Equal(5, ItemEdit.Read(ItemEdit.PropertiesOf(item).Single()).CostValue);
        Assert.Null(ItemEdit.Remove(item, 3, "x"));
        while (stack.Undo()) { }
        Assert.Null(item.Find(ItemEdit.Properties));

        var cost = ItemEdit.Fields.First(f => f.Field == "AddCost");
        stack.Do(Typed(item, cost, "250")!);
        Assert.Equal(250u, item.GetUInt("AddCost"));
    }

    [Fact]
    public void A_door_and_a_placeable_are_told_apart_and_take_their_boxes()
    {
        var door = new GffStruct { Id = 0xFFFFFFFF };
        door.Set("LinkedToFlags", GffType.Byte, 0u);
        door.Set("Lockable", GffType.Byte, 0u);
        var chest = new GffStruct { Id = 0xFFFFFFFF };
        chest.Set("Useable", GffType.Byte, 1u);
        chest.Set("Static", GffType.Byte, 0u);
        Assert.True(FixtureEdit.IsDoor(door) && !FixtureEdit.IsPlaceable(door));
        Assert.True(FixtureEdit.IsPlaceable(chest) && !FixtureEdit.IsDoor(chest));
        var stack = new CommandStack();
        stack.Do(Typed(door, Box(FixtureEdit.DoorFields, "OpenLockDC"), "27")!);
        Assert.Throws<FieldEditException>(() => Typed(door, Box(FixtureEdit.DoorFields, "OpenLockDC"), "300"));
        stack.Do(Typed(chest, Box(FixtureEdit.PlaceableFields, "HasInventory"), "1")!);
        stack.Do(Typed(chest, Box(FixtureEdit.PlaceableFields, "Appearance"), "157")!);
        Assert.Equal((27u, 1u, GffType.Dword), (door.GetUInt("OpenLockDC"), chest.GetUInt("HasInventory"), chest.Find("Appearance")!.Type));
    }

    [Fact]
    public void A_creature_wears_one_thing_a_slot_and_carries_the_rest()
    {
        var c = Creature();
        Assert.True(HoldEdit.ByBlueprint(c, placed: false));
        Assert.False(HoldEdit.ByBlueprint(c, placed: true));
        var stack = new CommandStack();
        Assert.Null(HoldEdit.Wear(c, 0x3, HoldEdit.Named("x"u8.ToArray(), true), "x")); // no such slot
        Assert.Null(HoldEdit.TakeOff(c, 0x10, "x"));
        stack.Do(HoldEdit.Wear(c, 0x10, HoldEdit.Named("sword"u8.ToArray(), true), "x")!);
        stack.Do(HoldEdit.Wear(c, 0x2, HoldEdit.Named("armour"u8.ToArray(), true), "x")!);
        stack.Do(HoldEdit.Wear(c, 0x10, HoldEdit.Named("axe"u8.ToArray(), true), "x")!);
        Assert.Equal([(0x2u, "armour"), (0x10u, "axe")], HoldEdit.WornOf(c).Select(e => (e.Id, Encoding.ASCII.GetString(HoldEdit.ResRefOf(e)))));
        Assert.True(HoldEdit.ByBlueprint(c, placed: true));
        stack.Undo();
        Assert.Equal("sword", Encoding.ASCII.GetString(HoldEdit.ResRefOf(HoldEdit.WornOf(c)[1])));
        stack.Redo();

        stack.Do(HoldEdit.Add(c, HoldEdit.Named("potion"u8.ToArray(), false), true, "x"));
        stack.Do(HoldEdit.Add(c, HoldEdit.Named("gem"u8.ToArray(), false), false, "x"));
        var read = GffDocument.Load(new GffDocument { FileType = "UTC ", Root = c }.ToBytes()).Root;
        var carried = HoldEdit.CarriedOf(read);
        Assert.Equal([(0u, 1u, 0u), (1u, 0u, 1u)], carried.Select(e => (e.Id, e.GetUInt("Dropable"), e.GetUInt("Repos_PosX"))));
        Assert.Equal(GffType.ResRef, carried[0].Find(HoldEdit.CarriedRes)!.Type);
        Assert.Null(HoldEdit.SetDropped(c, 0, true, "x"));
        stack.Do(HoldEdit.SetDropped(c, 1, true, "x")!);
        stack.Do(HoldEdit.Remove(c, 0, "x")!);
        Assert.Null(HoldEdit.Remove(c, 5, "x"));
        Assert.Equal("gem", Encoding.ASCII.GetString(HoldEdit.ResRefOf(HoldEdit.CarriedOf(c).Single())));
        stack.Do(HoldEdit.TakeOff(c, 0x2, "x")!);
        while (stack.Undo()) { }
        Assert.Null(c.Find(HoldEdit.Worn));
        Assert.Null(c.Find(HoldEdit.Carried));
    }

    [Fact]
    public void The_module_and_an_area_have_sheets_and_music_goes_to_the_git()
    {
        var ifo = new GffStruct { Id = 0xFFFFFFFF };
        ifo.Set("Mod_Entry_Area", GffType.ResRef, Encoding.ASCII.GetBytes("start"));
        ifo.Set("Mod_Entry_X", GffType.Float, BitConverter.SingleToUInt32Bits(1.5f));
        Assert.True(PlaceEdit.IsModule(ifo));
        Assert.False(PlaceEdit.IsArea(ifo));
        var x = Box(PlaceEdit.ModuleFields, "Mod_Entry_X");
        Assert.Equal("1.5", SheetEdit.Shown(ifo, x, Decode, Name));
        var stack = new CommandStack();
        stack.Do(Typed(ifo, x, "12.25")!);
        stack.Do(Typed(ifo, Box(PlaceEdit.ModuleFields, "Mod_OnModLoad"), "x0_start")!);
        Assert.Equal(12.25f, BitConverter.UInt32BitsToSingle(ifo.GetUInt("Mod_Entry_X")));
        Assert.Equal("x0_start", Encoding.ASCII.GetString(ifo.GetRaw("Mod_OnModLoad")!));
        while (stack.Undo()) { }
        Assert.Equal("1.5", SheetEdit.Shown(ifo, x, Decode, Name));
        Assert.Null(ifo.Find("Mod_OnModLoad"));

        var are = new GffStruct { Id = 0xFFFFFFFF };
        are.Set("Tileset", GffType.ResRef, Encoding.ASCII.GetBytes("tin01"));
        are.Set("Tile_List", GffType.List, new List<GffStruct>());
        Assert.True(PlaceEdit.IsArea(are));
        var git = new GffStruct { Id = 0xFFFFFFFF };
        var sound = new GffStruct { Id = 100 };
        sound.Set("MusicDay", GffType.Int, 0u);
        git.Set(PlaceEdit.Sound, GffType.Struct, sound);
        Assert.Same(sound, PlaceEdit.SoundOf(git));
        var day = Box(PlaceEdit.SoundFields, "MusicDay");
        Assert.True(PlaceEdit.IsSound(day));
        Assert.False(PlaceEdit.IsSound(Box(PlaceEdit.AreaFields, "OnEnter")));
        stack.Do(Typed(sound, day, "7")!);
        Assert.Equal(7u, sound.GetUInt("MusicDay"));
        Assert.Null(are.Find("MusicDay"));
        stack.Undo();
        Assert.Equal(0u, sound.GetUInt("MusicDay"));
    }
}
