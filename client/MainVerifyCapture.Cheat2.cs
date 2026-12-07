using Godot;
using OpenWinter.Client.UI;

namespace OpenWinter.Client;

public partial class Main
{
    /// <summary>
    /// --verify-cheat2: the later parts of the cheat console: favorites kept between runs, conditions, nothing-used-up and
    /// the banner, ready-for-testing and a test kit, killing hostiles, unlocking, and area marks across a save and load.
    /// </summary>
    async Task VerifyCheat2(string dir)
    {
        static IEnumerable<Node> All(Node n) => n.GetChildren().SelectMany(c => All(c).Prepend(c));
        void Log(OpenWinter.Net.NotifyMessage m)
        {
            if (m.Kind is "cheat-result")
            {
                using var d = System.Text.Json.JsonDocument.Parse(m.Json);
                GD.Print($"[verify] cheat2: result ok={d.RootElement.GetProperty("ok")} reason={d.RootElement.GetProperty("reason")}");
            }
            if (m.Kind == "cheat-nearby") GD.Print($"[verify] cheat2: creatures near {System.Text.RegularExpressions.Regex.Matches(m.Json, "creature").Count}");
            if (m.Kind is "cheat-effect" or "cheat-nocost" or "cheat-areamark" or "character-sheet")
                GD.Print($"[verify] cheat2: {m.Kind} {(m.Kind == "character-sheet" ? Part(m.Json) : m.Json.Length > 200 ? m.Json[..200] : m.Json)}");
        }
        static string Part(string json)
        {
            using var d = System.Text.Json.JsonDocument.Parse(json);
            var r = d.RootElement;
            return $"classes={(r.TryGetProperty("classes", out var c) ? c.GetRawText() : "?")} xp={(r.TryGetProperty("xp", out var x) ? x.GetRawText() : "?")}";
        }
        void Step(string what) => GD.Print($"[verify] cheat2: step {what}");
        CheatWindow? w = null;
        async Task<bool> Open()
        {
            var hud = All(GetTree().Root).OfType<UI.Hud>().FirstOrDefault(h => !h.IsQueuedForDeletion());
            if (hud == null) { Step("no hud"); return false; }
            HidePopups(hud);
            if (Spellbook != null) Spellbook.Visible = false;
            hud.OpenCheat?.Invoke();
            await Wait(1.0);
            w = CheatWindow.Instance;
            if (w != null && !w.Visible) { hud.OpenCheat?.Invoke(); await Wait(1.0); }
            All(GetTree().Root).FirstOrDefault(n => n.Name.ToString() == "ClassPanelNotice")?.QueueFree();
            await Wait(0.2);
            return w != null;
        }
        T? Find<T>(string name) where T : Node => All(w!).OfType<T>().FirstOrDefault(x => x.Name.ToString() == name && !x.IsQueuedForDeletion());
        async Task Press(string prefix, double wait = 2.0)
        {
            var b = All(w!).OfType<Button>().FirstOrDefault(x => (x.Name.ToString() == prefix || x is not OptionButton && x.Name.ToString().StartsWith(prefix) && prefix.EndsWith('_')) && !x.IsQueuedForDeletion());
            Step($"press {prefix} -> {b?.Name}");
            b?.EmitSignal(BaseButton.SignalName.Pressed);
            await Wait(wait);
        }
        async Task Tab(CheatWindow.Page page, double wait = 2.0) { w!.Tab((int)page); await Wait(wait); }

        _session.NotifyReceived += Log;
        if (!await Open()) { _session.NotifyReceived -= Log; return; }

        // favorites starred in an earlier run are still there
        await Tab(CheatWindow.Page.Feats);
        if (Find<OptionButton>("CheatView_feat") is { } view) { view.Select(1); view.EmitSignal(OptionButton.SignalName.ItemSelected, 1L); }
        await Wait(1.0);
        await Shot(dir, "140_cheat_favorites_kept");

        await Tab(CheatWindow.Page.Status, 3.0);
        await Press("CheatEffect_blind");
        if (Find<CheckBox>("CheatNoCost") is { } free) { Step($"nocost box disabled={free.Disabled}"); free.ButtonPressed = true; }
        await Wait(1.5);
        _session.Request("cheat", new { target = _session.ControlledId, key = "flag:immortal", value = "1" });
        await Wait(1.5);
        Step($"banner: {Find<Label>("CheatBanner")?.Text}");
        await Shot(dir, "141_cheat_banner");
        await Press("CheatAllOff");
        Step($"banner after: {Find<Label>("CheatBanner")?.Text}");
        await Press("CheatEffectClear");

        await Tab(CheatWindow.Page.Character);
        await Press("CheatKitStart", 1.0);
        if (Find<SpinBox>("CheatReadyLevel") is { } level) level.Value = 8;
        await Press("CheatReady", 8.0);
        if (Find<LineEdit>("CheatKitName") is { } name) { name.Text = "verify"; name.EmitSignal(LineEdit.SignalName.TextChanged, "verify"); }
        Step($"banner recording: {Find<Label>("CheatBanner")?.Text}");
        await Press("CheatKitSave", 1.0);
        _session.Request("character", new { version = "" });
        await Wait(8.0);   // PRC's heartbeat takes experience for a level adjustment: are the levels still there
        _session.Request("character", new { version = "" });
        await Wait(1.5);
        await Shot(dir, "142_cheat_ready_kit");
        await Press("CheatKitApply0", 3.0);

        string Foes() => string.Join(" ", _session.Objects.Values.Where(v => v.Kind == OpenWinter.Net.ObjectKind.Creature && v.ObjectId != _session.ControlledId)
            .Select(v => $"{v.ObjectId}:{_interaction.Reaction(v)}"));
        Step("spawn two hostile goblins");
        _session.Request("cheat-spawn", new { resref = "nw_goblina", hostile = true, count = 2 });
        await Wait(1.5);
        await Tab(CheatWindow.Page.Arena, 0.3);
        Step($"reactions {Foes()}");
        await Press("CheatKillHostiles", 3.0);
        Step($"status: {All(w!).OfType<Label>().LastOrDefault(l => l.Text.Contains('个'))?.Text}");
        _session.Request("cheat-nearby");
        await Wait(1.5);
        await Shot(dir, "143_cheat_arena_killed");
        await Press("CheatUnlock");

        await Tab(CheatWindow.Page.Marks);
        await Shot(dir, "143b_cheat_ground_marks");
        await Press("CheatMarkGroup_Planes", 1.0);
        await Shot(dir, "143c_cheat_plane_marks");
        await Tab(CheatWindow.Page.World, 3.0);
        await Press("CheatMarkArea_water");
        await Shot(dir, "144_cheat_marked");
        _saves!.SaveAs("verify-cheat");
        await Wait(4.0);
        await Press("CheatMarkArea_water");
        Step("load");
        _session.NotifyReceived -= Log;
        if (!_saves.LoadNamed("verify-cheat")) { Step("the save is not in the load list"); return; }
        await Wait(12.0);
        _session.NotifyReceived += Log;
        if (await Open())
        {
            await Tab(CheatWindow.Page.World, 3.0);
            await Shot(dir, "145_cheat_marked_after_load");
            await Tab(CheatWindow.Page.Character);
            await Shot(dir, "146_cheat_kit_after_load");
        }
        _session.NotifyReceived -= Log;
    }

    /// <summary>--verify-marks: the ground marks page against cheat-mark: an area mark, a circle, removing, clearing, save and load.</summary>
    async Task VerifyMarks(string dir)
    {
        static IEnumerable<Node> All(Node n) => n.GetChildren().SelectMany(c => All(c).Prepend(c));
        void Log(OpenWinter.Net.NotifyMessage m)
        {
            if (m.Kind is "cheat-result")
            {
                using var d = System.Text.Json.JsonDocument.Parse(m.Json);
                GD.Print($"[verify] marks: result ok={d.RootElement.GetProperty("ok")} reason={d.RootElement.GetProperty("reason")}");
            }
            if (m.Kind == "cheat-mark")
            {
                using var d = System.Text.Json.JsonDocument.Parse(m.Json);
                GD.Print("[verify] marks: list " + string.Join(" ", d.RootElement.GetProperty("marks").EnumerateArray()
                    .Where(x => x.GetProperty("name").GetString() != "OW_TRACE")
                    .Select(x => $"{x.GetProperty("scope")}:{x.GetProperty("name")}={x.GetProperty("value")}")));
            }
        }
        void Step(string what) => GD.Print($"[verify] marks: step {what}");
        CheatWindow? w = null;
        async Task<bool> Open()
        {
            var hud = All(GetTree().Root).OfType<UI.Hud>().FirstOrDefault(h => !h.IsQueuedForDeletion());
            if (hud == null) { Step("no hud"); return false; }
            HidePopups(hud);
            if (Spellbook != null) Spellbook.Visible = false;
            hud.OpenCheat?.Invoke();
            await Wait(1.0);
            w = CheatWindow.Instance;
            if (w != null && !w.Visible) { hud.OpenCheat?.Invoke(); await Wait(1.0); }
            All(GetTree().Root).FirstOrDefault(n => n.Name.ToString() == "ClassPanelNotice")?.QueueFree();
            await Wait(0.2);
            return w != null;
        }
        async Task Press(string name, double wait = 2.0)
        {
            var b = All(w!).OfType<Button>().FirstOrDefault(x => x.Name.ToString() == name && !x.IsQueuedForDeletion());
            Step($"press {name} -> {b?.Name} disabled={b?.Disabled}");
            b?.EmitSignal(BaseButton.SignalName.Pressed);
            await Wait(wait);
        }
        async Task Scope(int i)
        {
            if (All(w!).OfType<OptionButton>().FirstOrDefault(x => x.Name.ToString() == "CheatMarkScope" && !x.IsQueuedForDeletion()) is { } o) { o.Select(i); o.EmitSignal(OptionButton.SignalName.ItemSelected, (long)i); }
            await Wait(1.0);
        }

        _session.NotifyReceived += Log;
        if (!await Open()) { _session.NotifyReceived -= Log; return; }
        w!.Tab((int)CheatWindow.Page.Marks);
        await Wait(2.0);
        await Press("CheatMark_OW_TERRAIN_0");   // the whole area is forest
        await Press("CheatMarkGroup_Water", 1.0);
        await Scope(1);
        await Press("CheatMark_OW_RUNNING_WATER_0");   // a circle of running water
        await Shot(dir, "150_marks_set");
        await Press("CheatMarkGroup_Objects", 2.0);
        await Press("CheatMark_ZH_CHAIN_0");   // on whatever the list has chosen (yourself): the server takes the name
        await Press("CheatUnmark_ZH_CHAIN");
        await Press("CheatMarkGroup_Weather_and_hazards", 1.0);
        await Scope(0);
        await Press("CheatMark_OW_WIND_3");
        _saves!.SaveAs("verify-marks");
        await Wait(4.0);
        await Press("CheatUnmark_OW_WIND");
        await Press("CheatMarkClear");
        await Shot(dir, "151_marks_cleared");
        Step("load");
        _session.NotifyReceived -= Log;
        if (!_saves.LoadNamed("verify-marks")) { Step("the save is not in the load list"); return; }
        await Wait(12.0);
        _session.NotifyReceived += Log;
        if (await Open())
        {
            w!.Tab((int)CheatWindow.Page.Marks);
            await Wait(2.0);
            _session.Request("cheat-mark", new { });
            await Wait(2.0);
            await Shot(dir, "152_marks_after_load");
        }
        _session.NotifyReceived -= Log;
    }
}
