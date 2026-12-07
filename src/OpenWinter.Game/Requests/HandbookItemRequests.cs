using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Requests;

/// <summary>The handbook's two item cards made native: identify everything (card 4) and Weapons of Legacy (card 35).</summary>
public static class HandbookItemRequests
{
    [ClientRequest("identify-all")]
    static void IdentifyEverything(Request r)
    {
        var w = r.World;
        var (done, left) = IdentifyAll.Try(w, r.Player);
        w.Output?.Notify("identify-all", r.Player, new { identified = done, left }, r.Player);
        w.Output?.SendMessage(r.Player, done + left == 0 ? "You have nothing to identify." : $"Identified {done} items; {left} still unknown.");
    }

    [ClientRequest("legacy-open")]
    static void LegacyOpen(Request r) => Send(r);

    [ClientRequest("legacy-take")]
    static void LegacyTake(Request r)
    {
        if (LegacyWeapons.Take(r.World, r.Player, r.Int("row", 0))) Send(r);
    }

    [ClientRequest("legacy-ritual")]
    static void LegacyRitual(Request r)
    {
        if (LegacyWeapons.Perform(r.World, r.Player)) Send(r);
    }

    static void Send(Request r)
    {
        var w = r.World;
        var pc = r.Player;
        var all = LegacyWeapons.All(w);
        int owned = LegacyWeapons.Owned(w, pc);
        var weapons = all.Select(x =>
        {
            var why = LegacyWeapons.Problems(w, pc, x);
            return new { row = x.Row, name = x.Name, resref = x.ResRef, text = x.Text, cost = x.Cost, can = why.Count == 0, why };
        }).ToArray();
        var next = LegacyWeapons.Next(w, pc);
        w.Output?.Notify("legacy-open", pc, new
        {
            enabled = LegacyWeapons.Enabled(w), owned, ownedName = all.FirstOrDefault(x => x.Row == owned)?.Name ?? "",
            ritual = next == null ? null : new { tier = next.Tier, cost = next.Cost, can = next.Problems.Count == 0, why = next.Problems },
            weapons,
        }, pc);
    }
}
