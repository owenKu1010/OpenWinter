using Godot;
using OpenWinter.Client.UI;

namespace OpenWinter.Client;

public partial class Main
{
    /// <summary>
    /// --verify-race-pick: the racial choices (request 457) — the real server asked first (its answer logged), then the window
    /// shown with a made-up answer of two groups (one to pick, one that may be settled with none and raises the level
    /// adjustment); the immovable rod's rod-fixed notify taken and dropped again (request 397).
    /// </summary>
    async Task VerifyRacePick(string dir)
    {
        static IEnumerable<Node> All(Node n) => n.GetChildren().SelectMany(c => All(c).Prepend(c));
        var hud = All(GetTree().Root).OfType<UI.Hud>().FirstOrDefault();
        if (hud == null) { GD.Print("[verify] race-pick: no hud"); return; }
        HidePopups(hud);
        void Log(OpenWinter.Net.NotifyMessage m) { if (m.Kind is "race-picks") GD.Print($"[verify] race-pick: real {m.Json}"); }
        _session.NotifyReceived += Log;
        RacePickWindow.Show(hud, _session);
        await Wait(1.5);
        _session.NotifyReceived -= Log;
        await Shot(dir, "105_race_pick_real");
        RacePickWindow.Take(new OpenWinter.Net.NotifyMessage { Kind = RacePickWindow.Kind, Json = """
            {"tabletop":true,"groups":[
              {"group":"CARAPACE","name":"角质：能量抗力","count":1,"min":1,"noneLA":0,"picked":[],"finished":false,
               "options":[{"feat":0,"name":"火焰抗力 5"},{"feat":1,"name":"寒冷抗力 5"},{"feat":2,"name":"音波抗力 5"},{"feat":3,"name":"闪电抗力 5"}]},
              {"group":"FEYRI","name":"费伊里的类法术能力","count":3,"min":0,"noneLA":1,"picked":[4],"finished":false,
               "options":[{"feat":4,"name":"变身术"},{"feat":5,"name":"黑暗术"},{"feat":6,"name":"魅惑人类"}]}]}
            """ });
        await Wait(0.6);
        var w = RacePickWindow.Instance!;
        GD.Print($"[verify] race-pick: pending {RacePickWindow.AnyPending}, buttons {All(w).OfType<Button>().Count(b => b.Name.ToString().StartsWith("RacePick_"))}, " +
            $"settle enabled {All(w).OfType<Button>().FirstOrDefault(b => b.Name.ToString() == "RaceSettle_FEYRI")?.Disabled == false}");
        await Shot(dir, "106_race_pick_groups");
        RodFixed.Take(new OpenWinter.Net.NotifyMessage { Kind = "rod-fixed", Json = """{"item":424242,"fixed":true,"x":10,"y":12,"z":1}""" });
        bool held = RodFixed.Is(424242);
        RodFixed.Take(new OpenWinter.Net.NotifyMessage { Kind = "rod-fixed", Json = """{"item":424242,"fixed":false,"x":10,"y":12,"z":0}""" });
        GD.Print($"[verify] race-pick: rod fixed {held}, released {!RodFixed.Is(424242)}");
        w.Visible = false;
    }
}
