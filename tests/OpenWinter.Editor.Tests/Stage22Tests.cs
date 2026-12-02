using System.Text;
using OpenWinter.Editor.Commands;
using OpenWinter.Editor.Storage;
using Xunit;

namespace OpenWinter.Editor.Tests;

/// <summary>Stage 22: the plot wizard's quest, conversation and scripts.</summary>
public sealed class Stage22Tests
{
    static PlotWizard.Plot Plot(string item = "ow_ring", int gold = 100, int xp = 50) =>
        new("ow_ring", "The lost ring", "Find the ring.", "The ring is back.", "Find my ring?", "Yes.", "No.",
            "Found it?", "Not yet.", "My ring!", "Here.", "Thanks.", item, gold, xp);

    static byte[] Ascii(string s) => Encoding.ASCII.GetBytes(s);
    static string Text(GffStruct line) => Encoding.ASCII.GetString(((GffLocString)line.Find("Text")!.Value!).Texts[0].Raw);
    static string Ref(GffStruct s, string field) => Encoding.ASCII.GetString(s.GetRaw(field) ?? []);

    [Fact]
    public void Refusals()
    {
        bool None(string _) => false;
        Assert.Null(PlotWizard.Refusal(Plot(), None, None, None));
        Assert.NotNull(PlotWizard.Refusal(Plot() with { Tag = "" }, None, None, None));
        Assert.NotNull(PlotWizard.Refusal(Plot() with { Tag = "much_too_long_tag" }, None, None, None));
        Assert.NotNull(PlotWizard.Refusal(Plot() with { Tag = "Ow ring" }, None, None, None));
        Assert.NotNull(PlotWizard.Refusal(Plot() with { Done = " " }, None, None, None));
        Assert.NotNull(PlotWizard.Refusal(Plot(), s => s == "ow_ring_win", None, None));
        Assert.NotNull(PlotWizard.Refusal(Plot(), None, d => d == "ow_ring", None));
        Assert.NotNull(PlotWizard.Refusal(Plot(), None, None, q => q == "ow_ring"));
    }

    [Fact]
    public void Scripts()
    {
        var scripts = PlotWizard.Scripts(Plot()).ToDictionary(s => s.Name, s => s.Source);
        Assert.Equal(6, scripts.Count);
        Assert.Contains("!(GetLocalInt(oPC, \"NW_JOURNAL_ENTRY\" + \"ow_ring\") >= 1)", scripts["ow_ring_new"]);
        Assert.Contains("GetItemPossessedBy(oPC, \"ow_ring\")", scripts["ow_ring_rdy"]);
        Assert.Contains("!(GetLocalInt(oPC, \"NW_JOURNAL_ENTRY\" + \"ow_ring\") >= 2)", scripts["ow_ring_on"]);
        Assert.Contains("AddJournalQuestEntry(\"ow_ring\", 1, oPC);", scripts["ow_ring_go"]);
        string win = scripts["ow_ring_win"];
        Assert.Contains("GiveGoldToCreature(oPC, 100);", win);
        Assert.Contains("AddJournalQuestEntry(\"ow_ring\", 2, oPC);", win);
        Assert.True(win.IndexOf("oItem", StringComparison.Ordinal) < win.IndexOf("AddJournalQuestEntry", StringComparison.Ordinal));
        foreach (string source in scripts.Values) Assert.Equal(source.Count(c => c == '{'), source.Count(c => c == '}'));

        var bare = PlotWizard.Scripts(Plot(item: "", gold: 0, xp: 0)).ToDictionary(s => s.Name, s => s.Source);
        Assert.Contains("GetLocalInt(oPC, \"ow_ring_ok\") == 1", bare["ow_ring_rdy"]);
        Assert.DoesNotContain("oItem", bare["ow_ring_win"]);
        Assert.DoesNotContain("GiveGold", bare["ow_ring_win"]);
    }

    [Fact]
    public void Conversation()
    {
        var doc = PlotWizard.Dialog(Plot(), Ascii);
        var root = GffDocument.Load(doc.ToBytes()).Root;
        var starts = root.GetList(DialogEdit.Starts);
        var entries = root.GetList(DialogEdit.Entries);
        var replies = root.GetList(DialogEdit.Replies);
        Assert.Equal(4, starts.Count);
        Assert.Equal(["ow_ring_end", "ow_ring_rdy", "ow_ring_on", ""], starts.Select(s => Ref(s, "Active")));
        Assert.Equal(["Thanks.", "My ring!", "Found it?", "Find my ring?"], starts.Select(s => Text(entries[(int)s.GetUInt("Index")])));
        Assert.Equal(4, replies.Count);
        var offer = entries[(int)starts[3].GetUInt("Index")].GetList("RepliesList");
        Assert.Equal(2, offer.Count);
        var accept = replies[(int)offer[0].GetUInt("Index")];
        Assert.Equal("Yes.", Text(accept));
        Assert.Equal("ow_ring_go", Ref(accept, "Script"));
        Assert.Equal(1u, accept.GetUInt(JournalEdit.LineEntry));
        var handIn = replies[(int)entries[(int)starts[1].GetUInt("Index")].GetList("RepliesList")[0].GetUInt("Index")];
        Assert.Equal("ow_ring_win", Ref(handIn, "Script"));
        Assert.Empty(entries[(int)starts[0].GetUInt("Index")].GetList("RepliesList"));
    }

    [Fact]
    public void Journal()
    {
        var made = PlotWizard.Journal(null, Plot(), Ascii);
        var quest = made.Root.GetList(JournalEdit.Quests).Single();
        Assert.Equal("ow_ring", Ref(quest, "Tag"));
        var entries = quest.GetList(JournalEdit.Entries);
        Assert.Equal([1u, 2u], entries.Select(e => e.GetUInt("ID")));
        Assert.Equal([0u, 1u], entries.Select(e => e.GetUInt("End")));
        Assert.Equal("The ring is back.", Text(entries[1]));
        Assert.True(PlotWizard.HasQuest(made.Root, "OW_RING"));

        var again = PlotWizard.Journal(made, Plot() with { Tag = "ow_two" }, Ascii);
        Assert.Same(made, again);
        Assert.Equal(2, made.Root.GetList(JournalEdit.Quests).Count);
    }

    [Fact]
    public void Armour_shows_its_parts_and_colours_on_the_sheet()
    {
        var armour = new GffStruct();
        armour.Set("BaseItem", GffType.Int, 16u);
        armour.Set("ArmorPart_Torso", GffType.Byte, 14u);
        armour.Set("ModelPart1", GffType.Byte, 1u);
        armour.Set("Cloth1Color", GffType.Byte, 3u);
        var fields = ItemEdit.FieldsOf(armour).Select(f => f.Field).ToList();
        Assert.Contains("ArmorPart_Torso", fields);
        Assert.Contains("ArmorPart_Robe", fields);
        Assert.Contains("Metal2Color", fields);
        Assert.DoesNotContain("ModelPart1", fields);
        Assert.Equal(ItemEdit.Fields.Length + 19 + 6, fields.Count);

        var sword = new GffStruct();
        sword.Set("BaseItem", GffType.Int, 1u);
        sword.Set("ModelPart1", GffType.Byte, 11u);
        Assert.Equal(ItemEdit.Fields.Length + 3, ItemEdit.FieldsOf(sword).Length);
    }

    [Fact]
    public void Kill_and_escort_quests_ask_of_their_creature()
    {
        bool None(string _) => false;
        Assert.NotNull(PlotWizard.Refusal(Plot(item: "") with { What = PlotWizard.Kind.Kill }, None, None, None));
        Assert.NotNull(PlotWizard.Refusal(Plot(item: "") with { What = PlotWizard.Kind.Escort }, None, None, None));

        var kill = PlotWizard.Scripts(Plot(item: "ow_wolf") with { What = PlotWizard.Kind.Kill }).ToDictionary(s => s.Name, s => s.Source);
        Assert.Contains("GetIsDead(GetObjectByTag(\"ow_wolf\"))", kill["ow_ring_rdy"]);
        Assert.DoesNotContain("oItem", kill["ow_ring_win"]);

        var escort = PlotWizard.Scripts(Plot(item: "ow_boy") with { What = PlotWizard.Kind.Escort }).ToDictionary(s => s.Name, s => s.Source);
        Assert.Contains("GetDistanceBetween(GetObjectByTag(\"ow_boy\"), OBJECT_SELF) <= 10.0", escort["ow_ring_rdy"]);
        Assert.Contains("AddHenchman(oPC, GetObjectByTag(\"ow_boy\"));", escort["ow_ring_go"]);
        Assert.Contains("RemoveHenchman(oPC, GetObjectByTag(\"ow_boy\"));", escort["ow_ring_win"]);
        Assert.DoesNotContain("oItem", escort["ow_ring_win"]);
        foreach (string source in escort.Values.Concat(kill.Values)) Assert.Equal(source.Count(c => c == '('), source.Count(c => c == ')'));
    }

    [Fact]
    public void The_texts_are_written_in_the_chosen_language()
    {
        var plot = Plot() with { Language = 260 };
        var dialog = GffDocument.Load(PlotWizard.Dialog(plot, Ascii).ToBytes()).Root;
        Assert.All(dialog.GetList(DialogEdit.Entries).Concat(dialog.GetList(DialogEdit.Replies)),
            line => Assert.Equal(260u, ((GffLocString)line.Find("Text")!.Value!).Texts.Single().Id));
        var quest = PlotWizard.Journal(null, plot, Ascii).Root.GetList(JournalEdit.Quests).Single();
        Assert.Equal(260u, ((GffLocString)quest.Find("Name")!.Value!).Texts.Single().Id);
        Assert.All(quest.GetList(JournalEdit.Entries), e => Assert.Equal(260u, ((GffLocString)e.Find("Text")!.Value!).Texts.Single().Id));
    }

    [Fact]
    public void Part_numbers_above_255_go_into_the_wide_field()
    {
        var armour = new GffStruct();
        armour.Set("ArmorPart_Torso", GffType.Byte, 14u);
        var torso = ItemEdit.ArmorFields.Single(f => f.Field == "ArmorPart_Torso");
        Assert.Equal(SheetKind.Part, torso.Kind);
        string Shown() => SheetEdit.Shown(armour, torso, Encoding.ASCII.GetString, _ => "");
        IEditCommand? Change(string typed) => SheetEdit.Change(armour, torso, typed, Shown(), TextKind.Ascii, Encoding.ASCII.GetString, 0, "part");

        Assert.Equal("14", Shown());
        Change("20")!.Do();
        Assert.Null(armour.Find("xArmorPart_Torso"));
        var wide = Change("300")!;
        wide.Do();
        Assert.Equal(255u, armour.GetUInt("ArmorPart_Torso"));
        Assert.Equal(300u, armour.GetUInt("xArmorPart_Torso"));
        Assert.Equal("300", Shown());
        Change("12")!.Do(); // the wide field, once there, keeps the number too
        Assert.Equal(12u, armour.GetUInt("ArmorPart_Torso"));
        Assert.Equal(12u, armour.GetUInt("xArmorPart_Torso"));
        Assert.Null(Change("12"));
        Assert.Throws<FieldEditException>(() => Change("70000"));
        Assert.Throws<FieldEditException>(() => Change("-1"));

        var creature = new GffStruct();
        creature.Set("BodyPart_Torso", GffType.Byte, 1u);
        var chest = CreatureEdit.Fields.Single(f => f.Field == "BodyPart_Torso");
        Assert.Equal(SheetKind.Part, chest.Kind);
        var undo = SheetEdit.Change(creature, chest, "256", "1", TextKind.Ascii, Encoding.ASCII.GetString, 0, "part")!;
        undo.Do();
        Assert.Equal(256u, creature.GetUInt("xBodyPart_Torso"));
        undo.Undo();
        Assert.Null(creature.Find("xBodyPart_Torso"));
        Assert.Equal(1u, creature.GetUInt("BodyPart_Torso"));
    }
}
