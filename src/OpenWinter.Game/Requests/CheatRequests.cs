using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Requests;

/// <summary>
/// Request 459 batch 4: the cheat console and <c>transform</c>. One <c>cheat</c> request carries {target, key, value}
/// (keys in <see cref="ForkCheat"/>); <c>cheat-undo</c> {n} takes one back; <c>cheat-log</c> lists them. Each answers
/// with a <c>cheat-result</c> {ok, reason, log:[{n,target,key,before,after}]}. Level is just xp (<c>cheat-level</c> maps a
/// level to its xp), identify/charges/flags/iprp are keys of an item target, feat and skill keys of a creature.
/// </summary>
static class CheatRequests
{
    [ClientRequest("cheat")]
    static void Cheat(Request r) =>
        Answer(r, ForkCheat.Change(r.World, r.Player, r.World.Get(r.Id("target")), r.Str("key"), r.Str("value")));

    [ClientRequest("cheat-level")]
    static void Level(Request r)
    {
        int level = r.Int("level");
        Answer(r, level is < 1 or > 40 ? "bad-value" : ForkCheat.Change(r.World, r.Player, r.World.Get(r.Id("target")), "xp", (500 * level * (level - 1)).ToString()));
    }

    [ClientRequest("cheat-undo")]
    static void Undo(Request r) => Answer(r, ForkCheat.Undo(r.World, r.Player, r.Int("n")));

    [ClientRequest("cheat-log")]
    static void Log(Request r) => Answer(r, ForkCheat.Allowed(r.World, r.Player) ? "" : "disabled");

    /// <summary>Scale, rotation and translation of a creature, item or placeable; <c>reset</c> puts every channel back to its default.</summary>
    [ClientRequest("transform")]
    static void Transform(Request r)
    {
        var o = r.World.Get(r.Id("target"));
        if (o is not (Creature or Item or Placeable)) { Answer(r, "no-target"); return; }
        string why = "";
        void Set(int channel, string name)
        {
            if (why.Length > 0 || r.Element(name) is not { ValueKind: System.Text.Json.JsonValueKind.Number } v) return;
            why = ForkCheat.Change(r.World, r.Player, o, $"visual:{channel}", v.GetSingle().ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        if (r.Bool("reset"))
        {
            foreach (int ch in new[] { 10, 11, 12, 13, 21, 22, 23, 31, 32, 33 })
                if (why.Length == 0 && ForkCheat.Read(r.World, o, $"visual:{ch}") != WorldObjects.VisualTransform.Default(ch).ToString(System.Globalization.CultureInfo.InvariantCulture))
                    why = ForkCheat.Change(r.World, r.Player, o, $"visual:{ch}", WorldObjects.VisualTransform.Default(ch).ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        else
        {
            Set(10, "scale"); Set(11, "scaleX"); Set(12, "scaleY"); Set(13, "scaleZ");
            Set(21, "rotX"); Set(22, "rotY"); Set(23, "rotZ");
            Set(31, "transX"); Set(32, "transY"); Set(33, "transZ");
        }
        Answer(r, why);
    }

    /// <summary>cheat-swap {target,a,b,flags?}: see <see cref="ForkCheat.Swap"/>. The player only (a henchman cannot be the one who pays).</summary>
    [ClientRequest("cheat-swap")]
    static void Swap(Request r)
    {
        var target = ForkLook.Target(r.World, r.Player, r.Id("target"));
        Answer(r, target == null ? "no-target" : ForkCheat.Swap(r.World, r.Player, target, r.Obj<Item>("a"), r.Obj<Item>("b"), r.Bool("flags")));
    }

    /// <summary>
    /// cheat-store {store?}: with no store, a <c>cheat-stores</c> notification {stores:[{id,name,area}]}; with one, that store opens for the player.
    /// Henchmen cannot use it. A store made from a palette blueprint is not offered. appraise is not read: the engine has no appraise checks
    /// of its own to switch.
    /// </summary>
    [ClientRequest("cheat-store")]
    static void Store(Request r)
    {
        if (!ForkCheat.Allowed(r.World, r.Player)) { Answer(r, "disabled"); return; }
        if (r.Id("target") != r.Player.Id && r.Id("target") != GameObject.InvalidId) { Answer(r, "no-target"); return; }
        if (r.Id("store") == GameObject.InvalidId)
        {
            r.World.Output?.Notify("cheat-stores", r.Player, new { stores = ForkCheat.Stores(r.World) }, r.Player);
            return;
        }
        if (r.Obj<Store>("store") is not { } store) { Answer(r, "no-target"); return; }
        r.World.Inventory.OpenStore(store, r.Player, 0, 0);
    }

    static void Answer(Request r, string reason) =>
        r.World.Output?.Notify("cheat-result", r.Player, new { ok = reason.Length == 0, reason, log = ForkCheat.Log(r.Player) }, r.Player);
}
