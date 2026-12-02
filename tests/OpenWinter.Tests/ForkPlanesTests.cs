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
}
