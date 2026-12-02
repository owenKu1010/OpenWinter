using Godot;
using OpenWinter.Client.Editor;

namespace OpenWinter.Client;

public partial class Main
{
    /// <summary>--editor-place: the sheets of the module and of the shown area, changed, taken back and done again.</summary>
    async Task CaptureEditorPlace(string dir, EditorScreen editor)
    {
        async Task Try(bool module, string shot, params (string Field, string Value)[] set)
        {
            string what = module ? "module" : "area";
            GD.Print($"[editor] {what} sheet opens: {editor.DevOpenPlaceSheet(module)}");
            await Wait(0.5);
            string before = editor.DevSheet;
            GD.Print($"[editor] {what}: {before}");
            foreach (var (field, value) in set) GD.Print($"[editor] {what} set {field}='{value}': {editor.DevSheetSet(field, value)}");
            editor.DevApplySheet();
            await Wait(0.3);
            GD.Print($"[editor] {what} applied: {editor.DevStatus}");
            await Shot(dir, shot);
            string kept = editor.DevSheet;
            GD.Print($"[editor] {what} kept: {kept}");
            editor.DevUndo();
            await Wait(0.3);
            GD.Print($"[editor] {what} taken back: same as before {editor.DevSheet == before}");
            editor.DevRedo();
            await Wait(0.3);
            GD.Print($"[editor] {what} done again: same as kept {editor.DevSheet == kept}; unsaved {editor.Dirty}");
            editor.DevHideSheet();
        }
        await Try(true, "place_1_module", ("Mod_Name", "测试模组"), ("Mod_Entry_X", "300"), ("Mod_Entry_X", "12.5"), ("Mod_XPScale", "150"), ("Mod_OnPlrRest", "x0_rest"));
        await Try(false, "place_2_area", ("Name", "测试区域"), ("ChanceRain", "40"), ("NoRest", "1"), ("MusicDay", "3"), ("MusicBattle", "5"), ("OnEnter", "x0_enter"));
    }
}
