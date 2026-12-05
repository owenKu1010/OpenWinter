using System.Text.Json;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Requests;

/// <summary>
/// Request 459 batch 1 (C's appearance workshop): <c>look-open</c> asks what a target wears and looks like, the other three
/// change it. Every change answers with a <c>look-result</c> notification {ok, reason, skipped} and then the fresh
/// <c>look</c> notification, so the window never has to guess. Saving and loading looks is the client's own business.
/// </summary>
static class LookRequests
{
    [ClientRequest("look-open")]
    static void Open(Request r) => Send(r.World, r.Player, ForkLook.Target(r.World, r.Player, r.Id("target")) ?? r.Player);

    [ClientRequest("look-item")]
    static void Item(Request r)
    {
        var target = ForkLook.Target(r.World, r.Player, r.Id("target"));
        if (target == null || r.Obj<Item>("item") is not { } item) { Result(r, "no-target", ""); return; }
        string why = ForkLook.ApplyItem(r.World, r.Player, target, item, Ints(r, "parts"), Ints(r, "colors"), Ints(r, "partColors"));
        Result(r, why, "");
        Send(r.World, r.Player, target);
    }

    [ClientRequest("look-body")]
    static void Body(Request r)
    {
        var target = ForkLook.Target(r.World, r.Player, r.Id("target"));
        if (target == null) { Result(r, "no-target", ""); return; }
        string skipped = ForkLook.ApplyBody(r.World, r.Player, target, r.Data);
        Result(r, skipped == "disabled" ? "disabled" : "", skipped == "disabled" ? "" : skipped);
        Send(r.World, r.Player, target);
    }

    [ClientRequest("look-name")]
    static void Name(Request r)
    {
        var target = ForkLook.Target(r.World, r.Player, r.Id("target"));
        if (target == null) { Result(r, "no-target", ""); return; }
        Item? item = r.Id("item") != GameObject.InvalidId ? r.Obj<Item>("item") : null;
        if (r.Id("item") != GameObject.InvalidId && item == null) { Result(r, "no-target", ""); return; }
        string? name = r.Element("name") is { ValueKind: JsonValueKind.String } n ? n.GetString() : null;
        string? desc = r.Element("desc") is { ValueKind: JsonValueKind.String } d ? d.GetString() : null;
        Result(r, ForkLook.Rename(r.World, r.Player, target, item, name, desc, r.Bool("restore")), "");
        Send(r.World, r.Player, target);
    }

    static int[]? Ints(Request r, string name) =>
        r.Element(name) is { ValueKind: JsonValueKind.Array } a ? a.EnumerateArray().Select(e => e.TryGetInt32(out int v) ? v : -1).ToArray() : null;

    static void Result(Request r, string reason, string skipped) =>
        r.World.Output?.Notify("look-result", r.Player, new { ok = reason.Length == 0, reason, skipped }, r.Player);

    /// <summary>The target list, what the target wears (slot, item, look, original look, name, description) and the body.</summary>
    static void Send(World w, Creature player, Creature target)
    {
        var talk = w.Resources.Talk;
        var items = target.Equipment.Select(e =>
        {
            var look = ForkLook.Snapshot(w, e.Value);
            return new
            {
                slot = e.Key, id = e.Value.Id, name = e.Value.Name.Resolve(talk), desc = e.Value.Description,
                baseItem = e.Value.BaseItem, modelType = w.Resources.TwoDA("baseitems").GetInt(e.Value.BaseItem, "ModelType", 0),
                parts = look.Parts, colors = look.Colors, partColors = look.PartColors,
                orig = ForkLook.Original(w, e.Value),
                renamed = e.Value.OriginalName != null,
            };
        }).ToList();
        w.Output?.Notify("look", player, new
        {
            target = target.Id,
            targets = ForkLook.Targets(w, player).Select(c => new { id = c.Id, name = c.Name.Resolve(talk) }).ToList(),
            items,
            body = ForkLook.BodyOf(w, target),
            bodyOrig = ForkLook.OriginalBody(w, target),
            name = target.Name.Resolve(talk), desc = target.Description, renamed = target.OriginalName != null,
            canEdit = ForkLook.Allowed(w, player),
        }, player);
    }
}
