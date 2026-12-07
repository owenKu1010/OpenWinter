using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 719, 1: several spreading rules for one template. fork_template_spread rows (Template, Spread, SpreadHit, SpreadTypes,
/// SpreadDC, SpreadDelay, SpawnMax as in fork_template, and MinHD, MaxHD, MinAge, MaxAge of the one struck down) are tried in
/// order before the template row's own Spread; for one blow or drain the first that fits is the only one of that template that
/// works. Ages are the true dragon's (0 wyrmling to 11 great wyrm); a dragon without one counts as adult (5) from 18 Hit Dice,
/// as young (2) below.
/// </summary>
public sealed partial class ForkTemplates
{
    public const string SpreadTable = "fork_template_spread";
    const int AdultAge = 5, YoungAge = 2, AdultHitDice = 18;

    record SpreadRule(string Spread, string Hit, string Types, string Dc, string Delay, string SpawnMax, int? MinHD, int? MaxHD, int? MinAge, int? MaxAge);

    static IEnumerable<SpreadRule> SpreadRules(World w, string label)
    {
        var t = w.Resources.TwoDA(SpreadTable);
        for (int r = 0; r < t.RowCount; r++)
        {
            string At(string column) => t.ColumnIndex(column) >= 0 && t.Get(r, column) is var s && s != "****" ? s.Trim() : "";
            int? Number(string column) => int.TryParse(At(column), out int v) ? v : null;
            if (!At("Template").Equals(label, StringComparison.OrdinalIgnoreCase) || At("Spread") == "") continue;
            yield return new(At("Spread"), At("SpreadHit"), At("SpreadTypes"), At("SpreadDC"), At("SpreadDelay"), At("SpawnMax"),
                Number("MinHD"), Number("MaxHD"), Number("MinAge"), Number("MaxAge"));
        }
        int row = Row(w, label);
        if (row < 0 || Cell(w, row, "Spread") == "") yield break;
        string Own(string column) => w.Resources.TwoDA(Table).ColumnIndex(column) >= 0 ? Cell(w, row, column) : "";
        yield return new(Own("Spread"), Own("SpreadHit"), Own("SpreadTypes"), Own("SpreadDC"), Own("SpreadDelay"), Own("SpawnMax"), null, null, null, null);
    }

    /// <summary>Is the one struck down one the rule is about: SpreadTypes (type names or racialtypes.2da rows), Hit Dice, age.</summary>
    static bool SpreadFits(World w, Creature c, SpreadRule rule)
    {
        var types = List(rule.Types).ToList();
        if (types.Count > 0 && !types.Contains(CreatureRules.CreatureType(w, c), StringComparer.OrdinalIgnoreCase)
            && !types.Any(s => int.TryParse(s, out int race) && c.IsRace(race))) return false;
        if (c.TotalLevel < rule.MinHD || c.TotalLevel > rule.MaxHD) return false;
        if (rule.MinAge == null && rule.MaxAge == null) return true;
        int age = ForkDragons.Age(w, c) is >= 0 and var known ? known : c.TotalLevel >= AdultHitDice ? AdultAge : YoungAge;
        return !(age < rule.MinAge || age > rule.MaxAge);
    }
}
