using Godot;
using OpenWinter.Client.UI;

namespace OpenWinter.Client;

public partial class Main
{
    /// <summary>
    /// --verify-cheat: the cheat console (CCOH batch 4, request 459, FORK_API 73) against the real local server: opened from
    /// the HUD's menu entry, each page shot; the gold set, the creature scaled up, the log read and its last change undone.
    /// </summary>
    async Task VerifyCheat(string dir)
    {
        static IEnumerable<Node> All(Node n) => n.GetChildren().SelectMany(c => All(c).Prepend(c));
        var hud = All(GetTree().Root).OfType<UI.Hud>().FirstOrDefault();
        if (hud == null) { GD.Print("[verify] cheat: no hud"); return; }
        HidePopups(hud);
        if (Spellbook != null) Spellbook.Visible = false;
        void Log(OpenWinter.Net.NotifyMessage m)
        {
            if (m.Kind is "cheat-result" or "cheat-stores") GD.Print($"[verify] cheat: {m.Kind} {(m.Json.Length > 500 ? m.Json[..500] : m.Json)}");
        }
        _session.NotifyReceived += Log;
        hud.OpenCheat?.Invoke();
        await Wait(1.0);
        var w = CheatWindow.Instance;
        if (w == null) { GD.Print("[verify] cheat: no window"); _session.NotifyReceived -= Log; return; }
        T? Find<T>(string name) where T : Node => All(w).OfType<T>().FirstOrDefault(x => x.Name.ToString() == name);
        void Press(string name) => Find<BaseButton>(name)?.EmitSignal(BaseButton.SignalName.Pressed);
        await Shot(dir, "98_cheat_character");

        if (Find<LineEdit>("CheatGold") is { } gold) { gold.Text = "12345"; Press("CheatGoldSet"); }
        await Wait(1.0);
        await Shot(dir, "99_cheat_gold_set");

        w.Tab(1);
        await Wait(1.2);
        await Shot(dir, "100_cheat_items");

        w.Tab(2);
        await Wait(0.4);
        if (Find<SpinBox>("Transform_scale") is { } scale) scale.Value = 1.5;
        Press("TransformApply");
        await Wait(1.0);
        await Shot(dir, "101_cheat_transform");

        w.Tab(3);
        await Wait(1.2);
        await Shot(dir, "102_cheat_stores");

        w.Tab(4);
        await Wait(1.2);
        await Shot(dir, "103_cheat_log");
        All(w).OfType<Button>().FirstOrDefault(b => b.Name.ToString().StartsWith("CheatUndo"))?.EmitSignal(BaseButton.SignalName.Pressed);
        await Wait(1.2);
        w.Tab(4);
        await Wait(1.0);
        await Shot(dir, "104_cheat_undone");
        _session.NotifyReceived -= Log;
    }
}
