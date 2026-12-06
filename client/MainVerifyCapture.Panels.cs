using Godot;
using OpenWinter.Client.UI;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;

namespace OpenWinter.Client;

public partial class Main
{
    /// <summary>
    /// --verify-feats a,b and --verify-spells level:spell,...: gives the character these feats and known spells on the local
    /// server (the module's own character options would take many levels to reach them).
    /// </summary>
    void VerifyGrant(int cls)
    {
        if (_server?.World.Get<OpenWinter.Game.Objects.Creature>(_session.ControlledId) is not { } pc) { GD.PrintErr("[verify] no server creature to give feats to"); return; }
        foreach (var f in _args.GetValueOrDefault("verify-feats", "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse))
            if (!pc.Feats.Contains(f)) pc.Feats.Add(f);
        int ci = OpenWinter.Game.Rules.CreatureRules.ClassIndex(pc, cls);
        foreach (var s in _args.GetValueOrDefault("verify-spells", "").Split(',', StringSplitOptions.RemoveEmptyEntries))
            if (ci >= 0 && s.Split(':') is [var l, var id] && !pc.Classes[ci].KnownSpells[int.Parse(l)].Contains(int.Parse(id))) pc.Classes[ci].KnownSpells[int.Parse(l)].Add(int.Parse(id));
        _server.World.MarkChanged(pc);
        GD.Print($"[verify] feats given: {_args.GetValueOrDefault("verify-feats")}; spells given: {_args.GetValueOrDefault("verify-spells")}");
    }

    /// <summary>
    /// --verify-apply Label,Label: gives the character each template as the engine's own ForkTemplates.Apply does (the
    /// event, effects and feats run), prints what it answers, then shoots the character's sheet (all three tabs) and the world.
    /// </summary>
    async Task VerifyTemplates(string dir, string labels)
    {
        Character.Close();
        if (_server?.World.Get<OpenWinter.Game.Objects.Creature>(_session.ControlledId) is not { } pc) { GD.PrintErr("[verify] no server creature"); return; }
        GD.Print($"[verify] templates on: {OpenWinter.Game.Rules.ForkTemplates.On(_server.World)}; race {pc.Race}");
        int n = 0;
        if (_args.ContainsKey("verify-evil")) { pc.GoodEvil = 10; pc.LawfulChaotic = 30; }
        foreach (var label in labels.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            int r = OpenWinter.Game.Rules.ForkTemplates.Apply(_server.World, pc, label);
            GD.Print($"[verify] template {label} -> {r}; list = {pc.Locals.Strings.GetValueOrDefault(OpenWinter.Game.Rules.ForkTemplates.ListLocal)}; feats = {string.Join(',', pc.Feats)}");
            _server.World.MarkChanged(pc);
            await Wait(2);
            await Shot(dir, $"60_{n++}_{label}_world");
            for (int tab = 0; tab < 3; tab++)
            {
                if (!Character.Visible) Character.Toggle();
                Character.ShowTab(tab);
                await Wait(1.2);
                await Shot(dir, $"60_{n - 1}_{label}_sheet{tab}");
            }
            Character.Close();
        }
        // --verify-shift 28470,28471,28472: uses each feat (the lycanthrope's shape buttons) and shoots the world and sheet after.
        if (_args.ContainsKey("verify-shift")) { _camera.Target = _session.Controlled; _camera.Distance = 2.6f; _camera.Pitch = Mathf.DegToRad(-8); _camera.HeightOffset = 1.2f; _camera.Yaw = 3.3f; _camera.Snap(); await Wait(1.5); await Shot(dir, "60_front_before"); }
        foreach (var f in _args.GetValueOrDefault("verify-shift", "").Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            if (f.StartsWith("c")) _session.Send(new ChatSendMessage { Text = "/cast " + f[1..] }.Write()); else _session.Request("use-feat", new { feat = int.Parse(f), sub = 0 });
            GD.Print($"[verify] use-feat {f}");
            await Wait(4);
            await Shot(dir, $"61_{f}_world");
            if (_args.ContainsKey("verify-panel")) { Settings.Current.Gameplay.HideClassPanelNotice = true; ClassPanel.Toggle(); await Wait(2.5); await Shot(dir, $"61_{f}_panel"); ClassPanel.Toggle(); await Wait(0.5); }
            if (!Character.Visible) Character.Toggle();
            Character.ShowTab(0);
            await Wait(1.2);
            await Shot(dir, $"61_{f}_sheet");
            Character.Close();
            await Wait(8); await Shot(dir, $"61_{f}_late");
            GD.Print($"[verify] after {f}: appearance {pc.AppearanceType}, size {pc.Size}, str {pc.Abilities[0]}");
        }
    }

    /// <summary>
    /// --verify-meta: the Prepare view with each metamagic button. Prints what the server lists, presses the buttons
    /// (--verify-press a/b,c: each group from nothing, by the button's text) with a shot of each, then asks for prepared
    /// spells (--verify-prepare level:spell:meta,...) and prints the answer, and reopens the book to see nothing is left over.
    /// </summary>
    async Task VerifyMetamagic(string dir, int cls)
    {
        string book = "";
        _session.NotifyReceived += n =>
        {
            if (n.Kind == "spellbook" && n.Subject == _session.ControlledId) book = n.Json;
            if (n.Kind == "spellbook-error") GD.Print($"[verify] spellbook-error {n.Json}");
        };
        List<Button> Toggles() => Spellbook.FindChildren("*", "Button", true, false).OfType<Button>().Where(b => b.ToggleMode && b.IsVisibleInTree()).ToList();
        bool Press(string name)
        {
            var b = Toggles().FirstOrDefault(x => x.Text.Replace(" ", "") == name || x.Text == UiLanguage.T(name));
            b?.EmitSignal(BaseButton.SignalName.Pressed);
            return b != null;
        }
        Character.Close();
        Spellbook.Toggle();
        await Wait(2);
        Spellbook.CaptureOpenPicker();
        await Wait(1.5);
        await Shot(dir, "31_prepare");
        System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "spellbook.json"), book);
        GD.Print("[verify] toggles: " + string.Join(" | ", Toggles().Select(b => b.Text + (b.ButtonPressed ? "*" : "") + (b.Disabled ? "(off)" : ""))));
        int shot = 32;
        foreach (var group in _args.GetValueOrDefault("verify-press", "").Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            Press("None");
            await Wait(0.4);
            foreach (var name in group.Split('/'))
            {
                if (!Press(name)) GD.PrintErr($"[verify] no metamagic button '{name}'");
                await Wait(0.6);
            }
            GD.Print($"[verify] pressed {group}: on = " + string.Join(" | ", Toggles().Where(b => b.ButtonPressed).Select(b => b.Text)));
            foreach (var l in Spellbook.FindChildren("*", "Label", true, false).OfType<Label>().Where(l => l.IsVisibleInTree() && l.Text.Contains('·'))) GD.Print($"[verify]   label: {l.Text}");
            await Shot(dir, $"{shot++}_meta");
        }
        Press("None");
        foreach (var p in _args.GetValueOrDefault("verify-prepare", "").Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            if (p.Split(':') is not [var lv, var sp, var mt]) continue;
            _session.Request("spell-memorize", new { @class = cls, level = int.Parse(lv), slot = 0, spell = int.Parse(sp), meta = int.Parse(mt) });
            await Wait(1.2);
            using var d = System.Text.Json.JsonDocument.Parse(book);
            var slot = d.RootElement.GetProperty("classes").EnumerateArray().First(c => c.GetProperty("class").GetInt32() == cls).GetProperty("levels").EnumerateArray()
                .First(l => l.GetProperty("level").GetInt32() == int.Parse(lv)).GetProperty("slots").EnumerateArray().FirstOrDefault();
            GD.Print($"[verify] prepare level {lv} spell {sp} meta {mt} -> slot {(slot.ValueKind == System.Text.Json.JsonValueKind.Undefined ? "none" : slot.GetRawText())}");
        }
        await Shot(dir, $"{shot++}_prepared");
        foreach (var tab in _args.GetValueOrDefault("verify-tabs", "").Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            if (!Press(tab)) GD.PrintErr($"[verify] no tab '{tab}'");
            await Wait(0.8);
            await Shot(dir, $"{shot++}_tab");
        }
        Press(_args.GetValueOrDefault("verify-press", "").Split(',')[0].Split('/')[0]); // leave one ticked: it must be gone, or still shown as ticked, on reopening
        await Wait(0.5);
        Spellbook.Toggle();
        await Wait(0.8);
        Spellbook.Toggle();
        await Wait(1.5);
        Spellbook.CaptureOpenPicker();
        await Wait(1.2);
        GD.Print("[verify] toggles on after reopening: " + string.Join(" | ", Toggles().Where(b => b.ButtonPressed).Select(b => b.Text)));
        await Shot(dir, $"{shot}_reopened");
        Spellbook.Toggle();
    }

    /// <summary>
    /// --verify-nui [--verify-clicks element[:row],...]: every script window open after entering, its definition and values in
    /// a file and a shot; then each element clicked in the newest window, with what is open afterwards. "wait" waits 6 s, "save"
    /// and "load" are a save and a load in place, "close" presses the window's own close.
    /// </summary>
    async Task VerifyNui(string dir)
    {
        Character.Close();
        for (int i = 0; i < 40 && Nui.Windows.Count == 0; i++) await Wait(0.5);
        await Wait(1.5);
        int step = 0;
        async Task Dump(string what)
        {
            GD.Print($"[verify] nui after {what}: " + (Nui.Windows.Count == 0 ? "no window" : string.Join(" | ", Nui.Windows.Values.Select(w => $"{w.Token}:{w.WindowId} closable={w.Closable}"))));
            foreach (var w in Nui.Windows.Values)
                System.IO.File.WriteAllText(System.IO.Path.Combine(dir, $"nui_{step:00}_{w.Token}.json"),
                    w.Json.ToJsonString() + '\n' + string.Join('\n', w.Binds.Values.Select(b => $"{b.Key}	{b.Value?.ToJsonString()}")));
            await Shot(dir, $"50_{step++:00}_{what.Replace(':', '_').TrimEnd('*')}");
        }
        await Dump("enter");
        foreach (var c in _args.GetValueOrDefault("verify-clicks", "").Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            if (c.StartsWith("chat:")) { _session.Send(new ChatSendMessage { Text = c[5..].Replace('~', ' ') }.Write()); GD.Print($"[verify] chat {c[5..]}"); await Wait(4); }
            else if (c == "wait") await Wait(6);
            else if (c == "save") { _saves!.SaveAs("verify-nui"); await Wait(3); }
            else if (c == "load")
            {
                _saves!.Open(SaveLoadPanel.Mode.Load);
                await Wait(2);
                if (!_saves.LoadNamed("verify-nui")) GD.PrintErr("[verify] no save verify-nui");
                await Wait(12);
            }
            else if ((Nui.Windows.Values.LastOrDefault(x => x.Json.ToJsonString().Contains($"\"{c.Split(':')[0].TrimEnd('*')}")) ?? Nui.Windows.Values.LastOrDefault()) is { } w)
            {
                var parts = c.Split(':');
                // "name*" is the first element whose id starts with it; PRC's windows listen to mouseup, so this is a real press.
                string id = parts[0];
                if (id.EndsWith('*') && System.Text.RegularExpressions.Regex.Match(w.Json.ToJsonString(), $"\"id\":\"({id[..^1]}[^\"]*)\"") is { Success: true } hit) id = hit.Groups[1].Value;
                var el = id == "close" ? null : w.FindElement(id, parts.Length > 1 ? int.Parse(parts[1]) : -1);
                bool ok = id == "close" || el != null;
                if (el != null)
                {
                    var at = el.GetGlobalRect().GetCenter();
                    GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at }, true);
                    GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = at, GlobalPosition = at, ButtonMask = MouseButtonMask.Left }, true);
                    await Wait(0.2);
                    GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = at, GlobalPosition = at }, true);
                }
                if (parts[0] == "close") Nui.CloseByUser(w);
                GD.Print($"[verify] click {c} ({id}) in {w.WindowId}: {(ok ? "ok" : "not found")}");
                await Wait(1.5);
            }
            else GD.Print($"[verify] click {c}: no window");
            await Dump(c);
        }
    }
}
