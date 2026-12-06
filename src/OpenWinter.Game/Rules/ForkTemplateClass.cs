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
    public const string Table = "fork_templateclass", GivenLocal = "OW_TEMPLATE_CLASS";

    public sealed record Row(int Class, string Template, int Levels, string Stage, bool Empty, string GateLocal, int GateFrom)
    {
        public string StageLabel(int level) => Stage + level;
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
                map[cls] = new Row(cls, Cell("Template"), levels, Cell("Stage"), t.GetInt(r, "Empty", 1) != 0, Cell("GateLocal"), Math.Max(1, t.GetInt(r, "GateFrom", 2)));
            }
            return map;
        });
    }

    static bool Tabletop(World w) => ForkRaceGaps.Tabletop(w) && ForkTemplates.On(w);

    public static bool IsTemplateClass(World w, int cls) => Rows(w).ContainsKey(cls);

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
    public static string LabelAt(Row row, int level) => level >= row.Levels && row.Template.Length > 0 ? row.Template : row.StageLabel(Math.Min(level, row.Levels));

    /// <summary>Why the creature can't take a level of the class now, or null.</summary>
    public static string? Refusal(World w, Creature c, int cls)
    {
        if (!Rows(w).TryGetValue(cls, out var row) || !Tabletop(w)) return null;
        int level = CreatureRules.ClassLevel(c, cls);
        if (level == 0)
        {
            string first = LabelAt(row, 1);
            if (row.Template.Length > 0 && ForkTemplates.Has(c, row.Template)) return "You already have that template.";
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
            int level = CreatureRules.ClassLevel(c, row.Class);
            string? want = level > 0 ? LabelAt(row, level) : null;
            var mine = Enumerable.Range(1, row.Levels).Select(row.StageLabel).Append(row.Template).Where(l => l.Length > 0).ToList();
            foreach (var label in mine)
                if (!string.Equals(label, want, StringComparison.OrdinalIgnoreCase) && given.Contains(label, StringComparer.OrdinalIgnoreCase))
                {
                    ForkTemplates.Remove(w, c, label);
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
    }

    /// <summary>Whether a template of the creature came from a template class (its level adjustment is the class's levels).</summary>
    public static bool FromClass(Creature c, string label) =>
        (c.Locals.Strings.GetValueOrDefault(GivenLocal) ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries).Contains(label, StringComparer.OrdinalIgnoreCase);
}
