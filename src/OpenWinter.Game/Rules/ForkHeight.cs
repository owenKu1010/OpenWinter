using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Raised and lowered ground (request 146, tabletop rules; the module local OW_RULES_CLASSIC turns it off). The walkmesh is
/// never changed: a place only carries a height offset in metres on top of it, from a trigger's float local OW_HEIGHT or from
/// patches a script lays down (the area's string local OW_HEIGHTS, so a save keeps them). Positive is a mound or wall of earth,
/// negative a trench or pit. The last patch laid that contains a place wins over earlier ones, and any patch over a trigger.
///
/// What it feeds: a creature's eyes (and so where its sight lines start and end) sit at its ground height plus the offset; a sight
/// line is stopped by ground that rises above it (<see cref="Block"/>, used by <see cref="Society.LineOfSight"/>, so cover,
/// detection and spell targeting see it); and low ground gives cover (<see cref="Cover"/>). Creatures are not moved up or down
/// (the server keeps their z on the walkmesh); drawing the ground and lifting the models is for the client.
/// </summary>
public static class ForkHeight
{
    public const string TriggerLocal = "OW_HEIGHT", PatchLocal = "OW_HEIGHTS";
    /// <summary>How far above (or below) the lower of two bodies ground must stand to count as cover (half a Medium creature).</summary>
    public const float CoverRise = 0.75f;
    const float Sample = 0.5f, MaxRise = 50f;

    public readonly record struct Patch(int Id, bool Round, float X0, float Y0, float X1, float Y1, float Rise)
    {
        public bool Contains(Vector3 at) => Round
            ? (at.X - X0) * (at.X - X0) + (at.Y - Y0) * (at.Y - Y0) <= X1 * X1
            : at.X >= X0 && at.X <= X1 && at.Y >= Y0 && at.Y <= Y1;

        /// <summary>The text kept: "id,c,x,y,radius,rise" (a circle) or "id,r,x0,y0,x1,y1,rise" (a rectangle), in metres.</summary>
        public override string ToString()
        {
            var inv = CultureInfo.InvariantCulture;
            return Round ? string.Create(inv, $"{Id},c,{X0:0.##},{Y0:0.##},{X1:0.##},{Rise:0.##}") : string.Create(inv, $"{Id},r,{X0:0.##},{Y0:0.##},{X1:0.##},{Y1:0.##},{Rise:0.##}");
        }
    }


    /// <summary>The notification kind (request 399): the ground heights the client draws.</summary>
    public const string Notice = "ground-heights";

    /// <summary>
    /// The payload of <c>ground-heights</c>, in metres: <c>patches</c> (OW_HEIGHTS: id, round, x0 y0 x1 y1 - a circle is centre x0 y0 and radius x1 - and rise),
    /// <c>triggers</c> (trigger locals OW_HEIGHT: id, rise, polygon points) and <c>ground</c> (OW_GROUND_HEIGHT, the heights that
    /// really move the walkmesh and creatures' z, so the client draws them without lifting models again).
    /// </summary>
    public static object Data(Area area) => new
    {
        patches = Patches(area).Select(p => (object)new { id = p.Id, round = p.Round, x0 = p.X0, y0 = p.Y0, x1 = p.X1, y1 = p.Y1, rise = p.Rise }).ToList(),
        triggers = (area.TriggerCache ??= area.Objects.OfType<Trigger>().ToArray())
            .Where(t => t.Locals.Floats.TryGetValue(TriggerLocal, out float r) && float.IsFinite(r) && r != 0)
            .Select(t => (object)new { id = t.Id, rise = t.Locals.Floats[TriggerLocal], points = t.Geometry.Select(v => new[] { v.X, v.Y, v.Z }).ToList() }).ToList(),
        ground = ForkTerrain.Rises(area).Select(p => (object)new { id = p.Id, round = p.Round, x0 = p.X0, y0 = p.Y0, x1 = p.X1, y1 = p.Y1, rise = p.Metres }).ToList(),
    };

    /// <summary>Tells everyone in the area (or one player) the ground heights; nothing under classic rules.</summary>
    public static void Announce(World w, Area area, Creature? to = null)
    {
        if (!w.Pnp(PnpRule.Environment) || w.Output is not { } output) return;
        output.Notify(Notice, area, Data(area), to);
    }

    /// <summary>On arrival: sends the player the heights, but only when the area has some.</summary>
    public static void SendTo(World w, Creature pc, Area area)
    {
        if (!w.Pnp(PnpRule.Environment)) return;
        string ground = area.Locals.Strings.GetValueOrDefault(ForkTerrain.HeightLocal) ?? "";
        if (ground.Length == 0 && !Marked(area)) return;
        Announce(w, area, pc);
    }

    /// <summary>A local was set or deleted: tells the area's players when it is one of the height locals.</summary>
    public static void LocalChanged(World w, GameObject? on, string name)
    {
        Area? area = on switch { Area a => a, Trigger t => t.Area, _ => null };
        if (area == null) return;
        if (on is Area ? name is PatchLocal or ForkTerrain.HeightLocal : name == TriggerLocal) Announce(w, area);
    }

    static readonly ConditionalWeakTable<Area, Tuple<string, Patch[]>> Cache = new();

    /// <summary>The patches laid in an area (what cannot be read is left out).</summary>
    public static Patch[] Patches(Area area)
    {
        string text = area.Locals.Strings.GetValueOrDefault(PatchLocal) ?? "";
        if (text.Length == 0) return [];
        if (Cache.TryGetValue(area, out var had) && ReferenceEquals(had.Item1, text)) return had.Item2;
        var inv = CultureInfo.InvariantCulture;
        var list = new List<Patch>();
        foreach (string entry in text.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            string[] f = entry.Split(',');
            bool round = f.Length == 6 && f[1] == "c";
            if (!round && !(f.Length == 7 && f[1] == "r")) continue;
            if (!int.TryParse(f[0], out int id)) continue;
            var n = new float[5];
            bool ok = true;
            for (int i = 2; i < f.Length; i++) ok &= float.TryParse(f[i], NumberStyles.Float, inv, out n[i - 2]) && float.IsFinite(n[i - 2]);
            if (!ok) continue;
            list.Add(round ? new Patch(id, true, n[0], n[1], n[2], 0, n[3]) : new Patch(id, false, n[0], n[1], n[2], n[3], n[4]));
        }
        var patches = list.ToArray();
        Cache.AddOrUpdate(area, Tuple.Create(text, patches));
        return patches;
    }

    static void Write(Area area, IEnumerable<Patch> patches)
    {
        string text = string.Join(';', patches.Select(p => p.ToString()));
        if (text.Length == 0) area.Locals.Strings.Remove(PatchLocal); else area.Locals.Strings[PatchLocal] = text;
        area.Locals.Touch(PatchLocal);
    }

    /// <summary>Raises (or with a negative rise lowers) a round patch; the number to take it away with, 0 when nothing was laid (radius 0 or less, rise 0).</summary>
    public static int Add(Area area, Vector2 centre, float radius, float rise) =>
        radius > 0 ? Add(area, new Patch(0, true, centre.X, centre.Y, radius, 0, rise)) : 0;

    /// <summary>The same for a rectangle between two corners.</summary>
    public static int Add(Area area, Vector2 a, Vector2 b, float rise) =>
        Add(area, new Patch(0, false, Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y), rise));

    static int Add(Area area, Patch p)
    {
        if (!float.IsFinite(p.Rise) || Math.Abs(p.Rise) < 0.01f) return 0;
        var now = Patches(area);
        int id = now.Length == 0 ? 1 : now.Max(x => x.Id) + 1;
        Write(area, now.Append(p with { Id = id, Rise = Math.Clamp(p.Rise, -MaxRise, MaxRise) }));
        return id;
    }

    /// <summary>Takes a patch away (0: all of them); how many went.</summary>
    public static int Remove(Area area, int id)
    {
        var now = Patches(area);
        var left = id == 0 ? [] : now.Where(p => p.Id != id).ToArray();
        if (left.Length != now.Length) Write(area, left);
        return now.Length - left.Length;
    }

    /// <summary>Whether the area has any marked height at all (a quick way out for the common case).</summary>
    static bool Marked(Area area) =>
        area.Locals.Strings.ContainsKey(PatchLocal) || area.Locals.Strings.ContainsKey(ForkTerrain.HeightLocal) || (area.TriggerCache ??= area.Objects.OfType<Trigger>().ToArray()).Any(t => t.Locals.Floats.ContainsKey(TriggerLocal));

    /// <summary>How far the ground at a place is raised (negative: lowered) over the walkmesh, in metres. 0 under classic rules.</summary>
    public static float Offset(World w, Area area, Vector3 at)
    {
        if (!w.Pnp(PnpRule.Environment)) return 0;
        float here = 0;
        foreach (var t in area.TriggerCache ??= area.Objects.OfType<Trigger>().ToArray())
            if (t.Locals.Floats.TryGetValue(TriggerLocal, out float rise) && float.IsFinite(rise) && t.Contains(at)) here = rise;
        foreach (var p in Patches(area))
            if (p.Contains(at)) here = p.Rise;
        return here;
    }

    /// <summary>How far ground that really moves the walkmesh (OW_GROUND_HEIGHT, <see cref="ForkTerrain"/>) lies over its geometry at a place: creatures standing there already have it in their z.</summary>
    static float Moved(Area area, Vector3 at) => ForkTerrain.HeightChange(area, at.X, at.Y);

    /// <summary>
    /// The distance along a sight line (metres, from <paramref name="from"/>) where ground rises above it, or null when none does.
    /// <paramref name="lineFrom"/> and <paramref name="lineTo"/> are the heights of the line at the two ends (the eyes, with
    /// their offsets); the walkmesh's own ground is taken as a straight slope between the two feet, and the offsets are added to that.
    /// </summary>
    public static float? Block(World w, Area area, Vector3 from, Vector3 to, float marginFrom, float marginTo, float lineFrom, float lineTo)
    {
        if (!w.Pnp(PnpRule.Environment) || !Marked(area)) return null;
        float len = Vector3.Distance(from, to);
        int steps = Math.Max(2, (int)MathF.Ceiling(len / Sample));
        // The geometry under the two feet (raised ground that moves the walkmesh is already in the feet's z): ground between rises from there.
        float baseFrom = from.Z - Moved(area, from), baseTo = to.Z - Moved(area, to);
        for (int i = 1; i < steps; i++)
        {
            float t = (float)i / steps, dist = t * len;
            if (dist < marginFrom || dist > len - marginTo) continue;
            var at = Vector3.Lerp(from, to, t);
            float rise = Offset(w, area, at) + Moved(area, at);
            if (rise > 0 && lineFrom + (lineTo - lineFrom) * t < baseFrom + (baseTo - baseFrom) * t + rise) return dist;
        }
        return null;
    }

    /// <summary>
    /// Cover the lie of the ground gives the target against this shooter (none, or <see cref="Combat.ForkCover.Degree.Cover"/>):
    /// the target stands in a trench or pit at least <see cref="CoverRise"/> deep and the shooter isn't down in it; or a mound lies
    /// between them whose top is at least <see cref="CoverRise"/> over both bodies' feet but still below the line of sight
    /// (a mound above the line stops it altogether, which <see cref="Society.LineOfSight"/> sees).
    /// </summary>
    public static Combat.ForkCover.Degree Cover(World w, Creature attacker, GameObject target) =>
        attacker.Area is { } area ? Cover(w, area, attacker.Position, target) : Combat.ForkCover.Degree.None;

    /// <summary>The same from a point on the ground (where a spell bursts, PHB p.151 "Cover and Reflex Saves").</summary>
    public static Combat.ForkCover.Degree Cover(World w, Area area, Vector3 from, GameObject target)
    {
        if (area != target.Area || !w.Pnp(PnpRule.Environment) || !Marked(area)) return Combat.ForkCover.Degree.None;
        var to = target.Position;
        // How far each stands above or below the geometry: marked ground, and ground that really moved (a trench dug with OW_RaiseGround is in the feet already).
        float movedA = Moved(area, from), movedT = Moved(area, to);
        float offA = Offset(w, area, from) + movedA, offT = Offset(w, area, to) + movedT;
        if (offT <= -CoverRise && offA > offT + CoverRise / 2) return Combat.ForkCover.Degree.Cover;
        float len = Vector3.Distance(from, to);
        int steps = Math.Max(2, (int)MathF.Ceiling(len / Sample));
        float baseFrom = from.Z - movedA, baseTo = to.Z - movedT;
        float feet = Math.Max(baseFrom + offA, baseTo + offT);
        for (int i = 1; i < steps; i++)
        {
            float t = (float)i / steps;
            var at = Vector3.Lerp(from, to, t);
            float rise = Offset(w, area, at) + Moved(area, at);
            if (rise > 0 && baseFrom + (baseTo - baseFrom) * t + rise - feet >= CoverRise) return Combat.ForkCover.Degree.Cover;
        }
        return Combat.ForkCover.Degree.None;
    }
}
