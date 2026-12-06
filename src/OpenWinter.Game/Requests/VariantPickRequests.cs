using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Requests;

/// <summary>
/// The picks a class variant leaves to the player (requests 463 and 453, fork_variant column Pick; docs/FORK_API.md):
/// <c>variant-pick-list { class }</c> asks, <c>variant-pick { class, label, value }</c> makes one. The "variant-picks" notify
/// follows both: { class, picks:[{ label, name, kind: DOMAIN or SPELL, uses, chosen, canPick, options:[{ id, name }] }] }.
/// A refusal is a message line.
/// </summary>
static class VariantPickRequests
{
    [ClientRequest("variant-pick-list")]
    static void List(Request r) => Send(r, r.Int("class", -1));

    [ClientRequest("variant-pick")]
    static void Pick(Request r)
    {
        int cls = r.Int("class", -1);
        int result = ForkVariantPick.Choose(r.World, r.Player, cls, r.Str("label"), r.Int("value", -1));
        if (result != ForkVariantPick.Done)
            r.World.Output?.SendMessage(r.Player, result == ForkVariantPick.NotYet ? "That choice can only be made again when a new spell level opens." : "That cannot be chosen.");
        Send(r, cls);
    }

    static void Send(Request r, int cls)
    {
        var w = r.World; var c = r.Player;
        var picks = ForkVariantPick.Picks(w, c, cls).Select(p => new
        {
            label = p.Variant.Label, name = p.Variant.Name, kind = p.Kind, uses = p.Uses,
            chosen = ForkVariantPick.Chosen(c, cls, p.Variant.Label), canPick = ForkVariantPick.CanPick(w, c, cls, p.Variant.Label, p.Kind),
            options = ForkVariantPick.Options(w, c, cls, p.Kind).Select(id => new { id, name = Name(w, p.Kind, id) }).ToList(),
        }).ToList();
        w.Output?.Notify("variant-picks", c, new { @class = cls, picks }, c);
    }

    static string Name(World w, string kind, int id)
    {
        string table = kind == "DOMAIN" ? "domains" : "spells";
        var t = w.Resources.TwoDA(table);
        int strref = t.GetInt(id, "Name", -1);
        return strref >= 0 && w.Resources.TlkString((uint)strref) is { Length: > 0 } text ? text : t.Get(id, "Label");
    }
}
