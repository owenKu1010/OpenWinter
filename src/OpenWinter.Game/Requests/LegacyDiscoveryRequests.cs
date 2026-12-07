using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Requests;

/// <summary>The crafting window's page for unearthing one's own legacy item (<see cref="LegacyDiscovery"/>).</summary>
public static class LegacyDiscoveryRequests
{
    [ClientRequest("legacyforge-open")]
    static void Open(Request r)
    {
        var w = r.World;
        var items = LegacyDiscovery.Candidates(w, r.Player).Select(i => new { id = i.Id, name = i.Name.Resolve(w.Resources.Talk), resref = i.ResRef }).ToArray();
        var tables = LegacyDiscovery.Tables(w).Select(t => new
        {
            code = t.Code, name = t.Name, least = t.Least, lesser = t.Lesser, greater = t.Greater,
            levels = t.Levels.Select(l => new[] { l.Level, l.Attack, l.Save, l.OneSave, l.Skill, l.CasterLevel, l.ManifesterLevel, l.HitPoints, l.SkillPoints, l.PowerPoints, l.SpellSlot }).ToArray(),
        }).ToArray();
        var abilities = LegacyDiscovery.Abilities(w).Select(a => new { row = a.Row, name = a.Name, list = a.List.ToString(), cl = a.CasterLevel, text = a.Text, known = a.Known }).ToArray();
        w.Output?.Notify("legacyforge-open", r.Player, new { items, tables, abilities }, r.Player);
    }

    /// <summary>picks = ability rows in the order chosen, comma separated.</summary>
    [ClientRequest("legacyforge-quote")]
    static void Quote(Request r)
    {
        var w = r.World;
        var rows = r.Str("picks").Split(',', StringSplitOptions.RemoveEmptyEntries).Take(32).Select(x => int.TryParse(x, out var v) ? v : -1).ToList();
        var plan = LegacyDiscovery.Evaluate(w, r.Player, (uint)r.Int("item", 0), r.Str("table"), rows);
        w.Output?.Notify("legacyforge-quote", r.Player, new
        {
            levels = plan.Picks.Select(p => p.Level).ToArray(), least = plan.Least, lesser = plan.Lesser, greater = plan.Greater, problems = plan.Problems,
        }, r.Player);
    }
}
