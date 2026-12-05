using System.Globalization;
using System.Numerics;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Raised and lowered water (request 421, tabletop rules: Control Water). The module has no water depth: a tile triangle is
/// either ground (walkable) or deep water (swimmable). So a patch of "N feet" is turned into that: the water surface of the
/// area is the median height of its water triangles (with no water, the lowest ground under the patch); raising by N feet
/// floods the ground under the patch that lies more than <see cref="WadeFeet"/> below the new surface (it becomes deep water:
/// swimmers swim, walkers swim or drown by <see cref="SwimmingSystem"/>), and lowering by N feet dries the water under the patch
/// when what is left over the bottom is no more than <see cref="WadeFeet"/> deep. How deep the water is, is the area's float
/// local OW_WATER_DEPTH in feet (default <see cref="DefaultDepthFeet"/>). Patches add up where they overlap. The patches are
/// the area's string local OW_WATER (so a save keeps them), the walkmesh keeps the authored flags and puts them back when a
/// patch is taken away, and tile changes that build the walkmesh again lay the patches on again.
/// What the client draws (a higher or lower water plane) is told by the notification <c>water-level</c>.
/// </summary>
public static class ForkWater
{
    public const string PatchLocal = "OW_WATER", DepthLocal = "OW_WATER_DEPTH", Notice = "water-level";
    public const float DefaultDepthFeet = 10f, WadeFeet = 4f, MaxFeet = 100f;
    const float FeetToMetres = 0.3048f;

    public readonly record struct Patch(int Id, bool Round, float X0, float Y0, float X1, float Y1, float Feet)
    {
        public bool Contains(float x, float y) => Round
            ? (x - X0) * (x - X0) + (y - Y0) * (y - Y0) <= X1 * X1
            : x >= X0 && x <= X1 && y >= Y0 && y <= Y1;

        /// <summary>The text kept: "id,c,x,y,radius,feet" (a circle) or "id,r,x0,y0,x1,y1,feet" (a rectangle), in metres and feet.</summary>
        public override string ToString()
        {
            var inv = CultureInfo.InvariantCulture;
            return Round ? string.Create(inv, $"{Id},c,{X0:0.##},{Y0:0.##},{X1:0.##},{Feet:0.##}") : string.Create(inv, $"{Id},r,{X0:0.##},{Y0:0.##},{X1:0.##},{Y1:0.##},{Feet:0.##}");
        }
    }

    /// <summary>The patches laid in an area (what cannot be read is left out).</summary>
    public static Patch[] Patches(Area area)
    {
        string text = area.Locals.Strings.GetValueOrDefault(PatchLocal) ?? "";
        if (text.Length == 0) return [];
        var inv = CultureInfo.InvariantCulture;
        var list = new List<Patch>();
        foreach (string entry in text.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            string[] f = entry.Split(',');
            bool round = f.Length == 6 && f[1] == "c";
            if (!round && !(f.Length == 7 && f[1] == "r") || !int.TryParse(f[0], out int id)) continue;
            var n = new float[5];
            bool ok = true;
            for (int i = 2; i < f.Length; i++) ok &= float.TryParse(f[i], NumberStyles.Float, inv, out n[i - 2]) && float.IsFinite(n[i - 2]);
            if (ok) list.Add(round ? new Patch(id, true, n[0], n[1], n[2], 0, n[3]) : new Patch(id, false, n[0], n[1], n[2], n[3], n[4]));
        }
        return list.ToArray();
    }

    static void Write(World w, Area area, IEnumerable<Patch> patches)
    {
        string text = string.Join(';', patches.Select(p => p.ToString()));
        if (text.Length == 0) area.Locals.Strings.Remove(PatchLocal); else area.Locals.Strings[PatchLocal] = text;
        area.Locals.Touch(PatchLocal);
        Apply(area);
        area.ResetPathfinders();
        Announce(w, area);
    }

    /// <summary>Raises (positive feet) or lowers (negative) the water in a circle; the number to take it back with, 0 when nothing was laid.</summary>
    public static int Add(World w, Area area, Vector2 centre, float radius, float feet) =>
        radius > 0 ? Add(w, area, new Patch(0, true, centre.X, centre.Y, radius, 0, feet)) : 0;

    /// <summary>The same for a rectangle between two corners.</summary>
    public static int Add(World w, Area area, Vector2 a, Vector2 b, float feet) =>
        Add(w, area, new Patch(0, false, Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y), feet));

    static int Add(World w, Area area, Patch p)
    {
        if (!w.Pnp(PnpRule.Environment) || !float.IsFinite(p.Feet) || Math.Abs(p.Feet) < 0.01f) return 0;
        var now = Patches(area);
        int id = now.Length == 0 ? 1 : now.Max(x => x.Id) + 1;
        Write(w, area, now.Append(p with { Id = id, Feet = Math.Clamp(p.Feet, -MaxFeet, MaxFeet) }));
        return id;
    }

    /// <summary>Takes a patch away (0: all of them); how many went.</summary>
    public static int Remove(World w, Area area, int id)
    {
        var now = Patches(area);
        var left = id == 0 ? [] : now.Where(p => p.Id != id).ToArray();
        if (left.Length != now.Length) Write(w, area, left);
        return now.Length - left.Length;
    }

    /// <summary>The feet the water is raised (negative: lowered) at a place, all patches added.</summary>
    public static float Level(Area area, float x, float y) => Patches(area).Where(p => p.Contains(x, y)).Sum(p => p.Feet);

    /// <summary>Lays the area's patches on its walkmesh (none: the authored flags come back). How many triangles changed.</summary>
    public static int Apply(Area area)
    {
        var patches = Patches(area);
        if (patches.Length == 0) return area.Walkmesh.Retag(null);
        float depth = area.Locals.Floats.GetValueOrDefault(DepthLocal, DefaultDepthFeet);
        if (!(depth > 0) || !float.IsFinite(depth)) depth = DefaultDepthFeet;
        // The water surface: the median height of the area's water, else the lowest ground under a patch.
        area.Walkmesh.Retag(null);
        var water = new List<float>();
        float lowest = float.MaxValue;
        foreach (var t in area.Walkmesh.Triangles)
        {
            if (t.Owner != 0) continue;
            float z = (t.A.Z + t.B.Z + t.C.Z) / 3f, x = (t.A.X + t.B.X + t.C.X) / 3f, y = (t.A.Y + t.B.Y + t.C.Y) / 3f;
            if (t.Swimmable) water.Add(z);
            else if (t.Walkable && patches.Any(p => p.Contains(x, y))) lowest = Math.Min(lowest, z);
        }
        float surface = water.Count > 0 ? water.OrderBy(z => z).ElementAt(water.Count / 2) : lowest;
        return area.Walkmesh.Retag(t =>
        {
            float x = (t.A.X + t.B.X + t.C.X) / 3f, y = (t.A.Y + t.B.Y + t.C.Y) / 3f, z = (t.A.Z + t.B.Z + t.C.Z) / 3f, feet = 0;
            foreach (var p in patches) if (p.Contains(x, y)) feet += p.Feet;
            if (feet > 0 && t.Walkable && !t.Swimmable)
                return z < surface + feet * FeetToMetres - WadeFeet * FeetToMetres
                    ? new Walkmesh.Triangle(t.A, t.B, t.C, t.Surface, false, 0, true, true) : null;
            if (feet < 0 && t.Swimmable && !t.Walkable)
                return depth + feet <= WadeFeet ? new Walkmesh.Triangle(t.A, t.B, t.C, t.Surface, true, 0, false, t.Flyable) : null;
            return null;
        });
    }

    /// <summary>
    /// The payload of <c>water-level</c>, for a client that draws the water plane: <c>patches</c> (id, round, x0 y0 x1 y1 - a circle is centre
    /// x0 y0 and radius x1, metres - and <c>feet</c>, positive higher), and <c>depth</c> (feet, what OW_WATER_DEPTH says).
    /// </summary>
    public static object Data(Area area) => new
    {
        patches = Patches(area).Select(p => (object)new { id = p.Id, round = p.Round, x0 = p.X0, y0 = p.Y0, x1 = p.X1, y1 = p.Y1, feet = p.Feet }).ToList(),
        depth = area.Locals.Floats.GetValueOrDefault(DepthLocal, DefaultDepthFeet),
    };

    /// <summary>Tells everyone in the area (or one player) the water changes.</summary>
    public static void Announce(World w, Area area, Creature? to = null) => w.Output?.Notify(Notice, area, Data(area), to);

    /// <summary>On arrival: sends the player the water changes, but only when the area has some.</summary>
    public static void SendTo(World w, Creature pc, Area area)
    {
        if (area.Locals.Strings.ContainsKey(PatchLocal)) Announce(w, area, pc);
    }
}
