using System.Runtime.CompilerServices;
using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Spells;

/// <summary>
/// The level a class has a spell at under the tabletop rules, where that differs from spells.2da (a fork addition; the
/// module local OW_RULES_CLASSIC turns it off and the 2DA stands as it is). <c>fork_splvl_pnp.2da</c> lists only the
/// differences: <c>SpellID</c>, <c>Class</c>, <c>Level</c>. Class is a classes.2da row number, a classes.2da Label, or a
/// spells.2da column name (every class that reads that column, e.g. Wiz_Sorc). Level <c>****</c> takes the spell off
/// that class's list; a level on a spell the class did not have puts it on. Under OW_RULES_30 a row of
/// <c>fork_splvl_30.2da</c> (same columns) comes before the 3.5 one.
/// <see cref="CreatureRules.SpellLevelForClass"/> and <see cref="Progression.ProgressionRules.ClassSpells"/> read it, so
/// everything that asks them follows.
/// </summary>
public static class ForkSpellLevels
{
    public const string PnpTable = "fork_splvl_pnp", Table30 = "fork_splvl_30";

    sealed class Parsed
    {
        public readonly Dictionary<int, Dictionary<int, int>> ByClass = [];
        public readonly Dictionary<string, Dictionary<int, int>> ByColumn = new(StringComparer.OrdinalIgnoreCase);
    }

    sealed class ColumnKey : IEqualityComparer<(string, int)>
    {
        public bool Equals((string, int) a, (string, int) b) => a.Item2 == b.Item2 && string.Equals(a.Item1, b.Item1, StringComparison.OrdinalIgnoreCase);
        public int GetHashCode((string, int) k) => HashCode.Combine(k.Item1.ToUpperInvariant(), k.Item2);
    }

    // Keyed by the table object: resources added later give a new one and it is read again.
    static readonly ConditionalWeakTable<TwoDA, Parsed> Cache = [];

    static Parsed? Read(World w, string name)
    {
        var t = w.Resources.TwoDA(name);
        if (t.RowCount == 0) return null;
        return Cache.GetValue(t, table =>
        {
            var p = new Parsed();
            var classes = w.Resources.TwoDA("classes");
            var named = new HashSet<(string, int)>(new ColumnKey());
            for (int row = 0; row < table.RowCount; row++)
            {
                int spell = table.GetInt(row, "SpellID", -1);
                var cell = table.Get(row, "Class");
                if (spell < 0 || cell.Length == 0) continue;
                int level = int.TryParse(table.Get(row, "Level"), out int l) && l is >= 0 and <= 9 ? l : -1;
                void Class(int cls)
                {
                    if (!p.ByClass.TryGetValue(cls, out var map)) p.ByClass[cls] = map = [];
                    map[spell] = level;
                    // A row for one class also answers for its column where no row names the column itself (the first such row).
                    if (CreatureRules.SpellColumn(w, cls) is { Length: > 0 } own && !named.Contains((own, spell)))
                    {
                        if (!p.ByColumn.TryGetValue(own, out var shared)) p.ByColumn[own] = shared = [];
                        shared.TryAdd(spell, level);
                    }
                }
                if (int.TryParse(cell, out int id)) { Class(id); continue; }
                bool column = false;
                for (int cls = 0; cls < classes.RowCount && !column; cls++)
                    column = string.Equals(CreatureRules.SpellColumn(w, cls), cell, StringComparison.OrdinalIgnoreCase);
                if (column) named.Add((cell, spell));
                for (int cls = 0; cls < classes.RowCount; cls++)
                    if (string.Equals(CreatureRules.SpellColumn(w, cls), cell, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(classes.Get(cls, "Label"), cell, StringComparison.OrdinalIgnoreCase)) Class(cls);
                if (!column) continue;
                if (!p.ByColumn.TryGetValue(cell, out var byColumn)) p.ByColumn[cell] = byColumn = [];
                byColumn[spell] = level; named.Add((cell, spell));
            }
            return p;
        });
    }

    static IEnumerable<Parsed> Active(World w)
    {
        if (!ForkClassRules.Pnp(w)) yield break;
        if (ForkEdition.Is30(w) && Read(w, Table30) is { } old) yield return old;
        if (Read(w, PnpTable) is { } pnp) yield return pnp;
    }

    /// <summary>The level the rules in force give the class for the spell: null = as spells.2da says, -1 = not on its list.</summary>
    public static int? Override(World w, int cls, int spell)
    {
        foreach (var p in Active(w))
            if (p.ByClass.TryGetValue(cls, out var map) && map.TryGetValue(spell, out int level)) return level;
        return null;
    }

    /// <summary>Every difference for a class (spell → level, -1 = removed), or null when it has none.</summary>
    public static Dictionary<int, int>? ForClass(World w, int cls)
    {
        Dictionary<int, int>? all = null;
        foreach (var p in Active(w))
            if (p.ByClass.TryGetValue(cls, out var map))
                foreach (var (spell, level) in map) (all ??= []).TryAdd(spell, level);
        return all;
    }

    /// <summary>
    /// A spells.2da class column read through the rules in force, or -1 when the spell has no level there. For the few
    /// rules that ask about a column and not a class (is it on an arcane list, the Wiz_Sorc level of a knack). A row that
    /// names the column decides; without one, the first row for a class that reads the column.
    /// </summary>
    public static int ColumnLevel(World w, int spell, string column)
    {
        foreach (var p in Active(w))
            if (p.ByColumn.TryGetValue(column, out var map) && map.TryGetValue(spell, out int level)) return level;
        return int.TryParse(w.Resources.TwoDA("spells").Get(spell, column), out int l) ? l : -1;
    }

    /// <summary>The level a class casts a spell at under the rules in force, or -1 (the one lookup to use).</summary>
    public static int ClassLevel(World w, int spell, int cls) => CreatureRules.SpellLevelForClass(w, cls, spell);
}
