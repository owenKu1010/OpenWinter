using Godot;
using OpenWinter.Client.UI;
using OpenWinter.Game.Objects;
using NVec3 = System.Numerics.Vector3;

namespace OpenWinter.Client;

public partial class Main
{
    /// <summary>
    /// --verify-hench-window: the companions window (request 459 batch 3, J3, ApiLevel 84). This branch's server does not have
    /// the hench-* requests yet, so a bartender is put beside the player as the selected target, the party is handed two
    /// made-up associates, and the window is given the hench-states and hench-do answers as docs/FORK_API.md gives them.
    /// </summary>
    async Task VerifyHenchWindow(string dir)
    {
        static IEnumerable<Node> All(Node n) => n.GetChildren().SelectMany(c => All(c).Prepend(c));
        if (All(GetTree().Root).OfType<UI.Hud>().FirstOrDefault() is { } hud) HidePopups(hud);
        if (Spellbook != null) Spellbook.Visible = false;
        if (_hudState == null) { GD.Print("[verify] hench-window: no hud state"); return; }
        var world = _server!.World;
        var pc = world.Get<Creature>(_session.ControlledId)!;
        var target = VerifySpawn(world, "nw_bartender", pc.Area!, pc.Position + new NVec3(2.5f, 0, 0), 0);
        await Wait(2.0);
        const uint a = 0x7EF00001, b = 0x7EF00002;
        _hudState.Party.RemoveAll(p => p.Id is a or b);
        _hudState.Party.Add(new UI.HudParts.Vitals(a, "托梅", "", 20, 20, false) { Associate = 1, Level = 4 });
        _hudState.Party.Add(new UI.HudParts.Vitals(b, "灰狼", "", 15, 15, false) { Associate = 2, Level = 2 });
        if (target != null) _hudState.Select(target.Id);
        Hench.Open();
        await Wait(0.8);
        void Feed(string kind, string json) => Hench.OnNotify(new OpenWinter.Net.NotifyMessage { Kind = kind, Subject = a, Json = json });
        await Shot(dir, "94_hench_asking");
        Feed("hench-states", $$"""{"target":{{a}},"flags":{"ranged":true,"retryLocks":false,"disarmTraps":true,"search":false,"stealth":false,"busy":true},"distance":4,"healAt":50}""");
        await Wait(0.6);
        GD.Print($"[verify] hench-window: {All(Hench).OfType<Button>().Count(x => x.Name.ToString().StartsWith("Hench") && char.IsDigit(x.Name.ToString()[5]))} companions, " +
            $"ranged {All(Hench).OfType<CheckBox>().FirstOrDefault(x => x.Name.ToString() == "HenchFlag_ranged")?.ButtonPressed}, " +
            $"distance 4 {All(Hench).OfType<Button>().FirstOrDefault(x => x.Name.ToString() == "HenchDistance4")?.ButtonPressed}, " +
            $"attack enabled {All(Hench).OfType<Button>().FirstOrDefault(x => x.Name.ToString() == "HenchDo_attack")?.Disabled == false}");
        await Shot(dir, "95_hench_states");
        All(Hench).OfType<Button>().FirstOrDefault(x => x.Name.ToString() == "HenchDo_openlock")?.EmitSignal(BaseButton.SignalName.Pressed);
        Feed("hench-do", $$"""{"target":{{a}},"action":"openlock","object":{{target?.Id ?? 0}},"result":0}""");
        await Wait(0.5);
        await Shot(dir, "96_hench_refused");
        _hudState.Party.RemoveAll(p => p.Id is a or b);
        Hench.Visible = false;
    }
}
