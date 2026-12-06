using Godot;
using OpenWinter.Client.UI;

namespace OpenWinter.Client;

public partial class Main
{
    /// <summary>
    /// --verify-look: the appearance workshop (CCOH's own version, batch 1). Opens on the character, steps the head and a
    /// body part, then the equipment page: steps the first shape stepper of the first worn item; shots of each, then Cancel.
    /// </summary>
    async Task VerifyLook(string dir)
    {
        if (Spellbook != null) Spellbook.Visible = false;
        static IEnumerable<Node> All(Node n) => n.GetChildren().SelectMany(c => All(c).Prepend(c));
        if (All(GetTree().Root).OfType<LookWindow>().FirstOrDefault() is not { } look) { GD.Print("[verify] look: no window"); return; }
        if (All(GetTree().Root).OfType<UI.Hud>().FirstOrDefault() is { } hud) HidePopups(hud);
        look.Open();
        await Wait(2);
        await Shot(dir, "70_look_body");
        Button[] Steppers() => All(look).OfType<Button>().Where(b => b.IsVisibleInTree() && b.Text == "›").ToArray();
        var steps = Steppers();
        GD.Print($"[verify] look: open {look.Visible}, {steps.Length} steppers on the character page");
        if (steps.Length > 0) { steps[0].EmitSignal(BaseButton.SignalName.Pressed); steps[0].EmitSignal(BaseButton.SignalName.Pressed); }
        if (steps.Length > 3) steps[3].EmitSignal(BaseButton.SignalName.Pressed);
        await Wait(1.5);
        await Shot(dir, "71_look_body_changed");
        if (All(look).OfType<Button>().FirstOrDefault(b => b.Name.ToString() == "LookPageGear") is { } gear)
        {
            gear.EmitSignal(BaseButton.SignalName.Pressed);
            await Wait(1.5);
            var items = All(look).OfType<OptionButton>().FirstOrDefault(o => o.Name.ToString() == "LookItem");
            GD.Print($"[verify] look: equipment page, {items?.ItemCount ?? 0} items: {(items == null ? "" : string.Join(" / ", Enumerable.Range(0, items.ItemCount).Select(items.GetItemText)))}");
            await Shot(dir, "72_look_gear");
            var gs = Steppers();
            GD.Print($"[verify] look: {gs.Length} steppers on the equipment page");
            if (gs.Length > 1) { gs[1].EmitSignal(BaseButton.SignalName.Pressed); gs[1].EmitSignal(BaseButton.SignalName.Pressed); }
            await Wait(1.5);
            await Shot(dir, "73_look_gear_changed");
            if (items is { ItemCount: > 1 })
            {
                string second = items.GetItemText(1);
                items.Select(1);
                items.EmitSignal(OptionButton.SignalName.ItemSelected, 1L);
                await Wait(1.5);
                var ws = Steppers();
                GD.Print($"[verify] look: second item {second}, {ws.Length} steppers");
                if (ws.Length > 0) ws[0].EmitSignal(BaseButton.SignalName.Pressed);
                await Wait(1.5);
                await Shot(dir, "74_look_gear_second");
            }
        }
        // Batch 2 (request 459, J4): the server's ccoh-misc as its docs give it, handed straight to the window
        // (this branch's server does not have the requests yet).
        look.OnNotify(new OpenWinter.Net.NotifyMessage { Kind = "ccoh-misc", Subject = _session.ControlledId, Json =
            $"{{\"target\":{_session.ControlledId},\"deity\":\"Tyr\",\"vfx\":[{VfxRow("VFX_DUR_AURA_RED")},{VfxRow("VFX_DUR_GLOW_LIGHT_BLUE")}],\"wings\":0,\"scabbards\":[{{\"baseItem\":1,\"setting\":\"5,6,-1,-1\"}}],\"autoIdentify\":true}}" });
        int VfxRow(string label)
        {
            var t = _session.Content!.Resources.TwoDA("visualeffects");
            for (int r = 0; r < t.RowCount; r++) if (t.Get(r, "Label").Equals(label, StringComparison.OrdinalIgnoreCase)) return r;
            return 0;
        }
        foreach (var (page, firstShot) in new[] { ("LookPageEffects", "75_look_effects"), ("LookPageScabbards", "76_look_scabbards"), ("LookPageBody", "77_look_body_misc") })
        {
            string shot = firstShot;
            if (All(look).OfType<Button>().FirstOrDefault(b => b.Name.ToString() == page) is not { } button) continue;
            button.EmitSignal(BaseButton.SignalName.Pressed);
            await Wait(1.2);
            if (page == "LookPageBody" && All(look).OfType<ScrollContainer>().FirstOrDefault(c => c.Name.ToString() == "LookControls") is { } sc) { sc.ScrollVertical = 100000; await Wait(0.4); }
            if (page == "LookPageEffects" && All(look).OfType<OptionButton>().FirstOrDefault(o => o.GetParent() is HBoxContainer && o.ItemCount == 5) is { } kinds)
            {
                await Shot(dir, shot);
                kinds.Select(1);
                kinds.EmitSignal(OptionButton.SignalName.ItemSelected, 1L);
                await Wait(0.6);
                GD.Print($"[verify] look: effects, eyes {All(look).OfType<Button>().Count(b => b.Name.ToString().StartsWith("LookVfx"))} buttons, first \"{All(look).OfType<Button>().FirstOrDefault(b => b.Name.ToString().StartsWith("LookVfx"))?.Text}\"");
                shot += "_eyes";
            }
            if (page == "LookPageScabbards") GD.Print($"[verify] look: scabbard weapons {All(look).OfType<OptionButton>().FirstOrDefault(o => o.Name.ToString() == "LookScabItem")?.ItemCount}");
            await Shot(dir, shot);
        }
        GD.Print($"[verify] look: deity \"{All(look).OfType<LineEdit>().FirstOrDefault(l => l.Name.ToString() == "LookDeity")?.Text}\", auto-identify {All(look).OfType<CheckBox>().FirstOrDefault(c => c.Name.ToString() == "LookAutoIdentify")?.ButtonPressed}");
        if (All(GetTree().Root).OfType<UI.Hud>().FirstOrDefault() is { } h2 && All(h2).OfType<HBoxContainer>().FirstOrDefault(c => c.TooltipText.Length > 0 && c.TooltipText.Contains(':')) is { } clock)
            GD.Print($"[verify] look: clock tooltip \"{clock.TooltipText.Replace("\n", " | ")}\"");
        if (_args.ContainsKey("verify-look-real"))
        {
            // The real server (zh-api merged): confirm the changes made above and log what it answers.
            void Log(OpenWinter.Net.NotifyMessage m)
            {
                if (m.Kind is "look-result" or "look") GD.Print($"[verify] look: real {m.Kind} {(m.Json.Length > 300 ? m.Json[..300] + "…" : m.Json)}");
            }
            _session.NotifyReceived += Log;
            All(look).OfType<Button>().FirstOrDefault(b => b.Name.ToString() == "LookPageBody")?.EmitSignal(BaseButton.SignalName.Pressed);
            await Wait(0.5);
            All(look).OfType<Button>().FirstOrDefault(b => b.Name.ToString() == "LookConfirm")?.EmitSignal(BaseButton.SignalName.Pressed);
            await Wait(2.5);
            await Shot(dir, "75_look_confirmed");
            _session.NotifyReceived -= Log;
        }
        if (All(look).OfType<Button>().FirstOrDefault(b => b.Name.ToString() == "LookCancel") is { } cancel) cancel.EmitSignal(BaseButton.SignalName.Pressed);
        await Wait(0.5);
        GD.Print($"[verify] look: after Cancel visible {look.Visible}");
    }
}
