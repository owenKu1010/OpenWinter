using System.Numerics;
using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Skills;
using OpenWinter.Game.Society;
using OpenWinter.Net;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Which plane an area lies on, home planes, who is extraplanar, and travel between planes.</summary>
public class ForkPlanesTests
{
    const int Human = 6, Elemental = 16, Outsider = 20;

    static World Make()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var source = new MemorySource("plane tables");
        source.Set(ResKey.Of("fork_plane_area", ResType.TwoDA),
            Encoding.ASCII.GetBytes("2DA V2.0\n\n Area Plane\n0 hell01 Baator\n1 **** fire\n"));
        source.Set(ResKey.Of("fork_planes", ResType.TwoDA), Encoding.ASCII.GetBytes(
            "2DA V2.0\n\n Plane Kind Gravity Time Morphic Element Energy GoodEvil LawChaos Magic Enhanced EnhancedAs Impeded Subtype Area\n"
            + "0 baator Outer **** **** **** **** **** evil-mild law-mild **** **** **** **** **** ****\n"
            + "1 fire Inner heavy **** **** fire **** **** **** **** fire maximize water Fire nosucharea\n"));
        var misc = rm.Read("nw_it_msmlmisc11", ResType.Uti)!;                   // stand-ins for the tuning fork blueprints
        foreach (var fork in Enumerable.Range(0, ForkPlaneForks.Planes.Length).Select(i => ForkPlaneForks.Blueprint(ForkPlaneForks.Planes[i])!).Append(ForkPlaneForks.Untuned))
        {
            var uti = OpenWinter.Aurora.Formats.Gff.Read(misc);
            uti.SetResRef("TemplateResRef", fork);
            source.Set(ResKey.Of(fork, ResType.Uti), OpenWinter.Aurora.Formats.Gff.Write(uti, "UTI "));
        }
        rm.AddFirst(source);
        return new World(rm);
    }

    static Area Add(World w, string resref, string plane = "")
    {
        var a = new Area { ResRef = resref };
        if (plane.Length > 0) a.Locals.Strings["OW_PLANE"] = plane;
        w.Register(a);
        w.Areas.Add(a);
        return a;
    }

    static Waypoint Entry(World w, Area a, Vector3 at)
    {
        var p = new Waypoint();
        p.Locals.Ints["OW_PLANE_ENTRY"] = 1;
        w.Register(p);
        w.AddToArea(p, a, at, 0);
        return p;
    }

    static Creature Put(World w, Area a, Creature c)
    {
        w.Register(c);
        w.AddToArea(c, a, new Vector3(1, 1, 0), 0);
        return c;
    }

    [DataFact]
    public void AnAreaIsOnThePlaneItsVariableOrTheTableSaysElseTheMaterialPlane()
    {
        var w = Make();
        Assert.Equal("material", ForkPlanes.Of(w, new Area { ResRef = "town" }));
        Assert.Equal("baator", ForkPlanes.Of(w, new Area { ResRef = "HELL01" }));
        Assert.Equal("baator", ForkPlanes.Of(w, new Area { ResRef = "nw_3", SourceResRef = "hell01" }));   // a copy of it
        var marked = new Area { ResRef = "hell01" };
        marked.Locals.Strings["OW_PLANE"] = " Astral ";
        Assert.Equal("astral", ForkPlanes.Of(w, marked));                                                  // the variable first
        marked.Locals.Strings["OW_PLANE"] = "Pocket";
        Assert.Equal("pocket", ForkPlanes.Of(w, marked));                                                  // a plane of the module's own
        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        Assert.Equal("pocket", ForkPlanes.Of(w, marked));                                                  // classic rules answer too
    }

    [DataFact]
    public void ThePlanesAreTheBuiltInOnesAndTheTableAddsAndReplaces()
    {
        var w = Make();
        Assert.Equal(PlaneKind.Material, ForkPlanes.Info(w, "material").Kind);
        Assert.Equal(PlaneKind.Transitive, ForkPlanes.Info(w, "Shadow").Kind);
        Assert.Equal("timeless", ForkPlanes.Info(w, "astral")["Time"]);
        Assert.Equal("negative-major", ForkPlanes.Info(w, "negative")["Energy"]);
        Assert.Equal(PlaneKind.Outer, ForkPlanes.Info(w, "Hades").Kind);                                   // the DMG's wheel
        Assert.Equal("evil-strong", ForkPlanes.Info(w, "hades")["GoodEvil"]);
        Assert.Equal("wild", ForkPlanes.Info(w, "limbo")["Magic"]);
        Assert.Equal("objective", ForkPlanes.Info(w, "mechanus")["Gravity"]);
        Assert.Equal("Elysium", ForkPlanes.Info(w, "elysium")["Name"]);
        Assert.Equal(27, ForkPlanes.Known(w).Count);
        Assert.Equal(PlaneKind.Outer, ForkPlanes.Info(w, "baator").Kind);                                  // the table's row
        Assert.Equal("", ForkPlanes.Info(w, "baator")["Morphic"]);                                         // replaces the whole plane
        Assert.Equal("evil-mild", ForkPlanes.Info(w, "baator")["GoodEvil"]);
        Assert.Equal("heavy", ForkPlanes.Info(w, "fire")["Gravity"]);                                      // replaced
        Assert.Equal("", ForkPlanes.Info(w, "fire")["Time"]);
        Assert.Equal(PlaneKind.Demiplane, ForkPlanes.Info(w, "pocket").Kind);                              // unknown: the module's own
        Assert.Contains("baator", ForkPlanes.Known(w));
        Assert.Contains("ethereal", ForkPlanes.Known(w));
        Assert.Single(ForkPlanes.Known(w), "fire");

        var a = new Area();
        a.Locals.Strings["OW_PLANE"] = "fire";
        Assert.Equal("heavy", ForkPlanes.Trait(w, a, "Gravity"));
        a.Locals.Strings["OW_PLANE_GRAVITY"] = "Normal";
        Assert.Equal("normal", ForkPlanes.Trait(w, a, "Gravity"));                                         // this area differs
        Assert.Equal("fire", ForkPlanes.Trait(w, a, "Element"));
    }

    [DataFact]
    public void PlayersOfAnExtraplanarRaceHaveItsHomePlaneButPlayerOutsidersStayMaterial()
    {
        var w = Make();
        var source = new MemorySource("races");
        source.Set(ResKey.Of("racialtypes", ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\n\n Label\n0 Githzerai\n1 Human\n"));
        w.Resources.AddFirst(source);
        var gith = new Creature { Race = 0 };
        gith.Player = new PlayerSession { Connection = new NullConnection(), PlayerName = "pc" };
        Assert.True(gith.IsPC);
        Assert.Equal("limbo", ForkPlanes.HomeOf(w, gith));
        Assert.True(ForkPlanes.IsExtraplanar(w, gith, "material"));
        var pcOutsider = new Creature { Race = Outsider };
        pcOutsider.Player = new PlayerSession { Connection = new NullConnection(), PlayerName = "pc2" };
        Assert.Equal("material", ForkPlanes.HomeOf(w, pcOutsider));
    }

    [DataFact]
    public void ACreatureIsExtraplanarOffItsHomePlaneAndNobodyIsOnATransitivePlane()
    {
        var w = Make();
        var human = new Creature { Race = Human };
        Assert.Equal("material", ForkPlanes.HomeOf(w, human));
        Assert.False(ForkPlanes.IsExtraplanar(w, human, "material"));
        Assert.True(ForkPlanes.IsExtraplanar(w, human, "fire"));                                           // a native of the Material Plane abroad
        Assert.False(ForkPlanes.IsExtraplanar(w, human, "astral"));
        Assert.False(ForkPlanes.IsExtraplanar(w, human, "ethereal"));
        Assert.False(ForkPlanes.IsExtraplanar(w, human, "shadow"));

        var fiend = new Creature { Race = Outsider };
        Assert.Equal("outer", ForkPlanes.HomeOf(w, fiend));
        Assert.True(ForkPlanes.IsExtraplanar(w, fiend, "material"));
        Assert.False(ForkPlanes.IsExtraplanar(w, fiend, "shadow"));
        fiend.Locals.Strings["OW_HOME_PLANE"] = "Baator";
        Assert.False(ForkPlanes.IsExtraplanar(w, fiend, "baator"));                                        // at home
        Assert.True(ForkPlanes.IsExtraplanar(w, fiend, "material"));

        var born = new Creature { Race = Outsider };
        born.Locals.Strings["OW_HOME_PLANE"] = "material";                                                 // a native outsider
        Assert.False(ForkPlanes.IsExtraplanar(w, born, "material"));

        var summoned = new Creature { Race = Human, AssociateType = AssociateService.Summoned };
        Assert.True(ForkPlanes.IsExtraplanar(w, summoned, "material"));
        Assert.False(ForkPlanes.IsExtraplanar(w, summoned, "astral"));
        Assert.False(ForkPlanes.IsExtraplanar(w, new Creature { Race = Human, AssociateType = AssociateService.Henchman }, "material"));
    }

    [DataFact]
    public void TheEntriesOfAPlaneAreItsMarkedWaypoints()
    {
        var w = Make();
        var town = Add(w, "town");
        var hell = Add(w, "hell01");
        var first = Entry(w, hell, new Vector3(3, 3, 0));
        var tagged = new Waypoint { Tag = "ow_plane_entry" };
        w.Register(tagged);
        w.AddToArea(tagged, hell, new Vector3(5, 5, 0), 0);
        var plain = new Waypoint();
        w.Register(plain);
        w.AddToArea(plain, hell, new Vector3(7, 7, 0), 0);
        var home = Entry(w, town, new Vector3(2, 2, 0));

        Assert.Equal([first, tagged], ForkPlanes.Entries(w, "Baator"));
        Assert.Equal([home], ForkPlanes.Entries(w, "material"));
        Assert.Empty(ForkPlanes.Entries(w, "astral"));
        Assert.True(ForkPlanes.Reachable(w, "baator"));
        Assert.False(ForkPlanes.Reachable(w, "astral"));                                                   // no area, and none to put in
        Assert.False(ForkPlanes.Reachable(w, "fire"));                                                     // its area isn't in the data
        Assert.Null(ForkPlanes.Ensure(w, "fire"));
        Assert.Same(hell, ForkPlanes.Ensure(w, "baator"));
    }

    /// <summary>The plane areas of zh_planes.hak (made out of the repo, by 專案資料/g8_planes/areas/gen); skipped where it isn't.</summary>
    const string PlaneHak = @"E:\Claude\Openwinter\專案資料\g8_planes\areas\zh_planes.hak";

    [DataFact]
    public void ABuiltInPlaneWithoutAnAreaInTheModuleGetsItsOwnFromThePlaneHak()
    {
        if (!File.Exists(PlaneHak)) return;
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        rm.AddFirst(new ErfSource(PlaneHak));
        var w = new World(rm);
        Add(w, "town");
        Assert.Equal("owp_ysgard", ForkPlanes.Info(w, "ysgard")["Area"]);
        Assert.Equal("", ForkPlanes.Info(w, "material")["Area"]);
        Assert.True(ForkPlanes.Reachable(w, "ysgard"));                 // Ysgard's area is on the base game's rural tileset

        var ysgard = ForkPlanes.Ensure(w, "ysgard");
        Assert.NotNull(ysgard);
        Assert.Equal("ysgard", ForkPlanes.Of(w, ysgard!));
        Assert.Equal((8, 8), (ysgard!.Width, ysgard.Height));
        var entry = Assert.Single(ForkPlanes.Entries(w, "ysgard"));
        Assert.Equal(new Vector3(40, 40, 0), entry.Position with { Z = 0 });
        Assert.Same(ysgard, ForkPlanes.Ensure(w, "ysgard"));            // the second time, the one already made
    }

    [DataFact]
    public void ThePlaneHaksOutlandsHasAGateToEachOuterPlaneAndAMerchant()
    {
        if (!File.Exists(PlaneHak)) return;
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        rm.AddFirst(new ErfSource(PlaneHak));
        string tiles = Path.Combine(Path.GetDirectoryName(PlaneHak)!, "plane_tiles.hak");   // the wards' and mazes' tilesets
        if (File.Exists(tiles)) rm.AddFirst(new ErfSource(tiles));
        var w = new World(rm);
        Add(w, "town");
        var outlands = ForkPlanes.Ensure(w, "outlands")!;
        var gates = outlands.Objects.OfType<Placeable>().Where(p => p.Locals.Strings.ContainsKey(ForkPlanePortals.PortalLocal)).ToList();
        Assert.Equal(18, gates.Count);                                   // sixteen outer planes, the Material and Sigil
        Assert.All(gates, g => Assert.True(g.Useable));
        Assert.Contains(gates, g => g.Locals.Strings[ForkPlanePortals.PortalLocal] == "baator");
        var merchant = Assert.Single(outlands.Objects.OfType<Placeable>(), p => p.Locals.Strings.ContainsKey(ForkPlanePortals.StoreLocal));
        Assert.Single(outlands.Objects.OfType<Store>(), s => s.Tag == merchant.Locals.Strings[ForkPlanePortals.StoreLocal]);

        var limbo = ForkPlanes.Ensure(w, "limbo")!;
        Assert.True(ForkPlaneHazards.Stable(limbo, new Vector3(40, 40, 0)));
        Assert.False(ForkPlaneHazards.Stable(limbo, new Vector3(5, 5, 0)));
        var back = Assert.Single(limbo.Objects.OfType<Placeable>(), p => p.Locals.Strings.ContainsKey(ForkPlanePortals.PortalLocal));
        Assert.Equal("outlands", back.Locals.Strings[ForkPlanePortals.PortalLocal]);
        var fire = ForkPlanes.Ensure(w, "fire")!;
        Assert.Equal("zh_g8_m_fire", Assert.Single(fire.Objects.OfType<Store>()).Locals.Strings[ForkPlanePortals.StockLocal]);

        // Sigil: only its gate leads there, and it is the Outlands with normal magic, no natives and a ring of keyed doors
        var sigilGate = Assert.Single(gates, g => g.Locals.Strings.ContainsKey(ForkPlanePortals.AreaLocal));
        var c = Put(w, outlands, new Creature { Race = 6 });
        Assert.DoesNotContain(ForkPlanes.Entries(w, "outlands"), e => e.Area?.SourceResRef == "owp_sigil");
        OpenWinter.Game.WorldObjects.DoorService.Use(w, sigilGate, c);
        var sigil = c.Area!;
        Assert.Equal("owp_sigil", sigil.SourceResRef);
        Assert.Equal("outlands", ForkPlanes.Of(w, sigil));
        Assert.Equal(0, ForkPlaneHazards.SpireMiles(sigil));
        Assert.Empty(w.System<ForkPlaneSystem>().Encounters.TablesOf(sigil));
        Assert.DoesNotContain(ForkPlanes.Entries(w, "outlands"), e => e.Area == sigil);       // plane shift never lands in Sigil
        var doors = sigil.Objects.OfType<Placeable>().Where(p => p.Locals.Strings.ContainsKey(ForkPlanePortals.PortalLocal)).ToList();
        Assert.Equal(28, doors.Count);                                                       // 20 keyed, outlands, material, inn, five wards
        Assert.Equal(20, doors.Count(d => d.Locals.Strings.ContainsKey(ForkPlanePortals.KeyLocal)));
        Assert.Equal(2, sigil.Objects.OfType<Store>().Count());
        var toOutlands = Assert.Single(doors, d => d.Locals.Strings.GetValueOrDefault(ForkPlanePortals.AreaLocal) == "owp_outlands");
        OpenWinter.Game.WorldObjects.DoorService.Use(w, toOutlands, c);
        Assert.Same(outlands, c.Area);
        OpenWinter.Game.WorldObjects.DoorService.Use(w, sigilGate, c);
        Assert.Same(sigil, c.Area);                                                          // the same Sigil, not a second one

        // its inn (thv01, an interior): in through its door, out onto Sigil's street
        var toInn = Assert.Single(doors, d => d.Locals.Strings.GetValueOrDefault(ForkPlanePortals.AreaLocal) == "owp_sigilinn");
        OpenWinter.Game.WorldObjects.DoorService.Use(w, toInn, c);
        var inn = c.Area!;
        Assert.Equal("owp_sigilinn", inn.SourceResRef);
        Assert.Equal("outlands", ForkPlanes.Of(w, inn));
        Assert.Empty(w.System<ForkPlaneSystem>().Encounters.TablesOf(inn));
        Assert.Equal("OW_PLANE_SHOP_SIGIL_INN", Assert.Single(inn.Objects.OfType<Store>()).Tag);
        var outOfInn = Assert.Single(inn.Objects.OfType<Placeable>(), p => p.Locals.Strings.ContainsKey(ForkPlanePortals.PortalLocal));
        OpenWinter.Game.WorldObjects.DoorService.Use(w, outOfInn, c);
        Assert.Same(sigil, c.Area);

        // the other five wards through the market's arches, their faction halls, and back
        Assert.True(ForkSigil.InSigil(sigil));
        var arches = doors.Where(d => d.Tag == "OW_SIGIL_WARD_GATE").ToList();
        Assert.Equal(5, arches.Count);
        int halls = 0;
        foreach (var arch in arches)
        {
            OpenWinter.Game.WorldObjects.DoorService.Use(w, arch, c);
            var ward = c.Area!;
            Assert.StartsWith("owp_sig_", ward.SourceResRef);
            Assert.True(ForkSigil.InSigil(ward));
            Assert.Equal("outlands", ForkPlanes.Of(w, ward));
            Assert.Contains(ward.Objects.OfType<Placeable>(), p => p.Tag == "OW_SIGIL_PLAQUE");
            var wardDoors = ward.Objects.OfType<Placeable>().Where(p => p.Locals.Strings.ContainsKey(ForkPlanePortals.PortalLocal)).ToList();
            foreach (var hallDoor in wardDoors.Where(d => d.Tag == "OW_SIGIL_HQ_GATE"))
            {
                OpenWinter.Game.WorldObjects.DoorService.Use(w, hallDoor, c);
                var hall = c.Area!;
                Assert.StartsWith("owp_sigf_", hall.SourceResRef);
                Assert.True(ForkSigil.InSigil(hall));
                Assert.Contains(hall.Objects.OfType<Placeable>(), p => p.Tag == "OW_SIGIL_PLAQUE");
                OpenWinter.Game.WorldObjects.DoorService.Use(w, Assert.Single(hall.Objects.OfType<Placeable>(),
                    p => p.Locals.Strings.ContainsKey(ForkPlanePortals.PortalLocal)), c);
                Assert.Same(ward, c.Area);
                halls++;
            }
            OpenWinter.Game.WorldObjects.DoorService.Use(w, Assert.Single(wardDoors, d => d.Tag == "OW_SIGIL_WARD_GATE"), c);
            Assert.Same(sigil, c.Area);
        }
        Assert.Equal(12, halls);

        // sealed but for its portals; who hurts a dabus is mazed, alone, and a wish (here: the script's mark) frees him
        Assert.Equal(PlaneTravelResult.Blocked, ForkPlanes.Travel(w, c, "baator"));
        Assert.Same(sigil, c.Area);
        var dabus = Put(w, sigil, new Creature { Race = 20 });
        dabus.Locals.Ints[ForkSigil.DabusLocal] = 1;
        dabus.LastDamager = c.Id;
        ForkSigil.Step(w);
        var maze = c.Area!;
        Assert.True(ForkSigil.IsMaze(maze));
        Assert.Equal("owp_sig_maze", maze.SourceResRef);
        Assert.Equal(PlaneTravelResult.Blocked, ForkPlanes.Travel(w, c, "baator"));
        Assert.Same(maze, ForkSigil.Maze(w, c));                                            // no second maze
        if (maze.Walkmesh.HighestGround(c.Position.X, c.Position.Y) != null)                  // with the tilesets there
        {
            Assert.False(ForkSigil.Seek(w, c, _ => 1));                                     // the way out is hidden first
            var exit = c.Locals.Locations[ForkSigil.ExitLocal];                             // on ground he can walk to, away from him
            Assert.Equal(maze.Id, exit.Area);
            Assert.NotNull(maze.MovementPathfinder.FindPath(c.Position, exit.Position));
            Assert.True(Vector3.Distance(c.Position, exit.Position) > ForkSigil.ExitReach);
            c.Locals.Locations[ForkSigil.ExitLocal] = c.Location;
        }
        c.Locals.Ints[ForkSigil.FreeLocal] = 1;
        ForkSigil.Step(w);
        Assert.Same(sigil, c.Area);
    }

    [DataFact]
    public void AStoreGetsItsPlanarWaresOnce()
    {
        var w = Make();
        var a = Add(w, "town");
        var s = new Store();
        s.Locals.Strings[ForkPlanePortals.StockLocal] = "nw_wswls001; nw_waxbt001";
        w.Register(s);
        w.AddToArea(s, a, new Vector3(2, 2, 0), 0);
        ForkPlanePortals.Stock(w, s);
        ForkPlanePortals.Stock(w, s);
        Assert.Equal(["nw_wswls001", "nw_waxbt001"], s.Inventory.Select(i => i.ResRef));
        Assert.All(s.Inventory, i => Assert.True(i.Infinite));
    }

    [DataFact]
    public void TravelGoesToTheEntryNotesTheWayBackAndIsBarredByAnAnchor()
    {
        var w = Make();
        var town = Add(w, "town");
        var hell = Add(w, "hell01");
        var gate = Entry(w, hell, new Vector3(3, 3, 0));
        var c = Put(w, town, new Creature { Race = Human });

        Assert.Equal(PlaneTravelResult.Arrived, ForkPlanes.Travel(w, c, "material"));                        // already there
        Assert.Same(town, c.Area);
        Assert.Equal(PlaneTravelResult.NoSuchPlace, ForkPlanes.Travel(w, c, "astral"));
        c.Locals.Ints["PRC_DISABLE_CREATURE_TELEPORT"] = 1;
        Assert.Equal(PlaneTravelResult.Blocked, ForkPlanes.Travel(w, c, "baator"));
        Assert.Same(town, c.Area);
        c.Locals.Ints.Remove("PRC_DISABLE_CREATURE_TELEPORT");
        hell.Locals.Ints["PRC_DISABLE_TELEPORTATION_IN_AREA"] = 2;
        Assert.Equal(PlaneTravelResult.Blocked, ForkPlanes.Travel(w, c, "baator"));
        Assert.Equal(PlaneTravelResult.Arrived, ForkPlanes.Travel(w, c, "baator", flags: PlaneTravelFlags.IgnoreAnchor | PlaneTravelFlags.Precise));
        Assert.Same(hell, c.Area);
        Assert.True(Vector3.Distance(c.Position, gate.Position) < 2f);
        Assert.True(ForkPlanes.IsExtraplanar(w, c));
        Assert.Equal(town.Id, c.Locals.Locations["OW_PLANE_RETURN"].Area);

        Assert.Equal(PlaneTravelResult.Arrived, ForkPlanes.Travel(w, c, "material"));                       // back where it left
        Assert.Same(town, c.Area);
        Assert.False(ForkPlanes.IsExtraplanar(w, c));

        Assert.Equal(PlaneTravelResult.Arrived, ForkPlanes.Travel(w, c, "", gate, PlaneTravelFlags.IgnoreAnchor));   // a named entry tells the plane
        Assert.Same(hell, c.Area);
    }

    [DataFact]
    public void AGemDragonsPlanarTravelGoesOnlyBetweenTheMaterialAndTheInnerPlanes()
    {
        var w = Make();
        var town = Add(w, "town");
        var fire = Add(w, "fire01", "fire");
        Entry(w, fire, new Vector3(3, 3, 0));
        var heaven = Add(w, "heaven01", "celestia");
        Entry(w, heaven, new Vector3(3, 3, 0));
        var dragon = Put(w, town, new Creature { Race = Human });
        const PlaneTravelFlags gem = PlaneTravelFlags.MaterialInner | PlaneTravelFlags.Precise;

        Assert.Equal(PlaneTravelResult.Blocked, ForkPlanes.Travel(w, dragon, "celestia", flags: gem));   // an Outer Plane
        Assert.Same(town, dragon.Area);
        Assert.Equal(PlaneTravelResult.Arrived, ForkPlanes.Travel(w, dragon, "fire", flags: gem));
        Assert.Same(fire, dragon.Area);
        Assert.Equal(PlaneTravelResult.Blocked, ForkPlanes.Travel(w, dragon, "celestia", flags: gem));   // inner to outer
        dragon.Locals.Ints["PRC_DimAnch"] = 1;
        Assert.Equal(PlaneTravelResult.Blocked, ForkPlanes.Travel(w, dragon, "material", flags: gem));   // supernatural: anchored
        dragon.Locals.Ints.Remove("PRC_DimAnch");
        Assert.Equal(PlaneTravelResult.Arrived, ForkPlanes.Travel(w, dragon, "material", flags: gem));
        Assert.Same(town, dragon.Area);
    }

    [DataFact]
    public void TheScriptsFindThisSystemAndItsTraitNumbers()
    {
        var w = Make();
        var rules = ForkPlaneRules.Of(w);
        Assert.IsType<ForkPlaneSystem>(rules);
        Assert.Equal(3, rules.Trait("baator", ForkPlaneSystem.TraitKind));                                // outer
        Assert.Equal(3, rules.Trait("baator", ForkPlaneSystem.TraitGoodEvil));                            // evil, mild
        Assert.Equal(1, rules.Trait("baator", ForkPlaneSystem.TraitLawChaos));                            // law, mild
        Assert.Equal(3, rules.Trait("astral", ForkPlaneSystem.TraitTime));                                // timeless
        Assert.Equal(1, rules.Trait("fire", ForkPlaneSystem.TraitGravity));                               // heavy, from the table
        Assert.Equal(0, rules.Trait("material", ForkPlaneSystem.TraitGravity));
        Assert.Equal(1, rules.Trait("limbo", ForkPlaneSystem.TraitMagic));                                // wild
        Assert.Null(rules.Trait("material", 99));

        var town = Add(w, "town");
        var hell = Add(w, "hell01");
        var pocket = Add(w, "nw_7", "genesis_1");
        pocket.Locals.Strings["OW_PLANE_NAME"] = "Mordenkainen's Pocket";
        var gate = Entry(w, hell, new Vector3(3, 3, 0));
        var c = Put(w, town, new Creature { Race = Human });
        var where = rules.Destinations(c);
        Assert.DoesNotContain(where, d => d.Plane == "material");
        Assert.Contains(where, d => d.Plane == "baator" && d.Name == "Baator" && d.Entry == null);
        Assert.Contains(where, d => d.Plane == "genesis_1" && d.Name == "Mordenkainen's Pocket");
        Assert.DoesNotContain(where, d => d.Plane == "astral");                                          // no place there

        Assert.Equal(ForkPlaneRules.BadArgument, rules.Travel(c, " ", null, 0, 0));
        Assert.Equal(ForkPlaneRules.NoSuchPlane, rules.Travel(c, "astral", null, 0, 0));
        Assert.Equal(ForkPlaneRules.Done, rules.Travel(c, "baator", null, ForkPlaneRules.Precise, 0));
        Assert.Same(hell, c.Area);
        Assert.Equal([gate], rules.Entries("baator"));
        rules.SetHome(c, " Baator ");
        Assert.Equal("baator", rules.HomeOf(c));
        Assert.False(rules.IsExtraplanar(c));
    }

    [DataFact]
    public void AnAreasGravityIsItsOwnWordOrNumberElseItsPlanes()
    {
        var w = Make();
        var a = new Area();
        Assert.Equal(0, ForkPlanes.GravityCode(w, a));                                   // the Material Plane
        a.Locals.Strings[ForkPlanes.PlaneLocal] = "astral";
        Assert.Equal(5, ForkPlanes.GravityCode(w, a));                                   // subjective
        a.Locals.Strings["OW_PLANE_GRAVITY"] = " Heavy ";
        Assert.Equal(1, ForkPlanes.GravityCode(w, a));
        a.Locals.Strings["OW_PLANE_GRAVITY"] = "3";
        Assert.Equal(3, ForkPlanes.GravityCode(w, a));
        a.Locals.Strings["OW_PLANE_GRAVITY"] = "sideways";
        Assert.Equal(0, ForkPlanes.GravityCode(w, a));                                   // nobody spells it so
        Assert.Null(ForkPlaneSystem.TraitOf(w, a, ForkPlaneSystem.TraitGravity));
        a.Locals.Strings[ForkPlanes.PlaneLocal] = "mechanus";
        a.Locals.Strings.Remove("OW_PLANE_GRAVITY");
        Assert.Equal(4, ForkPlanes.GravityCode(w, a));
        Assert.Equal(3, ForkPlaneSystem.TraitOf(w, a, ForkPlaneSystem.TraitKind));       // outer
        Assert.Equal("trap", ForkPlanes.Info(w, "hades")["Special"]);                    // the rest of each plane's page
        Assert.Equal("class+10", ForkPlanes.Info(w, "positive")["Special"]);
        Assert.Equal("", ForkPlanes.Info(w, "mechanus")["Special"]);
    }

    sealed class NullConnection : IConnection
    {
        public int Id => 0;
        public bool IsConnected => true;
        public void Send(byte[] message, bool reliable = true) { }
        public bool TryReceive(out byte[] message) { message = Array.Empty<byte>(); return false; }
        public void Disconnect() { }
    }

    [DataFact]
    public void APlayerHasSeenItsHomePlaneAndEveryPlaneItHasStoodOn()
    {
        var w = Make();
        var hell = Add(w, "hell01");
        var pc = Put(w, hell, new Creature { Race = Human });
        pc.Player = new PlayerSession { Connection = new NullConnection(), PlayerName = "pc" };
        var npc = Put(w, hell, new Creature { Race = Human });
        Assert.True(ForkPlaneSystem.HasSeen(w, pc, "material"));                 // its home plane
        Assert.False(ForkPlaneSystem.HasSeen(w, pc, "baator"));
        var system = new ForkPlaneSystem(w);
        system.Step(0.5f);
        Assert.False(ForkPlaneSystem.HasSeen(w, pc, "baator"));                  // not yet a moment there
        system.Step(0.6f);
        Assert.True(ForkPlaneSystem.HasSeen(w, pc, " Baator "));
        Assert.Equal(1, pc.Locals.Ints["OW_PLANE_SEEN_BAATOR"]);
        Assert.False(ForkPlaneSystem.HasSeen(w, npc, "baator"));                 // only players are noted
    }

    [DataFact]
    public void TuningForksGoToPlaneShiftersStoresAndCreaturesFromOtherPlanes()
    {
        var w = Make();
        var home = Add(w, "town");
        var hell = Add(w, "hell01");
        var outlands = Add(w, "sigil", "outlands");
        var pc = Put(w, home, new Creature { Race = Human });
        pc.Player = new PlayerSession { Connection = new NullConnection(), PlayerName = "pc" };
        var cls = new CreatureClass { Class = 2, Level = 9 };
        pc.Classes.Add(cls);
        int Count(GameObject o) => Game.Inventory.InventorySystem.InventoryList(o)!.Count;
        ForkPlaneForks.Step(w);
        Assert.Equal(0, Count(pc));                                              // no plane shift yet
        cls.Memorized[5].Add((20600, 0, true));
        ForkPlaneForks.Step(w);
        Assert.Equal("zh_g8_fork00", Assert.Single(Game.Inventory.InventorySystem.InventoryList(pc)!).ResRef);
        ForkPlaneForks.Step(w);
        Assert.Equal(1, Count(pc));                                              // once

        Store Shop(Area a) { var s = new Store(); w.Register(s); w.AddToArea(s, a, new Vector3(2, 2, 0), 0); return s; }
        var townShop = Shop(home);
        var hellShop = Shop(hell);
        var hub = Shop(outlands);
        ForkPlaneForks.Step(w);
        Assert.Equal(["zh_g8_forkb"], townShop.Inventory.Select(i => i.ResRef));
        Assert.Equal(["zh_g8_forkb", "zh_g8_fork17", "zh_g8_fork00"], hellShop.Inventory.Select(i => i.ResRef));
        Assert.Equal(28, hub.Inventory.Count);
        Assert.All(hub.Inventory, i => Assert.True(i.Infinite));
        ForkPlaneForks.Step(w);
        Assert.Equal(28, hub.Inventory.Count);                                   // stocked once

        w.Module.Locals.Ints[ForkPlaneForks.DropChanceLocal] = 100;
        var devil = Put(w, hell, new Creature { Race = Outsider });
        devil.Locals.Strings[ForkPlanes.HomeLocal] = "baator";
        var summoned = Put(w, hell, new Creature { Race = Outsider, AssociateType = 7 });
        summoned.Locals.Strings[ForkPlanes.HomeLocal] = "baator";
        var local = Put(w, home, new Creature { Race = Human });
        ForkPlaneForks.Step(w);
        Assert.Equal("zh_g8_fork17", Assert.Single(Game.Inventory.InventorySystem.InventoryList(devil)!).ResRef);
        Assert.Equal(0, Count(summoned));
        Assert.Equal(0, Count(local));

        w.Module.Locals.Ints[OpenWinter.Game.Skills.SkillSystem.ClassicRulesVariable] = 1;   // classic plane shift needs no fork
        var later = Shop(hell);
        ForkPlaneForks.Step(w);
        Assert.Empty(later.Inventory);
    }
}
