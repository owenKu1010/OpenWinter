using System.Numerics;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// fork_feat_terrain.2da (Feat, Terrain, Kind, Amount; request 393, tabletop rules only): what a feat does on a kind of ground.
/// Terrain is a <see cref="Terrain"/> name (Forest, Frozen...), "Undergrowth" (difficult ground marked as undergrowth), any other
/// word as the kind of difficult ground a trigger or area names with the string local <see cref="GroundKindLocal"/> (Rubble: the
/// rubble terrain of another line sets it), or * / empty for anywhere. Kind: Ignore (difficult ground of that Terrain doesn't slow
/// the creature; Amount is the worst level ignored, 1 or 2, empty = 2), Initiative (Amount added to initiative while standing
/// there), Speed (Amount feet added to land speed while standing there), WallCover (Dungeonscape's Tunnel Fighter, the Mountain Warfare feat:
/// while standing with walls on at least <see cref="WallSidesNeeded"/> sides the creature has Amount (2) cover against melee attacks, which doesn't add to the
/// cover it already has; Terrain narrows where). Amounts of all the feats the creature owns add up, except WallCover, where the best counts.
/// Woodland Stride is Kind Ignore with Terrain Undergrowth (Amount 1: only the ordinary kind of difficult ground). A Jump kind isn't here: the game has no Jump skill.
/// </summary>
public static class ForkFeatTerrain
{
    public const string Table = "fork_feat_terrain", GroundKindLocal = "OW_GROUND_KIND";

    /// <summary>The kind of difficult ground named at a place: that of the triggers there, else the area's ("" if none).</summary>
    public static string GroundKind(World w, Area area, Vector3 at)
    {
        foreach (var t in area.TriggerCache ??= area.Objects.OfType<Trigger>().ToArray())
            if (t.Locals.Strings.GetValueOrDefault(GroundKindLocal) is { Length: > 0 } k && t.Contains(at)) return k;
        if (WorldObjects.AreaZones.Text(area, at, GroundKindLocal) is { } zoned) return zoned;
        return area.Locals.Strings.GetValueOrDefault(GroundKindLocal) is { Length: > 0 } a ? a : ForkTerrain.TilesetGround(w, area).Kind;
    }

    static bool Here(World w, Area area, Vector3 at, string terrain, bool ground)
    {
        terrain = terrain.Trim();
        if (terrain.Length == 0 || terrain is "*" or "****") return true;
        if (terrain.Equals("Undergrowth", StringComparison.OrdinalIgnoreCase)) return ground && ForkTerrain.Undergrowth(w, area, at);
        if (Enum.TryParse<Terrain>(terrain, true, out var t)) return t != Terrain.None && ForkTerrain.Of(w, area, at) == t;
        return ground && GroundKind(w, area, at).Equals(terrain, StringComparison.OrdinalIgnoreCase);
    }

    static int Sum(World w, Creature c, string kind)
    {
        if (c.Area is not { } area || !Combat.ForkClassRules.Pnp(w)) return 0;
        var t = w.Resources.TwoDA(Table);
        int sum = 0;
        for (int i = 0; i < t.RowCount; i++)
            if (t.Get(i, "Kind").Trim().Equals(kind, StringComparison.OrdinalIgnoreCase) && c.Feats.Contains(t.GetInt(i, "Feat", -1))
                && Here(w, area, c.Position, t.Get(i, "Terrain"), false)) sum += t.GetInt(i, "Amount");
        return sum;
    }

    /// <summary>How many walls a creature has round it for <see cref="Kind"/> WallCover: sides (of the four compass points) with no ground to stand on within its space.</summary>
    public const int WallSidesNeeded = 2;
    const float WallReach = 0.8f;

    public static int WallSides(Creature c)
    {
        if (c.Area == null) return 0;
        int sides = 0;
        foreach (var (dx, dy) in new[] { (1f, 0f), (-1f, 0f), (0f, 1f), (0f, -1f) })
            if (c.Area.Walkmesh.GroundHeight(c.Position.X + dx * WallReach, c.Position.Y + dy * WallReach, c.Position.Z, noPlaceables: false) == null) sides++;
        return sides;
    }

    /// <summary>The cover bonus (armour class) the creature's feats give against a melee attack where it stands: 0 unless walls are round it.</summary>
    public static int WallCover(World w, Creature c)
    {
        if (c.Area is not { } area || !Combat.ForkClassRules.Pnp(w)) return 0;
        var t = w.Resources.TwoDA(Table);
        int best = 0;
        for (int i = 0; i < t.RowCount; i++)
            if (t.Get(i, "Kind").Trim().Equals("WallCover", StringComparison.OrdinalIgnoreCase) && c.Feats.Contains(t.GetInt(i, "Feat", -1))
                && t.GetInt(i, "Amount") > best && Here(w, area, c.Position, t.Get(i, "Terrain"), false) && WallSides(c) >= WallSidesNeeded)
                best = t.GetInt(i, "Amount");
        return best;
    }

    /// <summary>Initiative the creature's feats add where it stands.</summary>
    public static int Initiative(World w, Creature c) => Sum(w, c, "Initiative");

    /// <summary>Feet of land speed the creature's feats add where it stands.</summary>
    public static int Speed(World w, Creature c) => Sum(w, c, "Speed");

    /// <summary>Whether the feats let the creature ignore difficult ground of this level (1 or 2) at a place.</summary>
    public static bool Ignores(World w, Creature c, Area area, Vector3 at, int level)
    {
        if (!Combat.ForkClassRules.Pnp(w)) return false;
        var t = w.Resources.TwoDA(Table);
        for (int i = 0; i < t.RowCount; i++)
        {
            if (!t.Get(i, "Kind").Trim().Equals("Ignore", StringComparison.OrdinalIgnoreCase) || !c.Feats.Contains(t.GetInt(i, "Feat", -1))) continue;
            int worst = t.GetInt(i, "Amount", 2);
            if (worst <= 0) worst = 2;
            if (worst >= level && Here(w, area, at, t.Get(i, "Terrain"), true)) return true;
        }
        return false;
    }
}
