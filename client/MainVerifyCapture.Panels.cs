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
            if (c == "wait") await Wait(6);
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
