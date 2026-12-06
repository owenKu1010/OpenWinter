using System.Runtime.CompilerServices;
using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 457: a race's traits the player picks from a list (XPH dromite chitin: resistance 5 to one of fire, cold, sonic or
/// electricity, its energy ray the same kind; feyri spell-like abilities; avariel rapier or longsword). fork_race_choice.2da,
/// one row an option: Race (racialtypes rows split by ';', a subrace or one of several races counting as a class variant's
/// Races does), Group (the pick it belongs to), Feat (what choosing it gives), and on the group's first row Count (how many to
/// pick, default 1), Min (the fewest a player may finish with, default Count), NoneLA (level adjustment added when the group is
/// finished with none picked) and Name (the group's title: a strref, else the text).
/// <list type="bullet">
/// <item>Tabletop rules: the feats of what was picked count as the creature's own (as an item's bonus feat does: nothing is
/// written into its feat list), so fork_resist, fork_rays and the like keyed on those feats follow the pick. A group not yet
/// finished gives nothing.</item>
/// <item>Classic rules: every option's feat is given, as before the picks existed.</item>
/// </list>
/// The picks are kept in the creature's local string OW_RACEPICK_&lt;GROUP&gt; ("feat,feat"; "-" finished with none) and are
/// final once the group is finished.
/// </summary>
public static class ForkRaceChoice
{
    public const string Table = "fork_race_choice", Local = "OW_RACEPICK_", None = "-";
    // Choose results.
    public const int Done = 1, Bad = 2, Finished = 3, Full = 4, Classic = 5, TooFew = 6;

    public sealed record Group(string Id, string Name, int Count, int Min, int NoneLA, List<int> Feats);

    sealed record Row(int[] Races, string Group, int Feat, int Count, int Min, int NoneLA, string Name);
    static readonly ConditionalWeakTable<TwoDA, List<Row>> Rows = new();

    static List<Row> Read(World w)
    {
        var t = w.Resources.TwoDA(Table);
        return Rows.GetValue(t, t =>
        {
            var list = new List<Row>();
            for (int r = 0; r < t.RowCount; r++)
            {
                string g = (t.Get(r, "Group") ?? "").Trim().ToUpperInvariant();
                if (g is "" or "****" || t.GetInt(r, "Feat", -1) is not (>= 0 and var feat)) continue;
                var races = (t.Get(r, "Race") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(x => int.TryParse(x, out int n) ? n : -1).Where(n => n >= 0).ToArray();
                int count = Math.Max(1, t.GetInt(r, "Count", 1));
                string name = t.Get(r, "Name") is { Length: > 0 } n && n != "****" ? n : "";
                if (races.Length > 0) list.Add(new Row(races, g, feat, count, Math.Clamp(t.GetInt(r, "Min", count), 0, count), t.GetInt(r, "NoneLA", 0), name));
            }
            return list;
        });
    }

    static bool RaceIs(Creature c, int[] races) =>
        races.Contains(ForkRaceOverlay.TraitRace(c)) || races.Any(r => ForkRaceOverlay.Is(c, r));

    /// <summary>The picks the creature's race offers, in the table's order.</summary>
    public static List<Group> Groups(World w, Creature c)
    {
        var groups = new List<Group>();
        foreach (var row in Read(w))
        {
            if (!RaceIs(c, row.Races)) continue;
            if (groups.FirstOrDefault(x => x.Id == row.Group) is { } known) { if (!known.Feats.Contains(row.Feat)) known.Feats.Add(row.Feat); continue; }
            string name = row.Name.Length == 0 ? row.Group
                : int.TryParse(row.Name, out int strref) && w.Resources.TlkString((uint)strref) is { Length: > 0 } text ? text : row.Name;
            groups.Add(new Group(row.Group, name, row.Count, row.Min, row.NoneLA, new List<int> { row.Feat }));
        }
        return groups;
    }

    /// <summary>What the creature picked in the group (empty: nothing yet, or finished with none).</summary>
    public static List<int> Picked(Creature c, string group) =>
        (c.Locals.Strings.GetValueOrDefault(Local + group.ToUpperInvariant()) ?? "").Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(x => int.TryParse(x, out int f) ? f : -1).Where(f => f >= 0).ToList();

    /// <summary>Whether the group is finished: as many picked as it asks, or finished early (at least its Min).</summary>
    public static bool IsFinished(Creature c, Group g)
    {
        string text = c.Locals.Strings.GetValueOrDefault(Local + g.Id) ?? "";
        return text.StartsWith(None, StringComparison.Ordinal) || text.EndsWith(";", StringComparison.Ordinal) || Picked(c, g.Id).Count >= g.Count;
    }

    /// <summary>
    /// Picks a feat of the group (feat -1: finish it with what is picked, allowed once at least Min are). Done, or why not:
    /// Bad (no such group or option), Finished (already finished), Full (as many picked as allowed), Classic (the classic rules
    /// give every option), TooFew (finishing with fewer than Min).
    /// </summary>
    public static int Choose(World w, Creature c, string group, int feat)
    {
        if (!ForkRaceGaps.Tabletop(w)) return Classic;
        if (Groups(w, c).FirstOrDefault(g => g.Id == group.Trim().ToUpperInvariant()) is not { } g) return Bad;
        if (IsFinished(c, g)) return Finished;
        var picked = Picked(c, g.Id);
        if (feat < 0)
        {
            if (picked.Count < g.Min) return TooFew;
            Set(c, g.Id, picked.Count == 0 ? None : string.Join(",", picked) + ";");
            return Done;
        }
        if (!g.Feats.Contains(feat) || picked.Contains(feat)) return Bad;
        if (picked.Count >= g.Count) return Full;
        picked.Add(feat);
        Set(c, g.Id, string.Join(",", picked));
        return Done;
    }

    static void Set(Creature c, string group, string text)
    {
        c.Locals.Strings[Local + group] = text;
        c.Locals.Touch(Local + group);
    }

    /// <summary>The feats the race's picks give (see the class summary); called with the creature's bonus feats.</summary>
    public static IEnumerable<int> Feats(World w, Creature c)
    {
        if (Read(w).Count == 0) yield break;
        bool tabletop = ForkRaceGaps.Tabletop(w);
        foreach (var g in Groups(w, c))
        {
            if (!tabletop) { foreach (int f in g.Feats) yield return f; continue; }
            if (!IsFinished(c, g)) continue;
            foreach (int f in Picked(c, g.Id)) yield return f;
        }
    }

    /// <summary>The level adjustment the picks add: each group finished with none picked adds its NoneLA (tabletop rules only).</summary>
    public static int ExtraLA(World w, Creature c)
    {
        if (Read(w).Count == 0 || !ForkRaceGaps.Tabletop(w)) return 0;
        int la = 0;
        foreach (var g in Groups(w, c))
            if (g.NoneLA != 0 && IsFinished(c, g) && Picked(c, g.Id).Count == 0) la += g.NoneLA;
        return la;
    }
}
