using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Requests;

/// <summary>
/// The client's side of adjusting furniture at home (request 394; shapes in docs/FORK_API.md, Homes). Each request is
/// answered with the notice "home-furniture" to the player: { ok, reason, piece } (piece as <see cref="ForkHomeFurniture.View"/>),
/// or { ok, list } for the list. Reasons: not-home (not in one's own home), not-furniture (not a piece of one's own
/// furniture), no-id, save-failed.
/// </summary>
static class HomeFurnitureRequests
{
    [ClientRequest("home-furniture-list")]
    static void List(Request r)
    {
        if (r.Player.Area is not { } area || !ForkHomes.Owns(r.World, r.Player, area)) { Reply(r, false, "not-home"); return; }
        var list = area.Objects.OfType<Placeable>().Where(p => !p.IsDestroyed && ForkHomes.IsFurniture(p)).Select(ForkHomeFurniture.View).ToList();
        r.World.Output?.Notify("home-furniture", r.Player, new { ok = true, reason = "", list }, r.Player);
    }

    [ClientRequest("home-furniture-select")]
    static void Select(Request r)
    {
        if (ForkHomeFurniture.Piece(r.World, r.Player, r.Id("object"), out var why) is not { } piece) { Reply(r, false, why); return; }
        Reply(r, true, "", piece);
    }

    [ClientRequest("home-furniture-adjust")]
    static void Adjust(Request r)
    {
        if (ForkHomeFurniture.Piece(r.World, r.Player, r.Id("object"), out var why) is not { } piece) { Reply(r, false, why); return; }
        float? F(string name) => r.Element(name) is { ValueKind: System.Text.Json.JsonValueKind.Number } n && n.TryGetSingle(out var f) && float.IsFinite(f) ? f : null;
        var change = new ForkHomeFurniture.Change
        {
            RotateX = F("rotateX"), RotateY = F("rotateY"), RotateZ = F("rotateZ"),
            Scale = F("scale"), ScaleX = F("scaleX"), ScaleY = F("scaleY"), ScaleZ = F("scaleZ"),
            MoveX = F("moveX") ?? 0, MoveY = F("moveY") ?? 0, MoveZ = F("moveZ") ?? 0,
            Reset = r.Bool("reset"),
        };
        ForkHomeFurniture.Apply(r.World, piece, change);
        // Saved at once: a ring has no "done" to press, and a crash after a nudge should not lose it.
        if (r.Player.Area is { } home) ForkHomes.Save(r.World, r.Player, home);
        Reply(r, true, "", piece);
    }

    /// <summary>Confirming saves the home now (it is saved on leaving anyway).</summary>
    [ClientRequest("home-furniture-confirm")]
    static void Confirm(Request r)
    {
        if (r.Player.Area is not { } area || !ForkHomes.Owns(r.World, r.Player, area)) { Reply(r, false, "not-home"); return; }
        ForkHomes.Save(r.World, r.Player, area);
        Reply(r, true, "");
    }

    static void Reply(Request r, bool ok, string reason, Placeable? piece = null) =>
        r.World.Output?.Notify("home-furniture", r.Player, new { ok, reason, piece = piece == null ? null : ForkHomeFurniture.View(piece) }, r.Player);
}
