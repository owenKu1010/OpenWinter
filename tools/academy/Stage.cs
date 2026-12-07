using System.Numerics;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Society;
using OpenWinter.Game.WorldObjects;

/// <summary>
/// Checks the stage module (OW_Stage.mod) the AI game master builds scenes from: every point stands on the ground, the
/// dressing stands on the ground, each entry reaches every point, the way from each entry to each heart has a choice
/// (blocking the first route half way still leaves a way round), each template copies, and fork_ai_scenes.2da names them.
/// </summary>
static class StageCheck
{
    static int _bad;
    static void Ok(bool ok, string what) { if (!ok) _bad++; Console.WriteLine($"{(ok ? "  ok   " : "  FAIL ")}{what}"); }

    public static int Run(GamePaths paths, string mod)
    {
        var rm = ResMan.ForModule(paths, mod);
        var w = new World(rm);
        w.LoadModule();
        var table = TwoDA.Parse(rm.Read("fork_ai_scenes", ResType.TwoDA) ?? throw new FileNotFoundException("fork_ai_scenes.2da"));
        foreach (var col in new[] { "Label", "Area", "Kind", "Name", "Description", "Pack", "Entries", "Gate", "Mid", "Nook", "Heart" }) Ok(table.ColumnIndex(col) >= 0, $"fork_ai_scenes.2da has {col}");
        var listed = Enumerable.Range(0, table.RowCount).Select(r => table.Get(r, "Area")).ToHashSet();
        foreach (var area in w.Areas.ToList())
        {
            Console.WriteLine($"== {area.ResRef} {area.Width}x{area.Height}");
            Ok(listed.Contains(area.ResRef), "listed in fork_ai_scenes.2da");
            Ok(area.Width <= 12 && area.Height <= 12, "at most 12 by 12");
            var here = w.AllObjects.Where(o => o.Area == area).ToList();
            var points = here.OfType<Waypoint>().Where(p => p.Tag.StartsWith("ow_stage_", StringComparison.Ordinal)).OrderBy(p => p.Tag, StringComparer.Ordinal).ToList();
            foreach (var p in points)
                Ok(area.Walkmesh.GroundHeight(p.Position.X, p.Position.Y, p.Position.Z, 1f) != null, $"{p.Tag} at {p.Position.X:0},{p.Position.Y:0},{p.Position.Z:0.0} stands on the ground (ground at {area.Walkmesh.GroundHeight(p.Position.X, p.Position.Y, p.Position.Z, 100f):0.0})");
            foreach (var o in here.Where(o => o is Placeable or Creature { HasPlayer: false }))
                Ok(area.Walkmesh.GroundHeight(o.Position.X, o.Position.Y, o.Position.Z, 1f, noPlaceables: true) != null, $"{o.Tag} ({o.ResRef}) at {o.Position.X:0},{o.Position.Y:0},{o.Position.Z:0.0} stands on the ground (ground at {area.Walkmesh.GroundHeight(o.Position.X, o.Position.Y, o.Position.Z, 100f, noPlaceables: true):0.0})");
            if (Environment.GetEnvironmentVariable("OW_STAGE_MAP") == "1")
            {
                Draw(area, points, here);
                foreach (var d in here.OfType<Door>()) Console.WriteLine($"   door {d.ResRef} app {d.Appearance} at {d.Position.X:0.0},{d.Position.Y:0.0},{d.Position.Z:0.0} facing {d.Facing * 180 / MathF.PI:0}");
            }
            int Count(string kind) => points.Count(p => p.Tag.StartsWith("ow_stage_" + kind + "_", StringComparison.Ordinal));
            var kinds = new[] { "gate", "mid", "nook", "heart" };
            bool small = area.ResRef is "stg_tavern" or "stg_shop" or "stg_camp";
            foreach (var k in small ? new[] { "mid", "nook" } : kinds) Ok(Count(k) >= 1, $"has a {k} point ({Count(k)})");
            Ok(kinds.Sum(Count) >= 6, $"at least 6 setup points ({kinds.Sum(Count)})");
            var entries = points.Where(p => p.Tag.StartsWith("ow_stage_entry_", StringComparison.Ordinal)).ToList();
            Ok(entries.Count >= (area.ResRef is "stg_tavern" or "stg_shop" ? 1 : 2), $"entries: {entries.Count}");
            // The table's counts are the area's.
            int row = Enumerable.Range(0, table.RowCount).FirstOrDefault(r => table.Get(r, "Area") == area.ResRef, -1);
            if (row >= 0)
                foreach (var (col, kind) in new[] { ("Entries", "entry"), ("Gate", "gate"), ("Mid", "mid"), ("Nook", "nook"), ("Heart", "heart") })
                    Ok(table.GetInt(row, col, -1) == Count(kind), $"fork_ai_scenes.2da {col} {table.Get(row, col)} = {Count(kind)}");
            var doors = here.OfType<Door>().ToList();
            float edge = 10f * Math.Min(area.Width, area.Height);
            foreach (var e in entries)
            {
                // Entries stand a few steps in from the way in: off the door, off the edge of the map.
                float fromDoor = doors.Count == 0 ? 99 : doors.Min(d => Vector2.Distance(new(d.Position.X, d.Position.Y), new(e.Position.X, e.Position.Y)));
                float fromEdge = new[] { e.Position.X, e.Position.Y, area.Width * 10 - e.Position.X, area.Height * 10 - e.Position.Y }.Min();
                Ok(fromDoor >= 3f && fromEdge >= 3f, $"{e.Tag} stands in from the way in (door {fromDoor:0.0} m, edge {fromEdge:0.0} m)");
                // With gates, each entry has one near it.
                if (Count("gate") > 0)
                {
                    float gate = points.Where(p => p.Tag.StartsWith("ow_stage_gate_", StringComparison.Ordinal)).Min(g => Vector3.Distance(g.Position, e.Position));
                    Ok(gate <= 18f, $"{e.Tag} has a gate near it ({gate:0} m)");
                }
            }
            // Hidden points: out of sight from every entry (round a corner, behind a door).
            var hidden = points.Where(p => p.Tag.StartsWith("ow_stage_hidden_", StringComparison.Ordinal)).ToList();
            // The camp is one open clearing: nowhere in it is out of sight of both ways in.
            if (area.ResRef != "stg_camp") Ok(hidden.Count >= 1, $"has a hidden point ({hidden.Count})");
            foreach (var h in hidden)
                foreach (var e in entries)
                    Ok(!LineOfSight.Clear(w, area, e.Position, h.Position), $"{h.Tag} cannot be seen from {e.Tag}");
            foreach (var d in doors.Where(d => d.Tag == "ow_stage_secret_door"))
                Ok(OpenWinter.Game.Rules.ForkHiddenThings.IsHidden(d), $"the secret door at {d.Position.X:0},{d.Position.Y:0} is hidden until searched for");
            // Where fights happen (the tiles of gate, mid and heart points, out of the tavern and the shop): at most 2 placeables a tile.
            if (area.ResRef is not ("stg_tavern" or "stg_shop"))
                foreach (var tile in points.Where(p => p.Tag.Contains("_gate_") || p.Tag.Contains("_mid_") || p.Tag.Contains("_heart_")).Select(p => ((int)(p.Position.X / 10), (int)(p.Position.Y / 10))).Distinct())
                {
                    int n = here.OfType<Placeable>().Count(o => ((int)(o.Position.X / 10), (int)(o.Position.Y / 10)) == tile);
                    Ok(n <= 2, $"tile {tile.Item1},{tile.Item2} where a fight may be has {n} placeables");
                }
            var finder = area.PathfinderFor(true, false);
            foreach (var e in entries)
                foreach (var p in points.Where(p => p != e))
                {
                    var path = finder.FindPath(e.Position, p.Position);
                    bool reached = path != null && Vector2.Distance(new(path[^1].X, path[^1].Y), new(p.Position.X, p.Position.Y)) < 2f;
                    Ok(reached, $"{e.Tag} reaches {p.Tag}");
                    if (!reached || !p.Tag.StartsWith("ow_stage_heart_", StringComparison.Ordinal) || small) continue;
                    // A choice on the way: block the first route half way along; there must be another.
                    var route = new List<Vector3> { e.Position };
                    route.AddRange(path!);
                    // Block the middle of the route (30% to 70% of its length, 6 m either side: wider than a tunnel) but not near the ends.
                    var block = new List<(Vector2, float)>();
                    for (float share = 0.3f; share <= 0.7f; share += 2f / Math.Max(1, Length(route)))
                    {
                        var at = Along(route, share);
                        if (Vector3.Distance(at, e.Position) > 10 && Vector3.Distance(at, p.Position) > 10) block.Add((new Vector2(at.X, at.Y), 6f));
                    }
                    var mid = Along(route, 0.5f);
                    var other = finder.FindPath(e.Position, p.Position, obstacles: block);
                    bool round = other != null && Vector2.Distance(new(other[^1].X, other[^1].Y), new(p.Position.X, p.Position.Y)) < 2f;
                    float clear = other == null || block.Count == 0 ? -1 : other.Min(q => block.Min(c => Vector2.Distance(c.Item1, new(q.X, q.Y)) - c.Item2));
                    Ok(round, $"{e.Tag} to {p.Tag}: blocked {block.Count} discs round {mid.X:0},{mid.Y:0}, clearance {clear:0.0} m: there is another way ({Length(route):0} m, other {(other == null ? "none" : Length(other.Prepend(e.Position).ToList()).ToString("0") + " m")})");
                }
            var copy = AreaInstancing.Create(w, area.ResRef, area.Tag + "_copy", "copy");
            Ok(copy != null && w.AllObjects.Count(o => o.Area == copy && o is Waypoint { Tag: var t } && t.StartsWith("ow_stage_")) == points.Count, "a copy keeps its points");
            if (copy != null && doors.Any(d => d.Tag == "ow_stage_secret_door"))
                Ok(w.AllObjects.OfType<Door>().Any(d => d.Area == copy && d.Tag == "ow_stage_secret_door" && OpenWinter.Game.Rules.ForkHiddenThings.IsHidden(d)), "a copy keeps its secret door hidden");
        }
        Console.WriteLine(_bad == 0 ? "all passed" : $"{_bad} failed");
        return _bad == 0 ? 0 : 1;
    }

    /// <summary>A top-down sketch, 2 m a letter, north up: '.' walkable, '#' not, 'o' a placeable, the points by their kind's letter.</summary>
    static void Draw(Area area, List<Waypoint> points, List<GameObject> here)
    {
        float r = float.TryParse(Environment.GetEnvironmentVariable("OW_STAGE_RES"), out var rr) ? rr : 2f;
        int w = (int)(area.Width * 10 / r), h = (int)(area.Height * 10 / r);
        var rows = new char[h][];
        for (int y = 0; y < h; y++)
        {
            rows[y] = new char[w];
            for (int x = 0; x < w; x++)
                rows[y][x] = area.Walkmesh.GroundHeight(x * r + r / 2, (h - 1 - y) * r + r / 2, 0, 100f, noPlaceables: true) is not float z ? '#'
                    : z > area.Walkmesh.GroundHeight(1, 1, 0, 100f).GetValueOrDefault() + 1.5f ? '^' : z < area.Walkmesh.GroundHeight(1, 1, 0, 100f).GetValueOrDefault() - 1.5f ? 'v' : '.';
        }
        void Mark(Vector3 at, char c)
        {
            int x = (int)(at.X / r), y = h - 1 - (int)(at.Y / r);
            if (x >= 0 && y >= 0 && x < w && y < h) rows[y][x] = c;
        }
        foreach (var o in here.Where(o => o is Placeable)) Mark(o.Position, 'o');
        foreach (var o in here.Where(o => o is Creature)) Mark(o.Position, '@');
        foreach (var o in here.Where(o => o is Door)) Mark(o.Position, 'D');
        foreach (var p in points) Mark(p.Position, p.Tag["ow_stage_".Length] is var k && k == 'e' ? 'E' : k == 'g' ? 'G' : k == 'm' ? 'M' : k == 'n' ? 'N' : k == 'h' ? 'H' : 'S');
        for (int y = 0; y < h; y++) Console.WriteLine($"{(h - 1 - y) * r,5:0} " + new string(rows[y]));
    }

    static float Length(List<Vector3> route) => route.Zip(route.Skip(1), Vector3.Distance).Sum();

    static Vector3 Along(List<Vector3> route, float share)
    {
        float want = Length(route) * share;
        for (int i = 1; i < route.Count; i++)
        {
            float d = Vector3.Distance(route[i - 1], route[i]);
            if (want <= d) return Vector3.Lerp(route[i - 1], route[i], d == 0 ? 0 : want / d);
            want -= d;
        }
        return route[^1];
    }
}
