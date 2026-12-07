using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Society;

namespace OpenWinter.Game.Requests;

/// <summary>
/// Request 744: "stat-breakdown" {subject, stat, target?}, "check-odds" {subject, target, action, offHand?, touch?, save?, dc?, spell?,
/// skill?, theirs?} and "load-actions" {subject}. The subject is the player's own creature or an associate of theirs; a target must be
/// one the player perceives. The answer comes back as a notify of the same name.
/// </summary>
public static class InterfaceQueries
{
    static Creature? Subject(Request r)
    {
        var c = r.Obj<Creature>("subject") ?? r.Player;
        return c == r.Player || AssociateService.PlayerMaster(r.World, c) == r.Player ? c : null;
    }

    static GameObject? Seen(Request r)
    {
        if (r.World.Get(r.Id("target")) is not { } o) return null;
        return o == r.Player || GameServer.Perceives(r.World, r.Player, o) ? o : null;
    }

    [ClientRequest("stat-breakdown")]
    static void Breakdown(Request r)
    {
        if (Subject(r) is not { } c) return;
        if (ForkStatBreakdown.Breakdown(r.World, c, r.Str("stat"), Seen(r)) is not { } b) return;
        r.World.Output?.Notify("stat-breakdown", c, new { subject = c.Id, stat = b.Stat, total = b.Total, parts = b.Parts, pnp = b.Pnp }, r.Player);
    }

    [ClientRequest("check-odds")]
    static void Odds(Request r)
    {
        if (Subject(r) is not { } c || Seen(r) is not { } target) return;
        var w = r.World;
        string action = r.Str("action");
        CheckOdds? odds = action switch
        {
            "attack" => ForkStatBreakdown.AttackOdds(w, c, target, r.Bool("offHand"), r.Bool("touch")),
            // The subject's spell (or a given DC) against the target's save: the chance is the target's to resist.
            "save" when r.Int("save") is >= 1 and <= 3 and var save =>
                ForkStatBreakdown.SaveOdds(w, target, save, r.Int("dc") > 0 ? r.Int("dc") : ForkStatBreakdown.SpellDc(w, c, r.Int("spell")), c),
            "opposed" when target is Creature t => ForkStatBreakdown.OpposedOdds(CreatureRules.SkillRank(w, c, r.Int("skill")), CreatureRules.SkillRank(w, t, r.Int("theirs", r.Int("skill")))),
            _ => null,
        };
        if (odds == null) return;
        w.Output?.Notify("check-odds", c, new { subject = c.Id, target = target.Id, odds }, r.Player);
    }

    [ClientRequest("load-actions")]
    static void LoadActions(Request r)
    {
        if (Subject(r) is { } c) r.World.Output?.Notify("load-actions", c, ForkStatBreakdown.LoadAndActions(r.World, c), r.Player);
    }
}
