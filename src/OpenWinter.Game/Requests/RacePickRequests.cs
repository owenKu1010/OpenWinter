using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Requests;

/// <summary>
/// The picks a race leaves to the player (request 457, fork_race_choice.2da; docs/FORK_API.md): <c>race-pick-list {}</c> asks,
/// <c>race-pick { group, feat }</c> makes one; <c>template-option-pick { group, option }</c> a template's (request 591) (feat -1: finish the group with what is picked). The "race-picks" notify follows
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

    [ClientRequest("template-option-pick")]
    static void PickTemplate(Request r)
    {
        int result = ForkTemplatePick.Choose(r.World, r.Player, r.Str("group"), r.Str("option"));
        if (result != ForkTemplatePick.Done)
            r.World.Output?.SendMessage(r.Player, result switch
            {
                ForkTemplatePick.Finished => "这一项已经选定，不能再改。",
                ForkTemplatePick.Full => "这一项能选的已经选满了。",
                ForkTemplatePick.TooFew => "这一项还要再选。",
                ForkTemplatePick.Classic => "经典规则下这些都会给，不用选。",
                _ => "不能这样选。",
            });
        Send(r);
    }

    static void Send(Request r) => Notify(r.World, r.Player);

    /// <summary>The "race-picks" notify; also when a template with picks is laid on a player (request 591: templateGroups:[{ group, template, name, count, min, picked:[option], finished, options:[{ option, name, feat, row }] }]).</summary>
    internal static void Notify(World w, Creature c)
    {
        var feats = w.Resources.TwoDA("feat");
        string Name(int feat) => feats.GetInt(feat, "FEAT", -1) is >= 0 and var strref && w.Resources.TlkString((uint)strref) is { Length: > 0 } text ? text : feats.Get(feat, "LABEL");
        var groups = ForkRaceChoice.Groups(w, c).Select(g => new
        {
            group = g.Id, name = g.Name, count = g.Count, min = g.Min, noneLA = g.NoneLA,
            picked = ForkRaceChoice.Picked(c, g.Id), finished = ForkRaceChoice.IsFinished(c, g),
            options = g.Feats.Select(f => new { feat = f, name = Name(f) }).ToList(),
        }).ToList();
        var templateGroups = ForkTemplatePick.Groups(w, c).Select(g => new
        {
            group = g.Id, template = g.Template, name = g.Name, count = g.Count, min = g.Min,
            picked = ForkTemplatePick.Picked(c, g.Id), finished = ForkTemplatePick.IsFinished(c, g),
            options = g.Options.Select(o => new { option = o.Key, name = o.Name, feat = o.Feat, row = o.Row }).ToList(),
        }).ToList();
        w.Output?.Notify("race-picks", c, new { tabletop = ForkRaceGaps.Tabletop(w), groups, templateGroups }, c);
    }
}
