using Godot;

namespace OpenWinter.Client;

public partial class Main
{
    /// <summary>
    /// --verify-obj-alpha: the obj-alpha notice (J6, a wondrous rod's "object turns translucent"). A made-up notice makes the
    /// player 30 % opaque for 2 seconds; a shot while translucent, then one after it has come back.
    /// </summary>
    async Task VerifyObjAlpha(string dir)
    {
        static IEnumerable<Node> All(Node n) => n.GetChildren().SelectMany(c => All(c).Prepend(c));
        if (All(GetTree().Root).OfType<UI.Hud>().FirstOrDefault() is { } hud) HidePopups(hud);
        if (Spellbook != null) Spellbook.Visible = false;
        uint id = _session.ControlledId;
        float Alpha() => _session.Objects.TryGetValue(id, out var v) ? v.PresentationAlpha : float.NaN;
        GD.Print($"[verify] obj-alpha: before {Alpha():0.00}");
        Views.ObjAlpha.Take(_session, this, new OpenWinter.Net.NotifyMessage { Kind = Views.ObjAlpha.Kind, Json = $$"""{"id":{{id}},"alpha":0.3,"seconds":2}""" });
        await Wait(0.5);
        GD.Print($"[verify] obj-alpha: translucent {Alpha():0.00}");
        await Shot(dir, "110_obj_alpha");
        await Wait(2.5);
        GD.Print($"[verify] obj-alpha: after {Alpha():0.00}");
        await Shot(dir, "111_obj_alpha_back");
    }
}
