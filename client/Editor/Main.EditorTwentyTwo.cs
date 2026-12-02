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
            GD.Print($"[editor] plot: tag {plot.DevSet(2, "ow_ring")} name {plot.DevSet(3, "失落的戒指")} task {plot.DevSet(4, "旅店老板丢了戒指，要我找回来。")} done {plot.DevSet(5, "我把戒指还给了老板。")} offer {plot.DevSet(6, "你能帮我找回戒指吗？")} item {plot.DevSet(14, "ow_ring")}");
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

        // A kill quest written in simplified Chinese, and an escort quest.
        foreach (var (tag, kind, target, offer) in new[] { ("ow_wolf", "#1", "ow_wolf_big", "林子里那头大狼得除掉。"), ("ow_lost", "#2", "ow_lost_boy", "我儿子迷路了，带他回来好吗？") })
        {
            editor.DevPlotWizard();
            await Wait(0.3);
            if (editor.DevForm is not { } form) { GD.Print($"[editor] plot {tag}: no form"); continue; }
            GD.Print($"[editor] plot {tag}: kind {form.DevSet(0, kind)} language {form.DevSet(1, "#6")} tag {form.DevSet(2, tag)} name {form.DevSet(3, tag)} task {form.DevSet(4, offer)} done {form.DevSet(5, "完成了。")} offer {form.DevSet(6, offer)} target {form.DevSet(14, target)}");
            if (tag == "ow_lost") await Shot(dir, "twentytwo_7_escort_wizard");
            GD.Print($"[editor] plot {tag} taken {form.DevTake()}; note '{form.DevNote}'; {editor.DevStatus}");
            await Wait(0.3);
        }
        if (editor.DevOpenDialog("ow_lost"))
        {
            await Wait(0.5);
            GD.Print($"[editor] escort dialog: {editor.DevDialog}");
            await Shot(dir, "twentytwo_8_escort_dialog");
        }
        GD.Print($"[editor] can undo {editor.DevCanUndo}");
    }
}
