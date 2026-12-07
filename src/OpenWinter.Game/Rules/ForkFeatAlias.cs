using System.Runtime.CompilerServices;

namespace OpenWinter.Game.Rules;

/// <summary>
/// feat.2da <see cref="Column"/> (a fork addition, request 778), tabletop rules only: the holder of a feat also counts as
/// holding the feats listed ("2830" or "2872;2873;2874") where something asks for them: class prerequisites, feat
/// prerequisites and the scripts' GetHasFeat. It is not added to the feat list, gives no use button or uses, and the
/// engine's own rules don't read it, so nothing the engine already does for the new feat applies twice. Not chained: a
/// feat counted this way doesn't count what its own cell lists.
/// </summary>
public static class ForkFeatAlias
{
    public const string Column = "ForkCountsAs";

    static readonly ConditionalWeakTable<object, Dictionary<int, int[]>> Cache = new();

    /// <summary>The feats that count as <paramref name="feat"/> (none under the classic rules).</summary>
    public static IReadOnlyList<int> Sources(World w, int feat) =>
        Combat.ForkClassRules.Pnp(w) && Map(w).TryGetValue(feat, out var from) ? from : [];

    /// <summary><paramref name="have"/> with every feat those in it count as; the same collection when that adds nothing.</summary>
    public static ICollection<int> Expand(World w, ICollection<int> have)
    {
        if (!Combat.ForkClassRules.Pnp(w)) return have;
        HashSet<int>? more = null;
        foreach (var (target, from) in Map(w))
            if (!have.Contains(target) && from.Any(have.Contains)) (more ??= new HashSet<int>(have)).Add(target);
        return more ?? have;
    }

    /// <summary>feat counted as → the feats whose cell names it.</summary>
    static Dictionary<int, int[]> Map(World w)
    {
        var t = w.Resources.TwoDA("feat");
        return Cache.GetValue(t, _ =>
        {
            var map = new Dictionary<int, List<int>>();
            int column = t.ColumnIndex(Column);
            for (int row = 0; column >= 0 && row < t.RowCount; row++)
                foreach (var part in t.Get(row, column).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    if (int.TryParse(part, out int target) && target >= 0 && target != row)
                    {
                        if (!map.TryGetValue(target, out var list)) map[target] = list = new List<int>();
                        list.Add(row);
                    }
            return map.ToDictionary(p => p.Key, p => p.Value.ToArray());
        });
    }
}
