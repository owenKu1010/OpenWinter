using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Progression;

/// <summary>One group of feat picks a level asks for beside the general and bonus feats (fork_pick.2da).</summary>
public sealed class PickGroup
{
    public string Key = "", Name = "";
    /// <summary>The picks of the group at this level, and those the choice uses.</summary>
    public int Slots, Used;
    /// <summary>The group's feats that can be taken now.</summary>
    public readonly List<int> Choices = new();
    /// <summary>Every feat of the group, with the class level it is offered from (0 any).</summary>
    public readonly Dictionary<int, int> Feats = new();

    /// <summary>The picks skip the feats' prerequisites (request 380, fork_variant PickFree).</summary>
    public bool NoPrereq;

    /// <summary>
    /// Request 699 (fork_variant Repeat): a feat of the group already held may be picked again, each time adding to
    /// <see cref="ForkPickGroups.Times"/>. 1: any of the picks; 2 (BOOST): of a level's two or more picks exactly one is a repeat.
    /// </summary>
    public int Repeat;
    public int Repeats;

    public bool Offers(int feat, int classLevel) => Slots > 0 && Feats.TryGetValue(feat, out int from) && classLevel >= from;
}

/// <summary>
/// A class with several kinds of picks, each with its own number and list (request 271: a favoured enemy and a special
/// ability beside the class's bonus feats). Tabletop rules only. fork_pick.2da, one row per class and schedule:
/// Class (classes.2da row), Group (a label; rows of one class and label are one group), Name (strref shown to the player,
/// or **** for the label), Start (the first class level with a pick), Every (the interval; **** once), Amount (picks each
/// time, 1 if ****), Cap (the last class level; **** none), FeatsTable (a 2da with a FeatIndex column, and optionally
/// GrantedOnLevel: the class level a feat is offered from). A feat listed in a group of the class is not offered by that
/// class's bonus feat slots.
/// </summary>
public static class ForkPickGroups
{
    public const string Table = "fork_pick";
    /// <summary>Internal: the legality replay sets it for a level taken before the class's groups.</summary>
    internal const string OffLocal = "OW_PICK_OFF";
    /// <summary>Level history entry: taken with pick groups.</summary>
    public const string MarkField = "OW_PickGroups";

    /// <summary>Request 699: the creature local (this and the feat) of the times a feat was picked again.</summary>
    public const string RepeatLocal = "OW_FEATSTACK_";
    /// <summary>Level history list of the level's repeat picks (feat words).</summary>
    public const string RepeatField = "OwRepeatList";

    /// <summary>How many times the creature has the feat: 0 without it, 1, and one more for each repeat pick.</summary>
    public static int Times(Creature c, int feat) =>
        c.Feats.Contains(feat) ? 1 + Math.Max(0, c.Locals.Ints.GetValueOrDefault(RepeatLocal + feat)) : 0;

    public static void AddRepeat(Creature c, int feat, int times)
    {
        string key = RepeatLocal + feat;
        int now = c.Locals.Ints.GetValueOrDefault(key) + times;
        if (now > 0) c.Locals.Ints[key] = now;
        else c.Locals.Ints.Remove(key);
    }

    /// <summary>fork_variant PickCount: a number, or "number@class level;..." (the last one reached counts; none yet: 0).</summary>
    public static int CountAt(string text, int level)
    {
        if (int.TryParse(text, out int plain)) return plain <= 0 ? 1 : plain;
        int count = 0, from = 0;
        foreach (var part in text.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var p = part.Split('@');
            if (p.Length == 2 && int.TryParse(p[0], out int n) && int.TryParse(p[1], out int l) && l <= level && l >= from) (count, from) = (n, l);
        }
        return Math.Max(0, count);
    }

    static bool On(World w, Creature c) =>
        w.Resources.TwoDA(Table).RowCount > 0 && Rules.ForkRaceGaps.Tabletop(w) && c.Locals.Ints.GetValueOrDefault(OffLocal) == 0;

    /// <summary>The class's groups with their picks at a class level (0 for a level without); empty without rows.</summary>
    public static List<PickGroup> For(World w, Creature c, int cls, int level)
    {
        var groups = new List<PickGroup>();
        if (!On(w, c) || !Rules.ForkSystems.ClassOn(w, cls)) { VariantGroups(w, c, cls, level, groups); return groups; }
        var t = w.Resources.TwoDA(Table);
        for (int i = 0; i < t.RowCount; i++)
        {
            if (t.GetInt(i, "Class", -1) != cls || t.GetInt(i, "Start", -1) is not (> 0 and var start)) continue;
            string key = t.Get(i, "Group").Trim();
            if (key.Length == 0) continue;
            var g = groups.FirstOrDefault(x => x.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
            if (g == null) groups.Add(g = new PickGroup { Key = key, Name = key });
            if (ProgressionRules.Tlk(w, Table, i, "Name") is { Length: > 0 } name) g.Name = name;
            int every = t.GetInt(i, "Every", 0), cap = t.GetInt(i, "Cap", 0);
            if (level >= start && (cap <= 0 || level <= cap) && (level == start || (every > 0 && (level - start) % every == 0)))
                g.Slots += Math.Max(0, t.GetInt(i, "Amount", 1));
            if (t.Get(i, "FeatsTable").Trim() is not { Length: > 0 } list) continue;
            var feats = w.Resources.TwoDA(list.ToLowerInvariant());
            for (int r = 0; r < feats.RowCount; r++)
                if (feats.GetInt(r, "FeatIndex", -1) is int f and >= 0 && ProgressionRules.FeatExists(w, f) && Rules.ForkMantles.DeityAllows(w, c, cls, f))   // a divine mind's mantles come from its deity
                {
                    int from = Math.Max(0, feats.GetInt(r, "GrantedOnLevel", 0));
                    g.Feats[f] = g.Feats.TryGetValue(f, out int old) ? Math.Min(old, from) : from;
                }
        }
        VariantGroups(w, c, cls, level, groups);
        return groups;
    }

    /// <summary>
    /// Request 380: the picks a class variant gives in place of what it replaced. fork_variant columns PickTable (a 2da with FeatIndex and
    /// optionally GrantedOnLevel, like fork_pick's FeatsTable), PickGroup (the group's name or label; the variant's label when empty), PickCount
    /// (picks each time, 1 when empty; Count too; or "number@class level;...", request 699), Repeat (1: a feat already held may be picked
    /// again; BOOST: one of a level's two or more picks is such a repeat and the rest are new) and PickFree (1: the picks skip the feats' prerequisites). The picks come at the class
    /// levels of the slots the variant replaces (a substitution level: its own). Tabletop rules, Variants on; the same group as a
    /// fork_pick row of the class is added to it.
    /// </summary>
    static void VariantGroups(World w, Creature c, int cls, int level, List<PickGroup> groups)
    {
        if (!ForkVariants.Active(w, c) || !c.Locals.Strings.ContainsKey(ForkVariants.Local + cls)) return;
        var t = w.Resources.TwoDA(ForkVariants.VariantTable);
        var slots = ForkVariants.Slots(w, cls);
        foreach (var label in ForkVariants.Taken(c, cls))
        {
            if (ForkVariants.Find(w, label) is not { } v) continue;
            int row = -1;
            for (int r = 0; r < t.RowCount && row < 0; r++) if (t.Get(r, "Label").Trim().Equals(v.Label, StringComparison.OrdinalIgnoreCase)) row = r;
            if (row < 0 || t.Get(row, "PickTable").Trim() is not { Length: > 0 } list || list == "****") continue;
            string key = t.Get(row, "PickGroup").Trim() is { Length: > 0 } k && k != "****" ? k : v.Label;
            var g = groups.FirstOrDefault(x => x.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
            if (g == null) groups.Add(g = new PickGroup { Key = key, Name = v.Name.Length > 0 && v.Name != "****" ? v.Name : key });
            if (t.GetInt(row, "PickFree", 0) != 0) g.NoPrereq = true;
            var at = slots.Where(s => v.Replaces.Contains(s.Slot, StringComparer.OrdinalIgnoreCase)).SelectMany(s => s.Levels).ToHashSet();
            if (v.IsSubLevel && v.Level > 0) at.Add(v.Level);
            string count = t.Get(row, "PickCount").Trim();
            if (count.Length == 0 || count == "****") count = t.GetInt(row, "Count", 1).ToString();
            if (at.Contains(level)) g.Slots += CountAt(count, level);
            string repeat = t.Get(row, "Repeat").Trim();
            if (repeat.Equals("BOOST", StringComparison.OrdinalIgnoreCase)) g.Repeat = 2;
            else if (repeat == "1" && g.Repeat == 0) g.Repeat = 1;
            var feats = w.Resources.TwoDA(list.ToLowerInvariant());
            for (int r = 0; r < feats.RowCount; r++)
                if (feats.GetInt(r, "FeatIndex", -1) is int f and >= 0 && ProgressionRules.FeatExists(w, f))
                {
                    int from = Math.Max(0, feats.GetInt(r, "GrantedOnLevel", 0));
                    g.Feats[f] = g.Feats.TryGetValue(f, out int old) ? Math.Min(old, from) : from;
                }
        }
    }

    /// <summary>The feats the class's groups keep to themselves (its bonus feat slots don't offer them).</summary>
    public static HashSet<int> Reserved(IEnumerable<PickGroup> groups) => groups.SelectMany(g => g.Feats.Keys).ToHashSet();

    /// <summary>
    /// Fills the groups with the chosen feats they list (those no general slot takes first, and of those the ones with
    /// the fewest groups). Returns the feats left without a group's pick.
    /// </summary>
    public static List<(int Feat, bool General)> Fill(IReadOnlyList<PickGroup> groups, int classLevel, IEnumerable<(int Feat, bool General)> chosen)
    {
        var left = new List<(int Feat, bool General)>();
        foreach (var x in chosen.OrderBy(x => x.General).ThenBy(x => groups.Count(g => g.Offers(x.Feat, classLevel))))
            if (groups.FirstOrDefault(g => g.Offers(x.Feat, classLevel) && g.Used < g.Slots) is { } g) g.Used++;
            else left.Add(x);
        return left;
    }

    /// <summary>Marks the level's history entry as taken with the class's groups (LevelApplier).</summary>
    public static void Levelled(World w, Creature c, int cls, int level, GffStruct? entry)
    {
        if (entry != null && For(w, c, cls, level).Count > 0) entry.SetByte(MarkField, 1);
    }
}
