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
        var abilities = LegacyDiscovery.Abilities(w).Select(a => new { row = a.Row, name = a.Name, list = a.List.ToString(), cl = a.CasterLevel, text = a.Text, known = a.Known, choice = LegacyDiscovery.ChoiceKind(a), enhancement = a.Param is "enh_weapon" or "enh_armor" }).ToArray();
        var skills = w.Resources.TwoDA("skills");
        var choices = new Dictionary<string, object[]>
        {
            ["ability"] = LegacyDiscovery.AbilityNames.Select((n, i) => (object)new { value = i, name = n }).ToArray(),
            ["energy_resist"] = LegacyDiscovery.EnergyNames.Select((n, i) => (object)new { value = i, name = n }).ToArray(),
            ["speed"] = LegacyDiscovery.SpeedNames.Select((n, i) => (object)new { value = i, name = n }).ToArray(),
            ["skill"] = Enumerable.Range(0, skills.RowCount).Where(i => (skills.Get(i, "Label") ?? "").Length > 0)
                .Select(i => (object)new { value = i, name = Progression.ProgressionRules.SkillName(w, i) }).ToArray(),
        };
        // one's unearthed legacy: more abilities may be added to it
        object? owned = null;
        if (LegacyDiscovery.ItemOf(w, r.Player) is { } mine)
        {
            var all = LegacyDiscovery.Abilities(w).ToDictionary(a => a.Row);
            owned = new
            {
                id = mine.Id, name = mine.Name.Resolve(w.Resources.Talk), resref = mine.ResRef, table = r.Player.Locals.Strings.GetValueOrDefault(ForkLegacyCost.TableLocal, ""),
                abilities = LegacyAbilities.Slots(w, mine).Where(s => all.ContainsKey(s.Row)).Select(s => new { level = s.Level, name = all[s.Row].Name }).ToArray(),
            };
        }
        w.Output?.Notify("legacyforge-open", r.Player, new { items, tables, abilities, choices, owned }, r.Player);
    }

    /// <summary>The special abilities an enhancement slot may give on that item: {item}; answers legacyforge-specials {item, rows[{value, name, plus}]}.</summary>
    [ClientRequest("legacyforge-specials")]
    static void Specials(Request r)
    {
        var w = r.World;
        if (r.Obj<Objects.Item>("item") is not { } item || w.Inventory.Owner(item) != r.Player) return;
        var rows = LegacyDiscovery.Specials(w, item).Select((s, i) => new { value = i, plus = s.Plus, name = Examine.PropertyText(w, ItemEnchanting.Parse(s.Spec)!) })
            .Where(x => x.name.Length > 0).ToArray();
        w.Output?.Notify("legacyforge-specials", r.Player, new { item = item.Id, rows }, r.Player);
    }

    /// <summary>picks = "row:choice" in the order chosen, comma separated; choice -1 when none is made or asked.</summary>
    static List<(int Row, int Choice)> Picks(Request r) => r.Str("picks").Split(',', StringSplitOptions.RemoveEmptyEntries).Take(32).Select(x => x.Split(':'))
        .Select(x => (Row: int.TryParse(x[0], out var row) ? row : -1, Choice: x.Length > 1 && int.TryParse(x[1], out var c) ? c : -1)).ToList();

    /// <summary>{item, table, picks, save?}; save 1 Fortitude, 2 Reflex, 3 Will for a table with a single-save column.</summary>
    [ClientRequest("legacyforge-quote")]
    static void Quote(Request r)
    {
        var w = r.World;
        var plan = LegacyDiscovery.Evaluate(w, r.Player, (uint)r.Int("item", 0), r.Str("table"), Picks(r), r.Int("save", 0));
        w.Output?.Notify("legacyforge-quote", r.Player, new
        {
            levels = plan.Picks.Select(p => p.Level).ToArray(), notes = plan.Notes, least = plan.Least, lesser = plan.Lesser, greater = plan.Greater, problems = plan.Problems,
        }, r.Player);
    }

    /// <summary>The least ritual, with what legacyforge-quote takes; answers legacyforge-done {item}.</summary>
    [ClientRequest("legacyforge-perform")]
    static void Perform(Request r)
    {
        var w = r.World;
        uint id = (uint)r.Int("item", 0);
        if (LegacyDiscovery.Perform(w, r.Player, id, r.Str("table"), Picks(r), r.Int("save", 0)) is { Length: > 0 } why)
        {
            w.Output?.SendMessage(r.Player, why);
            return;
        }
        w.Output?.Notify("legacyforge-done", r.Player, new { item = w.Get<Objects.Item>(id)?.Name.Resolve(w.Resources.Talk) ?? "" }, r.Player);
    }
}
