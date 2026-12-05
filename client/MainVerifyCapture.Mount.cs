using Godot;
using OpenWinter.Client.UI;
using OpenWinter.Game.Objects;
using NVec3 = System.Numerics.Vector3;

namespace OpenWinter.Client;

public partial class Main
{
    /// <summary>
    /// --verify-mount: the riding window (CCOH's own version, batch 3). Puts a bear (large) and a bartender (medium) beside
    /// the player, opens the window, then hands it the server's "mount" answers as docs/FORK_API.md gives them (this
    /// branch's server does not have the requests yet): mount-info on foot, mounted on the bear, a refusal, dismounted.
    /// </summary>
    async Task VerifyMount(string dir)
    {
        if (Spellbook != null) Spellbook.Visible = false;
        static IEnumerable<Node> All(Node n) => n.GetChildren().SelectMany(c => All(c).Prepend(c));
        if (All(GetTree().Root).OfType<MountWindow>().FirstOrDefault() is not { } window) { GD.Print("[verify] mount: no window"); return; }
        if (All(GetTree().Root).OfType<UI.Hud>().FirstOrDefault() is { } hud) HidePopups(hud);
        var world = _server!.World;
        var pc = world.Get<Creature>(_session.ControlledId)!;
        var bear = VerifySpawn(world, _args.GetValueOrDefault("verify-mount", "nw_bearbrwn"), pc.Area!, pc.Position + new NVec3(2.5f, 0, 0), 0);
        VerifySpawn(world, "nw_bartender", pc.Area!, pc.Position + new NVec3(-2.5f, 1, 0), 0);
        GD.Print($"[verify] mount: spawned {(bear == null ? "nothing" : bear.Id.ToString())}");
        await Wait(2.5);
        window.Open();
        await Wait(1.5);
        void Answer(int result, uint mount) =>
            window.OnNotify(new OpenWinter.Net.NotifyMessage { Kind = "mount", Subject = _session.ControlledId,
                Json = $"{{\"target\":{_session.ControlledId},\"mount\":{mount},\"result\":{result},\"rider\":{(result == 1 ? _session.ControlledId : 0x7F000000u)}}}" });
        int Rows() => All(window).OfType<Button>().Count(b => b.Name.ToString().StartsWith("Mount") && b.Name.ToString().Length > 5 && char.IsDigit(b.Name.ToString()[5]));
        Answer(0, 0x7F000000);   // mount-info: on foot
        await Wait(0.8);
        GD.Print($"[verify] mount: {Rows()} creatures listed");
        await Shot(dir, "80_mount_open");
        if (bear != null)
        {
            All(window).OfType<Button>().FirstOrDefault(b => b.Name.ToString() == "MountOn")?.EmitSignal(BaseButton.SignalName.Pressed);
            Answer(1, bear.Id);
            await Wait(0.8);
            GD.Print($"[verify] mount: after mounting \"{All(window).OfType<Label>().Select(l => l.Text).FirstOrDefault(t => t.Contains('骑') || t.Contains("riding"))}\"");
            await Shot(dir, "81_mount_riding");
            All(window).OfType<Button>().FirstOrDefault(b => b.Name.ToString() == "MountOff")?.EmitSignal(BaseButton.SignalName.Pressed);
            Answer(2, bear.Id);
            await Wait(0.5);
        }
        All(window).OfType<Button>().FirstOrDefault(b => b.Name.ToString() == "MountOn")?.EmitSignal(BaseButton.SignalName.Pressed);
        Answer(-2, 0x7F000000);
        await Wait(0.8);
        await Shot(dir, "82_mount_refused");
        window.Visible = false;
    }
}
