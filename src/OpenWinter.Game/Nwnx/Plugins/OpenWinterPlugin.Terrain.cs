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

    /// <summary>GroundPatchRemove (push the area and a patch's number, 0 for all; pops how many went, -1 not an area).</summary>
    [NwnxFunc("OpenWinter", "GroundPatchRemove")]
    static void GroundPatchRemove(NwnxCall n)
    {
        int id = n.PopInt();
        if (n.PopObject<Area>() is not { } area) { n.Push(-1); return; }
        n.Push(Rules.ForkTerrain.RemovePatch(area, id));
    }
}
