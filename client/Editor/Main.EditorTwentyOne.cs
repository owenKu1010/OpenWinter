using Godot;
using OpenWinter.Client.Editor;

namespace OpenWinter.Client;

public partial class Main
{
    /// <summary>--editor-twentyone: stage 21 — spells and special abilities, a property changed in
    /// place, the script wizard, the journal in another language, and a tileset changed.</summary>
    async Task CaptureEditorTwentyOne(string dir, EditorScreen editor)
    {
        // A creature: a spell and a special ability.
        string creature = editor.DevFirstFile(2027);
        GD.Print($"[editor] creature {creature}: chosen {editor.DevChooseBlueprint(creature)}, sheet {editor.DevOpenSheet()}");
        await Wait(0.5);
        editor.DevSheetDo("spell");
        await Wait(0.3);
        if (editor.DevForm is { } spell)
        {
            GD.Print($"[editor] spell: level {spell.DevSet(1, "1")}");
            await Wait(0.2);
            GD.Print($"[editor] spell pick {spell.DevSet(4, "·  2")}"); // the list shows the first rows before anything is typed
            await Shot(dir, "twentyone_1_spell_form");
            GD.Print($"[editor] spell taken {spell.DevTake()}; {editor.DevStatus}");
            await Wait(0.3);
            if (editor.DevForm == spell) spell.QueueFree();
        }
        else GD.Print($"[editor] spell: no form; {editor.DevStatus}");
        editor.DevSheetDo("ability");
        await Wait(0.3);
        if (editor.DevForm is { } ability)
        {
            GD.Print($"[editor] ability: filter {ability.DevSet(0, "Fireball")} pick {ability.DevSet(1, "Fireball")} level {ability.DevSet(2, "9")}");
            GD.Print($"[editor] ability taken {ability.DevTake()}; {editor.DevStatus}");
            await Wait(0.3);
        }
        else GD.Print($"[editor] ability: no form; {editor.DevStatus}");
        GD.Print($"[editor] creature rows: {editor.DevSheetRows}");
        await Shot(dir, "twentyone_2_creature_spells");
        editor.DevHideSheet();

        // An item: add a property, then change it in place.
        string item = editor.DevFirstFile(2025);
        GD.Print($"[editor] item {item}: chosen {editor.DevChooseBlueprint(item)}, sheet {editor.DevOpenSheet()}; cost {editor.DevFieldValue("Cost")}");
        editor.DevSheetDo("property");
        await Wait(0.3);
        if (editor.DevForm is { } property) { GD.Print($"[editor] property pick {property.DevSet(1, "·  1")} taken {property.DevTake()}"); await Wait(0.3); }
        if (editor.DevChooseSheetRow('p', 0))
        {
            editor.DevSheetDo("change property");
            await Wait(0.3);
            if (editor.DevForm is { } change)
            {
                await Shot(dir, "twentyone_3_change_property");
                GD.Print($"[editor] change taken {change.DevTake()}; {editor.DevStatus}");
                await Wait(0.3);
            }
            else GD.Print($"[editor] change: no form; {editor.DevStatus}");
        }
        else GD.Print("[editor] the item has no property to change");
        editor.DevHideSheet();

        // The script wizard: a script that does things, and a condition; both compile against the game's nwscript.nss.
        editor.DevScriptWizard(false);
        await Wait(0.3);
        if (editor.DevForm is { } wizard)
        {
            GD.Print($"[editor] wizard: name {wizard.DevSet(0, "ow_wiz_do")} who {wizard.DevSet(1, "itself")} step {wizard.DevSet(2, "Heal fully")} step {wizard.DevSet(4, "Say a line aloud")}");
            await Shot(dir, "twentyone_4_script_wizard");
            GD.Print($"[editor] wizard taken {wizard.DevTake()}; note '{wizard.DevNote}'; {editor.DevStatus}");
            await Wait(0.5);
            GD.Print($"[editor] wizard script: {editor.DevScript}");
            await Shot(dir, "twentyone_5_wizard_script");
            editor.DevHideScript();
        }
        editor.DevScriptWizard(true);
        await Wait(0.3);
        if (editor.DevForm is { } condition)
        {
            GD.Print($"[editor] condition: name {condition.DevSet(0, "ow_wiz_if")} test {condition.DevSet(2, "Is female")}");
            GD.Print($"[editor] condition taken {condition.DevTake()}; note '{condition.DevNote}'; {editor.DevStatus}");
            await Wait(0.3);
            editor.DevHideScript();
        }

        // The journal in another language.
        if (editor.DevOpenJournal() && editor.DevChooseJournal(0, 0))
        {
            GD.Print($"[editor] journal first language: '{editor.DevJournalText}'");
            editor.DevJournalLanguage(7); // Chinese (simplified)
            await Wait(0.2);
            GD.Print($"[editor] journal in Chinese: '{editor.DevJournalText}'");
            editor.DevJournalType("中文条目");
            await Wait(0.3);
            editor.DevJournalLanguage(7);
            GD.Print($"[editor] journal in Chinese after: '{editor.DevJournalText}'");
            editor.DevJournalLanguage(0);
            await Wait(0.2);
            GD.Print($"[editor] journal first language after: '{editor.DevJournalText}'; {editor.DevStatus}");
            await Shot(dir, "twentyone_6_journal_language");
            editor.DevUndo();
            editor.DevHideJournal();
        }
        else GD.Print("[editor] journal: none");

        // The area's tileset.
        GD.Print($"[editor] area before: {editor.DevArea}");
        editor.DevChangeTileset();
        await Wait(0.3);
        if (editor.DevForm is { } tileset)
        {
            GD.Print($"[editor] tileset pick {tileset.DevSet(0, "")}");
            await Shot(dir, "twentyone_7_tileset_form");
            GD.Print($"[editor] tileset taken {tileset.DevTake()}; note '{tileset.DevNote}'; {editor.DevStatus}");
            await Wait(1.5);
            GD.Print($"[editor] area after: {editor.DevArea}");
            await Shot(dir, "twentyone_8_tileset_changed");
            editor.DevUndo();
            await Wait(1.0);
            GD.Print($"[editor] area after undo: {editor.DevArea}");
        }
        else GD.Print($"[editor] tileset: no form; {editor.DevStatus}");
        GD.Print($"[editor] can undo {editor.DevCanUndo}");
    }
}
