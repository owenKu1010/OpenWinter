using Godot;

namespace OpenWinter.Client;

public partial class Main
{
    /// <summary>
    /// --verify-native: the windows that replaced PRC8's handbook pages and class windows, opened against the real server
    /// (after zh-rel was merged in): the character gets gold, experience and Epic Spellcasting on the server, then the
    /// epic spell, legacy weapon, shapechange and spell thematics windows are asked for one after another, and the
    /// spellbook (its class row: reset, shapechange, thematics), each shot (80_native_*). A window the server leaves
    /// closed is said in the log, not faked.
    /// </summary>
    async Task VerifyNativeWindows(string dir)
    {
        if (_server?.World.Get<OpenWinter.Game.Objects.Creature>(_session.ControlledId) is not { } pc) { GD.PrintErr("[verify] no server creature"); return; }
        if (FindNode(GetTree().Root, n => n is UI.Hud) is UI.Hud popupsOf) HidePopups(popupsOf);
        if (Spellbook.Visible) Spellbook.Toggle();
        const int EpicSpellcasting = 4073;
        if (!pc.Feats.Contains(EpicSpellcasting)) pc.Feats.Add(EpicSpellcasting);
        pc.Gold = Math.Max(pc.Gold, 500000);
        pc.Experience = Math.Max(pc.Experience, 300000);
        _server.World.MarkChanged(pc);
        await Wait(1);

        async Task Try(string name, Func<UI.UiTheme.Window?> find, Action open)
        {
            open();
            await Wait(3);
            var w = find();
            GD.Print($"[verify] native {name}: " + (w is { Visible: true } ? "open" : "not opened by the server"));
            await Shot(dir, "80_native_" + name);
            if (w != null) w.Visible = false;
        }

        UI.UiTheme.Window? Of<T>() where T : UI.UiTheme.Window => FindNode(GetTree().Root, n => n is T) as T;
        await Try("epic", Of<UI.EpicWindow>, () => (Of<UI.EpicWindow>() as UI.EpicWindow)?.Open());
        await Try("legacy", Of<UI.LegacyWindow>, () => (Of<UI.LegacyWindow>() as UI.LegacyWindow)?.Open());
        await Try("shape", Of<UI.ShapeWindow>, () => UI.ShapeWindow.Instance?.Open());
        await Try("thematic", Of<UI.ThematicWindow>, () => UI.ThematicWindow.Instance?.Open());
        GD.Print($"[verify] native flags: epic {UI.EpicWindow.Native} legacy {UI.LegacyWindow.Native} reset {UI.SpellbookPanel.ResetNative} shapes {UI.ShapeWindow.HasShapes} thematic {UI.ThematicWindow.HasFeat}");

        if (!Spellbook.Visible) Spellbook.Toggle();
        await Wait(2);
        await Shot(dir, "81_native_spellbook");
        if (Spellbook.Visible) Spellbook.Toggle();
    }
}
