using System.Numerics;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>What kind of land a place is.</summary>
public enum Terrain { None, Forest, Marsh, Hills, Mountain, Desert, Frozen, Plains, Beach, Rock, Underground, Aquatic, City }

/// <summary>
/// Terrain (a fork addition, tabletop rules; the module local OW_RULES_CLASSIC turns it off): the kind of land a place is, and
/// difficult terrain.
///
/// The kind: a trigger's local string OW_TERRAIN (a <see cref="Terrain"/> name in any case) decides inside the trigger, else
/// the area's; "none" is an answer too. Without either it is guessed: from fork_terrain.2da (columns Tileset and Terrain),
/// else the original's tilesets in <see cref="Tilesets"/>, else an area flagged underground is Underground. Anything
/// else is None.
///
/// Difficult terrain is never guessed, so a module that marks nothing plays as before: the local int OW_DIFFICULT of a
/// trigger, or else of the area, is 1 (a square costs 2, half speed) or 2 (it costs 4, a quarter: deep bog, heavy
/// undergrowth, heavy snow), and -1 on a trigger is a path through difficult land. Overlapping triggers: the worst counts,
/// over any path. Fliers, burrowers, swimmers and who floats aren't hampered, nor by undergrowth who has woodland stride.
/// </summary>
public static class ForkTerrain
{
    public const string TerrainLocal = "OW_TERRAIN", DifficultLocal = "OW_DIFFICULT", UndergrowthLocal = "OW_UNDERGROWTH", Table = "fork_terrain", StrideFeat = "WoodlandStride";
    const int Heavy = 2;
    const float Sample = 0.5f;

    static readonly Dictionary<string, Terrain> Tilesets = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ttf01"] = Terrain.Forest, ["ttf02"] = Terrain.Forest,
        ["ttd01"] = Terrain.Desert,
        ["tti01"] = Terrain.Frozen, ["tts01"] = Terrain.Frozen, ["tts02"] = Terrain.Frozen,
        ["ttr01"] = Terrain.Plains,
        ["tcn01"] = Terrain.City, ["tcm02"] = Terrain.City,
        ["ttu01"] = Terrain.Underground, ["tdm01"] = Terrain.Underground, ["tib01"] = Terrain.Underground, ["tdt01"] = Terrain.Underground,
    };

    /// <summary>The kind of land where the creature is; None under classic rules and outside any area.</summary>
    public static Terrain Of(World w, Creature c) => c.Area is { } area ? Of(w, area, c.Position) : Terrain.None;

    /// <summary>The kind of land at a place.</summary>
    public static Terrain Of(World w, Area area, Vector3 at)
    {
        if (!ForkRaceGaps.Tabletop(w)) return Terrain.None;
        foreach (var t in Triggers(area))
            if (Parse(t.Locals.Strings.GetValueOrDefault(TerrainLocal)) is { } marked && t.Contains(at)) return marked;
        return Parse(area.Locals.Strings.GetValueOrDefault(TerrainLocal)) ?? Guess(w, area);
    }

    /// <summary>The kind of land an unmarked area is taken for.</summary>
    static Terrain Guess(World w, Area area)
    {
        var table = w.Resources.TwoDA(Table);
        for (int r = 0; r < table.RowCount; r++)
            if (area.Tileset.Length > 0 && table.Get(r, "Tileset").Equals(area.Tileset, StringComparison.OrdinalIgnoreCase)
                && Parse(table.Get(r, "Terrain")) is { } listed) return listed;
        if (Tilesets.TryGetValue(area.Tileset, out var known)) return known;
        return area.IsUnderground ? Terrain.Underground : Terrain.None;
    }

    static Terrain? Parse(string? name) =>
        name is { Length: > 0 } && char.IsLetter(name[0]) && Enum.TryParse<Terrain>(name, ignoreCase: true, out var t) ? t : null;

    /// <summary>How difficult the ground is at a place: 0 not, 1 a square costs 2, 2 a square costs 4. Always 0 under classic rules.</summary>
    public static int Difficulty(World w, Area area, Vector3 at)
    {
        return ForkRaceGaps.Tabletop(w) ? Math.Clamp(Marked(area, at, DifficultLocal), 0, Heavy) : 0;
    }

    /// <summary>
    /// What a local int marks a place with: that of the triggers there, else the area's. Overlapping triggers: the highest counts,
    /// or with <paramref name="lowest"/> a negative one (a shelter) before any other.
    /// </summary>
    internal static int Marked(Area area, Vector3 at, string local, bool lowest = false)
    {
        int high = 0, low = 0;
        foreach (var t in Triggers(area))
        {
            int here = t.Locals.Ints.GetValueOrDefault(local);
            if (here == 0 || !t.Contains(at)) continue;
            high = Math.Max(high, here);
            low = Math.Min(low, here);
        }
        if (low < 0 && (lowest || high == 0)) return low;
        return high > 0 ? high : area.Locals.Ints.GetValueOrDefault(local);
    }

    /// <summary>Whether difficult ground doesn't hamper the creature: it flies, burrows, swims or floats (<see cref="ForkGravity.Floats"/>).</summary>
    public static bool Unhampered(World w, Creature c) =>
        CreatureRules.IsFlying(c) || CreatureRules.IsBurrowing(c) || CreatureRules.IsSwimming(w, c) || ForkGravity.Floats(w, c);

    /// <summary>How difficult the ground is for the creature where it is.</summary>
    public static int Difficulty(World w, Creature c) => Difficulty(w, c, c.Position);

    /// <summary>How difficult the ground of its area is for the creature at a place.</summary>
    public static int Difficulty(World w, Creature c, Vector3 at) =>
        c.Area is { } area && Difficulty(w, area, at) is > 0 and var d && !Unhampered(w, c) && !(Strides(w, c) && Undergrowth(w, area, at)) ? d : 0;

    /// <summary>
    /// Woodland stride (the feat WoodlandStride: druid 2nd, ranger 7th): undergrowth doesn't slow the creature. Undergrowth is where
    /// the local int OW_UNDERGROWTH of a trigger, or else of the area, is 1, or in a forest unless it is -1 there (bog, snow, rubble).
    /// </summary>
    public static bool Strides(World w, Creature c)
    {
        int feat = w.Resources.TwoDA("feat").Find("LABEL", StrideFeat);
        return feat >= 0 && CreatureRules.OwnsFeat(w, c, feat);
    }

    /// <summary>Whether the difficult ground at a place is undergrowth (see <see cref="Strides"/>).</summary>
    public static bool Undergrowth(World w, Area area, Vector3 at) =>
        Marked(area, at, UndergrowthLocal) is var u && (u > 0 || u == 0 && Of(w, area, at) == Terrain.Forest);

    /// <summary>
    /// Whether the straight way to a place goes into ground that hampers the creature, so that it can't charge or take a
    /// 5-foot step there. The cost is for entering ground: the spot it stands on itself doesn't count.
    /// </summary>
    public static bool Crosses(World w, Creature c, Vector3 to)
    {
        if (c.Area == null || !ForkRaceGaps.Tabletop(w)) return false;
        int steps = Math.Max(1, (int)MathF.Ceiling(Vector3.Distance(c.Position, to) / Sample));
        for (int i = 1; i <= steps; i++)
            if (Difficulty(w, c, Vector3.Lerp(c.Position, to, (float)i / steps)) > 0) return true;
        return false;
    }

    /// <summary>The factor the ground puts on the creature's movement (1 on open ground and under classic rules).</summary>
    public static float SpeedFactor(World w, Creature c) => Difficulty(w, c) switch { 0 => 1f, 1 => 0.5f, _ => 0.25f };

    static Trigger[] Triggers(Area area) => area.TriggerCache ??= area.Objects.OfType<Trigger>().ToArray();
}
