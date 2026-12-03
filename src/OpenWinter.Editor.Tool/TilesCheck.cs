using OpenWinter.Aurora.Resources;
using OpenWinter.Editor.Storage;
using OpenWinter.Editor.Tiles;

namespace OpenWinter.Editor.Tool;

/// <summary>
/// tiles-check: reads every area of the given modules as corners and edges, counts the cells
/// whose tile disagrees with its neighbours, and tries random strokes (a terrain at a corner,
/// a corner raised or lowered, a crosser on an edge) to see how often the solver finds tiles
/// and whether every cell then agrees with its neighbours. Nothing is written.
/// </summary>
static class TilesCheck
{
    public const string Usage = "openwinter-editor-tool tiles-check <game-root> <user-root> <module>... [--strokes <n per area>]";

    public static int Run(string[] args)
    {
        var paths = new GamePaths(args[1], args[2]);
        int strokes = 20;
        var files = new List<string>();
        for (int i = 3; i < args.Length; i++)
        {
            if (args[i] == "--strokes") strokes = int.Parse(args[++i]);
            else files.Add(args[i]);
        }
        var rng = new Random(12345);
        var kinds = new[] { "terrain", "raise", "lower", "crosser" };
        var tried = new int[4]; var solved = new int[4]; var broken = new int[4]; var changed = new long[4];
        long cells = 0, misfit = 0, unknown = 0; int areas = 0, noSet = 0;
        foreach (var file in files)
        {
            ResMan rm;
            try { rm = ResMan.ForModule(paths, file); }
            catch (Exception e) when (e is IOException or InvalidDataException) { Console.WriteLine($"{Path.GetFileName(file)}: {e.Message}"); continue; }
            var sets = new Dictionary<string, (Tileset, TileSolver)?>();
            foreach (var key in rm.All(ResType.Are))
            {
                if (rm.Read(key.ResRef, ResType.Are) is not { } bytes) continue;
                GffDocument are;
                try { are = GffDocument.Load(bytes); } catch (GffFormatException) { continue; }
                string name = System.Text.Encoding.Latin1.GetString(are.Root.GetRaw("Tileset") ?? []).ToLowerInvariant();
                if (!sets.TryGetValue(name, out var pair))
                {
                    var set = rm.Read(name, ResType.Set) is { } b ? Tileset.Parse(b, name) : null;
                    sets[name] = pair = set == null ? null : (set, new TileSolver(set));
                }
                if (pair is not var (tileset, solver)) { noSet++; continue; }
                if (TileMap.Read(are, tileset) is not { } map) continue;
                areas++;
                var bad = new HashSet<int>();
                for (int i = 0; i < map.Cells.Length; i++)
                {
                    cells++;
                    if (tileset.Tile(map.Cells[i].Id) is not { } def || def.Corners.Any(c => c.Length == 0)) { unknown++; bad.Add(i); }
                    else if (!map.Fits(i % map.Width, i / map.Width)) { misfit++; bad.Add(i); }
                }
                if (bad.Count > 0 || tileset.Terrains.Count == 0) continue; // strokes only on areas that are whole to begin with
                for (int s = 0; s < strokes; s++)
                {
                    int k = rng.Next(4);
                    if (k is 1 or 2 && !tileset.HasHeight) k = 0;
                    if (k == 3 && tileset.Crossers.Count == 0) k = 0;
                    var stroke = new TileStroke(map, solver);
                    int cx = rng.Next(map.Width + 1), cy = rng.Next(map.Height + 1);
                    switch (k)
                    {
                        case 0: stroke.SetTerrain(cx, cy, tileset.Terrains[rng.Next(tileset.Terrains.Count)]); break;
                        case 1: stroke.Raise(cx, cy, 1); break;
                        case 2: stroke.Raise(cx, cy, -1); break;
                        default: stroke.SetEdge(rng.Next(map.Width), rng.Next(map.Height), rng.Next(4), tileset.Crossers[rng.Next(tileset.Crossers.Count)]); break;
                    }
                    tried[k]++;
                    if (!stroke.Solve()) continue;
                    solved[k]++;
                    changed[k] += stroke.Changed().Count();
                    for (int i = 0; i < map.Cells.Length; i++)
                        if (!stroke.Map.Fits(i % map.Width, i / map.Width)) { broken[k]++; break; }
                }
            }
            Console.WriteLine($"{Path.GetFileName(file)}: done");
        }
        Console.WriteLine($"areas {areas} (no tileset file: {noSet}), cells {cells}, tile unknown {unknown}, tile disagrees with a neighbour {misfit}");
        for (int k = 0; k < 4; k++)
            Console.WriteLine($"{kinds[k],-8} tried {tried[k]}, solved {solved[k]} ({100.0 * solved[k] / Math.Max(1, tried[k]):0.0}%), left a cell disagreeing {broken[k]}, cells changed per stroke {(double)changed[k] / Math.Max(1, solved[k]):0.0}");
        return 0;
    }
}
