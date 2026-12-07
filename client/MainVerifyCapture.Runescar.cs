using Godot;

namespace OpenWinter.Client;

public partial class Main
{
    /// <summary>
    /// --verify-runescar: the character made a Runescarred Berserker 3 on the server (the class, the scribing feat, Wisdom,
    /// gold and two cuts at tier 1, one at tier 2), PRC8's scribing window opened (/script prc_nui_rb_view) and drawn as ours,
    /// then a place, a tier and a spell picked through our window, each step shot (47_rune_*).
    /// </summary>
    async Task VerifyRunescar(string dir)
    {
        if (_server?.World.Get<OpenWinter.Game.Objects.Creature>(_session.ControlledId) is not { } pc) { GD.PrintErr("[verify] no server creature"); return; }
        if (FindNode(GetTree().Root, n => n is UI.Hud) is UI.Hud popupsOf) HidePopups(popupsOf);
        if (Spellbook.Visible) Spellbook.Toggle();
        pc.Classes.Add(new OpenWinter.Game.Objects.CreatureClass { Class = 134, Level = 3 });
        if (!pc.Feats.Contains(2361)) pc.Feats.Add(2361);
        pc.Abilities[4] = 16;
        pc.Gold = Math.Max(pc.Gold, 5000);
        pc.Experience = Math.Max(pc.Experience, 12000);
        pc.Locals.Ints["Runescar_slot_1"] = 2;
        pc.Locals.Ints["Runescar_slot_2"] = 1;
        _server.World.MarkChanged(pc);
        await Wait(1);
        _session.Send(new OpenWinter.Net.ChatSendMessage { Text = "/script prc_nui_rb_view" }.Write());
        await Wait(4);
        await Shot(dir, "47_rune_open");
        UI.PrcRunescarWindow? W() => FindNode(GetTree().Root, n => n is UI.PrcRunescarWindow) as UI.PrcRunescarWindow;
        GD.Print("[verify] runescar window: " + (W() != null));
        void Dump(string tag)
        {
            foreach (var v in Nui.Windows.Values.Where(v => v.WindowId == UI.Nui.Model.RunescarScribeLayout.WindowId))
                System.IO.File.WriteAllText(System.IO.Path.Combine(dir, $"47_rune_{tag}.json"),
                    v.Json.ToJsonString() + System.Environment.NewLine + "BINDS" + System.Environment.NewLine
                    + string.Join(System.Environment.NewLine, v.Binds.Values.Select(kv => kv.Key + " = " + kv.Value?.ToJsonString())));
        }
        Dump("open");
        foreach (var step in new[] { "Tier1", "Spells", "CasterUp" })
        {
            if (W() is not { } w) break;
            if (step == "Spells")
            {
                if (FindNode(w, n => n.Name == "Spells") is Control list && list.GetChildCount() > 1 && list.GetChild(1) is Button b) b.EmitSignal(BaseButton.SignalName.Pressed);
            }
            else if (FindNode(w, n => n.Name == step) is Button b && !b.Disabled) b.EmitSignal(BaseButton.SignalName.Pressed);
            await Wait(2.5f);
            await Shot(dir, "47_rune_" + step);
            Dump(step);
        }
        if (W() is { } last) last.Close();
        await Wait(1);
    }

    /// <summary>--verify-chatprompt: the card PRC8's chat questions get (595), shown as the server would ask Dimension Door's distance.</summary>
    async Task VerifyChatPrompt(string dir)
    {
        if (FindNode(GetTree().Root, n => n is UI.Hud) is not UI.Hud hud) return;
        HidePopups(hud);
        if (Spellbook.Visible) Spellbook.Toggle();
        UI.ChatPrompt.Show(_session, hud, UI.ChatPrompt.Asks["prc_dimdoor_aux"], 10);
        await Wait(1);
        await Shot(dir, "48_chatprompt_dimdoor");
        UI.ChatPrompt.Show(_session, hud, UI.ChatPrompt.Asks["prc_telep_lname"], 30);
        await Wait(1);
        await Shot(dir, "48_chatprompt_mark");
        hud.GetNodeOrNull("ChatPrompt")?.QueueFree();
    }

    /// <summary>
    /// --verify-binder: the character made a Binder 3 on the server, PRC8's pact window opened (/script prc_nui_bnd_open) and
    /// drawn as ours, then the first vestige and the first choice of each step picked through our window, each step shot
    /// (49_pact_*) with PRC8's layout and binds written beside it.
    /// </summary>
    async Task VerifyBinder(string dir)
    {
        if (_server?.World.Get<OpenWinter.Game.Objects.Creature>(_session.ControlledId) is not { } pc) { GD.PrintErr("[verify] no server creature"); return; }
        if (FindNode(GetTree().Root, n => n is UI.Hud) is UI.Hud popupsOf) HidePopups(popupsOf);
        if (Spellbook.Visible) Spellbook.Toggle();
        pc.Classes.Add(new OpenWinter.Game.Objects.CreatureClass { Class = 43, Level = 3 });
        pc.Abilities[5] = 16;
        _server.World.MarkChanged(pc);
        await Wait(1);
        _session.Send(new OpenWinter.Net.ChatSendMessage { Text = "/script prc_nui_bnd_open" }.Write());
        await Wait(4);
        UI.PrcBinderWindow? W() => FindNode(GetTree().Root, n => n is UI.PrcBinderWindow) as UI.PrcBinderWindow;
        void Dump(string tag)
        {
            foreach (var v in Nui.Windows.Values.Where(v => v.WindowId == UI.Nui.Model.BinderPactsLayout.WindowId))
                System.IO.File.WriteAllText(System.IO.Path.Combine(dir, $"49_pact_{tag}.json"),
                    v.Json.ToJsonString() + System.Environment.NewLine + "BINDS" + System.Environment.NewLine
                    + string.Join(System.Environment.NewLine, v.Binds.Values.Select(kv => kv.Key + " = " + kv.Value?.ToJsonString())));
        }
        GD.Print("[verify] binder window: " + (W() != null));
        await Shot(dir, "49_pact_home");
        Dump("home");
        string[] lists = [UI.Nui.Model.BinderPactsLayout.BindList, UI.Nui.Model.BinderPactsLayout.ChoiceList, UI.Nui.Model.BinderPactsLayout.ChoiceList];
        for (int step = 0; step < lists.Length; step++)
        {
            if (W() is not { } w) break;
            if (FindNode(w, n => n.Name == lists[step]) is Control rows && rows.GetChildCount() > 0 && rows.GetChild(0) is Button b) b.EmitSignal(BaseButton.SignalName.Pressed);
            else if (FindNode(w, n => n.Name == UI.Nui.Model.BinderPactsLayout.Continue) is Button go && !go.Disabled) go.EmitSignal(BaseButton.SignalName.Pressed);
            await Wait(2.5f);
            await Shot(dir, "49_pact_step" + step);
            if (W() is { } sized) GD.Print($"[verify] pact window {sized.Size}: " + string.Join(", ", sized.Body.GetChildren().OfType<Control>().Select(c => $"{c.GetType().Name} {c.GetCombinedMinimumSize()}")));
            Dump("step" + step);
        }
        if (W() is { } last) last.Close();
        await Wait(1);
    }
}
