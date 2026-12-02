using Godot;
using OpenWinter.Client.Editor;

namespace OpenWinter.Client;

public partial class Main
{
    /// <summary>--editor-twentytwo: stage 22 — the plot wizard, and creatures and armour shown on a body beside the sheet.</summary>
    async Task CaptureEditorTwentyTwo(string dir, EditorScreen editor)
    {
        // A creature beside its sheet.
        string creature = editor.DevFirstFile(2027);
        GD.Print($"[editor] creature {creature}: chosen {editor.DevChooseBlueprint(creature)}, sheet {editor.DevOpenSheet()}");
        await Wait(2.0);
        GD.Print($"[editor] creature preview: {editor.DevSheetPreview}");
        await Shot(dir, "twentytwo_1_creature_preview");
        editor.DevHideSheet();

        // Armour worn by a plain human; another torso shows at once.
        string item = editor.DevFirstFile(2025);
        GD.Print($"[editor] item {item}: chosen {editor.DevChooseBlueprint(item)}, sheet {editor.DevOpenSheet()}; torso {editor.DevFieldValue("ArmorPart_Torso")}");
        await Wait(2.0);
        GD.Print($"[editor] armour preview: {editor.DevSheetPreview}");
        await Shot(dir, "twentytwo_2_armour_preview");
        GD.Print($"[editor] torso set {editor.DevSheetSet("ArmorPart_Torso", "7")}");
        editor.DevApplySheet();
        await Wait(2.0);
        GD.Print($"[editor] armour preview after: {editor.DevSheetPreview}; {editor.DevStatus}");
        await Shot(dir, "twentytwo_3_armour_changed");
        editor.DevUndo();
        editor.DevHideSheet();

        // The plot wizard: a fetch quest; its six scripts compile against the game's nwscript.nss.
        editor.DevPlotWizard();
        await Wait(0.3);
        if (editor.DevForm is { } plot)
        {
            GD.Print($"[editor] plot: tag {plot.DevSet(0, "ow_ring")} name {plot.DevSet(1, "失落的戒指")} task {plot.DevSet(2, "旅店老板丢了戒指，要我找回来。")} done {plot.DevSet(3, "我把戒指还给了老板。")} offer {plot.DevSet(4, "你能帮我找回戒指吗？")} item {plot.DevSet(12, "ow_ring")}");
            await Shot(dir, "twentytwo_4_plot_wizard");
            GD.Print($"[editor] plot taken {plot.DevTake()}; note '{plot.DevNote}'; {editor.DevStatus}");
            await Wait(0.5);
        }
        else GD.Print($"[editor] plot: no form; {editor.DevStatus}");
        if (editor.DevOpenJournal())
        {
            await Wait(0.3);
            GD.Print($"[editor] journal: {editor.DevJournal}");
            await Shot(dir, "twentytwo_5_plot_journal");
            editor.DevHideJournal();
        }
        if (editor.DevOpenDialog("ow_ring"))
        {
            await Wait(0.5);
            GD.Print($"[editor] plot dialog: {editor.DevDialog}");
            await Shot(dir, "twentytwo_6_plot_dialog");
        }
        else GD.Print("[editor] plot dialog: none");
        GD.Print($"[editor] can undo {editor.DevCanUndo}");
    }
}
