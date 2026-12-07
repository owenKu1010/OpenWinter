using System.Numerics;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>What kind of land a place is. Cliff, River and Lake (request 597 item 12) are names for the marking; "Swamp" is Marsh.</summary>
public enum Terrain { None, Forest, Marsh, Hills, Mountain, Desert, Frozen, Plains, Beach, Rock, Underground, Aquatic, City, Cliff, River, Lake }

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

    /// <summary>
    /// Request 596 (3): the slope ahead of the creature, rise over run, from the walkmesh ground 1.5 metres in front of it (where it faces) against
    /// the ground under it; positive going up. 0 outside an area, with no ground ahead, or under the classic rules.
    /// </summary>
    public static float Slope(World w, Creature c)
    {
        if (c.Area is not { } area || !w.Pnp(PnpRule.Environment)) return 0;
        const float Run = 1.5f;
        double a = c.Facing * Math.PI / 180;
        float x = c.Position.X + (float)Math.Cos(a) * Run, y = c.Position.Y + (float)Math.Sin(a) * Run;
        if (area.Walkmesh.GroundHeight(c.Position.X, c.Position.Y, c.Position.Z) is not { } here) return 0;
        if (area.Walkmesh.GroundHeight(x, y, here, 3f) is not { } ahead) return 0;
        return (ahead - here) / Run;
    }

    /// <summary>A rise of this much over the run (about 20 degrees) is a slope the book speaks of; less is level ground.</summary>
    public const float SlopeLimit = 0.35f;

    /// <summary>The kind of land where the creature is; None under classic rules and outside any area.</summary>
    public static Terrain Of(World w, Creature c) => c.Area is { } area ? Of(w, area, c.Position) : Terrain.None;

    /// <summary>The kind of land at a place.</summary>
    public static Terrain Of(World w, Area area, Vector3 at)
    {
        var land = Marked(w, area, at);
        // Request 706-9: a river or lake whose water has all gone into a fissure (OW_DrainWater) is muddy ground.
        return land is Terrain.River or Terrain.Lake && ForkWater.Level(area, at.X, at.Y) <= -ForkWater.MaxFeet ? Terrain.Marsh : land;
    }

    static Terrain Marked(World w, Area area, Vector3 at)
    {
        if (!w.Pnp(PnpRule.Environment)) return Terrain.None;
        foreach (var t in Triggers(area))
            if (Parse(t.Locals.Strings.GetValueOrDefault(TerrainLocal)) is { } marked && t.Contains(at)) return marked;
        if (Parse(WorldObjects.AreaZones.Text(area, at, TerrainLocal)) is { } zoned) return zoned;   // request 430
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

    static Terrain? Parse(string? name)
    {
        if (name is not { Length: > 0 } || !char.IsLetter(name[0])) return null;
        if (name.Equals("Swamp", StringComparison.OrdinalIgnoreCase)) return Terrain.Marsh;
        return Enum.TryParse<Terrain>(name, ignoreCase: true, out var t) ? t : null;
    }

    /// <summary>How difficult the ground is at a place: 0 not, 1 a square costs 2, 2 a square costs 4. Always 0 under classic rules.</summary>
    public static int Difficulty(World w, Area area, Vector3 at)
    {
        if (!w.Pnp(PnpRule.DifficultTerrain)) return 0;
        int marked = Marked(area, at, DifficultLocal);
        return marked != 0 ? Math.Clamp(marked, 0, Heavy) : Math.Clamp(TilesetGround(w, area).Difficult, 0, Heavy);   // 0 = nothing marked: the tileset's default
    }

    /// <summary>
    /// What fork_terrain.2da says of the whole tileset of an area, in the optional columns Ground (the kind of difficult ground,
    /// as <c>OW_GROUND_KIND</c>: Rubble) and Difficult (1 or 2, as <c>OW_DIFFICULT</c>): a cave tileset whose floor is all rubble.
    /// Anything marked in the area or a trigger beats it. Empty or absent columns: nothing.
    /// </summary>
    public static (string Kind, int Difficult) TilesetGround(World w, Area area)
    {
        if (area.Tileset.Length == 0) return ("", 0);
        var table = w.Resources.TwoDA(Table);
        for (int r = 0; r < table.RowCount; r++)
            if (table.Get(r, "Tileset").Equals(area.Tileset, StringComparison.OrdinalIgnoreCase)
                && (table.GetInt(r, "Difficult") > 0 || table.Get(r, "Ground").Trim() is { Length: > 0 } g && g != "****"))
            {
                var kind = table.Get(r, "Ground").Trim();
                return (kind == "****" ? "" : kind, table.GetInt(r, "Difficult"));
            }
        return ("", 0);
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
        WorldObjects.AreaZones.Mark(area, at, local, ref high, ref low);   // request 430: a zone marks like a trigger
        if (local == DifficultLocal)
            foreach (var p in Patches(area))
            {
                if (!p.Contains(at)) continue;
                high = Math.Max(high, p.Level);
                low = Math.Min(low, p.Level);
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
        c.Area is { } area && Difficulty(w, area, at) is > 0 and var d && !Unhampered(w, c) && !(Strides(w, c) && Undergrowth(w, area, at))
            && !ForkFeatTerrain.Ignores(w, c, area, at, d) ? d : 0;   // request 393: fork_feat_terrain Ignore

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
        if (c.Area == null || !w.Pnp(PnpRule.DifficultTerrain)) return false;
        int steps = Math.Max(1, (int)MathF.Ceiling(Vector3.Distance(c.Position, to) / Sample));
        for (int i = 1; i <= steps; i++)
            if (Difficulty(w, c, Vector3.Lerp(c.Position, to, (float)i / steps)) > 0) return true;
        return false;
    }

    /// <summary>The factor the ground puts on the creature's movement (1 on open ground and under classic rules).</summary>
    public static float SpeedFactor(World w, Creature c) => Difficulty(w, c) switch { 0 => 1f, 1 => 0.5f, _ => 0.25f };

    // ------------------------------------------------------------------ patches a script lays down (request 146)

    /// <summary>
    /// The area's string local the patches are kept in, so they are saved with it: entries joined with ";", each
    /// "id,c,x,y,radius,level" (a circle) or "id,r,x0,y0,x1,y1,level" (a rectangle), in metres. A patch counts like
    /// a trigger with OW_DIFFICULT: 1 difficult, 2 very difficult, -1 a path.
    /// </summary>
    public const string PatchLocal = "OW_GROUND";

    public readonly record struct Patch(int Id, bool Round, float X0, float Y0, float X1, float Y1, int Level)
    {
        public bool Contains(Vector3 at) => Round
            ? (at.X - X0) * (at.X - X0) + (at.Y - Y0) * (at.Y - Y0) <= X1 * X1
            : at.X >= X0 && at.X <= X1 && at.Y >= Y0 && at.Y <= Y1;

        public override string ToString()
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            return Round ? string.Create(inv, $"{Id},c,{X0:0.##},{Y0:0.##},{X1:0.##},{Level}") : string.Create(inv, $"{Id},r,{X0:0.##},{Y0:0.##},{X1:0.##},{Y1:0.##},{Level}");
        }
    }

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Area, Tuple<string, Patch[]>> PatchCache = new();

    /// <summary>The patches laid down in an area (read from its local; what cannot be read is left out).</summary>
    public static Patch[] Patches(Area area)
    {
        string text = area.Locals.Strings.GetValueOrDefault(PatchLocal) ?? "";
        if (text.Length == 0) return [];
        if (PatchCache.TryGetValue(area, out var had) && ReferenceEquals(had.Item1, text)) return had.Item2;
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        var list = new List<Patch>();
        foreach (string entry in text.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            string[] f = entry.Split(',');
            bool round = f.Length == 6 && f[1] == "c";
            if (!round && !(f.Length == 7 && f[1] == "r")) continue;
            if (!int.TryParse(f[0], out int id) || !int.TryParse(f[^1], out int level)) continue;
            var n = new float[4];
            bool ok = true;
            for (int i = 2; i < f.Length - 1; i++) ok &= float.TryParse(f[i], System.Globalization.NumberStyles.Float, inv, out n[i - 2]);
            if (ok) list.Add(new Patch(id, round, n[0], n[1], n[2], n[3], level));
        }
        var patches = list.ToArray();
        PatchCache.AddOrUpdate(area, Tuple.Create(text, patches));
        return patches;
    }

    static void Write(Area area, IEnumerable<Patch> patches)
    {
        string text = string.Join(';', patches.Select(p => p.ToString()));
        if (text.Length == 0) area.Locals.Strings.Remove(PatchLocal); else area.Locals.Strings[PatchLocal] = text;
        area.Locals.Touch(PatchLocal);
    }

    /// <summary>Lays down a round patch; the number to take it away with. A level of 0 lays nothing (0).</summary>
    public static int AddPatch(Area area, Vector2 centre, float radius, int level) =>
        radius > 0 ? Add(area, new Patch(0, true, centre.X, centre.Y, radius, 0, level)) : 0;

    /// <summary>Lays down a rectangle between two corners.</summary>
    public static int AddPatch(Area area, Vector2 a, Vector2 b, int level) =>
        Add(area, new Patch(0, false, Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y), level));

    static int Add(Area area, Patch p)
    {
        if (p.Level == 0) return 0;
        var now = Patches(area);
        int id = now.Length == 0 ? 1 : now.Max(x => x.Id) + 1;
        Write(area, now.Append(p with { Id = id, Level = Math.Clamp(p.Level, -1, Heavy) }));
        return id;
    }

    /// <summary>Takes a patch away (0: all of them); how many went.</summary>
    public static int RemovePatch(Area area, int id)
    {
        var now = Patches(area);
        var left = id == 0 ? [] : now.Where(p => p.Id != id).ToArray();
        if (left.Length != now.Length) Write(area, left);
        return now.Length - left.Length;
    }

    // ---- request 146: raising and lowering the ground (a ditch, a rampart) ----

    /// <summary>
    /// The area's string local the height changes are kept in (saved with the area): entries joined with ";", each
    /// "id,c,x,y,radius,metres" or "id,r,x0,y0,x1,y1,metres"; where they overlap the heights add up. The ground there
    /// (every walkmesh view) lies that many metres higher (or lower, negative) than its geometry; creatures, paths and the
    /// standing height follow. Line of sight and cover are not changed by them.
    /// </summary>
    public const string HeightLocal = "OW_GROUND_HEIGHT";

    public readonly record struct Rise(int Id, bool Round, float X0, float Y0, float X1, float Y1, float Metres)
    {
        public bool Contains(float x, float y) => Round ? (x - X0) * (x - X0) + (y - Y0) * (y - Y0) <= X1 * X1 : x >= X0 && x <= X1 && y >= Y0 && y <= Y1;

        public override string ToString()
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            return Round ? string.Create(inv, $"{Id},c,{X0:0.##},{Y0:0.##},{X1:0.##},{Metres:0.##}") : string.Create(inv, $"{Id},r,{X0:0.##},{Y0:0.##},{X1:0.##},{Y1:0.##},{Metres:0.##}");
        }
    }

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Area, Tuple<string, Rise[]>> RiseCache = new();

    public static Rise[] Rises(Area area)
    {
        string text = area.Locals.Strings.GetValueOrDefault(HeightLocal) ?? "";
        if (text.Length == 0) return [];
        if (RiseCache.TryGetValue(area, out var had) && ReferenceEquals(had.Item1, text)) return had.Item2;
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        var list = new List<Rise>();
        foreach (string entry in text.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            string[] f = entry.Split(',');
            bool round = f.Length == 6 && f[1] == "c";
            if (!round && !(f.Length == 7 && f[1] == "r")) continue;
            if (!int.TryParse(f[0], out int id) || !float.TryParse(f[^1], System.Globalization.NumberStyles.Float, inv, out float metres)) continue;
            var n = new float[4];
            bool ok = true;
            for (int i = 2; i < f.Length - 1; i++) ok &= float.TryParse(f[i], System.Globalization.NumberStyles.Float, inv, out n[i - 2]);
            if (ok) list.Add(new Rise(id, round, n[0], n[1], n[2], n[3], metres));
        }
        var rises = list.ToArray();
        RiseCache.AddOrUpdate(area, Tuple.Create(text, rises));
        return rises;
    }

    /// <summary>How much higher (negative: lower) the ground at a point lies than its geometry.</summary>
    public static float HeightChange(Area area, float x, float y)
    {
        float sum = 0;
        foreach (var r in Rises(area)) if (r.Contains(x, y)) sum += r.Metres;
        return sum;
    }

    static int AddRise(Area area, Rise r)
    {
        if (MathF.Abs(r.Metres) < 0.01f) return 0;
        var now = Rises(area);
        int id = now.Length == 0 ? 1 : now.Max(x => x.Id) + 1;
        WriteRises(area, now.Append(r with { Id = id, Metres = Math.Clamp(r.Metres, -10f, 10f) }));
        return id;
    }

    static void WriteRises(Area area, IEnumerable<Rise> rises)
    {
        string text = string.Join(';', rises.Select(p => p.ToString()));
        if (text.Length == 0) area.Locals.Strings.Remove(HeightLocal); else area.Locals.Strings[HeightLocal] = text;
        area.Locals.Touch(HeightLocal);
        area.Walkmesh.HeightsChanged();
    }

    /// <summary>Raises (or lowers) the ground in a circle; the number to take it back with, 0 for nothing.</summary>
    public static int RaiseGround(Area area, Vector2 centre, float radius, float metres) =>
        radius > 0 ? AddRise(area, new Rise(0, true, centre.X, centre.Y, radius, 0, metres)) : 0;

    /// <summary>Raises (or lowers) the ground in a rectangle between two corners.</summary>
    public static int RaiseGround(Area area, Vector2 a, Vector2 b, float metres) =>
        AddRise(area, new Rise(0, false, Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y), metres));

    /// <summary>Levels the ground again (0: all height changes); how many went.</summary>
    public static int LevelGround(Area area, int id)
    {
        var now = Rises(area);
        var left = id == 0 ? [] : now.Where(p => p.Id != id).ToArray();
        if (left.Length != now.Length) WriteRises(area, left);
        return now.Length - left.Length;
    }

    /// <summary>Request 193: a trigger (not the whole area) here marks the ground climbable (OW_CLIMB_DC above 0).</summary>
    internal static bool ClimbMarked(Area area, Vector3 at)
    {
        foreach (var t in Triggers(area))
            if (t.Locals.Ints.GetValueOrDefault(ForkClimb.DcLocal) > 0 && t.Contains(at)) return true;
        int high = 0, low = 0;
        WorldObjects.AreaZones.Mark(area, at, ForkClimb.DcLocal, ref high, ref low);
        return high > 0;
    }

    /// <summary>What a local string marks a place with: that of the first trigger there that says, else the area's; "" when neither does.</summary>
    internal static string MarkedText(Area area, Vector3 at, string local)
    {
        foreach (var t in Triggers(area))
            if (t.Locals.Strings.GetValueOrDefault(local) is { Length: > 0 } here && t.Contains(at)) return here;
        return WorldObjects.AreaZones.Text(area, at, local) ?? area.Locals.Strings.GetValueOrDefault(local) ?? "";
    }

    static Trigger[] Triggers(Area area) => area.TriggerCache ??= area.Objects.OfType<Trigger>().ToArray();
}
