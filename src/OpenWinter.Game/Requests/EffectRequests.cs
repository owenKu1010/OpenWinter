using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using System.Text.Json.Nodes;

namespace OpenWinter.Game.Requests;

/// <summary>
/// The player's active spells for the status window ("active-effects", polled by the client): the spell that
/// caused each effect, its icon, how long it still lasts, and whether this player cast it.
/// </summary>
public static class EffectRequests
{
    [ClientRequest("active-effects")]
    static void Active(Request r)
    {
        if (r.World.Output is not { } output) return;
        var pc = r.Player;
        var k = EffectConstants.Of(r.World);
        var effects = r.World.System<EffectSystem>();
        double now = r.World.Time;
        var list = new JsonArray();
        foreach (var e in pc.Effects)
        {
            if (e.Hidden || effects.ShowsNothing(e)) continue;
            double remaining = e.DurationType == k.Permanent ? -1 : Math.Max(0, e.ExpiresAt - now);
            list.Add(new JsonObject
            {
                ["icon"] = effects.IconFor(e),
                ["spell"] = e.SpellId,
                ["remaining"] = Math.Round(remaining, 1),
                ["self"] = e.Creator == pc.Id,
            });
        }
        var payload = new JsonObject { ["effects"] = list };
        // 队友身上的效果（队友卡片右侧的小 buff 图标）：和「party」通知同一批成员（同阵营的活着的生物）。
        var party = new JsonArray();
        foreach (var m in r.World.AllObjects.OfType<OpenWinter.Game.Objects.Creature>())
        {
            if (m == pc || m.IsDestroyed || m.Faction != pc.Faction) continue;
            var effs = new JsonArray();
            foreach (var e in m.Effects)
            {
                if (e.Hidden || effects.ShowsNothing(e)) continue;
                double left = e.DurationType == k.Permanent ? -1 : Math.Max(0, e.ExpiresAt - now);
                effs.Add(new JsonObject
                {
                    ["icon"] = effects.IconFor(e),
                    ["spell"] = e.SpellId,
                    ["remaining"] = Math.Round(left, 1),
                    ["self"] = e.Creator == pc.Id,
                });
            }
            if (effs.Count == 0) continue;
            party.Add(new JsonObject { ["id"] = m.Id, ["effects"] = effs });
        }
        if (party.Count > 0) payload["party"] = party;
        output.Notify("active-effects", pc, payload, pc);
    }
}
