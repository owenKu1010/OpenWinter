using Godot;
using OpenWinter.Client.Editor;
using OpenWinter.Editor.Browse;
using OpenWinter.Net;

namespace OpenWinter.Client;

public partial class Main
{
    // --editor module --editor-play dir --editor-play-here --editor-sit: a stool made twice as tall and a seat, played in the game.

    /// <summary>In the editor: the first placeable becomes a tall seat, the view centres on it, and the module is saved.</summary>
    async Task<bool> PrepareEditorSit()
    {
        if (_editor is not { } editor) return false;
        var stool = editor.DevObjects.FirstOrDefault(o => o.Kind == AreaObjectKind.Placeable);
        if (stool == null) { GD.Print("[sit] no placeable"); return false; }
        editor.DevSelect(stool);
        editor.Stage.LookAt(stool);
        editor.Stage.Zoom(0.1f);
        await Wait(1.0);
        editor.DevLookForm();
        await Wait(0.3);
        if (editor.DevForm is not { } form) return false;
        GD.Print($"[sit] axes {form.DevSet(2, "1,1,2")}");  // twice as tall
        form.DevSet(4, "1");      // a seat
        GD.Print($"[sit] form taken {form.DevTake()}; {editor.DevLook}");
        editor.DevSave();
        await Wait(3.0);
        GD.Print($"[sit] saved; changed {editor.Dirty}");
        return true;
    }

    /// <summary>In the game: the nearest placeable's size, then the character uses it.</summary>
    async Task PlayEditorSit(string dir)
    {
        for (int i = 0; i < 900 && (_session == null || _session.Area == null || _session.Controlled == null); i++) await Wait(0.1);
        if (_session?.Controlled is not { } me) { GD.Print("[sit] no character after 90 s"); ExitToMainMenu(); return; }
        await Wait(3);
        var seat = _session.Objects.Values.Where(o => o.Kind == ObjectKind.Placeable)
            .OrderBy(o => o.NetPosition.DistanceTo(me.NetPosition)).FirstOrDefault();
        if (seat == null) { GD.Print("[sit] no placeable near"); ExitToMainMenu(); return; }
        var part = seat.GetChildren().OfType<Node3D>().FirstOrDefault();
        GD.Print($"[sit] nearest placeable {seat.DisplayName} {seat.NetPosition.DistanceTo(me.NetPosition):0.0} m away; model scale {part?.Transform.Basis.Scale}");
        await PressKey(Key.Enter); // the module's expansion pack notice
        await Wait(1);
        await Shot(dir, "sit_1_before");
        _session.Send(new ActionRequestMessage { Action = ActionKind.Use, Target = seat.ObjectId }.Write());
        for (int i = 0; i < 8; i++)
        {
            await Wait(0.5);
            GD.Print($"[sit] {i * 0.5 + 0.5:0.0}s: {me.NetPosition.DistanceTo(seat.NetPosition):0.00} m from the seat");
        }
        await Shot(dir, "sit_2_seated");
        GD.Print($"[sit] player at {me.NetPosition}, seat at {seat.NetPosition}");
        ExitToMainMenu();
    }
}
