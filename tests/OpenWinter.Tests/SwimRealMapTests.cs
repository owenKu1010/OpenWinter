using System.Numerics;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using Xunit;
using Xunit.Abstractions;

namespace OpenWinter.Tests;

/// <summary>Swimming on a real campaign map: some stretch of its deep water is reachable from the shore by swimmers only.</summary>
public class SwimRealMapTests(ITestOutputHelper output)
{
    [DataFact]
    public void ASwimmerCanLeaveTheShoreForDeepWaterOnACampaignMap()
    {
        var folder = Path.Combine(TestData.Config!.GameRoot, "data", "nwm");
        if (!Directory.Exists(folder)) return;
        foreach (var module in Directory.GetFiles(folder, "*.nwm").Order())
        {
            var world = new World(ResMan.ForModule(TestData.Paths, module));
            world.LoadModule();
            foreach (var area in world.AllObjects.OfType<OpenWinter.Game.Areas.Area>().ToList())
            {
                var water = area.Walkmesh.Triangles.Where(t => t.Swimmable).ToList();
                int tried = 0;
                foreach (var t in water.Where((_, i) => i % 7 == 0))
                {
                    var deep = (t.A + t.B + t.C) / 3;
                    if (area.Walkmesh.GroundHeight(deep.X, deep.Y, deep.Z) != null) continue;
                    if (area.Walkmesh.NearestWalkable(deep, 8f) is not { } shore || Vector3.Distance(shore, deep) < 2f) continue;
                    if (++tried > 12) break;
                    var swim = area.PathfinderFor(false, swim: true).FindPath(shore, deep);
                    if (swim == null || Vector2.Distance(new(swim[^1].X, swim[^1].Y), new(deep.X, deep.Y)) > 0.3f) continue;
                    var walk = area.Pathfinder.FindPath(shore, deep);
                    if (walk != null && Vector2.Distance(new(walk[^1].X, walk[^1].Y), new(deep.X, deep.Y)) < 1f) continue;
                    output.WriteLine($"{Path.GetFileName(module)} {area.ResRef} ({area.Tileset}): {water.Count} water faces; shore {shore} -> deep {deep}");
                    return;
                }
            }
        }
        Assert.Fail("no campaign area had deep water a swimmer could reach and a walker couldn't");
    }
}
