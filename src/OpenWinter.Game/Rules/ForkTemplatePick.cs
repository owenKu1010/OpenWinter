using System.Runtime.CompilerServices;
using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 591: the picks a template leaves to the player. fork_race_choice.2da rows with a Template (a fork_template Label) in place of a Race: Group, Count, Min, Name as
/// for a race's picks (<see cref="ForkRaceChoice"/>, request 457), and the option is a Feat (what choosing it gives, counted as the creature's own as a race pick's feat is) or a
/// Row (the Label of a fork_template row: choosing it lays that row on the creature, effects, feats and all, and taking the template away takes it too). Own groups: a template's
/// group id is its own namespace (OW_TPICK_&lt;GROUP&gt;), so one id may serve a race and a template.
/// <list type="bullet">
/// <item>Players: the client is told ("race-picks" notify, templateGroups) when the template is laid on and while a group is not finished; they answer "template-pick".</item>
/// <item>Others (not a player's character): script OW_TemplatePick(creature, group, option), or without it the first Count options are taken at the next sync.</item>
/// <item>Req (optional, request 719): who may pick the option, in the words of <see cref="ForkReq"/> ("race:2", "align:E;type:Undead", "align:!G;STR:17;living", "arcane:2").</item>
/// <item>Classic rules: a template is not laid on at all (the picks come with it).</item>
/// </list>
/// The picks are kept in the creature's local string OW_TPICK_&lt;GROUP&gt; ("option,option"; ";" at the end or "-" finished early), final once finished.
/// </summary>
public static class ForkTemplatePick
{
    public const string Local = "OW_TPICK_";
    public const int Done = 1, Bad = 2, Finished = 3, Full = 4, Classic = 5, TooFew = 6;

    public sealed record Option(string Key, string Name, int Feat, string Row);
    public sealed record Group(string Id, string Template, string Name, int Count, int Min, List<Option> Options);

    static readonly ConditionalWeakTable<TwoDA, List<(string Template, string Group, int Count, int Min, string Name, int Feat, string Row, int Per, string Req)>> Cache = new();

    static List<(string Template, string Group, int Count, int Min, string Name, int Feat, string Row, int Per, string Req)> Read(World w)
    {
        var t = w.Resources.TwoDA(ForkRaceChoice.Table);
        return Cache.GetValue(t, t =>
        {
            var list = new List<(string, string, int, int, string, int, string, int, string)>();
            if (Array.IndexOf(t.Columns, "Template") < 0) return list;
            bool hasRow = Array.IndexOf(t.Columns, "Row") >= 0;
            for (int r = 0; r < t.RowCount; r++)
            {
                string tpl = (t.Get(r, "Template") ?? "").Trim(), g = (t.Get(r, "Group") ?? "").Trim().ToUpperInvariant();
                if (tpl is "" or "****" || g is "" or "****") continue;
                string row = hasRow ? (t.Get(r, "Row") ?? "").Trim() : "";
                int feat = t.GetInt(r, "Feat", -1);
                if (row is "****") row = "";
                if (row.Length == 0 && feat < 0) continue;
                // Request 696: Count may grow with Hit Dice, "1+HD/4": one, and one more for every four.
                // Request 707: "HD/4": one for every four, never fewer than Min (1); kept as a negative Count, its floor.
                var grows = System.Text.RegularExpressions.Regex.Match((t.Get(r, "Count") ?? "").Trim(), @"^(?:(\d+)\+)?HD/([1-9]\d*)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                int per = grows.Success ? int.Parse(grows.Groups[2].Value) : 0;
                int count = grows.Success && !grows.Groups[1].Success ? -Math.Max(1, t.GetInt(r, "Min", 1))
                    : Math.Max(1, grows.Success ? int.Parse(grows.Groups[1].Value) : t.GetInt(r, "Count", 1));
                string name = t.Get(r, "Name") is { Length: > 0 } n && n != "****" ? n : "";
                list.Add((tpl, g, count, count < 0 ? count : Math.Clamp(t.GetInt(r, "Min", count), 0, count), name, feat, row, per,
                    Array.IndexOf(t.Columns, "Req") >= 0 && t.Get(r, "Req") is { } req && req != "****" ? req.Trim() : ""));
            }
            return list;
        });
    }

    /// <summary>The picks the creature's templates offer, in the table's order.</summary>
    public static List<Group> Groups(World w, Creature c)
    {
        var groups = new List<Group>();
        var own = ForkTemplates.Of(c);
        if (own.Count == 0) return groups;
        foreach (var r in Read(w))
        {
            if (!own.Any(l => l.Equals(r.Template, StringComparison.OrdinalIgnoreCase))) continue;
            string key = r.Row.Length > 0 ? r.Row : r.Feat.ToString();
            // request 719, 15: an option with a prerequisite is offered only to those who meet it (one already picked stays)
            if (r.Req.Length > 0 && !ForkReq.Meets(w, c, r.Req) && !Picked(c, r.Group).Contains(key, StringComparer.OrdinalIgnoreCase)) continue;
            string name = r.Row.Length > 0 ? (ForkTemplates.Row(w, r.Row) is >= 0 and var tr ? ForkTemplates.Name(w, tr) : r.Row)
                : w.Resources.TwoDA("feat") is var f && f.GetInt(r.Feat, "FEAT", -1) is >= 0 and var sr && w.Resources.TlkString((uint)sr) is { Length: > 0 } text ? text : f.Get(r.Feat, "LABEL");
            var option = new Option(key, name, r.Row.Length > 0 ? -1 : r.Feat, r.Row);
            if (groups.FirstOrDefault(x => x.Id == r.Group) is { } known) { if (!known.Options.Any(o => o.Key == key)) known.Options.Add(option); continue; }
            string title = r.Name.Length == 0 ? r.Group
                : int.TryParse(r.Name, out int strref) && w.Resources.TlkString((uint)strref) is { Length: > 0 } s ? s : r.Name;
            int most = CountFor(c, r.Count, r.Per);
            groups.Add(new Group(r.Group, r.Template, title, most, r.Count < 0 ? most : r.Min + most - r.Count, new List<Option> { option }));
        }
        return groups;
    }

    public static List<string> Picked(Creature c, string group) =>
        (c.Locals.Strings.GetValueOrDefault(Local + group.ToUpperInvariant()) ?? "").Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(x => x.Trim()).Where(x => x != "-").ToList();

    public static bool IsFinished(Creature c, Group g)
    {
        string text = c.Locals.Strings.GetValueOrDefault(Local + g.Id) ?? "";
        return text.StartsWith("-", StringComparison.Ordinal) || text.EndsWith(";", StringComparison.Ordinal) || Picked(c, g.Id).Count >= g.Count;
    }

    /// <summary>Picks an option (its Row label or feat number; null or "": finish the group with what is picked, allowed once at least Min are). Done, or why not (as <see cref="ForkRaceChoice.Choose"/>).</summary>
    public static int Choose(World w, Creature c, string group, string? option)
    {
        if (!ForkRaceGaps.Tabletop(w)) return Classic;
        if (Groups(w, c).FirstOrDefault(g => g.Id == group.Trim().ToUpperInvariant()) is not { } g) return Bad;
        if (IsFinished(c, g)) return Finished;
        var picked = Picked(c, g.Id);
        if (string.IsNullOrWhiteSpace(option))
        {
            if (picked.Count < g.Min) return TooFew;
            Set(c, g.Id, picked.Count == 0 ? "-" : string.Join(",", picked) + ";");
            return Done;
        }
        var o = g.Options.FirstOrDefault(x => x.Key.Equals(option.Trim(), StringComparison.OrdinalIgnoreCase));
        if (o == null || picked.Contains(o.Key, StringComparer.OrdinalIgnoreCase)) return Bad;
        if (picked.Count >= g.Count) return Full;
        picked.Add(o.Key);
        bool finished = picked.Count >= g.Count;
        Set(c, g.Id, string.Join(",", picked));
        if (o.Row.Length > 0) ForkTemplates.ApplyStage(w, c, o.Row);
        _ = finished;
        return Done;
    }

    static int CountFor(Creature c, int count, int per) => count < 0 ? Math.Max(-count, c.TotalLevel / Math.Max(1, per)) : count + (per > 0 ? c.TotalLevel / per : 0);

    static void Set(Creature c, string group, string text) { c.Locals.Strings[Local + group] = text; c.Locals.Touch(Local + group); }

    /// <summary>The feats the template picks give (counted as the creature's own); called with the creature's bonus feats.</summary>
    public static IEnumerable<int> Feats(World w, Creature c)
    {
        if (!ForkTemplates.Of(c).Any() || Read(w).Count == 0) yield break;
        foreach (var g in Groups(w, c))
            foreach (var key in Picked(c, g.Id))
                if (g.Options.FirstOrDefault(o => o.Key == key) is { Feat: >= 0 } o) yield return o.Feat;
    }

    /// <summary>Any group of the creature's templates still open.</summary>
    public static bool Open(World w, Creature c) => ForkRaceGaps.Tabletop(w) && Groups(w, c).Any(g => !IsFinished(c, g));

    /// <summary>The creature is not a player's and has an open group: it takes the first Count options.</summary>
    public static void AutoPick(World w, Creature c)
    {
        if (c.IsPC || !ForkRaceGaps.Tabletop(w)) return;
        foreach (var g in Groups(w, c).Where(g => !IsFinished(c, g)))
            foreach (var o in g.Options.Take(g.Count - Picked(c, g.Id).Count)) Choose(w, c, g.Id, o.Key);
    }

    /// <summary>
    /// The template is gone: what its groups picked goes with it (the option rows are taken off, the picks forgotten).
    /// Request 696: with a successor (a template class moving to another stage) a group the successor also has keeps the picks it still offers, up to its Count;
    /// a successor with a larger Count opens a finished group again.
    /// </summary>
    public static void Release(World w, Creature c, string template, string? successor = null)
    {
        var all = Read(w);
        foreach (var r in all.Where(r => r.Template.Equals(template, StringComparison.OrdinalIgnoreCase)).GroupBy(r => r.Group))
        {
            string key = Local + r.Key, text = c.Locals.Strings.GetValueOrDefault(key) ?? "";
            var next = successor == null ? [] : all.Where(x => x.Group == r.Key && x.Template.Equals(successor, StringComparison.OrdinalIgnoreCase)).ToList();
            var keep = new List<string>();
            foreach (var picked in Picked(c, r.Key))
            {
                if (next.Count > 0 && CountFor(c, next[0].Count, next[0].Per) > keep.Count && next.Any(x => (x.Row.Length > 0 ? x.Row : x.Feat.ToString()).Equals(picked, StringComparison.OrdinalIgnoreCase))) keep.Add(picked);
                else if (r.Any(x => x.Row.Equals(picked, StringComparison.OrdinalIgnoreCase)) && ForkTemplates.Has(c, picked)) ForkTemplates.Remove(w, c, picked);
            }
            bool early = (text.StartsWith("-", StringComparison.Ordinal) || text.EndsWith(";", StringComparison.Ordinal)) && next.Count > 0 && CountFor(c, next[0].Count, next[0].Per) <= CountFor(c, r.First().Count, r.First().Per);
            string rest = keep.Count > 0 ? string.Join(",", keep) + (early ? ";" : "") : early ? "-" : "";
            if (rest.Length > 0) Set(c, r.Key, rest);
            else if (c.Locals.Strings.Remove(key)) c.Locals.Touch(key);
        }
    }
}
