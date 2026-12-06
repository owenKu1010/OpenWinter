using Godot;
using OpenWinter.Client.UI;
using OpenWinter.Game.Objects;

namespace OpenWinter.Client;

public partial class Main
{
    /// <summary>
    /// --verify-rod-stand: the immovable rod stood on (request 397). A made-up rod-fixed puts a rod a metre up 2 m east of the
    /// player; "Stand on it" walks there and the player's model is drawn on the rod's height, then walking away brings it down.
    /// </summary>
    async Task VerifyRodStand(string dir)
    {
        static IEnumerable<Node> All(Node n) => n.GetChildren().SelectMany(c => All(c).Prepend(c));
        if (All(GetTree().Root).OfType<UI.Hud>().FirstOrDefault() is { } hud) HidePopups(hud);
        if (Spellbook != null) Spellbook.Visible = false;
        var pc = _server!.World.Get<Creature>(_session.ControlledId)!;
        var p = pc.Position;
        const uint rod = 0x7EF0AA01;
        RodFixed.Take(new OpenWinter.Net.NotifyMessage { Kind = "rod-fixed", Json = $$"""{"item":{{rod}},"fixed":true,"x":{{p.X + 2}},"y":{{p.Y}},"z":{{p.Z + 1}}}""" });
        float Drawn() => All(GetTree().Root).OfType<Views.CreatureView>().FirstOrDefault(v => v.ObjectId == _session.ControlledId) is { } v ? v.Position.Z : float.NaN;
        await Shot(dir, "107_rod_before");
        RodFixed.StandOn(_session, rod);
        await Wait(3.0);
        GD.Print($"[verify] rod-stand: standing {RodFixed.StandingOn == rod}, server z {pc.Position.Z:0.00}, drawn z {Drawn():0.00}, at {pc.Position.X - p.X:0.00},{pc.Position.Y - p.Y:0.00}");
        await Shot(dir, "108_rod_standing");
        _session.Send(new OpenWinter.Net.ActionRequestMessage { Action = OpenWinter.Net.ActionKind.MoveTo, Position = p with { X = p.X + 6 }, Run = true }.Write());
        await Wait(2.5);
        GD.Print($"[verify] rod-stand: walked off, standing {RodFixed.StandingOn == rod}, server z {pc.Position.Z:0.00}, drawn z {Drawn():0.00}");
        await Shot(dir, "109_rod_off");
        RodFixed.Take(new OpenWinter.Net.NotifyMessage { Kind = "rod-fixed", Json = $$"""{"item":{{rod}},"fixed":false}""" });
    }
}
