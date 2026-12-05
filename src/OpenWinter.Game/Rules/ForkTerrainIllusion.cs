using System.Runtime.CompilerServices;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting.Functions;
using OpenWinter.Game.WorldObjects;
using OpenWinter.Net;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Terrain illusions (request 421, tabletop rules: Hallucinatory Terrain, Mirage Arcana, Programmed Image on the land). The
/// area itself, its walkmesh and every rule keep the real ground; only what a player is sent to draw changes. An illusion holds the
/// tiles a painting would make (the same painting <see cref="AreaInstancing.PaintTerrain"/> takes) and the creatures that have
/// seen through it. A player is sent the false tiles when he arrives in the area and, through the notification <c>area-tiles</c>
/// (the one SetTile sends, aimed at that player), when an illusion is made; one who disbelieves is sent the real tiles again.
/// Where illusions overlap, the later one is drawn. Illusions are not saved: they end with a reload, and everyone then sees the real land.
/// </summary>
public static class ForkTerrainIllusion
{
    sealed class Illusion
    {
        public int Id;
        public readonly Dictionary<int, TileInfo> Tiles = new();
        public readonly HashSet<uint> Disbelievers = new();
    }

    static readonly ConditionalWeakTable<Area, Dictionary<int, Illusion>> All = new();
    static int _next;

    /// <summary>
    /// Makes an illusion that paints the area (see PaintTerrain for the painting) for everyone who has not seen through it, and tells the
    /// players in the area. The illusion's number; -1 unknown tileset, -2 unreadable painting, -3 no tiles for it, -4 under classic rules.
    /// </summary>
    public static int Create(World w, Area area, string painting)
    {
        if (!w.Pnp(PnpRule.Environment)) return -4;
        int code = AreaInstancing.PlanTerrain(w, area, painting, out var planned, out var changed);
        if (code != 1) return code;
        var it = new Illusion { Id = ++_next };
        foreach (int i in changed) it.Tiles[i] = planned[i];
        All.GetOrCreateValue(area)[it.Id] = it;
        foreach (var pc in Viewers(area)) Send(w, area, pc, changed);
        return it.Id;
    }

    /// <summary>The creature sees through the illusion: 1 it does now (and is sent the real tiles), 2 it already did, -1 no such illusion.</summary>
    public static int Disbelieve(World w, Area area, int id, Creature who)
    {
        if (!All.TryGetValue(area, out var all) || !all.TryGetValue(id, out var it)) return -1;
        if (!it.Disbelievers.Add(who.Id)) return 2;
        if (who.IsPC && who.Area == area) Send(w, area, who, it.Tiles.Keys.ToList());
        return 1;
    }

    /// <summary>1 the creature sees the illusion, 2 it sees the real ground (it saw through it), -1 no such illusion.</summary>
    public static int Sees(Area area, int id, Creature who) =>
        !All.TryGetValue(area, out var all) || !all.TryGetValue(id, out var it) ? -1 : it.Disbelievers.Contains(who.Id) ? 2 : 1;

    /// <summary>Ends an illusion (0: all of them) and sends those who saw it the real tiles; how many ended.</summary>
    public static int End(World w, Area area, int id)
    {
        if (!All.TryGetValue(area, out var all)) return 0;
        var gone = id == 0 ? all.Values.ToList() : all.TryGetValue(id, out var one) ? [one] : [];
        foreach (var it in gone) all.Remove(it.Id);
        foreach (var pc in Viewers(area))
        {
            var seen = gone.Where(it => !it.Disbelievers.Contains(pc.Id)).SelectMany(it => it.Tiles.Keys).Distinct().ToList();
            if (seen.Count > 0) Send(w, area, pc, seen);
        }
        return gone.Count;
    }

    /// <summary>The tiles a creature is to be sent for the area: the real ones, or with the illusions it has not seen through laid over them.</summary>
    public static TileInfo[] TilesFor(Area area, Creature? viewer)
    {
        if (viewer == null || !All.TryGetValue(area, out var all) || all.Count == 0) return area.Tiles;
        TileInfo[]? seen = null;
        foreach (var it in all.Values.OrderBy(x => x.Id))
        {
            if (it.Disbelievers.Contains(viewer.Id)) continue;
            seen ??= (TileInfo[])area.Tiles.Clone();
            foreach (var (i, t) in it.Tiles) if (i < seen.Length) seen[i] = t;
        }
        return seen ?? area.Tiles;
    }

    /// <summary>The real ground of some tiles changed and went out to everybody: those who believe an illusion over them are shown it again.</summary>
    public static void RealChanged(World w, Area area, List<int> indices)
    {
        if (!All.TryGetValue(area, out var all) || all.Count == 0) return;
        foreach (var pc in Viewers(area))
        {
            var again = indices.Where(i => all.Values.Any(it => !it.Disbelievers.Contains(pc.Id) && it.Tiles.ContainsKey(i))).ToList();
            if (again.Count > 0) Send(w, area, pc, again);
        }
    }

    static IEnumerable<Creature> Viewers(Area area) => area.Objects.OfType<Creature>().Where(c => c.IsPC).ToList();

    static void Send(World w, Area area, Creature pc, List<int> indices)
    {
        var tiles = TilesFor(area, pc);
        w.Output?.Notify("area-tiles", area, new
        {
            tileset = area.Tileset, flags = 4,
            tiles = indices.Where(i => i < tiles.Length).Select(i => AreaFunctions.TileData(i, tiles[i])).ToList(),
        }, pc);
    }
}
