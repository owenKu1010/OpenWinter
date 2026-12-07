using Godot;

namespace OpenWinter.Client;

public partial class Main
{
    /// <summary>
    /// --verify-thematic-live: Spell Thematics against the real engine (J4 ForkSpellThematics, merged): the character gets the
    /// feat (ZH_SpellThematics), the window opens from thematic-list, a theme preset is taken (thematic-set {theme}) and a
    /// spell of the first level made thematic (thematic-set {spell}). Shots 91_tlive_*.
    /// </summary>
    async Task VerifyThematicLive(string dir)
    {
        if (UI.ThematicWindow.Instance is not { } w) return;
        if (_server?.World is not { } world || world.Get<OpenWinter.Game.Objects.Creature>(_session.ControlledId) is not { } pc) { GD.PrintErr("[verify] no server creature"); return; }
        var feats = world.Resources.TwoDA("feat");
        int feat = -1;
        for (int r = 0; r < feats.RowCount && feat < 0; r++) if (feats.Get(r, "LABEL").Equals("ZH_SpellThematics", StringComparison.OrdinalIgnoreCase)) feat = r;
        if (feat >= 0 && !pc.Feats.Contains(feat)) pc.Feats.Add(feat);
        world.MarkChanged(pc);
        GD.Print($"[verify] thematic live: feat {feat} has {OpenWinter.Game.Rules.ForkSpellThematics.Has(world, pc)} fx rows {world.Resources.TwoDA("fork_spellfx").RowCount} themes {world.Resources.TwoDA("fork_spelltheme").RowCount}");
        if (FindNode(GetTree().Root, n => n is UI.Hud) is UI.Hud hud) HidePopups(hud);
        if (Spellbook.Visible) Spellbook.Toggle();
        string state = "";
        void Log(OpenWinter.Net.NotifyMessage m) { if (m.Kind == "thematic-state") { state = m.Json; GD.Print($"[verify] thematic-state: {(m.Json.Length > 700 ? m.Json[..700] + "…" : m.Json)}"); } }
        _session.NotifyReceived += Log;
        try
        {
            w.Open();
            await Wait(2.0);
            await Shot(dir, "91_tlive_open");
            _session.Request("thematic-set", new { theme = 0 });
            await Wait(3.0);   // the look plays on the stand once more
            await Shot(dir, "91_tlive_theme");
            int spell = -1;
            if (state.Length > 0)
            {
                using var doc = System.Text.Json.JsonDocument.Parse(state);
                foreach (var l in doc.RootElement.GetProperty("levels").EnumerateArray())
                    if (l.GetProperty("options").GetArrayLength() > 0) { spell = l.GetProperty("options")[0].GetProperty("spell").GetInt32(); break; }
            }
            if (spell >= 0)
            {
                _session.Request("thematic-set", new { spell });
                await Wait(1.5);
                await Shot(dir, "91_tlive_spell");
            }
            GD.Print($"[verify] thematic live: chosen spell {spell}, look {pc.Locals.Ints.GetValueOrDefault("OW_THEME_CAST")}/{pc.Locals.Ints.GetValueOrDefault("OW_THEME_PROJ")}/{pc.Locals.Ints.GetValueOrDefault("OW_THEME_IMPACT")}");
        }
        finally { _session.NotifyReceived -= Log; }
        w.Visible = false;
    }
}
