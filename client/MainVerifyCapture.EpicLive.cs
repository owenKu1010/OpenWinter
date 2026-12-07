using Godot;

namespace OpenWinter.Client;

public partial class Main
{
    /// <summary>
    /// --verify-epic-live: a spell of one's own against the real engine (A4 zh-epicdesign, merged): the character gets Epic
    /// Spellcasting, gold, experience and the Fortify seed, designs "+Strength" with it, develops it and casts it on itself.
    /// Shots 90_elive_*.
    /// </summary>
    async Task VerifyEpicLive(string dir)
    {
        if (FindNode(GetTree().Root, n => n is UI.EpicWindow) is not UI.EpicWindow w) return;
        if (_server?.World is not { } world || world.Get<OpenWinter.Game.Objects.Creature>(_session.ControlledId) is not { } pc) { GD.PrintErr("[verify] no server creature"); return; }
        int feat = OpenWinter.Game.Rules.ForkEpicSpells.Feat;
        if (!pc.Feats.Contains(feat)) pc.Feats.Add(feat);
        pc.Gold = Math.Max(pc.Gold, 1_000_000);
        pc.Experience = Math.Max(pc.Experience, 600_000);
        OpenWinter.Game.Rules.PrcPsionics.Write(world, pc, OpenWinter.Game.Rules.ForkEpicSpells.SeedVariable + OpenWinter.Game.Rules.ForkEpicDesign.Fortify, 1);
        world.MarkChanged(pc);
        GD.Print($"[verify] epic live: on {OpenWinter.Game.Rules.ForkEpicSpells.Enabled(world)} caster {OpenWinter.Game.Rules.ForkEpicSpells.Caster(world, pc)}");
        if (FindNode(GetTree().Root, n => n is UI.Hud) is UI.Hud hud) HidePopups(hud);
        if (Spellbook.Visible) Spellbook.Toggle();
        void Log(OpenWinter.Net.NotifyMessage m) { if (m.Kind.StartsWith("epic-")) GD.Print($"[verify] {m.Kind}: {(m.Json.Length > 500 ? m.Json[..500] + "…" : m.Json)}"); }
        _session.NotifyReceived += Log;
        try
        {
            w.Open();
            await Wait(1.5);
            w.Page(3);
            await Wait(1.0);
            w.VerifyDraft("巨力", OpenWinter.Game.Rules.ForkEpicDesign.Fortify, "str");
            await Wait(1.5);
            await Shot(dir, "90_elive_designer");
            w.VerifyDevelop();
            await Wait(2.0);
            await Shot(dir, "90_elive_developed");
            int slot = w.VerifyFirstOwn;
            GD.Print($"[verify] epic live: first own slot {slot}");
            if (slot >= 0)
            {
                w.VerifyCast(slot);
                await Wait(1.0);
                await Shot(dir, "90_elive_casting");
                await Wait(8.0);   // a minute's casting runs on the world clock; see what came of it
                await Shot(dir, "90_elive_cast");
            }
        }
        finally { _session.NotifyReceived -= Log; }
        w.Visible = false;
    }
}
