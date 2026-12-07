using Godot;

namespace OpenWinter.Client;

public partial class Main
{
    /// <summary>
    /// --verify-epic-live2: A4's third batch against the real engine. The character learns the Ward and Conjure seeds, prices a
    /// conjured longsword with no spoken words and a day of casting, develops a dismissible fire ward, casts it on itself, then
    /// dismisses it and tries to let out a force it never stored. Shots 91_elive2_*.
    /// </summary>
    async Task VerifyEpicLive2(string dir)
    {
        if (FindNode(GetTree().Root, n => n is UI.EpicWindow) is not UI.EpicWindow w) return;
        if (_server?.World is not { } world || world.Get<OpenWinter.Game.Objects.Creature>(_session.ControlledId) is not { } pc) { GD.PrintErr("[verify] no server creature"); return; }
        int feat = OpenWinter.Game.Rules.ForkEpicSpells.Feat;
        if (!pc.Feats.Contains(feat)) pc.Feats.Add(feat);
        pc.Gold = Math.Max(pc.Gold, 1_000_000);
        pc.Experience = Math.Max(pc.Experience, 600_000);
        foreach (int seed in new[] { OpenWinter.Game.Rules.ForkEpicDesign.Ward, OpenWinter.Game.Rules.ForkEpicDesign.Conjure })
            OpenWinter.Game.Rules.PrcPsionics.Write(world, pc, OpenWinter.Game.Rules.ForkEpicSpells.SeedVariable + seed, 1);
        pc.Locals.Ints["nSpellSlotBonus"] = 2;
        pc.Locals.Ints[OpenWinter.Game.Rules.ClassResources.EpicSlotsLocal] = 2;
        world.MarkChanged(pc);
        if (FindNode(GetTree().Root, n => n is UI.Hud) is UI.Hud hud) HidePopups(hud);
        if (Spellbook.Visible) Spellbook.Toggle();
        void Log(OpenWinter.Net.NotifyMessage m) { if (m.Kind.StartsWith("epic-")) GD.Print($"[verify] {m.Kind}: {(m.Json.Length > 500 ? m.Json[..500] + "…" : m.Json)}"); }
        _session.NotifyReceived += Log;
        void Chat(OpenWinter.Net.ChatMessage m) => GD.Print($"[verify] chat: {m.Text}");
        _session.ChatReceived += Chat;
        try
        {
            w.Open();
            await Wait(1.5);
            w.Page(3);
            await Wait(1.0);
            w.VerifyMultiDraft("唤剑", [(OpenWinter.Game.Rules.ForkEpicDesign.Conjure, "longsword", 0)], "noVerbal", "days");
            w.VerifyAskPrice();
            await Wait(1.5);
            await Shot(dir, "91_elive2_conjure");
            w.VerifyMultiDraft("唤剑", [(OpenWinter.Game.Rules.ForkEpicDesign.Conjure, "longsword", 0)], "noVerbal", "days", "material", "contingent");
            w.VerifyHelpers(3, 3, 10);
            await Wait(1.5);
            w.VerifyScrollDetail();
            await Wait(0.4);
            await Shot(dir, "91_elive2_helpers");
            w.VerifyMultiDraft("火焰结界", [(OpenWinter.Game.Rules.ForkEpicDesign.Ward, "fire", 2)], "dismissible", "personal");
            w.VerifyAskPrice();
            await Wait(1.5);
            await Shot(dir, "91_elive2_ward");
            w.VerifyDevelop();
            await Wait(2.0);
            int slot = w.VerifyFirstOwn;
            GD.Print($"[verify] epic live2: first own slot {slot}");
            await Shot(dir, "91_elive2_developed");
            if (slot >= 0)
            {
                w.VerifyCast(slot);
                for (int i = 0; i < 8; i++) { GD.Print($"[verify] epic live2 t{i * 11}: effects {pc.Effects.Count} actions [{string.Join(",", pc.Actions.Select(a => a.GetType().Name))}] hp {pc.CurrentHitPoints}"); await Wait(11.0); }
                GD.Print($"[verify] epic live2: after cast effects {pc.Effects.Count}, slots left {OpenWinter.Game.Rules.ClassResources.EpicSlotsLeft(world, pc)}");
                await Shot(dir, "91_elive2_cast");
                _session.Request("epic-dismiss", new { });
                await Wait(1.5);
                GD.Print($"[verify] epic live2: after dismiss effects {pc.Effects.Count}");
                await Shot(dir, "91_elive2_dismissed");
                _session.Request("epic-discharge", new { target = pc.Id });
                await Wait(1.5);
                await Shot(dir, "91_elive2_discharge");
            }
            w.Page(3, -1);
            w.VerifyBook("DAMNATION");
            await Wait(1.5);
            await Shot(dir, "91_elive2_books");
        }
        finally { _session.NotifyReceived -= Log; _session.ChatReceived -= Chat; }
        w.Visible = false;
        // A4's touchstone card: shown in the handbook once the character has ZH_Touchstone
        var feats = world.Resources.TwoDA("feat");
        int touch = -1;
        for (int r = 0; r < feats.RowCount; r++) if (feats.Get(r, "LABEL").Equals("ZH_Touchstone", StringComparison.OrdinalIgnoreCase)) { touch = r; break; }
        GD.Print($"[verify] touchstone feat row {touch}");
        if (touch >= 0)
        {
            if (!pc.Feats.Contains(touch)) pc.Feats.Add(touch);
            world.MarkChanged(pc);
            _session.Request("character");
            await Wait(1.5);
            GD.Print($"[verify] touchstone: client knows feat {UI.CharacterPanel.Feats?.Contains(touch)}");
            _session.Request("prc-options");
            await Wait(2.5);
            await Shot(dir, "91_touchstone_handbook");
            _session.Request("touchstone", new { });
            await Wait(2.0);
            await Shot(dir, "91_touchstone_open");
        }
    }
}
