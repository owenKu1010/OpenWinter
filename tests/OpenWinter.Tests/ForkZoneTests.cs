using System.Numerics;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.WorldObjects;
using OpenWinter.Net;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 430: zones, circles inside an area with an edge, a radius that grows, and variables the rules read inside.</summary>
public class ForkZoneTests
{
    sealed class NullConnection : IConnection
    {
        public int Id => 0;
        public bool IsConnected => true;
        public void Send(byte[] message, bool reliable = true) { }
        public bool TryReceive(out byte[] message) { message = Array.Empty<byte>(); return false; }
        public void Disconnect() { }
    }

    sealed class Output : IWorldOutput
    {
        public readonly List<(string Kind, uint To)> Notes = new();
        public readonly List<(string Kind, string Json)> Sent = new();
        public void Speak(GameObject speaker, string text, int volume) { }
        public void PlayAnimation(GameObject o, int animation, float speed, float duration) { }
        public void SendMessage(Creature pc, string text) { }
        public void FloatingText(Creature over, string text, bool toFaction) { }
        public void Notify(string kind, GameObject? subject, object data, Creature? player = null)
        {
            Notes.Add((kind, player?.Id ?? 0));
            Sent.Add((kind, System.Text.Json.JsonSerializer.Serialize(data)));
        }
    }

    static (World W, Area Area) Make(bool data = false)
    {
        var rm = new ResMan(data ? TestData.Paths : new GamePaths("", ""));
        if (data) rm.AddBaseGame();
        var w = new World(rm);
        w.Register(w.Module);
        var area = new Area { ResRef = "zones", Tag = "zones", Width = 4, Height = 4 };   // 40 m across
        w.Register(area);
        w.Areas.Add(area);
        float s = 4 * Area.TileSize;
        area.Walkmesh.Add(new(0, 0, 0), new(s, 0, 0), new(s, s, 0), 4, true);
        area.Walkmesh.Add(new(0, 0, 0), new(s, s, 0), new(0, s, 0), 4, true);
        return (w, area);
    }

    static Creature Spawn(World w, Area area, float x, float y)
    {
        var c = new Creature();
        w.Register(c);
        w.AddToArea(c, area, new Vector3(x, y, 0), 0);
        return c;
    }

    [Fact]
    public void ZonesAreNumberedFoundAndKeptInTheAreasText()
    {
        var (w, a) = Make();
        Assert.Equal(1, AreaZones.Create(w, a, new Vector2(20, 20), 5f, "genesis"));
        Assert.Equal(2, AreaZones.Create(w, a, new Vector2(20, 20), 2f, "a,b;c%"));
        Assert.Equal(0, AreaZones.Create(w, a, new Vector2(20, 20), 0f, "x"));
        Assert.Equal(1, AreaZones.At(a, 20, 24));                     // 4 m out: only the big one
        Assert.Equal(2, AreaZones.At(a, 20, 21));                     // inside both: the smaller
        Assert.Equal(0, AreaZones.At(a, 20, 30));
        Assert.Equal(2, AreaZones.Named(a, "a,b;c%"));
        Assert.Equal(0, AreaZones.Named(a, "nothing"));
        Assert.Equal(2, AreaZones.Named(a, "", 1));
        var copy = new Area();                                        // a save keeps the text alone
        copy.Locals.Strings[AreaZones.LocalZones] = a.Locals.Strings[AreaZones.LocalZones] + ";nonsense;9,x";
        Assert.Equal(2, AreaZones.Zones(copy).Length);
        Assert.Equal("a,b;c%", AreaZones.Zones(copy)[1].Tag);
        Assert.True(AreaZones.Remove(w, a, 2));
        Assert.False(AreaZones.Remove(w, a, 2));
        Assert.Equal(3, AreaZones.Create(w, a, new Vector2(30, 30), 1f, ""));   // numbers are not used twice
        Assert.Equal(1f, AreaZones.Find(a, 3)!.Value.Radius);
        Assert.Equal(4, AreaZones.Create(w, a, new Vector2(30, 30), 0.5f, ""));
        Assert.Equal(AreaZones.MinRadius, AreaZones.Find(a, 4)!.Value.Radius);   // never smaller than a metre
        Assert.Equal(20f, AreaZones.Find(a, AreaZones.Create(w, a, new Vector2(20, 20), 300f, ""))!.Value.Radius);   // no wider than the nearest side
    }

    [Fact]
    public void AnObjectKnowsWhichZoneItStandsIn()
    {
        var (w, a) = Make();
        int id = AreaZones.Create(w, a, new Vector2(20, 20), 5f, "");
        var inside = Spawn(w, a, 22, 20);
        var outside = Spawn(w, a, 30, 20);
        Assert.Equal(id, AreaZones.Of(inside));
        Assert.Equal(0, AreaZones.Of(outside));
        Assert.Equal(0, AreaZones.Of(new Creature()));                // in no area
    }

    [Fact]
    public void TheEdgeIsAWallBothWaysUntilItIsOpenedOrTheZoneGoes()
    {
        var (w, a) = Make();
        int id = AreaZones.Create(w, a, new Vector2(20, 20), 5f, "");
        var mesh = a.Walkmesh;
        Assert.True(mesh.Trace(new(18, 20, 0), new(22, 20, 0)) >= 0.999f);       // inside, not touching the edge
        Assert.True(mesh.Trace(new(10, 10, 0), new(12, 10, 0)) >= 0.999f);       // outside
        Assert.True(mesh.Trace(new(18, 20, 0), new(30, 20, 0)) < 0.7f);          // out
        Assert.True(mesh.Trace(new(30, 20, 0), new(21, 20, 0)) < 0.6f);          // in
        Assert.True(mesh.Trace(new(30, 31, 0), new(30, 1, 0)) >= 0.999f);        // past it altogether
        Assert.Null(mesh.GroundHeight(25, 20, 0, 1f));                           // nobody stands in the wall
        Assert.NotNull(mesh.GroundHeight(26, 20, 0, 1f));
        Assert.True(mesh.Flying.Trace(new(18, 20, 0), new(30, 20, 0), 4f) < 0.7f);   // every kind of movement
        Assert.True(mesh.Swimming.Trace(new(30, 20, 0), new(21, 20, 0)) < 0.6f);

        Assert.True(AreaZones.SetOpen(w, a, id, true));
        Assert.True(mesh.Trace(new(18, 20, 0), new(30, 20, 0)) >= 0.999f);
        Assert.True(AreaZones.SetOpen(w, a, id, false));
        Assert.True(mesh.Trace(new(18, 20, 0), new(30, 20, 0)) < 0.7f);
        Assert.True(AreaZones.Remove(w, a, id));
        Assert.True(mesh.Trace(new(18, 20, 0), new(30, 20, 0)) >= 0.999f);
        Assert.Empty(mesh.Rings);
    }

    [Fact]
    public void WhoStandsWhereTheWallIsRaisedIsPutOnTheNearerSide()
    {
        var (w, a) = Make();
        var in_ = Spawn(w, a, 24.9f, 20);
        var out_ = Spawn(w, a, 25.1f, 20);
        AreaZones.Create(w, a, new Vector2(20, 20), 5f, "");
        Assert.True(Vector2.Distance(new(in_.Position.X, in_.Position.Y), new(20, 20)) < 5f - Walkmesh.RingHalfWidth);
        Assert.True(Vector2.Distance(new(out_.Position.X, out_.Position.Y), new(20, 20)) > 5f + Walkmesh.RingHalfWidth);
    }

    [Fact]
    public void ARadiusIsSetOrGrowsByTheCalendarToACapAndStopsAtTheAreasSide()
    {
        var (w, a) = Make();
        int id = AreaZones.Create(w, a, new Vector2(20, 20), 2f, "");
        var system = new AreaZones(w);
        Assert.True(AreaZones.StartGrowth(w, a, id, 2f, 1f, 6f, 0.5f));          // a metre a day to 6 m, then half a metre
        Assert.Equal(2f, AreaZones.Find(a, id)!.Value.Radius, 2);
        w.Clock.AddHours(48);
        system.Step(10);
        Assert.Equal(4f, AreaZones.Find(a, id)!.Value.Radius, 1);
        Assert.Equal(4f, a.Walkmesh.Rings[0].Radius, 1);                         // the wall moved with it
        Assert.True(AreaZones.ExtendGrowth(w, a, id, 4f));                       // cap 6 -> 10, keeps 4
        w.Clock.AddHours(24 * 20);
        system.Step(10);
        Assert.Equal(17f, AreaZones.Find(a, id)!.Value.Radius, 1);               // 4 -> 10 in 6 days, then 14 days of 0.5
        w.Clock.AddHours(24 * 100);
        system.Step(10);
        Assert.Equal(20f, AreaZones.Find(a, id)!.Value.Radius, 2);               // the side of the area is 20 m from the middle
        Assert.True(AreaZones.SetRadius(w, a, id, 7f));
        w.Clock.AddHours(24 * 10);
        system.Step(10);
        Assert.Equal(7f, AreaZones.Find(a, id)!.Value.Radius, 2);                // fixed: no more growth
        Assert.False(AreaZones.ExtendGrowth(w, a, id, 1f));
        Assert.False(AreaZones.SetRadius(w, a, 99, 3f));
    }

    [Fact]
    public void TheRulesReadAZonesVariablesInsideItAsTheyReadATriggers()
    {
        var (w, a) = Make();
        int id = AreaZones.Create(w, a, new Vector2(20, 20), 5f, "");
        Vector3 inside = new(21, 20, 0), outside = new(30, 20, 0);
        Assert.Equal(0, ForkTerrain.Difficulty(w, a, inside));
        AreaZones.SetInt(a, id, ForkTerrain.DifficultLocal, 2);
        Assert.Equal(2, ForkTerrain.Difficulty(w, a, inside));
        Assert.Equal(0, ForkTerrain.Difficulty(w, a, outside));
        a.Locals.Ints[ForkTerrain.DifficultLocal] = 1;                           // the area is difficult, the zone is worse
        Assert.Equal(2, ForkTerrain.Difficulty(w, a, inside));
        Assert.Equal(1, ForkTerrain.Difficulty(w, a, outside));
        AreaZones.SetString(a, id, ForkTerrain.TerrainLocal, "Desert");
        Assert.Equal(Terrain.Desert, ForkTerrain.Of(w, a, inside));
        Assert.NotEqual(Terrain.Desert, ForkTerrain.Of(w, a, outside));
        Assert.False(AreaZones.Marks(a, SwimmingSystem.LocalNoAir));
        AreaZones.SetInt(a, id, SwimmingSystem.LocalNoAir, 1);
        Assert.True(AreaZones.Marks(a, SwimmingSystem.LocalNoAir));
        Assert.Equal(1, AreaZones.GetInt(a, id, SwimmingSystem.LocalNoAir));
        AreaZones.SetInt(a, id, SwimmingSystem.LocalNoAir, 0);                   // 0 takes it away
        Assert.False(AreaZones.Marks(a, SwimmingSystem.LocalNoAir));
        Assert.True(AreaZones.Remove(w, a, id));                                 // and the zone takes its variables with it
        Assert.Equal(1, ForkTerrain.Difficulty(w, a, inside));                   // back to the area's own
        Assert.DoesNotContain(a.Locals.Ints.Keys, k => k.StartsWith("ZONE"));
    }

    [Fact]
    public void AZoneKeepsItsOwnWaterOnItsCircleAsItGrows()
    {
        var (w, a) = Make();
        var swim = new Vector2(20, 20);
        int id = AreaZones.Create(w, a, swim, 4f, "");
        a.Walkmesh.Add(new(0, 0, -1), new(40, 0, -1), new(40, 40, -1), 17, false, 0, true);   // deep water under the whole field, 1 m below
        a.Walkmesh.Add(new(0, 0, -1), new(40, 40, -1), new(0, 40, -1), 17, false, 0, true);
        AreaZones.SetFloat(a, id, AreaZones.Water, 5f);
        AreaZones.Changed(w, a);
        int patch = AreaZones.GetInt(a, id, "waterId");
        Assert.True(patch > 0);
        Assert.Equal(5f, ForkWater.Level(a, 21, 20));
        Assert.Equal(0f, ForkWater.Level(a, 30, 20));
        AreaZones.SetRadius(w, a, id, 8f);
        Assert.Equal(5f, ForkWater.Level(a, 26, 20));                            // the water followed the circle
        Assert.Single(ForkWater.Patches(a));
        AreaZones.Remove(w, a, id);
        Assert.Empty(ForkWater.Patches(a));
    }

    [DataFact]
    public void APlayerInAZoneThatSetsItsOwnSkyAndFogIsSentThemAloneAndTheAreasOnLeaving()
    {
        var (w, a) = Make(data: true);
        var output = new Output();
        w.Output = output;
        var pc = Spawn(w, a, 10, 10);
        pc.Player = new PlayerSession { Connection = new NullConnection(), PlayerName = "pc" };
        int id = AreaZones.Create(w, a, new Vector2(20, 20), 5f, "");
        AreaZones.SetInt(a, id, AreaZones.SkyBox, 3);
        AreaZones.SetInt(a, id, AreaZones.SunFog, 200);
        var system = new AreaZones(w);
        output.Notes.Clear();
        system.Step(2);
        Assert.DoesNotContain(output.Notes, n => n.Kind == "area-skybox");        // outside: nothing of the zone's
        AreaZones.SetOpen(w, a, id, true);                                       // let him walk in
        pc.Position = new Vector3(20, 20, 0);
        system.Step(2);
        Assert.Contains(("area-skybox", pc.Id), output.Notes);
        Assert.Contains(("area-fog", pc.Id), output.Notes);
        Assert.DoesNotContain(output.Notes, n => n.Kind == "weather" || n.Kind == "area-audio");   // it set neither
        output.Notes.Clear();
        system.Step(2);
        Assert.Empty(output.Notes.Where(n => n.Kind is "area-skybox" or "area-fog"));   // told once
        pc.Position = new Vector3(5, 5, 0);
        system.Step(2);
        Assert.Contains(("area-skybox", pc.Id), output.Notes);                    // the area's own back
        Assert.Contains(("area-fog", pc.Id), output.Notes);
    }

    [DataFact]
    public void AZoneSetsItsOwnLightAndFogColoursAndDirectionsAndGivesTheAreasBack()
    {
        var (w, a) = Make(data: true);
        var output = new Output();
        w.Output = output;
        var pc = Spawn(w, a, 10, 10);
        pc.Player = new PlayerSession { Connection = new NullConnection(), PlayerName = "pc" };
        int id = AreaZones.Create(w, a, new Vector2(20, 20), 5f, "");
        AreaZones.SetInt(a, id, AreaZones.Ambient, 0x112233);
        AreaZones.SetInt(a, id, AreaZones.SunFogColor, 0xFF0000);
        AreaZones.SetString(a, id, AreaZones.SunDirection, "0,0,-1");
        var system = new AreaZones(w);
        system.Step(2);
        Assert.DoesNotContain(output.Notes, n => n.Kind is "area-light-color" or "fog-color" or "area-light-direction");
        AreaZones.SetOpen(w, a, id, true);
        pc.Position = new Vector3(20, 20, 0);
        system.Step(2);
        var lights = output.Sent.Where(s => s.Kind == "area-light-color").ToList();
        Assert.Equal(2, lights.Count);                                            // moon and sun ambient; no diffuse was set
        Assert.All(lights, s => Assert.Contains($"\"color\":{0x112233}", s.Json));
        Assert.Single(output.Sent, s => s.Kind == "fog-color" && s.Json.Contains($"\"color\":{0xFF0000}") && s.Json.Contains("\"fogType\":1"));
        Assert.Single(output.Sent, s => s.Kind == "area-light-direction" && s.Json.Contains("\"type\":1") && s.Json.Contains("-1"));
        output.Sent.Clear();
        system.Step(2);
        Assert.Empty(output.Sent.Where(s => s.Kind is "area-light-color" or "fog-color" or "area-light-direction"));   // told once
        pc.Position = new Vector3(5, 5, 0);
        system.Step(2);
        Assert.Equal(2, output.Sent.Count(s => s.Kind == "area-light-color"));    // the area's own back
        Assert.Contains(output.Sent, s => s.Kind == "fog-color");
    }

    [Fact]
    public void TheClientsAreToldTheAreasEdgeWhenItAppearsAndGrows()
    {
        var (w, a) = Make();
        var output = new Output();
        w.Output = output;
        var system = new AreaBounds(w);
        system.Step(1);
        Assert.DoesNotContain(output.Notes, n => n.Kind == "area-bounds");
        AreaBounds.Set(a, new Vector2(20, 20), 10f);
        system.Step(1);
        Assert.Single(output.Sent, s => s.Kind == "area-bounds" && s.Json.Contains("\"radius\":10"));
        system.Step(1);
        Assert.Single(output.Sent, s => s.Kind == "area-bounds");                 // not again
        AreaBounds.Set(a, new Vector2(20, 20), 10.2f);
        system.Step(1);
        Assert.Single(output.Sent, s => s.Kind == "area-bounds");                 // under half a metre
        AreaBounds.Set(a, new Vector2(20, 20), 12f);
        system.Step(1);
        Assert.Equal(2, output.Sent.Count(s => s.Kind == "area-bounds"));
        a.Locals.Strings[AreaBounds.LocalEdge] = "void";
        Assert.Contains("OW_ZONE_EDGE", System.Text.Json.JsonSerializer.Serialize(AreaBounds.Data(a)));
        AreaBounds.Set(a, default, 0);
        system.Step(1);
        Assert.Contains(output.Sent, s => s.Kind == "area-bounds" && s.Json.Contains("null"));
    }

    [Fact]
    public void TheClientsAreToldTheZonesWhenTheyChange()
    {
        var (w, a) = Make();
        var output = new Output();
        w.Output = output;
        int id = AreaZones.Create(w, a, new Vector2(20, 20), 5f, "t");
        Assert.Contains(output.Notes, n => n.Kind == "zones");
        output.Notes.Clear();
        AreaZones.SetInt(a, id, "OW_COLD", 2);
        AreaZones.Changed(w, a);
        Assert.Contains(output.Notes, n => n.Kind == "zones");
        var data = System.Text.Json.JsonSerializer.SerializeToElement(AreaZones.Data(w, a));
        var zone = data.GetProperty("zones")[0];
        Assert.Equal(id, zone.GetProperty("id").GetInt32());
        Assert.Equal(5f, zone.GetProperty("radius").GetSingle());
        Assert.Equal(2, zone.GetProperty("ints").GetProperty("OW_COLD").GetInt32());
    }

    /// <summary>The wrappers of ow_inc push and pop in the order the functions take them.</summary>
    [DataFact]
    public void TheIncludeMakesAndAsksAboutZones()
    {
        var w = new World(ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm")));
        w.Register(w.Module);
        w.EnableScripts();
        var area = new Area { ResRef = "zonescript", Tag = "zonescript", Width = 4, Height = 4 };
        w.Register(area);
        w.Areas.Clear();
        w.Areas.Add(area);
        float s = 4 * Area.TileSize;
        area.Walkmesh.Add(new(0, 0, 0), new(s, 0, 0), new(s, s, 0), 4, true);
        area.Walkmesh.Add(new(0, 0, 0), new(s, s, 0), new(0, s, 0), 4, true);
        var c = Spawn(w, area, 22, 20);
        w.Module.Locals.Objects["area"] = area.Id;
        w.Module.Locals.Objects["who"] = c.Id;
        string include = File.ReadAllText(Path.Combine(ForkApiTests.RootPath, "tools", "nwscript", "ow_inc.nss"));
        var code = OpenWinter.Game.Scripting.Compiler.NssCompiler.Compile("#include \"ow_inc\"\nvoid main(){" + """
            object o = GetModule();
            object a = GetLocalObject(o, "area");
            int z = OW_ZoneCreate(a, Vector(20.0, 20.0, 0.0), 5.0, "gen");
            SetLocalInt(o, "z", z);
            SetLocalInt(o, "of", OW_ZoneOf(GetLocalObject(o, "who")));
            SetLocalInt(o, "at", OW_ZoneAt(a, Vector(30.0, 30.0, 0.0)));
            SetLocalInt(o, "find", OW_ZoneFind(a, "gen"));
            SetLocalInt(o, "set", OW_ZoneSetInt(a, z, "OW_COLD", 2));
            SetLocalInt(o, "get", OW_ZoneGetInt(a, z, "OW_COLD"));
            OW_ZoneSetString(a, z, "OW_TERRAIN", "Desert");
            SetLocalString(o, "terrain", OW_ZoneGetString(a, z, "OW_TERRAIN"));
            OW_ZoneGrowth(a, z, 5.0, 1.0, 9.0, 0.0);
            SetLocalFloat(o, "cap", OW_ZoneInfo(a, z, "cap"));
            SetLocalFloat(o, "count", OW_ZoneInfo(a, 0, "count"));
            SetLocalInt(o, "open", OW_ZoneOpen(a, z, TRUE));
            SetLocalInt(o, "gone", OW_ZoneRemove(a, z));
            SetLocalInt(o, "again", OW_ZoneRemove(a, z));
            """ + "}", "ow_zone_test", w.Scripts!.Definitions, n => n == "ow_inc" ? include : null, out var error);
        Assert.True(code != null, error);
        w.Scripts.Register("ow_zone_test", new OpenWinter.Game.Scripting.NcsProgram("ow_zone_test", code!));
        w.Scripts.Run("ow_zone_test", w.Module.Id);
        var ints = w.Module.Locals.Ints;
        Assert.Equal(1, ints["z"]);
        Assert.Equal(1, ints["of"]);
        Assert.Equal(0, ints["at"]);
        Assert.Equal(1, ints["find"]);
        Assert.Equal(1, ints["set"]);
        Assert.Equal(2, ints["get"]);
        Assert.Equal("Desert", w.Module.Locals.Strings["terrain"]);
        Assert.Equal(9f, w.Module.Locals.Floats["cap"]);
        Assert.Equal(1f, w.Module.Locals.Floats["count"]);
        Assert.Equal(1, ints["open"]);
        Assert.Equal(1, ints["gone"]);
        Assert.Equal(2, ints["again"]);               // OW_NO
    }
}
