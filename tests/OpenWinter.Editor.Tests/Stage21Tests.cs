using System.Text;
using OpenWinter.Editor.Commands;
using OpenWinter.Editor.Storage;
using Xunit;

namespace OpenWinter.Editor.Tests;

/// <summary>Stage 21: spells and special abilities, a property changed in place, slots and feats, containers, lists moved several at once, the script wizard.</summary>
public sealed class Stage21Tests
{
    static GffStruct Creature(int classes = 1)
    {
        var c = new GffStruct();
        for (int i = 0; i < classes; i++)
        {
            var entry = new GffStruct { Id = 2 };
            entry.Set("Class", GffType.Int, (uint)i);
            entry.Set("ClassLevel", GffType.Short, 1u);
            new InsertStructCommand(c, CreatureEdit.Classes, i, entry, "x").Do();
        }
        return c;
    }

    [Fact]
    public void A_spell_is_given_known_or_ready_and_taken_away()
    {
        var c = Creature();
        var stack = new CommandStack();
        stack.Do(SpellEdit.AddSpell(c, 0, 1, 31, false, 0, "s")!);
        Assert.Null(SpellEdit.AddSpell(c, 0, 1, 31, false, 0, "s")); // known twice: no
        stack.Do(SpellEdit.AddSpell(c, 0, 1, 31, true, 0, "s")!);
        stack.Do(SpellEdit.AddSpell(c, 0, 1, 31, true, 0, "s")!); // ready twice: yes
        Assert.Null(SpellEdit.AddSpell(c, 1, 1, 31, false, 0, "s")); // no such class entry
        Assert.Null(SpellEdit.AddSpell(c, 0, 10, 31, false, 0, "s"));
        var all = SpellEdit.Spells(c);
        Assert.Equal(3, all.Count);
        Assert.Equal(1, all.Count(k => !k.Memorized));
        var ready = all.Last();
        Assert.Equal((0, 1, true, 1), SpellEdit.FromCode(SpellEdit.Code(ready)));
        stack.Do(SpellEdit.RemoveSpell(c, SpellEdit.Code(ready), "r")!);
        Assert.Equal(2, SpellEdit.Spells(c).Count);
        stack.Undo(); stack.Undo(); stack.Undo(); stack.Undo();
        Assert.Empty(SpellEdit.Spells(c));
    }

    [Fact]
    public void A_special_ability_keeps_its_caster_level()
    {
        var c = Creature();
        var stack = new CommandStack();
        stack.Do(SpellEdit.AddAbility(c, 100, 7, "a")!);
        stack.Do(SpellEdit.AddAbility(c, 100, 7, "a")!);
        Assert.Equal(2, SpellEdit.AbilitiesOf(c).Count);
        Assert.Equal(7u, SpellEdit.AbilitiesOf(c)[0].GetUInt("SpellCasterLevel"));
        stack.Do(SpellEdit.RemoveAbility(c, 0, "r")!);
        Assert.Single(SpellEdit.AbilitiesOf(c));
        stack.Undo(); stack.Undo(); stack.Undo();
        Assert.Empty(SpellEdit.AbilitiesOf(c));
    }

    [Fact]
    public void A_property_is_changed_in_its_place()
    {
        var item = new GffStruct();
        var stack = new CommandStack();
        stack.Do(ItemEdit.Add(item, new ItemEdit.Property(1, 0, 2, 1, 255, 0), "a")!);
        stack.Do(ItemEdit.Add(item, new ItemEdit.Property(6, 0, 2, 3, 255, 0), "a")!);
        stack.Do(SpellEdit.ChangeProperty(item, 0, new ItemEdit.Property(1, 0, 2, 5, 255, 0), "c")!);
        Assert.Equal(2, ItemEdit.PropertiesOf(item).Count);
        Assert.Equal(5, ItemEdit.Read(ItemEdit.PropertiesOf(item)[0]).CostValue);
        Assert.Equal(6, ItemEdit.Read(ItemEdit.PropertiesOf(item)[1]).Type);
        stack.Undo();
        Assert.Equal(1, ItemEdit.Read(ItemEdit.PropertiesOf(item)[0]).CostValue);
    }

    [Fact]
    public void Slots_and_feats_come_from_the_base_item_table()
    {
        string Cell(string table, int row, string column) => (row, column) switch
        {
            (1, "EquipableSlots") => "0x00030",
            (2, "EquipableSlots") => "2",
            (1, "ReqFeat0") => "44",
            (1, "ReqFeat1") => "45",
            _ => "****",
        };
        Assert.True(SpellEdit.FitsSlot(1, 0x10, Cell));
        Assert.False(SpellEdit.FitsSlot(1, 0x2, Cell));
        Assert.True(SpellEdit.FitsSlot(2, 0x2, Cell));
        var c = Creature();
        Assert.Equal([44, 45], SpellEdit.LackingFeats(c, 1, Cell));
        new CommandStack().Do(CreatureEdit.AddFeat(c, 45, "f")!);
        Assert.Empty(SpellEdit.LackingFeats(c, 1, Cell));
        Assert.Empty(SpellEdit.LackingFeats(c, 2, Cell));
    }

    [Fact]
    public void An_item_given_to_a_placeable_makes_it_a_container()
    {
        var chest = new GffStruct();
        chest.Set("Useable", GffType.Byte, 1u);
        chest.Set("Static", GffType.Byte, 0u);
        chest.Set("HasInventory", GffType.Byte, 0u);
        var stack = new CommandStack();
        stack.Do(HoldEdit.Add(chest, HoldEdit.Named(Encoding.ASCII.GetBytes("nw_it_gold001"), false), null, "h"));
        Assert.Equal(1u, chest.GetUInt("HasInventory"));
        Assert.Single(HoldEdit.CarriedOf(chest));
        stack.Undo();
        Assert.Equal(0u, chest.GetUInt("HasInventory"));
        Assert.Empty(HoldEdit.CarriedOf(chest));
    }

    static List<GffStruct> Letters(string s) => s.Select(ch => { var g = new GffStruct(); g.Set("L", GffType.Byte, (uint)ch); return g; }).ToList();
    static string Read(List<GffStruct> l) => string.Concat(l.Select(g => (char)g.GetUInt("L")));

    [Fact]
    public void Several_entries_step_and_drop_together()
    {
        var list = Letters("abcdef");
        var stack = new CommandStack();
        stack.Do(ListOrder.Step(list, [1, 2], -1, "m")!);
        Assert.Equal("bcadef", Read(list));
        Assert.Null(ListOrder.Step(list, [0, 3], -1, "m")); // the first can go no higher
        stack.Do(ListOrder.Drop(list, [0, 1], 4, "m")!); // b, c dropped onto e from above: after it
        Assert.Equal("adebcf", Read(list));
        stack.Do(ListOrder.Drop(list, [5], 1, "m")!); // f dropped onto d from below: before it
        Assert.Equal("afdebc", Read(list));
        Assert.Null(ListOrder.Drop(list, [1], 1, "m"));
        stack.Undo(); stack.Undo(); stack.Undo();
        Assert.Equal("abcdef", Read(list));
    }

    [Fact]
    public void The_wizard_writes_plain_script()
    {
        var steps = new List<ScriptWizard.Step>
        {
            new(ScriptWizard.Act.GiveGold, Number: 50),
            new(ScriptWizard.Act.TakeItem, "Key\"1"),
            new(ScriptWizard.Act.Journal, "q_main", 2),
        };
        string a = ScriptWizard.Action(steps, ScriptWizard.Who.Speaker);
        Assert.Contains("void main()", a);
        Assert.Contains("object oPC = GetPCSpeaker();", a);
        Assert.Contains("GiveGoldToCreature(oPC, 50);", a);
        Assert.Contains("GetItemPossessedBy(oPC, \"Key\\\"1\")", a);
        Assert.Contains("object oItem;", a);
        Assert.Contains("AddJournalQuestEntry(\"q_main\", 2, oPC);", a);
        Assert.Equal(a.Count(ch => ch == '{'), a.Count(ch => ch == '}'));

        string c = ScriptWizard.Condition([new(ScriptWizard.Ask.GoldAtLeast, Number: 10), new(ScriptWizard.Ask.IsFemale, Not: true)], ScriptWizard.Who.Entering, any: false);
        Assert.Contains("int StartingConditional()", c);
        Assert.Contains("GetEnteringObject()", c);
        Assert.Contains("GetGold(oPC) >= 10", c);
        Assert.Contains("&& !(GetGender(oPC) == GENDER_FEMALE)", c);

        Assert.NotNull(ScriptWizard.Refusal(new ScriptWizard.Step(ScriptWizard.Act.GiveItem, " ")));
        Assert.NotNull(ScriptWizard.Refusal(new ScriptWizard.Step(ScriptWizard.Act.GiveGold, Number: 0)));
        Assert.Null(ScriptWizard.Refusal(new ScriptWizard.Step(ScriptWizard.Act.Heal)));
        Assert.NotNull(ScriptWizard.Refusal(new ScriptWizard.Test(ScriptWizard.Ask.HasItem)));
    }
}
