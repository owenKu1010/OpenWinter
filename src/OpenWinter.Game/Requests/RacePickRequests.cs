using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Requests;

/// <summary>
/// The picks a race leaves to the player (request 457, fork_race_choice.2da; docs/FORK_API.md): <c>race-pick-list {}</c> asks,
/// <c>race-pick { group, feat }</c> makes one (feat -1: finish the group with what is picked). The "race-picks" notify follows
/// both: { tabletop, groups:[{ group, name, count, min, noneLA, picked:[feat], finished, options:[{ feat, name }] }] }. A refusal
/// is a message line.
/// </summary>
static class RacePickRequests
{
    [ClientRequest("race-pick-list")]
    static void List(Request r) => Send(r);

    [ClientRequest("race-pick")]
    static void Pick(Request r)
    {
        int result = ForkRaceChoice.Choose(r.World, r.Player, r.Str("group"), r.Int("feat", -1));
        if (result != ForkRaceChoice.Done)
            r.World.Output?.SendMessage(r.Player, result switch
            {
                ForkRaceChoice.Finished => "这一项已经选定，不能再改。",
                ForkRaceChoice.Full => "这一项能选的已经选满了。",
                ForkRaceChoice.TooFew => "这一项还要再选。",
                ForkRaceChoice.Classic => "经典规则下这些都会给，不用选。",
                _ => "不能这样选。",
            });
        Send(r);
    }

    static void Send(Request r)
    {
        var w = r.World; var c = r.Player;
        var feats = w.Resources.TwoDA("feat");
        string Name(int feat) => feats.GetInt(feat, "FEAT", -1) is >= 0 and var strref && w.Resources.TlkString((uint)strref) is { Length: > 0 } text ? text : feats.Get(feat, "LABEL");
        var groups = ForkRaceChoice.Groups(w, c).Select(g => new
        {
            group = g.Id, name = g.Name, count = g.Count, min = g.Min, noneLA = g.NoneLA,
            picked = ForkRaceChoice.Picked(c, g.Id), finished = ForkRaceChoice.IsFinished(c, g),
            options = g.Feats.Select(f => new { feat = f, name = Name(f) }).ToList(),
        }).ToList();
        w.Output?.Notify("race-picks", c, new { tabletop = ForkRaceGaps.Tabletop(w), groups }, c);
    }
}
