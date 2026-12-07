using System.Runtime.CompilerServices;
using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Template classes (request 549; Savage Progressions): a class whose levels are the levels of a template's level adjustment,
/// taken a stage at a time. fork_templateclass.2da: Class (classes.2da row), Template (the fork_template label of the whole
/// template, laid on at the last level; empty for a class with no whole template), Levels (the last level), Stage (the stage
/// rows of fork_template are the labels Stage1, Stage2 … : each level N lays row StageN and takes StageN-1 off, and the last
/// level lays Template instead), Empty (default 1: a level gives no Hit Die, hit points, attack, saves, skill points or feat),
/// Variants (the kinds a class is taken as, ';': the half-dragon's ten colours): the kind chosen before the first level (<see cref="Choose"/>, creature string <see cref="PickLocal"/><c>&lt;class&gt;</c>) goes between the prefix and the number, so level N lays row <c>Stage</c>+kind+N and the last level the whole template <c>Template</c>+kind (HalfDragon+Black), and the choice can't change once a level is taken.
/// Request 567: Template may hold a <c>*</c> where the kind goes (<c>Lycan*Bear</c> with kinds Nat;Acq is LycanNatBear and LycanAcqBear); without one the kind
/// is added at the end as before. A kind may carry a top level, <c>Acq:2</c>: taken as that kind the class stops at level 2 and that level lays the kind's whole
/// template instead of a stage (the lycanthropes: the afflicted, bitten ones have only the first two levels); stage rows keep Stage+kind+level.
/// GateLocal and GateFrom (a creature int that has to reach the level already taken before the next one: the lich's phylactery
/// stage; the gate holds from level GateFrom on, default 2).
/// Tabletop rules with the new templates (<see cref="ForkTemplates.On"/>) only; the classic rules and PRC8's templates play
/// PRC8's classes. The first level goes by the template's CanTake (race, type, alignment, what it excludes) and a creature that
/// already has the whole template can't take the class; later stages are laid on without asking again (the type has changed
/// by then). A template laid by a class doesn't count again in <see cref="ForkTemplates.TemplateLA"/>: its levels are the adjustment.
/// Stage rows should be Kind 4 (<see cref="ForkTemplates.KindStage"/>): they are not offered to pick.
/// </summary>
public static class ForkTemplateClass
{
    public const string Table = "fork_templateclass", GivenLocal = "OW_TEMPLATE_CLASS", PickLocal = "OW_TCLASS_PICK_";

    public sealed record Row(int Class, string Template, int Levels, string Stage, bool Empty, string GateLocal, int GateFrom, List<string>? Variants = null, Dictionary<string, int>? Caps = null)
    {
        /// <summary>The label of a stage; with Variants (the half-dragon's colours) the chosen one sits between the prefix and the level.</summary>
        public string StageLabel(int level, string pick = "") => Stage + pick + level;
        public string Whole(string pick = "") => Template.Length == 0 ? "" : Template.Contains('*') ? Template.Replace("*", pick) : Template + pick;
        /// <summary>The last level taken as this kind: its cap, else the class's Levels.</summary>
        public int Last(string pick = "") => Caps != null && Caps.TryGetValue(pick, out int cap) ? Math.Min(cap, Levels) : Levels;
    }

    static readonly ConditionalWeakTable<TwoDA, Dictionary<int, Row>> Cache = new();

    static Dictionary<int, Row> Rows(World w)
    {
        var t = w.Resources.TwoDA(Table);
        return Cache.GetValue(t, static t =>
        {
            var map = new Dictionary<int, Row>();
            for (int r = 0; r < t.RowCount; r++)
            {
                int cls = t.GetInt(r, "Class", -1), levels = t.GetInt(r, "Levels", 0);
                if (cls < 0 || levels < 1) continue;
                string Cell(string column) => t.Get(r, column) is var s && s != "****" ? s.Trim() : "";
                List<string>? kinds = null;
                Dictionary<string, int>? caps = null;
                if (Cell("Variants") is { Length: > 0 } v)
                {
                    kinds = new();
                    foreach (var part in v.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    {
                        int colon = part.IndexOf(':');
                        string name = colon < 0 ? part : part[..colon].Trim();
                        kinds.Add(name);
                        if (colon >= 0 && int.TryParse(part[(colon + 1)..], out int cap) && cap >= 1) (caps ??= new(StringComparer.OrdinalIgnoreCase))[name] = cap;
                    }
                }
                map[cls] = new Row(cls, Cell("Template"), levels, Cell("Stage"), t.GetInt(r, "Empty", 1) != 0, Cell("GateLocal"), Math.Max(1, t.GetInt(r, "GateFrom", 2)), kinds, caps);
            }
            // The Baelnorn (classes.2da 519) is a template class with no template of its own: empty levels, and the phylactery stage before each later one.
            // fork_templateclass.2da may carry its own row; this one stands when it doesn't.
            map.TryAdd(BaelnornRules.Class, new Row(BaelnornRules.Class, "", 4, "", true, BaelnornRules.PhylacteryLocal, 2));
            return map;
        });
    }

    static bool Tabletop(World w) => ForkRaceGaps.Tabletop(w) && ForkTemplates.On(w);

    /// <summary>A row with no template or stages (the Baelnorn) needs only the tabletop rules.</summary>
    static bool Plays(World w, Row row) => row.Template.Length == 0 && row.Stage.Length == 0 ? ForkRaceGaps.Tabletop(w) : Tabletop(w);

    public static bool IsTemplateClass(World w, int cls) => Rows(w).ContainsKey(cls);

    /// <summary>Request 674: a template class that is played under these rules: the class lists' filter and tag.</summary>
    public static bool Listed(World w, int cls) => Rows(w).TryGetValue(cls, out var row) && Plays(w, row);

    /// <summary>Whether a level of the class gives no Hit Die (and so no hit points, skill points or feat): its Empty column, tabletop rules.</summary>
    public static bool EmptyLevel(World w, int cls) => Rows(w).TryGetValue(cls, out var row) && row.Empty && ForkRaceGaps.Tabletop(w);

    /// <summary>The Hit Dice the creature's template classes don't give.</summary>
    public static int EmptyDice(World w, Creature c)
    {
        if (!ForkRaceGaps.Tabletop(w)) return 0;
        int total = 0;
        var rows = Rows(w);
        if (rows.Count == 0) return 0;
        foreach (var cc in c.Classes)
            if (cc.Level > 0 && rows.TryGetValue(cc.Class, out var row) && row.Empty) total += cc.Level;
        return total;
    }

    /// <summary>The label of the template the class gives at that level (its stage, or the whole template at the last).</summary>
    public static string LabelAt(Row row, int level, string pick = "") => level >= row.Last(pick) && row.Template.Length > 0 ? row.Whole(pick) : row.StageLabel(Math.Min(level, row.Last(pick)), pick);

    /// <summary>The kinds the class can be taken as (the Variants column, ';'), empty for a class with one template.</summary>
    public static IReadOnlyList<string> Choices(World w, int cls) => Rows(w).TryGetValue(cls, out var row) && row.Variants != null ? row.Variants : [];

    /// <summary>
    /// Request 635: what a kind of the class is called on the choosing screen: the Name of the kind's whole template in fork_template, else the Chinese word for the usual tags (the dragon colours, Nat / Acq), else the tag itself.
    /// The value sent back stays the tag.
    /// </summary>
    public static string KindName(World w, int cls, string kind)
    {
        if (Rows(w).TryGetValue(cls, out var row) && row.Whole(kind) is { Length: > 0 } whole && ForkTemplates.Row(w, whole) is >= 0 and var r
            && ForkTemplates.Name(w, r) is var name && name.Length > 0 && !name.Equals(whole, StringComparison.OrdinalIgnoreCase)) return name;
        return KindWords.GetValueOrDefault(kind, kind);
    }

    static readonly Dictionary<string, string> KindWords = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Black"] = "黑龙", ["Blue"] = "蓝龙", ["Green"] = "绿龙", ["Red"] = "红龙", ["White"] = "白龙",
        ["Brass"] = "黄铜龙", ["Bronze"] = "青铜龙", ["Copper"] = "赤铜龙", ["Gold"] = "金龙", ["Silver"] = "银龙",
        ["Nat"] = "先天", ["Acq"] = "后天",
    };

    /// <summary>The kind the creature chose for the class, or "" (none yet, or the class has no kinds).</summary>
    public static string Picked(World w, Creature c, int cls) =>
        Choices(w, cls) is { Count: > 0 } all && c.Locals.Strings.GetValueOrDefault(PickLocal + cls) is { } p && all.FirstOrDefault(x => x.Equals(p, StringComparison.OrdinalIgnoreCase)) is { } found ? found : "";

    /// <summary>Chooses the kind before the class's first level (the half-dragon's colour): true when it is one of the class's and the creature hasn't taken a level yet.</summary>
    public static bool Choose(World w, Creature c, int cls, string kind)
    {
        if (CreatureRules.ClassLevel(c, cls) > 0 || Choices(w, cls).FirstOrDefault(x => x.Equals(kind.Trim(), StringComparison.OrdinalIgnoreCase)) is not { } found) return false;
        c.Locals.Strings[PickLocal + cls] = found;
        c.Locals.Touch(PickLocal + cls);
        return true;
    }

    /// <summary>Why the creature can't take a level of the class now, or null.</summary>
    public static string? Refusal(World w, Creature c, int cls)
    {
        if (!Rows(w).TryGetValue(cls, out var row) || !Plays(w, row)) return null;
        int level = CreatureRules.ClassLevel(c, cls);
        if (level == 0)
        {
            if (row.Template.Length == 0 && row.Stage.Length == 0) return null;
            if (row.Variants != null && Picked(w, c, cls).Length == 0) return "Choose which kind of template you take first.";
            string pick = Picked(w, c, cls), first = LabelAt(row, 1, pick);
            if (row.Template.Length > 0 && ForkTemplates.Has(c, row.Whole(pick))) return "You already have that template.";
            return ForkTemplates.CanTake(w, c, first) switch
            {
                ForkTemplates.Done => null,
                ForkTemplates.AlreadyHas => "You already have that template.",
                ForkTemplates.Excluded => "Another template of yours rules this one out.",
                ForkTemplates.WrongAlignment => "Your alignment doesn't let you take this template.",
                ForkTemplates.NoSuchTemplate => null,   // the data is not there yet: the class stands as it is
                _ => "Your kind of creature can't take this template.",
            };
        }
        if (row.Caps != null && level >= row.Last(Picked(w, c, cls))) return "This kind of the template goes no further.";   // request 567: a kind with a top level
        if (row.GateLocal.Length > 0 && level >= row.GateFrom - 1 && level < row.Levels && c.Locals.Ints.GetValueOrDefault(row.GateLocal) < level)
            return "The next stage must be prepared before you take this level.";
        return null;
    }

    /// <summary>
    /// Lays the template stage the creature's levels in each template class stand for, and takes the earlier one off. Called as
    /// levels are taken and lost; harmless to repeat.
    /// </summary>
    public static void Sync(World w, Creature c)
    {
        var rows = Rows(w);
        if (rows.Count == 0 || !Tabletop(w)) return;
        var given = (c.Locals.Strings.GetValueOrDefault(GivenLocal) ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries).ToList();
        bool changed = false;
        foreach (var row in rows.Values)
        {
            if (row.Template.Length == 0 && row.Stage.Length == 0) continue;   // no template to lay
            int level = CreatureRules.ClassLevel(c, row.Class);
            string pick = Picked(w, c, row.Class);
            if (row.Variants != null && pick.Length == 0 && level > 0) continue;   // the kind isn't chosen yet
            string? want = level > 0 ? LabelAt(row, level, pick) : null;
            var mine = (row.Variants ?? [""]).SelectMany(v => Enumerable.Range(1, row.Levels).Select(n => row.StageLabel(n, v)).Append(row.Whole(v))).Where(l => l.Length > 0).ToList();
            foreach (var label in mine)
                if (!string.Equals(label, want, StringComparison.OrdinalIgnoreCase) && given.Contains(label, StringComparer.OrdinalIgnoreCase))
                {
                    ForkTemplates.Remove(w, c, label, want);
                    given.RemoveAll(g => string.Equals(g, label, StringComparison.OrdinalIgnoreCase));
                    changed = true;
                }
            if (want != null && !ForkTemplates.Has(c, want) && ForkTemplates.ApplyStage(w, c, want) == ForkTemplates.Done)
            {
                given.Add(want);
                changed = true;
            }
        }
        if (!changed) return;
        if (given.Count > 0) c.Locals.Strings[GivenLocal] = string.Join(';', given); else c.Locals.Strings.Remove(GivenLocal);
        c.Locals.Touch(GivenLocal);
        if (c.IsPC && ForkTemplatePick.Open(w, c)) Requests.RacePickRequests.Notify(w, c);   // request 696: a new stage may ask for more
    }

    /// <summary>The kind chosen, then the stage laid at once for a character that already has levels (a repair); harmless otherwise.</summary>
    public static bool ChooseAndSync(World w, Creature c, int cls, string kind)
    {
        if (!Choose(w, c, cls, kind)) return false;
        Sync(w, c);
        return true;
    }

    /// <summary>Whether a template of the creature came from a template class (its level adjustment is the class's levels).</summary>
    public static bool FromClass(Creature c, string label) =>
        (c.Locals.Strings.GetValueOrDefault(GivenLocal) ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries).Contains(label, StringComparer.OrdinalIgnoreCase);
}
