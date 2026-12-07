using Godot;

namespace OpenWinter.Client;

public partial class Main
{
    /// <summary>
    /// --verify-mounts-live: the mount panel against the real engine (J2 705). K's draft tables (fork_mountshop, fork_animaltrick,
    /// fork_animaltask, fork_saddle) aren't in the game yet: the server reads them from E:/Claude/Openwinter/tmp-C/mountdata for this
    /// run only. Buys the first mount, lists its training and gear, stables it and takes it back. Shots 89_mlive_*.
    /// </summary>
    async Task VerifyMountsLive(string dir)
    {
        if (UI.MountShopWindow.Instance is not { } w) return;
        if (_server?.World is not { } world || world.Get<OpenWinter.Game.Objects.Creature>(_session.ControlledId) is not { } pc) { GD.PrintErr("[verify] no server creature"); return; }
        const string data = "E:/Claude/Openwinter/tmp-C/mountdata2";   // Q's zh_mt_* blueprints, not in the game data yet (K's tables are)
        // --verify-real-data: only what the game's own data has (A's 507 1207h carries Q's blueprints)
        if (!_args.ContainsKey("verify-real-data") && System.IO.Directory.Exists(data)) { world.Resources.AddFirst(new OpenWinter.Aurora.Resources.DirectorySource(data)); world.Resources.ClearCaches(); }
        pc.Gold = Math.Max(pc.Gold, 5000);
        world.MarkChanged(pc);
        GD.Print($"[verify] mounts live: pnp {OpenWinter.Game.Combat.ForkClassRules.Pnp(world)} shop rows {world.Resources.TwoDA("fork_mountshop").RowCount}");
        if (FindNode(GetTree().Root, n => n is UI.Hud) is UI.Hud hud) HidePopups(hud);
        if (Spellbook.Visible) Spellbook.Toggle();
        string last = "";
        void Log(OpenWinter.Net.NotifyMessage m) { if (m.Kind.StartsWith("mount-")) { last = m.Json; GD.Print($"[verify] {m.Kind}: {(m.Json.Length > 600 ? m.Json[..600] + "…" : m.Json)}"); } }
        _session.NotifyReceived += Log;
        try
        {
            w.Open();
            await Wait(1.5);
            await Shot(dir, "89_mlive_shop");
            _session.Request("mount-buy", new { row = 0 });
            await Wait(2.0);
            w.Open(1);
            await Wait(1.5);
            await Shot(dir, "89_mlive_owned");
            int id = 0;
            var owned = OpenWinter.Game.Rules.ForkOwnedMounts.Of(pc);
            if (owned.Count > 0) id = owned[0].Id;
            GD.Print($"[verify] mounts owned {owned.Count}, first id {id}");
            if (id > 0)
            {
                _session.Request("mount-gear", new { id });
                await Wait(1.5);
                if (FindNode(w, n => n is ScrollContainer sc && sc.GetParent() is VBoxContainer) is ScrollContainer detail) detail.ScrollVertical = 100000;
                await Wait(0.4);
                await Shot(dir, "89_mlive_gear");
                _session.Request("mount-stable", new { id });
                await Wait(1.5);
                await Shot(dir, "89_mlive_stabled");
                _session.Request("mount-retrieve", new { id });
                await Wait(1.5);
                await Shot(dir, "89_mlive_back");
            }
        }
        finally { _session.NotifyReceived -= Log; }
        w.Visible = false;
    }
}
