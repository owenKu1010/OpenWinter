using System.Numerics;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Net;
using Xunit;
using Outcome = OpenWinter.Game.Rules.ForkPlaneMagic.Outcome;

namespace OpenWinter.Tests;

/// <summary>Layers, Limbo, Pandemonium's wind, the planes that bind, the Outlands' Spire, the natives, and gravity's weight (DMG 3.5 p.148–167).</summary>
public class ForkPlaneHazardsTests
{
    const int Fireball = 58;

    static World Make()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var w = new World(rm);
        var planes = w.System<ForkPlaneSystem>();
        planes.Energy.Dice = planes.Hazards.Dice = planes.Magic.Dice = planes.Encounters.Dice = _ => 1;   // a save of 1 fails, a die shows 1
        return w;
    }

    static Area Add(World w, string plane, string layer = "")
    {
        var a = new Area { ResRef = "a" + w.Areas.Count };
        a.Locals.Strings["OW_PLANE"] = plane;
        if (layer.Length > 0) a.Locals.Strings[ForkPlanes.LayerLocal] = layer;
        w.Register(a);
        w.Areas.Add(a);
        return a;
    }

    static Creature Put(World w, Area a, int race = 6)
    {
        var c = new Creature { Race = (ushort)race };
        c.Abilities[NwRules.AbilityCon] = 10;
        c.BaseHitPoints = c.MaxHitPoints = c.CurrentHitPoints = 100;
        w.Register(c);
        w.AddToArea(c, a, new Vector3(1, 1, 0), 0);
        CreatureRules.SyncHitPoints(w, c);
        return c;
    }

    static SpellCastInfo Cast(int level) => new() { SpellId = Fireball, SpellLevel = level, CasterLevel = 5, Target = 12345 };

    [DataFact]
    public void LayersChangeTheirPlanesTraits()
    {
        var w = Make();
        var cania = Add(w, "baator", "Cania");
        Assert.Equal("cold", ForkPlanes.Trait(w, cania, "Element"));
        Assert.Equal("fire", ForkPlanes.Trait(w, Add(w, "baator", "phlegethos"), "Element"));
        Assert.Equal("", ForkPlanes.Trait(w, Add(w, "baator", "avernus"), "Element"));
        var pc = Put(w, cania);
        w.System<ForkPlaneSystem>().Energy.Round(pc);
        Assert.Equal(97, HitPoints.Current(pc));                                     // 3d10 cold of ones

        var at = new Vector3(1, 1, 0);
        Assert.Equal(Gravity.Objective, ForkGravity.Of(w, Add(w, "pandemonium"), at));
        Assert.Equal(Gravity.Normal, ForkGravity.Of(w, Add(w, "pandemonium", "phlegethon"), at));
    }

    [DataFact]
    public void RawLimboDriftsThroughTheFourElementsButStablePlacesAreCalm()
    {
        var w = Make();
        var limbo = Add(w, "limbo");
        var seen = new HashSet<int>();
        for (int x = 0; x < 40; x++) seen.Add(ForkPlaneHazards.LimboElement(limbo, new Vector3(x * 12f, 0, 0), 7));
        Assert.Equal([1, 2, 3, 4], seen.Order());
        Assert.Equal(ForkPlaneHazards.LimboElement(limbo, new Vector3(1, 1, 0), 3), ForkPlaneHazards.LimboElement(limbo, new Vector3(11, 11, 0), 3));   // one region

        var pc = Put(w, limbo);
        int element = w.System<ForkPlaneSystem>().Energy.Traits(pc).Element;
        Assert.InRange(element, 1, 4);
        limbo.Locals.Ints[ForkPlaneHazards.StableLocal] = 1;
        Assert.Equal(0, w.System<ForkPlaneSystem>().Energy.Traits(pc).Element);

        var magic = w.System<ForkPlaneSystem>().Magic;
        var info = Cast(3);
        Assert.Equal(Outcome.Go, magic.Check(pc, info, false));                     // stable: no wild check, so no surge back on the caster
        Assert.Equal(12345u, info.Target);
        Assert.Equal(20, ForkPlaneHazards.WildDc(w, pc));
    }

    [DataFact]
    public void PandemoniumsWindSpoilsShotsAndBlowsTinyCreaturesOver()
    {
        var w = Make();
        var pan = Add(w, "pandemonium");
        var big = Put(w, pan);
        var tiny = Put(w, pan);
        tiny.Size = 1;
        Assert.Equal(-2, ForkPlaneHazards.RangedPenalty(w, big));
        Assert.Equal(0, ForkPlaneHazards.RangedPenalty(w, Put(w, Add(w, "material"))));
        var hazards = w.System<ForkPlaneSystem>().Hazards;
        hazards.Blow(big);
        hazards.Blow(tiny);
        Assert.False(ForkProne.Prone(big));
        Assert.True(ForkProne.Prone(tiny));
        var gas = Put(w, pan);                                                   // 接口 323: a gaseous Medium creature
        gas.Locals.Ints[ForkWindBlown.BlownLocal] = 1;
        hazards.Blow(gas);
        Assert.True(ForkProne.Prone(gas));
    }

    [DataFact]
    public void HadesBindsWhoFailsTheWeeklyWillSaveAndOutsidersAreSpared()
    {
        var w = Make();
        var hades = Add(w, "hades");
        var pc = Put(w, hades);
        var fiend = Put(w, hades, race: 20);
        var hazards = w.System<ForkPlaneSystem>().Hazards;
        hazards.Stay(pc, 100);
        Assert.Null(ForkPlaneHazards.TrappedOn(pc));                                  // not a week yet
        hazards.Stay(pc, 68);
        hazards.Stay(fiend, 168);
        Assert.Equal("hades", ForkPlaneHazards.TrappedOn(pc));
        Assert.Null(ForkPlaneHazards.TrappedOn(fiend));

        Add(w, "material");
        Assert.Equal(PlaneTravelResult.Unwilling, ForkPlanes.Travel(w, pc, "material"));
        ForkPlaneHazards.Free(pc);
        Assert.Equal(PlaneTravelResult.Arrived, ForkPlanes.Travel(w, pc, "material"));
    }

    [DataFact]
    public void TheSpireHindersAndThenStopsMagicTheCloserOneIs()
    {
        Assert.Equal(10, ForkPlaneHazards.Hindered(1200));
        Assert.Equal(9, ForkPlaneHazards.Hindered(1100));
        Assert.Equal(8, ForkPlaneHazards.Hindered(950));
        Assert.Equal(2, ForkPlaneHazards.Hindered(400));
        Assert.Equal(0, ForkPlaneHazards.Hindered(300));
        Assert.Equal(10, ForkPlaneHazards.Restricted(1000));
        Assert.Equal(9, ForkPlaneHazards.Restricted(900));
        Assert.Equal(2, ForkPlaneHazards.Restricted(200));
        Assert.Equal(0, ForkPlaneHazards.Restricted(100));

        var w = Make();
        var magic = w.System<ForkPlaneSystem>().Magic;
        var far = Add(w, "outlands");
        far.Locals.Ints[ForkPlaneHazards.SpireLocal] = 650;                            // hindered from 5th, restricted from 7th
        var c = Put(w, far);
        Assert.Equal(Outcome.Go, magic.Check(c, Cast(3), false));
        Assert.Equal(Outcome.Lost, magic.Check(c, Cast(5), false));                   // Spellcraft DC 35
        Assert.Equal(Outcome.Lost, magic.Check(c, Cast(7), true));                    // even an item's
        Assert.False(ForkPlaneHazards.AstralCut(w, far));
        far.Locals.Ints[ForkPlaneHazards.SpireLocal] = 450;
        Assert.True(ForkPlaneHazards.AstralCut(w, far));
        Assert.Equal(PlaneTravelResult.Blocked, ForkPlanes.Travel(w, c, "astral"));
    }

    [DataFact]
    public void NativesComeFromThePlanesTables()
    {
        var w = Make();
        var enc = w.System<ForkPlaneSystem>().Encounters;
        var baator = Add(w, "baator");
        Assert.Equal(["infernal"], enc.TablesOf(baator));
        Assert.Equal(4, enc.TablesOf(Add(w, "outlands")).Length);
        Assert.Empty(enc.TablesOf(Add(w, "material")));
        var none = Add(w, "abyss");
        none.Locals.Strings[ForkPlaneEncounters.TablesLocal] = "none";
        Assert.Empty(enc.TablesOf(none));

        var pc = Put(w, baator);
        enc.Dice = sides => sides;                                                   // d% 100 on the infernal table: a nightmare (the hag isn't there)
        var came = enc.Come(baator, pc);
        var one = Assert.Single(came);
        Assert.Equal("x3_nightmare001", one.ResRef, ignoreCase: true);
        Assert.Equal(1, one.Faction);
        Assert.Empty(enc.Come(baator, pc));                                           // not while that one lives
    }

    [DataFact]
    public void HeavyGravityDoublesTheLoadAndLightHalvesIt()
    {
        var world = new World(ResMan.ForClient(TestData.Paths, [], ""));
        var area = new Area(); world.Register(area); world.Areas.Add(area);
        var pc = world.Creatures.FromTemplate(new GffStruct());
        pc.Abilities[0] = 10;
        world.AddToArea(pc, area, default, 0);
        for (int left = 500; left > 0; left -= 50) world.Inventory.CreateOn("nw_wthdt001", pc, 50, "GRAVLOAD");   // 50 lbs: under the 86 of Strength 10
        Assert.Equal(0, world.Inventory.Rules.Encumbrance(pc));
        area.Locals.Ints[ForkGravity.GravityLocal] = (int)Gravity.Heavy;
        Assert.Equal(1, world.Inventory.Rules.Encumbrance(pc));                         // 100 lbs: encumbered, not yet over the 110
        for (int left = 500; left > 0; left -= 50) world.Inventory.CreateOn("nw_wthdt001", pc, 50, "GRAVLOAD");
        area.Locals.Ints[ForkGravity.GravityLocal] = (int)Gravity.Light;
        Assert.Equal(0, world.Inventory.Rules.Encumbrance(pc));                         // 100 lbs that weigh 50
        area.Locals.Ints.Remove(ForkGravity.GravityLocal);
        Assert.Equal(1, world.Inventory.Rules.Encumbrance(pc));
    }
    [DataFact]
    public void PortalsTakeThePartyToTheirPlaneAndAskForTheirKey()
    {
        var w = Make();
        var sigil = Add(w, "outlands");
        var baator = Add(w, "baator");
        var gate = new Waypoint { Tag = "AVERNUS_GATE" };
        gate.Locals.Ints[ForkPlanes.EntryLocal] = 1;
        w.Register(gate);
        w.AddToArea(gate, baator, new Vector3(9, 9, 0), 0);
        var door = new Placeable { Tag = "PORTAL", Useable = true };
        door.Locals.Strings[ForkPlanePortals.PortalLocal] = "baator";
        door.Locals.Strings[ForkPlanePortals.ToLocal] = "AVERNUS_GATE";
        door.Locals.Strings[ForkPlanePortals.KeyLocal] = "RUSTY_NAIL";
        w.Register(door);
        w.AddToArea(door, sigil, new Vector3(2, 2, 0), 0);
        var c = Put(w, sigil);

        OpenWinter.Game.WorldObjects.DoorService.Use(w, door, c);
        Assert.Same(sigil, c.Area);                                                   // no key, no way
        w.Inventory.CreateOn("nw_wthdt001", c, 1, "RUSTY_NAIL");
        OpenWinter.Game.WorldObjects.DoorService.Use(w, door, c);
        Assert.Same(baator, c.Area);
        Assert.Equal(new Vector3(9, 9, 0), c.Position);

        Assert.False(ForkPlanePortals.Use(w, new Placeable(), c));                    // a plain placeable is no portal
    }

    /// <summary>Request 266: a player clicking a portal set by locals alone (no OnUsed, no dialogue) goes through.</summary>
    [DataFact]
    public void ClickingAPortalWithoutAScriptUsesIt()
    {
        var w = Make();
        var here = Add(w, "outlands");
        var baator = Add(w, "baator");
        var gate = new Waypoint { Tag = "AVERNUS_GATE" };
        gate.Locals.Ints[ForkPlanes.EntryLocal] = 1;
        w.Register(gate);
        w.AddToArea(gate, baator, new Vector3(9, 9, 0), 0);
        var door = new Placeable { Tag = "PORTAL", Useable = true };
        door.Locals.Strings[ForkPlanePortals.PortalLocal] = "baator";
        door.Locals.Strings[ForkPlanePortals.ToLocal] = "AVERNUS_GATE";
        w.Register(door);
        w.AddToArea(door, here, new Vector3(2, 2, 0), 0);
        var c = Put(w, here);

        Assert.Equal(OpenWinter.Game.ActionStatus.Done,
            new OpenWinter.Game.Conversations.InteractAction { Target = door.Id, Clicked = true }.Step(w, c, 0.1f));
        Assert.Same(baator, c.Area);
        Assert.Equal(new Vector3(9, 9, 0), c.Position);
    }

    [DataFact]
    public void SigilLetsOnlyItsPortalsInOrOutAndTheLadyFlaysHerWorshippers()
    {
        var w = Make();
        var sigil = Add(w, "outlands");
        sigil.Locals.Ints[ForkSigil.SigilLocal] = 1;
        var baator = Add(w, "baator");
        var gate = new Waypoint { Tag = "AVERNUS_GATE" };
        gate.Locals.Ints[ForkPlanes.EntryLocal] = 1;
        w.Register(gate);
        w.AddToArea(gate, baator, new Vector3(9, 9, 0), 0);
        var mark = new Waypoint { Tag = "SIGIL_MARK" };
        w.Register(mark);
        w.AddToArea(mark, sigil, new Vector3(5, 5, 0), 0);
        var c = Put(w, sigil);

        Assert.Equal(PlaneTravelResult.Blocked, ForkPlanes.Travel(w, c, "baator"));
        Assert.Equal(PlaneTravelResult.Blocked, ForkPlanes.Travel(w, c, "baator", null, PlaneTravelFlags.IgnoreAnchor));   // not even so
        Assert.Equal(PlaneTravelResult.Arrived, ForkPlanes.Travel(w, c, "baator", gate, PlaneTravelFlags.Portal));
        Assert.Same(baator, c.Area);
        Assert.Equal(PlaneTravelResult.Blocked, ForkPlanes.Travel(w, c, "outlands", mark));                              // nor in
        Assert.Same(baator, c.Area);
        Assert.Equal(PlaneTravelResult.Arrived, ForkPlanes.Travel(w, c, "outlands", mark, PlaneTravelFlags.Portal));
        Assert.Same(sigil, c.Area);

        c.Deity = "Lady of Pain";
        Assert.True(ForkSigil.WorshipsHer(c));
        var elsewhere = Put(w, baator);
        elsewhere.Deity = "痛苦女士";
        ForkSigil.Step(w);
        Assert.True(c.IsDead);
        Assert.False(elsewhere.IsDead);                                             // only in her city
        Assert.Null(ForkSigil.Maze(w, Put(w, sigil)));                               // no maze in this module to send anyone to
    }

    [DataFact]
    public void ALoneCharacterCanBuyAWishOrSearchItsWayOutOfAMaze()
    {
        var w = Make();
        var hades = Add(w, "hades");
        var pc = Put(w, hades);
        pc.Player = new PlayerSession { Connection = LoopbackConnection.CreatePair().Server, PlayerName = "pc" };
        pc.Locals.Strings[ForkPlaneHazards.TrappedLocal] = "hades";
        var shrine = new Placeable();
        shrine.Locals.Ints[ForkPlanePortals.UnbindLocal] = 100;
        w.Register(shrine);
        w.AddToArea(shrine, hades, new Vector3(5, 5, 0), 0);
        Assert.True(ForkPlanePortals.Use(w, shrine, pc));
        Assert.Equal("hades", ForkPlaneHazards.TrappedOn(pc));                        // no gold, no wish
        w.Inventory.AddGold(pc, 150);
        ForkPlanePortals.Use(w, shrine, pc);
        Assert.Null(ForkPlaneHazards.TrappedOn(pc));
        Assert.Equal(50, pc.Gold);

        var sigil = new Area { ResRef = ForkSigil.SigilBlueprint };
        sigil.Locals.Strings["OW_PLANE"] = "outlands";
        w.Register(sigil);
        w.Areas.Add(sigil);
        var maze = Add(w, "outlands");
        maze.Locals.Ints[ForkSigil.MazeAreaLocal] = 1;
        var lost = Put(w, maze);
        lost.Player = new PlayerSession { Connection = LoopbackConnection.CreatePair().Server, PlayerName = "lost" };
        lost.Locals.Locations[ForkSigil.ExitLocal] = lost.Location;
        Assert.False(ForkSigil.Seek(w, lost, _ => 1));                                // the way slips
        Assert.Equal(1, lost.Locals.Ints[ForkSigil.TriesLocal]);
        lost.Locals.Locations[ForkSigil.ExitLocal] = lost.Location;
        lost.Locals.Ints[ForkSigil.TriesLocal] = 20;                                  // enough tries and anyone finds it
        Assert.True(ForkSigil.Seek(w, lost, _ => 1));
        Assert.NotSame(maze, lost.Area);
    }
}
