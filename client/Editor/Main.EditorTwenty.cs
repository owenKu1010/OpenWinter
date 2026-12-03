using Godot;
using OpenWinter.Client.Editor;

namespace OpenWinter.Client;

public partial class Main
{
    /// <summary>--editor-twenty: stage 20 — numbers worked out, local variables, items in items,
    /// area light colours, 2DA columns, journal numbers that follow, palette categories, building,
    /// the module's talk table, and the ERF import.</summary>
    async Task CaptureEditorTwenty(string dir, EditorScreen editor)
    {
        // A creature: Constitution changes the hit points; a variable is added.
        string creature = editor.DevFirstFile(2027);
        GD.Print($"[editor] creature {creature}: chosen {editor.DevChooseBlueprint(creature)}, sheet {editor.DevOpenSheet()}");
        await Wait(0.5);
        string Numbers() => $"HP {editor.DevFieldValue("HitPoints")}/{editor.DevFieldValue("MaxHitPoints")}/{editor.DevFieldValue("CurrentHitPoints")} CR {editor.DevFieldValue("ChallengeRating")} Con {editor.DevFieldValue("Con")}";
        GD.Print($"[editor] creature before: {Numbers()}");
        GD.Print($"[editor] creature set Con: {editor.DevSheetSet("Con", "20")}");
        editor.DevApplySheet();
        await Wait(0.3);
        GD.Print($"[editor] creature after Con 20: {Numbers()}; {editor.DevStatus}");
        editor.DevSheetDo("variable");
        await Wait(0.3);
        if (editor.DevForm is { } variable)
        {
            GD.Print($"[editor] variable: {variable.DevSet(0, "nTest")} {variable.DevSet(1, "int")} {variable.DevSet(2, "7")}");
            GD.Print($"[editor] variable taken {variable.DevTake()}; {editor.DevStatus}");
            await Wait(0.3);
        }
        else GD.Print($"[editor] variable: no form; {editor.DevStatus}");
        GD.Print($"[editor] creature rows: {editor.DevSheetRows}");
        await Shot(dir, "twenty_1_creature");
        // Something carried or worn: its own sheet, then back.
        bool opened = editor.DevChooseSheetRow('v', 0) || editor.DevChooseSheetRow('e', 0) || Enumerable.Range(1, 18).Any(i => editor.DevChooseSheetRow('e', i));
        if (opened)
        {
            editor.DevSheetDo("open");
            await Wait(0.3);
            GD.Print($"[editor] held item: {editor.DevSheet}; {editor.DevStatus}");
            await Shot(dir, "twenty_2_held_item");
            editor.DevSheetDo("back");
            await Wait(0.3);
            GD.Print($"[editor] back: {editor.DevSheet[..Math.Min(80, editor.DevSheet.Length)]}");
        }
        else GD.Print("[editor] the creature holds nothing");
        editor.DevHideSheet();

        // An item: its cost follows its properties; the property list fits the base item.
        string item = editor.DevFirstFile(2025);
        GD.Print($"[editor] item {item}: chosen {editor.DevChooseBlueprint(item)}, sheet {editor.DevOpenSheet()}; cost {editor.DevFieldValue("Cost")}");
        editor.DevSheetDo("property");
        await Wait(0.3);
        if (editor.DevForm is { } property)
        {
            await Shot(dir, "twenty_3_property_form");
            GD.Print($"[editor] property pick: {property.DevSet(1, "·  1")}; note '{property.DevNote}'");
            await Wait(0.3);
            GD.Print($"[editor] property taken {property.DevTake()}; cost now {editor.DevFieldValue("Cost")}; {editor.DevStatus}");
            await Wait(0.3);
        }
        else GD.Print($"[editor] property: no form; {editor.DevStatus}");
        editor.DevHideSheet();

        // The area's light colours.
        GD.Print($"[editor] area sheet: {editor.DevOpenPlaceSheet(false)}; sun fog {editor.DevFieldValue("SunFogColor")}");
        GD.Print($"[editor] set colour: {editor.DevSheetSet("SunFogColor", "#336699")}");
        editor.DevApplySheet();
        await Wait(0.3);
        GD.Print($"[editor] sun fog now {editor.DevFieldValue("SunFogColor")}; {editor.DevStatus}");
        await Shot(dir, "twenty_4_area_colours");
        editor.DevHideSheet();

        // 2DA: rename a column, then take it away.
        GD.Print($"[editor] table opens: {editor.DevOpenTable("gender") ?? "ok"}; {editor.DevTable}");
        GD.Print($"[editor] table cell 0,1: {editor.DevChooseCell(0, 1)}");
        editor.DevTableDo("rename");
        await Wait(0.3);
        if (editor.DevForm is { } rename) GD.Print($"[editor] rename: {rename.DevSet(0, "NAME_N")} taken {rename.DevTake()}; {editor.DevStatus}");
        await Wait(0.3);
        await Shot(dir, "twenty_5_table_renamed");
        editor.DevTableDo("uncolumn");
        await Wait(0.3);
        GD.Print($"[editor] column removed: {editor.DevTable}; {editor.DevStatus}");
        editor.DevUndo();
        editor.DevUndo();
        await Wait(0.3);
        GD.Print($"[editor] both taken back: {editor.DevTable}");

        // The journal: a new entry number, followed by conversations and scripts.
        if (editor.DevOpenJournal() && editor.DevChooseJournal(0, 0))
        {
            GD.Print($"[editor] journal: {editor.DevJournal}");
            editor.DevJournalType(null, id: "777");
            await Wait(0.3);
            GD.Print($"[editor] renumbered: {editor.DevStatus}");
            await Shot(dir, "twenty_6_journal");
            editor.DevUndo();
            editor.DevHideJournal();
        }
        else GD.Print("[editor] no journal entry to renumber");

        // Palette: rename the category of a placeable.
        string placeable = editor.DevFirstFile(2044);
        GD.Print($"[editor] category {placeable}: chosen {editor.DevChooseBlueprint(placeable)}");
        editor.DevChooseCategory();
        await Wait(0.3);
        if (editor.DevForm is { } category)
        {
            GD.Print($"[editor] category rename: {category.DevSet(1, "Rename the category")} {category.DevSet(2, "N 改名")}");
            await Shot(dir, "twenty_7_category_form");
            GD.Print($"[editor] category taken {category.DevTake()}; {editor.DevStatus}");
            await Wait(0.3);
        }
        else GD.Print($"[editor] category: no form; {editor.DevStatus}");

        // Build the module.
        GD.Print($"[editor] build: {editor.DevBuild()}");
        await Wait(0.5);
        await Shot(dir, "twenty_8_build");
        editor.DevModal?.DevAnswer("OK");
        await Wait(0.3);

        // The module's talk table.
        GD.Print($"[editor] module sheet: {editor.DevOpenPlaceSheet(true)}; tlk box {editor.DevSheetSet(OpenWinter.Editor.Commands.ModuleTools.CustomTlk, "n_test_tlk")}");
        editor.DevTalkTable();
        await Wait(0.3);
        if (editor.DevForm is { } talk)
        {
            GD.Print($"[editor] tlk text: {talk.DevSet(1, "N 测试文字")}");
            await Shot(dir, "twenty_9_tlk");
            GD.Print($"[editor] tlk taken {talk.DevTake()}; {editor.DevStatus}");
        }
        else GD.Print($"[editor] tlk: no form; {editor.DevStatus}");
        editor.DevHideSheet();
        GD.Print($"[editor] unsaved {editor.Dirty}");
    }

    /// <summary>--editor-imports file: the hak list and the import of an ERF or another module (the file given).</summary>
    async Task CaptureEditorImports(string dir, EditorScreen editor, string file)
    {
        GD.Print($"[editor] module sheet: {editor.DevOpenPlaceSheet(true)}");
        editor.DevSheetDo("hak");
        await Wait(0.3);
        if (editor.DevForm is { } hak)
        {
            GD.Print($"[editor] hak: {hak.DevSet(0, "cep2_top_v28")} note '{hak.DevNote}'");
            GD.Print($"[editor] hak taken {hak.DevTake()}; {editor.DevStatus}");
            await Wait(0.3);
            GD.Print($"[editor] hak rows: {editor.DevSheetRows}");
            await Shot(dir, "imports_1_hak");
        }
        else GD.Print($"[editor] hak: no form; {editor.DevStatus}");
        editor.DevHideSheet();
        editor.DevImportErf();
        await Wait(0.3);
        if (editor.DevForm is { } import)
        {
            GD.Print($"[editor] import: {import.DevSet(1, file)}");
            await Shot(dir, "imports_2_form");
            GD.Print($"[editor] import taken {import.DevTake()}; {editor.DevStatus}");
            await Wait(0.5);
            await Shot(dir, "imports_3_done");
        }
        else GD.Print($"[editor] import: no form; {editor.DevStatus}");
        GD.Print($"[editor] unsaved {editor.Dirty}");
    }
}
