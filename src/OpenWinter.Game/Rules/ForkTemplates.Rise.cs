using System.Globalization;
using System.Numerics;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 707: what rises from those a template's drain kills. A fork_template row with SpreadHit "killed_by_drain" (or
/// "killed_by_drain:str" for one ability brought to nothing, ":energy" for negative levels only): a creature its maker brings
/// down that way dies, and after SpreadDelay ("1d4r" rounds, "1d4d" days, a number of hours) rises where it lay: Spread "bp:resref"
/// that creature, else its own blueprint with the template Spread names. The race and type limits of that template still hold.
/// </summary>
public sealed partial class ForkTemplates
{
    /// <summary>Module local string: what is waiting to rise, "due|what|blueprint|area|x|y|z|maker;...".</summary>
    public const string RiseLocal = "OW_TEMPLATE_RISE";
    /// <summary>Raised on what has risen: TEMPLATE (the Spread cell), MASTER (who killed it).</summary>
    public const string RiseEvent = "OW_ON_TEMPLATE_RISE";
    const string RisingLocal = "OW_TEMPLATE_RISING";
    const int AbilityNothing = 3;   // the lowest score the engine keeps stands for 0

    /// <summary>An ability decrease or negative levels are landing on the creature: looks, once they have, whether that has killed it.</summary>
    public static void DrainWatch(World w, GameObject target, Effect e)
    {
        if (target is not Creature c || c.IsDead || !On(w) || w.Get<Creature>(e.Creator) is not { } maker || maker == c) return;
        bool levels = e.Type == NwRules.EffectNegativeLevel;
        int ability = levels ? -1 : e.Ints[0];
        if (!Of(maker).Any(label => DrainRow(w, label, ability) >= 0)) return;
        w.After(0.05f, () => DrainLanded(w, maker, c, ability));
    }

    static int DrainRow(World w, string label, int ability)
    {
        int row = Row(w, label);
        if (row < 0 || Cell(w, row, "Spread") == "") return -1;
        var hit = Cell(w, row, "SpreadHit").ToLowerInvariant().Split(':', StringSplitOptions.TrimEntries);
        if (hit[0] != "killed_by_drain") return -1;
        if (hit.Length < 2) return row;
        string[] names = ["str", "dex", "con", "int", "wis", "cha"];
        return (ability < 0 ? hit[1] == "energy" : Array.IndexOf(names, hit[1]) == ability) ? row : -1;
    }

    static void DrainLanded(World w, Creature maker, Creature c, int ability)
    {
        if (c.IsDestroyed || c.Area == null || c.Locals.Ints.ContainsKey(RisingLocal)) return;
        if (ability < 0)
        {
            if (c.Effects.Where(x => x.Type == NwRules.EffectNegativeLevel).Sum(x => x.Ints[0]) < Math.Max(1, c.TotalLevel)) return;
        }
        else if (CreatureRules.AbilityScore(w, c, ability) > AbilityNothing) return;
        foreach (var label in Of(maker))
        {
            int row = DrainRow(w, label, ability);
            if (row < 0) continue;
            string spread = Cell(w, row, "Spread");
            bool blueprint = spread.StartsWith("bp:", StringComparison.OrdinalIgnoreCase);
            if (!SpreadFits(w, c, row) || !blueprint && (Row(w, spread) is not (>= 0 and var other) || !KindFits(w, c, other))) continue;
            if (!c.IsDead) Rules.HitPoints.Kill(w, c, maker.Id);
            if (c.IsPC) return;   // a player's character dies and goes through its own rising
            c.Locals.Ints[RisingLocal] = 1;
            string delay = Cell(w, row, "SpreadDelay").ToLowerInvariant();
            char unit = delay.Length > 0 && delay[^1] is 'r' or 'd' or 'h' ? delay[^1] : 'h';
            double amount = Amount(w, delay.TrimEnd('r', 'd', 'h'));
            var area = c.Area; var at = c.Position; string from = c.ResRef; uint by = maker.Id;
            if (unit == 'r' || amount <= 0) { w.After((float)(amount * Combat.CombatSystem.RoundSeconds + 0.1), () => Rise(w, spread, from, area, at, by)); return; }
            var waiting = (w.Module.Locals.Strings.GetValueOrDefault(RiseLocal) ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries).ToList();
            var inv = CultureInfo.InvariantCulture;
            waiting.Add(string.Join("|", (w.GameTime + amount * (unit == 'd' ? 24 : 1) * 3600).ToString("R", inv), spread, from, area.ResRef,
                at.X.ToString("R", inv), at.Y.ToString("R", inv), at.Z.ToString("R", inv), by.ToString(inv)));
            w.Module.Locals.Strings[RiseLocal] = string.Join(";", waiting);
            return;
        }
    }

    static bool KindFits(World w, Creature c, int row)
    {
        var races = List(Cell(w, row, "Races")).Select(s => int.TryParse(s, out int r) ? r : -1).ToList();
        if (races.Count > 0 && !races.Contains(c.Race) && !races.Contains(ForkRaceOverlay.Of(c))) return false;
        var types = List(Cell(w, row, "Types")).ToList();
        return types.Count == 0 || types.Contains(CreatureRules.CreatureType(w, c), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>SpreadTypes (request 707, addendum): creature type names or racialtypes.2da rows the one struck down must be one of; nothing: any.</summary>
    static bool SpreadFits(World w, Creature c, int row)
    {
        var types = List(Cell(w, row, "SpreadTypes")).ToList();
        return types.Count == 0 || types.Contains(CreatureRules.CreatureType(w, c), StringComparer.OrdinalIgnoreCase)
            || types.Any(s => int.TryParse(s, out int race) && c.IsRace(race));
    }

    static double Amount(World w, string dice)
    {
        var parts = dice.Split('d');
        if (parts.Length == 2 && int.TryParse(parts[0], out int n) && int.TryParse(parts[1], out int die) && die > 0)
        {
            int sum = 0;
            for (int i = 0; i < n; i++) sum += Random.Shared.Next(1, die + 1);
            return sum;
        }
        return double.TryParse(dice, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;
    }

    static void RiseStep(World w)
    {
        if (!w.Module.Locals.Strings.TryGetValue(RiseLocal, out var all) || all.Length == 0) return;
        var keep = new List<string>();
        var due = new List<string[]>();
        foreach (var entry in all.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var p = entry.Split('|');
            if (p.Length == 8 && double.TryParse(p[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var at) && at > w.GameTime) keep.Add(entry);
            else if (p.Length == 8) due.Add(p);
        }
        if (due.Count == 0) return;
        w.Module.Locals.Strings[RiseLocal] = string.Join(";", keep);
        var inv = CultureInfo.InvariantCulture;
        foreach (var p in due)
            if (w.Areas.FirstOrDefault(a => a.ResRef.Equals(p[3], StringComparison.OrdinalIgnoreCase)) is { } area)
                Rise(w, p[1], p[2], area, new Vector3(float.Parse(p[4], inv), float.Parse(p[5], inv), float.Parse(p[6], inv)), uint.Parse(p[7], inv));
    }

    static void Rise(World w, string spread, string from, Areas.Area area, Vector3 at, uint maker)
    {
        bool blueprint = spread.StartsWith("bp:", StringComparison.OrdinalIgnoreCase);
        string resref = blueprint ? spread[3..].Trim() : from;
        if (resref.Length == 0 || Scripting.Functions.ObjectFunctions.Spawn(w, 1, resref, area, at, 0) is not Creature risen) return;
        var by = w.Get<Creature>(maker);
        if (by != null)
        {
            risen.Faction = by.Faction;
            risen.Locals.Objects[SpawnMasterLocal] = by.Id; risen.Locals.Touch(SpawnMasterLocal);
        }
        if (!blueprint) Apply(w, risen, spread, by);
        Nwnx.NwnxEvent.Begin(w, RiseEvent, risen)?.Add("TEMPLATE", spread).Add("MASTER", by?.Id ?? GameObject.InvalidId).After();
    }
}
