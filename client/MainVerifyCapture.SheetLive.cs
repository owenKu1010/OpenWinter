using Godot;

namespace OpenWinter.Client;

public partial class Main
{
    /// <summary>
    /// --verify-sheet-live: the character sheet against the real engine (744 stat-breakdown and load-actions, 772's fields from J3, J4
    /// and J6), nothing fed. Logs which of the new fields the sheet carries. Shots 94_*.
    /// </summary>
    async Task VerifySheetLive(string dir)
    {
        if (FindNode(GetTree().Root, n => n is UI.CharacterPanel) is not UI.CharacterPanel sheet) return;
        if (FindNode(GetTree().Root, n => n is UI.Hud) is UI.Hud hud) HidePopups(hud);
        string last = "";
        void Grab(OpenWinter.Net.NotifyMessage m)
        {
            if (m.Kind == "character-sheet") last = m.Json;
            if (m.Kind is "stat-breakdown" or "load-actions") GD.Print($"[verify] {m.Kind}: {(m.Json.Length > 300 ? m.Json[..300] + "…" : m.Json)}");
        }
        _session.NotifyReceived += Grab;
        try
        {
            if (!sheet.Visible) sheet.Toggle();
            await Wait(3.0);
            if (last.Length > 0 && System.Text.Json.JsonDocument.Parse(last) is { } doc)
            {
                foreach (var key in new[] { "grapple", "conditions", "languages", "languagePicks", "casting", "levels", "favoredClass", "xpPenalty", "ecl", "resources", "powerResistance" })
                    GD.Print($"[verify] sheet {key}: {(doc.RootElement.TryGetProperty(key, out var v) ? (v.GetRawText().Length > 300 ? v.GetRawText()[..300] + "…" : v.GetRawText()) : "(none)")}");
                doc.Dispose();
            }
            await Shot(dir, "94_live_combat");
            if (FindNode(sheet, n => n is ScrollContainer s && s.Name == "CombatScroll") is ScrollContainer combat)
            {
                combat.ScrollVertical = 100000;
                await Wait(0.6);
                await Shot(dir, "94_live_load");
            }
            foreach (var (stat, title) in new[] { ("ac", "Armor Class"), ("will", "Will"), ("ability:3", "Intelligence"), ("grapple", "Grapple"), ("attack", "Attack") })
            {
                sheet.VerifyShowTip(stat, title);
                await Wait(0.5);
                await Shot(dir, "94_live_tip_" + stat.Replace(':', '_'));
            }
            sheet.VerifyShowTip(null);
            sheet.ShowTab(2);
            await Wait(1.0);
            await Shot(dir, "94_live_details");
            if (FindNode(sheet, n => n is ScrollContainer s && s.Name == "Details") is ScrollContainer details)
            {
                details.ScrollVertical = 100000;
                await Wait(0.6);
                await Shot(dir, "94_live_details_end");
            }
            sheet.ShowTab(0);
            if (sheet.Visible) sheet.Toggle();
        }
        finally { _session.NotifyReceived -= Grab; }
    }
}
