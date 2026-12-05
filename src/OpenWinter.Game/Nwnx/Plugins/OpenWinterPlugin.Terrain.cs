using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.WorldObjects;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>Areas painted from terrain by a script (request 167).</summary>
public static partial class OpenWinterPlugin
{
    /// <summary>
    /// TerrainArea (push the tileset, the width and height in tiles, the painting, the tag, the name; pops the new area,
    /// invalid when it could not be made).
    /// </summary>
    [NwnxFunc("OpenWinter", "TerrainArea")]
    static void TerrainArea(NwnxCall n)
    {
        string name = n.PopString(), tag = n.PopString(), terrain = n.PopString();
        int height = n.PopInt(), width = n.PopInt();
        string tileset = n.PopString();
        n.PushObject(AreaInstancing.CreateTerrain(n.World, tileset, width, height, terrain, tag, name) is { } area ? area.Id : GameObject.InvalidId);
    }

    /// <summary>CampaignHours (pops the game hours since the campaign began; request 158).</summary>
    [NwnxFunc("OpenWinter", "CampaignHours")]
    static void CampaignHours(NwnxCall n) => n.Push((int)Math.Min(int.MaxValue, n.World.CampaignHours));

    /// <summary>PaintTerrain (push the area, then the painting; pops 1 done, 2 not an area, -1 unknown tileset, -2 unreadable painting, -3 no tiles for it).</summary>
    [NwnxFunc("OpenWinter", "PaintTerrain")]
    static void PaintTerrain(NwnxCall n)
    {
        string terrain = n.PopString();
        n.Push(n.PopObject<Area>() is { } area ? AreaInstancing.PaintTerrain(n.World, area, terrain) : 2);
    }

    /// <summary>
    /// AreaGrowth (push the area, the centre's x and y in metres, the radius to start at, the metres a day it grows by,
    /// the radius it grows to, the metres a day after that; a start radius of 0 or less takes it away; pops 1, or 2 not an area).
    /// The walkable edge (AreaBounds) then follows the calendar by itself and stops at the area's nearest side.
    /// </summary>
    [NwnxFunc("OpenWinter", "AreaGrowth")]
    static void AreaGrowthStart(NwnxCall n)
    {
        float slow = n.PopFloat(), cap = n.PopFloat(), perDay = n.PopFloat(), start = n.PopFloat(), y = n.PopFloat(), x = n.PopFloat();
        if (n.PopObject<Area>() is not { } area) { n.Push(2); return; }
        AreaGrowth.Start(n.World, area, new System.Numerics.Vector2(x, y), start, perDay, cap, slow);
        n.Push(1);
    }

    /// <summary>AreaGrowthExtend (push the area and the metres to add to the radius it grows to; pops 1, 0 when it has no growth, 2 not an area).</summary>
    [NwnxFunc("OpenWinter", "AreaGrowthExtend")]
    static void AreaGrowthExtend(NwnxCall n)
    {
        float metres = n.PopFloat();
        n.Push(n.PopObject<Area>() is not { } area ? 2 : AreaGrowth.Extend(n.World, area, metres) ? 1 : 0);
    }

    /// <summary>AreaLink (push the area, its side 0 north 1 east 2 south 3 west, the other area, its side, the offset in metres along the edge; pops 1 linked, 0 can't, 2 not an area). Request 167.</summary>
    [NwnxFunc("OpenWinter", "AreaLink")]
    static void AreaLinkCall(NwnxCall n)
    {
        float offset = n.PopFloat();
        int sideB = n.PopInt();
        var b = n.PopObject<Area>();
        int sideA = n.PopInt();
        var a = n.PopObject<Area>();
        n.Push(a == null || b == null ? 2 : AreaLinks.Link(a, sideA, b, sideB, offset) ? 1 : 0);
    }

    /// <summary>AreaUnlink (push the area, the side; pops 1 the link (and its other end) is gone, 0 there was none, 2 not an area). Request 167.</summary>
    [NwnxFunc("OpenWinter", "AreaUnlink")]
    static void AreaUnlinkCall(NwnxCall n)
    {
        int side = n.PopInt();
        n.Push(n.PopObject<Area>() is not { } area ? 2 : AreaLinks.Unlink(area, side, n.World) ? 1 : 0);
    }

    /// <summary>AreaBounds (push the area, the centre's x and y in metres, the radius; a radius of 0 or less removes it; pops 1, or 2 not an area).</summary>
    [NwnxFunc("OpenWinter", "AreaBounds")]
    static void AreaBoundsSet(NwnxCall n)
    {
        float radius = n.PopFloat(), y = n.PopFloat(), x = n.PopFloat();
        if (n.PopObject<Area>() is not { } area) { n.Push(2); return; }
        AreaBounds.Set(area, new System.Numerics.Vector2(x, y), radius);
        n.Push(1);
    }

    /// <summary>
    /// GroundPatch (push the area, the shape 0 a circle or 1 a rectangle, four numbers in metres: a circle's centre
    /// x, y, its radius and 0, or a rectangle's two corners; then the level 1 difficult, 2 very difficult, -1 a path;
    /// pops the patch's number, 0 nothing laid, -1 not an area). Saved with the area (string local OW_GROUND).
    /// </summary>
    [NwnxFunc("OpenWinter", "GroundPatch")]
    static void GroundPatch(NwnxCall n)
    {
        int level = n.PopInt();
        float d = n.PopFloat(), c = n.PopFloat(), b = n.PopFloat(), a = n.PopFloat();
        int shape = n.PopInt();
        if (n.PopObject<Area>() is not { } area) { n.Push(-1); return; }
        n.Push(shape == 0
            ? Rules.ForkTerrain.AddPatch(area, new System.Numerics.Vector2(a, b), c, level)
            : Rules.ForkTerrain.AddPatch(area, new System.Numerics.Vector2(a, b), new System.Numerics.Vector2(c, d), level));
    }

    /// <summary>
    /// RaiseGround (push the area, the shape 0 a circle or 1 a rectangle, four numbers in metres as GroundPatch has them, then the
    /// height in metres, negative to dig; pops the change's number, 0 nothing, -1 not an area; request 146). The ground there lies
    /// that much higher for walking, paths and standing; sight and cover don't change. Saved with the area (string local OW_GROUND_HEIGHT).
    /// </summary>
    [NwnxFunc("OpenWinter", "RaiseGround")]
    static void RaiseGround(NwnxCall n)
    {
        float metres = n.PopFloat(), d = n.PopFloat(), c = n.PopFloat(), b = n.PopFloat(), a = n.PopFloat();
        int shape = n.PopInt();
        if (n.PopObject<Area>() is not { } area) { n.Push(-1); return; }
        int made = shape == 0
            ? Rules.ForkTerrain.RaiseGround(area, new System.Numerics.Vector2(a, b), c, metres)
            : Rules.ForkTerrain.RaiseGround(area, new System.Numerics.Vector2(a, b), new System.Numerics.Vector2(c, d), metres);
        if (made != 0) Rules.ForkHeight.Announce(n.World, area);   // request 399
        n.Push(made);
    }

    /// <summary>LevelGround (push the area and a change's number, 0 for all; pops how many went, -1 not an area).</summary>
    [NwnxFunc("OpenWinter", "LevelGround")]
    static void LevelGround(NwnxCall n)
    {
        int id = n.PopInt();
        if (n.PopObject<Area>() is not { } area) { n.Push(-1); return; }
        int went = Rules.ForkTerrain.LevelGround(area, id);
        if (went != 0) Rules.ForkHeight.Announce(n.World, area);
        n.Push(went);
    }

    /// <summary>GroundPatchRemove (push the area and a patch's number, 0 for all; pops how many went, -1 not an area).</summary>
    [NwnxFunc("OpenWinter", "GroundPatchRemove")]
    static void GroundPatchRemove(NwnxCall n)
    {
        int id = n.PopInt();
        if (n.PopObject<Area>() is not { } area) { n.Push(-1); return; }
        n.Push(Rules.ForkTerrain.RemovePatch(area, id));
    }

    /// <summary>
    /// HeightPatch (push the area, the shape 0 a circle or 1 a rectangle, four numbers in metres as GroundPatch takes them, then the
    /// rise in metres, negative to dig; pops the patch's number, 0 nothing laid, -1 not an area). Saved with the area (string
    /// local OW_HEIGHTS). Request 146.
    /// </summary>
    [NwnxFunc("OpenWinter", "HeightPatch")]
    static void HeightPatch(NwnxCall n)
    {
        float rise = n.PopFloat(), d = n.PopFloat(), c = n.PopFloat(), b = n.PopFloat(), a = n.PopFloat();
        int shape = n.PopInt();
        if (n.PopObject<Area>() is not { } area) { n.Push(-1); return; }
        int made = shape == 0
            ? Rules.ForkHeight.Add(area, new System.Numerics.Vector2(a, b), c, rise)
            : Rules.ForkHeight.Add(area, new System.Numerics.Vector2(a, b), new System.Numerics.Vector2(c, d), rise);
        if (made != 0) Rules.ForkHeight.Announce(n.World, area);   // request 399: the players see the new ground
        n.Push(made);
    }

    /// <summary>HeightPatchRemove (push the area and a patch's number, 0 for all; pops how many went, -1 not an area).</summary>
    [NwnxFunc("OpenWinter", "HeightPatchRemove")]
    static void HeightPatchRemove(NwnxCall n)
    {
        int id = n.PopInt();
        if (n.PopObject<Area>() is not { } area) { n.Push(-1); return; }
        int went = Rules.ForkHeight.Remove(area, id);
        if (went != 0) Rules.ForkHeight.Announce(n.World, area);
        n.Push(went);
    }

    /// <summary>
    /// WaterLevel (push the area, the shape 0 a circle or 1 a rectangle, four numbers in metres as GroundPatch takes them, then the feet
    /// the water rises, negative to sink; pops the change's number to take it away with, 0 nothing (no depth, or classic rules), -1 not an
    /// area; request 421, Control Water). Ground the new surface covers more than 4 feet deep turns to deep water, water that is left
    /// no more than 4 feet deep turns to ground; OW_WATER_DEPTH on the area is how deep its water is (feet, 10 when not set).
    /// Saved with the area (string local OW_WATER); the clients are sent the notification water-level.
    /// </summary>
    [NwnxFunc("OpenWinter", "WaterLevel")]
    static void WaterLevel(NwnxCall n)
    {
        float feet = n.PopFloat(), d = n.PopFloat(), c = n.PopFloat(), b = n.PopFloat(), a = n.PopFloat();
        int shape = n.PopInt();
        if (n.PopObject<Area>() is not { } area) { n.Push(-1); return; }
        n.Push(shape == 0
            ? Rules.ForkWater.Add(n.World, area, new System.Numerics.Vector2(a, b), c, feet)
            : Rules.ForkWater.Add(n.World, area, new System.Numerics.Vector2(a, b), new System.Numerics.Vector2(c, d), feet));
    }

    /// <summary>WaterLevelRevert (push the area and a change's number, 0 for all; pops how many went, -1 not an area). The water goes back as it was.</summary>
    [NwnxFunc("OpenWinter", "WaterLevelRevert")]
    static void WaterLevelRevert(NwnxCall n)
    {
        int id = n.PopInt();
        n.Push(n.PopObject<Area>() is { } area ? Rules.ForkWater.Remove(n.World, area, id) : -1);
    }

    /// <summary>WaterLevelAt (push the area, then x and y in metres; pops how many feet the water there is raised, negative lowered, all changes added; 0 for none).</summary>
    [NwnxFunc("OpenWinter", "WaterLevelAt")]
    static void WaterLevelAt(NwnxCall n)
    {
        float y = n.PopFloat(), x = n.PopFloat();
        n.Push(n.PopObject<Area>() is { } area ? Rules.ForkWater.Level(area, x, y) : 0f);
    }

    /// <summary>
    /// TerrainIllusion (push the area, then the painting as PaintTerrain takes it; pops the illusion's number, 2 not an area, -1 unknown
    /// tileset, -2 unreadable painting, -3 no tiles for it, -4 classic rules; request 421). Players in the area who have not seen through
    /// it are drawn the painted ground; the walkmesh, the rules and everyone's real position stay on the real ground. Not saved.
    /// </summary>
    [NwnxFunc("OpenWinter", "TerrainIllusion")]
    static void TerrainIllusion(NwnxCall n)
    {
        string terrain = n.PopString();
        n.Push(n.PopObject<Area>() is { } area ? Rules.ForkTerrainIllusion.Create(n.World, area, terrain) : 2);
    }

    /// <summary>TerrainIllusionDisbelieve (push the area, the illusion's number, then the creature; pops 1 it sees the real ground now, 2 it already did, -1 no such illusion, -2 not a creature, 3 not an area).</summary>
    [NwnxFunc("OpenWinter", "TerrainIllusionDisbelieve")]
    static void TerrainIllusionDisbelieve(NwnxCall n)
    {
        var who = n.PopObject<Creature>();
        int id = n.PopInt();
        var area = n.PopObject<Area>();
        n.Push(area == null ? 3 : who == null ? -2 : Rules.ForkTerrainIllusion.Disbelieve(n.World, area, id, who));
    }

    /// <summary>TerrainIllusionSees (push the area, the illusion's number, then the creature; pops 1 it sees the illusion, 2 it sees the real ground, -1 no such illusion, -2 not a creature, 3 not an area).</summary>
    [NwnxFunc("OpenWinter", "TerrainIllusionSees")]
    static void TerrainIllusionSees(NwnxCall n)
    {
        var who = n.PopObject<Creature>();
        int id = n.PopInt();
        var area = n.PopObject<Area>();
        n.Push(area == null ? 3 : who == null ? -2 : Rules.ForkTerrainIllusion.Sees(area, id, who));
    }

    /// <summary>TerrainIllusionEnd (push the area and the illusion's number, 0 for all; pops how many ended, -1 not an area). Players who saw it are drawn the real ground.</summary>
    [NwnxFunc("OpenWinter", "TerrainIllusionEnd")]
    static void TerrainIllusionEnd(NwnxCall n)
    {
        int id = n.PopInt();
        n.Push(n.PopObject<Area>() is { } area ? Rules.ForkTerrainIllusion.End(n.World, area, id) : -1);
    }

    /// <summary>GroundRise (push the area, then x and y in metres; pops how far the ground there is raised over the walkmesh, negative lowered; 0 under classic rules or for no area).</summary>
    [NwnxFunc("OpenWinter", "GroundRise")]
    static void GroundRise(NwnxCall n)
    {
        float y = n.PopFloat(), x = n.PopFloat();
        n.Push(n.PopObject<Area>() is { } area ? Rules.ForkHeight.Offset(n.World, area, new System.Numerics.Vector3(x, y, 0)) : 0f);
    }

    /// <summary>
    /// TerrainOf (push an object; pops the name of the kind of land where it is, as <see cref="Rules.Terrain"/> spells it:
    /// "Forest", "Frozen"..., and "" for none, under classic rules, or for no object; an area answers for itself, leaving
    /// its triggers out; request 124).
    /// </summary>
    [NwnxFunc("OpenWinter", "TerrainOf")]
    static void TerrainOf(NwnxCall n)
    {
        var o = n.PopObject<GameObject>();
        var area = o as Area ?? o?.Area;
        n.Push(area == null ? "" : Name(Rules.ForkTerrain.Of(n.World, area, o is Area ? new System.Numerics.Vector3(float.MinValue) : o!.Position)));
    }

    /// <summary>TerrainAt (push the area, then x and y in metres; pops the name as TerrainOf does).</summary>
    [NwnxFunc("OpenWinter", "TerrainAt")]
    static void TerrainAt(NwnxCall n)
    {
        float y = n.PopFloat(), x = n.PopFloat();
        n.Push(n.PopObject<Area>() is { } area ? Name(Rules.ForkTerrain.Of(n.World, area, new System.Numerics.Vector3(x, y, 0))) : "");
    }

    static string Name(Rules.Terrain t) => t == Rules.Terrain.None ? "" : t.ToString();

    /// <summary>CeilingHeight (push an area; pops how far over the floor its ceiling is, in metres; request 58).</summary>
    [NwnxFunc("OpenWinter", "CeilingHeight")]
    static void CeilingHeight(NwnxCall n) => n.Push(Rules.CreatureRules.CeilingMetres(n.World, n.PopObject<Area>()));
}
