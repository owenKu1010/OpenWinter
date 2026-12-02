using System.Numerics;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Society;

namespace OpenWinter.Game.Rules;

/// <summary>
/// What stops a detection spell (PHB 3.5 detect magic, detect evil, detect undead and the like: "1 foot of stone,
/// 1 inch of common metal, a thin sheet of lead, or 3 feet of wood or dirt blocks it"). The spell passes a wall
/// thinner than that and an ordinary door; it stops at solid rock, a thick wall, or whatever the module marks.
/// The classic rules keep plain line of sight.
///
/// The area's walls: the length of the line that runs through ground nobody can walk on, between the first and the
/// last thing that blocks sight, against the thickness that stops the spell — the area's float OW_DETECT_THICK, else
/// the module's, else fork_detect.2da (Tileset, Thickness in metres) for the area's tileset, else 0.3 (a foot of
/// stone). 0 makes every wall stop it (lead-lined), a large number none.
/// A door or placeable in the way: OW_DETECT_BLOCK on it, 1 stops the spell, 2 never does; unset, a closed door stops
/// it when its doortypes.2da / genericdoors.2da row says ForkDetectBlock 1 (a metal door), and a placeable doesn't.
/// ponytail: thickness is measured on the walkmesh, not from the tile models, so a pit or water between two walls
/// counts as wall; give the area OW_DETECT_THICK where that matters.
/// </summary>
public static class ForkDetection
{
    public const string LocalThickness = "OW_DETECT_THICK", LocalBlock = "OW_DETECT_BLOCK";
    public const string Table = "fork_detect", DoorColumn = "ForkDetectBlock";
    public const float StoneFoot = 0.3f;
    const float Step = 0.1f;

    /// <summary>Whether a detection spell cast at one object fails to reach the other.</summary>
    public static bool Blocked(World w, GameObject a, GameObject b)
    {
        if (a.Area == null || a.Area != b.Area) return true;
        if (a == b) return false;
        return Blocked(w, a.Area, a.Position, b.Position, Margin(a), Margin(b));
    }

    static float Margin(GameObject o) => o is Placeable or Door ? 1.5f : 0.3f;

    /// <summary>Whether a detection spell is stopped between two points of an area.</summary>
    public static bool Blocked(World w, Area area, Vector3 from, Vector3 to, float marginFrom = 0.3f, float marginTo = 0.3f)
    {
        if (!Combat.ForkClassRules.Pnp(w)) return !LineOfSight.Clear(w, area, from, to, marginFrom, marginTo);
        var hits = LineOfSight.Barriers(w, area, from, to, marginFrom, marginTo, o => Flag(w, o) == 1);
        if (hits.Count == 0) return false;
        var walls = new List<float>();
        foreach (var (at, owner) in hits)
        {
            if (owner == 0) { walls.Add(at); continue; }
            if (w.Get(owner) is { } o && Flag(w, o) == 1) return true;
        }
        if (walls.Count == 0) return false;
        float need = Thickness(w, area);
        if (need <= 0) return true;

        // The solid part of the way from the first wall face to the last.
        var d = to - from;
        float len = d.Length();
        var dir = d / len;
        float solid = 0;
        for (float at = walls[0]; at <= walls[^1]; at += Step)
        {
            var p = from + dir * at;
            if (area.Walkmesh.GroundHeight(p.X, p.Y, p.Z, 3f, tilesOnly: true) == null) solid += Step;
        }
        // A rise in walkable ground (a hill) hides nothing from the walkmesh's point of view: measure in and out.
        if (solid == 0)
            for (int i = 0; i + 1 < walls.Count; i += 2) solid += walls[i + 1] - walls[i];
        return solid >= need;
    }

    /// <summary>What the object says about stopping detection: 1 stops, 2 never, 0 as the engine has it.</summary>
    static int Flag(World w, GameObject o)
    {
        int flag = o.Locals.Ints.GetValueOrDefault(LocalBlock);
        if (flag != 0) return flag == 1 ? 1 : 2;
        if (o is Door door)
        {
            bool typed = door.Appearance > 0;
            return w.Resources.TwoDA(typed ? "doortypes" : "genericdoors").GetInt(typed ? door.Appearance : door.GenericType, DoorColumn, 0) == 1 ? 1 : 0;
        }
        return 0;
    }

    /// <summary>How much wall (metres) stops detection in the area.</summary>
    public static float Thickness(World w, Area area)
    {
        if (area.Locals.Floats.TryGetValue(LocalThickness, out float own)) return own;
        if (w.Module.Locals.Floats.TryGetValue(LocalThickness, out float all)) return all;
        var t = w.Resources.TwoDA(Table);
        for (int r = 0; r < t.RowCount; r++)
            if (t.Get(r, "Tileset").Equals(area.Tileset, StringComparison.OrdinalIgnoreCase) && area.Tileset.Length > 0) return t.GetFloat(r, "Thickness", StoneFoot);
        return StoneFoot;
    }
}
