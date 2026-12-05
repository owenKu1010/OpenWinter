using System.Numerics;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.WorldObjects;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>Zones inside an area (request 430): see <see cref="AreaZones"/>.</summary>
public static partial class OpenWinterPlugin
{
    /// <summary>ZoneCreate (push the area, the centre's x and y in metres, the radius, the tag; pops the zone's number, 0 when none was made, -1 not an area).</summary>
    [NwnxFunc("OpenWinter", "ZoneCreate")]
    static void ZoneCreate(NwnxCall n)
    {
        string tag = n.PopString();
        float radius = n.PopFloat(), y = n.PopFloat(), x = n.PopFloat();
        n.Push(n.PopObject<Area>() is { } area ? AreaZones.Create(n.World, area, new Vector2(x, y), radius, tag) : -1);
    }

    /// <summary>ZoneRemove (push the area and the zone; pops 1, 0 no such zone, 2 not an area).</summary>
    [NwnxFunc("OpenWinter", "ZoneRemove")]
    static void ZoneRemove(NwnxCall n)
    {
        int id = n.PopInt();
        n.Push(n.PopObject<Area>() is not { } area ? 2 : AreaZones.Remove(n.World, area, id) ? 1 : 0);
    }

    /// <summary>ZoneRadius (push the area, the zone and the radius in metres; any growth stops; pops 1, 0 no such zone, 2 not an area).</summary>
    [NwnxFunc("OpenWinter", "ZoneRadius")]
    static void ZoneRadius(NwnxCall n)
    {
        float radius = n.PopFloat();
        int id = n.PopInt();
        n.Push(n.PopObject<Area>() is not { } area ? 2 : AreaZones.SetRadius(n.World, area, id, radius) ? 1 : 0);
    }

    /// <summary>ZoneGrowth (push the area, the zone, the radius to start at, the metres a day, the radius it grows to, the metres a day after that; a start of 0 or less ends growth; pops 1, 0 no such zone, 2 not an area).</summary>
    [NwnxFunc("OpenWinter", "ZoneGrowth")]
    static void ZoneGrowth(NwnxCall n)
    {
        float slow = n.PopFloat(), cap = n.PopFloat(), perDay = n.PopFloat(), from = n.PopFloat();
        int id = n.PopInt();
        n.Push(n.PopObject<Area>() is not { } area ? 2 : AreaZones.StartGrowth(n.World, area, id, from, perDay, cap, slow) ? 1 : 0);
    }

    /// <summary>ZoneGrowthExtend (push the area, the zone and the metres to add to what it grows to; pops 1, 0 no such zone or it doesn't grow, 2 not an area).</summary>
    [NwnxFunc("OpenWinter", "ZoneGrowthExtend")]
    static void ZoneGrowthExtend(NwnxCall n)
    {
        float metres = n.PopFloat();
        int id = n.PopInt();
        n.Push(n.PopObject<Area>() is not { } area ? 2 : AreaZones.ExtendGrowth(n.World, area, id, metres) ? 1 : 0);
    }

    /// <summary>ZoneOpen (push the area, the zone and 1 to let anybody cross its edge, 0 to close it again; pops 1, 0 no such zone, 2 not an area).</summary>
    [NwnxFunc("OpenWinter", "ZoneOpen")]
    static void ZoneOpen(NwnxCall n)
    {
        bool open = n.PopInt() != 0;
        int id = n.PopInt();
        n.Push(n.PopObject<Area>() is not { } area ? 2 : AreaZones.SetOpen(n.World, area, id, open) ? 1 : 0);
    }

    /// <summary>ZoneOf (push the object; pops the number of the zone it stands in, 0 for none; the smallest when zones lie inside each other).</summary>
    [NwnxFunc("OpenWinter", "ZoneOf")]
    static void ZoneOf(NwnxCall n) => n.Push(n.PopObject() is { } o ? AreaZones.Of(o) : 0);

    /// <summary>ZoneAt (push the area, then x and y in metres; pops the number of the zone there, 0 for none).</summary>
    [NwnxFunc("OpenWinter", "ZoneAt")]
    static void ZoneAt(NwnxCall n)
    {
        float y = n.PopFloat(), x = n.PopFloat();
        n.Push(n.PopObject<Area>() is { } area ? AreaZones.At(area, x, y) : 0);
    }

    /// <summary>ZoneFind (push the area, the tag - empty for any - and which of those, from 0; pops the zone's number, 0 for none).</summary>
    [NwnxFunc("OpenWinter", "ZoneFind")]
    static void ZoneFind(NwnxCall n)
    {
        int index = n.PopInt();
        string tag = n.PopString();
        n.Push(n.PopObject<Area>() is { } area ? AreaZones.Named(area, tag, index) : 0);
    }

    /// <summary>
    /// ZoneInfo (push the area, the zone and what: radius, x, y, cap, rate, open, growing, or count for how many zones the area has; pops a float,
    /// -1 for no such zone or thing). The radius is what it is now, rate the metres a day it grows by now.
    /// </summary>
    [NwnxFunc("OpenWinter", "ZoneInfo")]
    static void ZoneInfo(NwnxCall n)
    {
        string what = n.PopString().ToLowerInvariant();
        int id = n.PopInt();
        if (n.PopObject<Area>() is not { } area) { n.Push(-1f); return; }
        if (what == "count") { n.Push((float)AreaZones.Zones(area).Length); return; }
        if (AreaZones.Find(area, id) is not { } z) { n.Push(-1f); return; }
        n.Push(what switch
        {
            "radius" => z.Radius, "x" => z.X, "y" => z.Y, "cap" => z.Growing ? z.Cap : z.Radius,
            "rate" => z.Growing ? (z.Radius < z.Cap ? z.Rate : z.Slow) : 0f, "open" => z.Open ? 1f : 0f, "growing" => z.Growing ? 1f : 0f,
            _ => -1f,
        });
    }

    /// <summary>ZoneSetInt (push the area, the zone, the name, the value; pops 1, 0 no such zone, 2 not an area). The zone's own variable: the rules read OW_NO_AIR, OW_COLD, OW_HEAT, OW_DIFFICULT and the like inside it as they read a trigger's.</summary>
    [NwnxFunc("OpenWinter", "ZoneSetInt")]
    static void ZoneSetInt(NwnxCall n)
    {
        int value = n.PopInt();
        string name = n.PopString();
        int id = n.PopInt();
        if (n.PopObject<Area>() is not { } area) { n.Push(2); return; }
        if (AreaZones.Find(area, id) == null) { n.Push(0); return; }
        AreaZones.SetInt(area, id, name, value);
        AreaZones.Changed(n.World, area);
        n.Push(1);
    }

    /// <summary>ZoneSetFloat (as ZoneSetInt, with a float).</summary>
    [NwnxFunc("OpenWinter", "ZoneSetFloat")]
    static void ZoneSetFloat(NwnxCall n)
    {
        float value = n.PopFloat();
        string name = n.PopString();
        int id = n.PopInt();
        if (n.PopObject<Area>() is not { } area) { n.Push(2); return; }
        if (AreaZones.Find(area, id) == null) { n.Push(0); return; }
        AreaZones.SetFloat(area, id, name, value);
        AreaZones.Changed(n.World, area);
        n.Push(1);
    }

    /// <summary>ZoneSetString (as ZoneSetInt, with a string; OW_TERRAIN is the kind of land inside).</summary>
    [NwnxFunc("OpenWinter", "ZoneSetString")]
    static void ZoneSetString(NwnxCall n)
    {
        string value = n.PopString();
        string name = n.PopString();
        int id = n.PopInt();
        if (n.PopObject<Area>() is not { } area) { n.Push(2); return; }
        if (AreaZones.Find(area, id) == null) { n.Push(0); return; }
        AreaZones.SetString(area, id, name, value);
        AreaZones.Changed(n.World, area);
        n.Push(1);
    }

    /// <summary>ZoneGetInt (push the area, the zone, the name; pops the value, 0 when there is none).</summary>
    [NwnxFunc("OpenWinter", "ZoneGetInt")]
    static void ZoneGetInt(NwnxCall n)
    {
        string name = n.PopString();
        int id = n.PopInt();
        n.Push(n.PopObject<Area>() is { } area ? AreaZones.GetInt(area, id, name) : 0);
    }

    /// <summary>ZoneGetFloat (as ZoneGetInt).</summary>
    [NwnxFunc("OpenWinter", "ZoneGetFloat")]
    static void ZoneGetFloat(NwnxCall n)
    {
        string name = n.PopString();
        int id = n.PopInt();
        n.Push(n.PopObject<Area>() is { } area ? AreaZones.GetFloat(area, id, name) : 0f);
    }

    /// <summary>ZoneGetString (as ZoneGetInt).</summary>
    [NwnxFunc("OpenWinter", "ZoneGetString")]
    static void ZoneGetString(NwnxCall n)
    {
        string name = n.PopString();
        int id = n.PopInt();
        n.Push(n.PopObject<Area>() is { } area ? AreaZones.GetString(area, id, name) : "");
    }
}
