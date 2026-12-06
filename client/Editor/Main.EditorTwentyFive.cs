using Godot;
using OpenWinter.Client.Editor;
using OpenWinter.Editor.Browse;

namespace OpenWinter.Client;

public partial class Main
{
    /// <summary>--editor-twentyfive: stage 25 — a placeable turned over, scaled along one axis, shifted and made a seat.</summary>
    async Task CaptureEditorTwentyFive(string dir, EditorScreen editor)
    {
        var chair = editor.DevObjects.FirstOrDefault(o => o.Kind == AreaObjectKind.Placeable);
        if (chair == null) { GD.Print("[look] no placeable in the area"); return; }
        editor.DevSelect(chair);
        editor.Stage.LookAt(chair);
        editor.Stage.Zoom(0.1f); // close to it: distance 4 m
        await Wait(2.0);
        GD.Print($"[look] before: {editor.DevLook}");
        await Shot(dir, "twentyfive_1_before");
        editor.DevLookForm();
        await Wait(0.3);
        if (editor.DevForm is not { } form) { GD.Print("[look] no form"); return; }
        // Rows: turn, scale, scale axes, shift, seat, seat offset, face, how.
        GD.Print($"[look] turn {form.DevSet(0, "180,0,0")} scale {form.DevSet(1, "1.5")} axes {form.DevSet(2, "1,1,0.5")} shift {form.DevSet(3, "0,0,0.3")}");
        GD.Print($"[look] seat {form.DevSet(4, "1")} offset {form.DevSet(5, "0,0,0.4")} face {form.DevSet(6, "90")} how {form.DevSet(7, "#2")}");
        await Shot(dir, "twentyfive_2_form");
        GD.Print($"[look] taken {form.DevTake()}; {editor.DevStatus}");
        await Wait(1.5);
        GD.Print($"[look] after: {editor.DevLook}");
        await Shot(dir, "twentyfive_3_changed");
        editor.DevUndo();
        await Wait(1.0);
        GD.Print($"[look] undone: {editor.DevLook}");
        await Shot(dir, "twentyfive_4_undone");
        editor.DevRedo();
        await Wait(0.5);
        GD.Print($"[look] redone: {editor.DevLook}");
        editor.DevSave();
        await Wait(3.0);
        GD.Print($"[look] saved; changed {editor.Dirty}");
    }
}
