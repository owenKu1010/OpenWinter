using Godot;

namespace OpenWinter.Client;

public partial class Main
{
    /// <summary>
    /// --verify-real-api: after zh-api came into this branch, each window's requests sent to the real local server, logging
    /// every notify that comes back (kind and the first part of its data), to check the formats the windows read.
    /// </summary>
    async Task VerifyRealApi(string dir)
    {
        var seen = new List<string>();
        void Log(OpenWinter.Net.NotifyMessage m)
        {
            if (m.Kind is "hud" or "character-sheet" or "status" or "quickbar" or "time" or "party" or "xp-changed") return;
            string json = m.Json.Length > 600 ? m.Json[..600] + "…" : m.Json;
            GD.Print($"[verify] real-api: {m.Kind} {json}");
            seen.Add(m.Kind);
        }
        _session.NotifyReceived += Log;
        uint me = _session.ControlledId;
        async Task Ask(string kind, object data) { GD.Print($"[verify] real-api: >> {kind}"); _session.Request(kind, data); await Wait(1.2); }
        await Ask("look-open", new { target = me });
        await Ask("ccoh-misc-list", new { target = me });
        await Ask("mount-info", new { target = me });
        await Ask("variant-pick-list", new { @class = 10 });
        await Ask("graft-shops", new { });
        await Ask("hench-states", new { target = me });
        await Ask("cheat-store", new { });
        await Ask("cheat-log", new { target = me });
        _session.NotifyReceived -= Log;
        GD.Print($"[verify] real-api: kinds {string.Join(",", seen.Distinct())}");
        await Shot(dir, "97_real_api");
    }
}
