using System.Numerics;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.DungeonMaster;
using OpenWinter.Game.Objects;
using OpenWinter.Game.WorldObjects;
using OpenWinter.Net;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>接口 511 and 512: a server-side dungeon master builds the scene (doors, solid placeables, transitions) and sets the mood (sky, light, music, sounds).</summary>
public class DMSceneryTests
{
    static readonly DmActor Ai = new("AI dungeon master");

    static (ModuleTransitionTests.Fixture F, World W, Area Area, Creature Pc, LoopbackConnection Client) Start()
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, client) = f.Join("Alice");
        var pc = session.Creature!;
        return (f, f.Server.World, pc.Area!, pc, client);
    }

    static List<NotifyMessage> Notes(LoopbackConnection client, string kind) => ModuleTransitionTests.Fixture.Drain(client)
        .Select(b => new MessageReader(b)).Where(r => r.Type == MessageType.Notify).Select(NotifyMessage.Read).Where(n => n.Kind == kind).ToList();

    static Waypoint Waypoint(World w, Area area, string tag, Vector3 at)
    {
        var wp = new Waypoint { Tag = tag };
        w.AddToArea(wp, area, at, 0);
        return wp;
    }

    [DataFact]
    public void ADoorIsSpawnedFromItsBlueprintWithItsWalkmeshAndAskedLikeTheRest()
    {
        var (f, w, area, pc, _) = Start(); using var _f = f;
        var at = pc.Position + new Vector3(2, 0, 0);
        var door = DMCreator.SpawnDoor(w, Ai, "nw_door_normal", area, at, 0);
        Assert.NotNull(door);
        Assert.Same(area, door!.Area); Assert.Equal("nw_door_normal", door.ResRef); Assert.NotEqual(0, door.WalkmeshOwner);
        Assert.Same(door, w.Get(door.Id));
        Assert.IsType<Door>(DMCreator.Spawn(w, Ai, "door", "nw_door_normal", area, at + new Vector3(0, 2, 0), 0));     // a kind of Spawn too
        Assert.Null(DMCreator.SpawnDoor(w, Ai, "no_such_door", area, at, 0));
        Assert.Null(Palettes.Kind("door"));                                                                                // not one of the client's palettes
        var guest = f.Server.Sessions.First();
        Assert.Null(DMCreator.Spawn(w, guest, "door", "nw_door_normal", area, at, 0));                                      // a player is no dungeon master
    }

    [DataFact]
    public void APlaceableMadeHereStandsInTheWayLikeOneTheAreaHad()
    {
        var (f, w, area, pc, _) = Start(); using var _f = f;
        int ground = area.Walkmesh.Triangles.Count;
        var chest = DMCreator.Spawn(w, Ai, "placeable", "plc_chest1", area, pc.Position + new Vector3(4, 0, 0), 0);
        Assert.IsType<Placeable>(chest);
        Assert.True(area.Walkmesh.Triangles.Any(t => t.Owner == (int)chest!.Id));
        Assert.True(area.Walkmesh.Triangles.Count > ground);
    }

    [DataFact]
    public void ADoorOrTriggerCanBeLinkedToADoorOrAWaypointInAnyArea()
    {
        var (f, w, area, pc, _) = Start(); using var _f = f;
        var door = DMCreator.SpawnDoor(w, Ai, "nw_door_normal", area, pc.Position + new Vector3(2, 0, 0), 0)!;
        var far = new Area { ResRef = "dm_far", Width = 1, Height = 1 }; w.Register(far); w.Areas.Add(far);
        var landing = Waypoint(w, far, "dm_landing", new Vector3(3, 3, 0));
        Assert.True(DMActions.LinkTransition(w, Ai, door, landing));
        Assert.Equal((uint)landing.Id, door.TransitionTargetId); Assert.True(door.TransitionResolved);
        Assert.Equal(("dm_landing", (byte)2), (door.LinkedTo, door.LinkedToFlags));
        Assert.Same(landing, TransitionService.ResolveTarget(w, door));
        // a door to a door; a trigger becomes a transition one
        var second = DMCreator.SpawnDoor(w, Ai, "nw_door_normal", area, pc.Position + new Vector3(0, 3, 0), 0)!;
        var trigger = new Trigger { Tag = "dm_plain", TriggerType = Trigger.TypeGeneric, Geometry = [new(0, 0, 0), new(1, 0, 0), new(1, 1, 0)] };
        w.AddToArea(trigger, area, pc.Position, 0);
        Assert.True(DMActions.LinkTransition(w, Ai, trigger, second));
        Assert.Equal(Trigger.TypeTransition, trigger.TriggerType); Assert.Equal((byte)1, trigger.LinkedToFlags);
        Assert.Same(second, TransitionService.ResolveTarget(w, trigger));
        // not these
        Assert.False(DMActions.LinkTransition(w, Ai, door, door));
        Assert.False(DMActions.LinkTransition(w, Ai, pc, landing));                                                      // a creature leads nowhere
        Assert.False(DMActions.LinkTransition(w, Ai, door, pc));
        Assert.False(DMActions.LinkTransition(w, Ai, door, new Waypoint { Tag = "nowhere" }));                           // in no area
        Assert.False(DMActions.LinkTransition(w, f.Server.Sessions.First(), door, landing));                             // not a dungeon master
    }

    [DataFact]
    public void ATransitionTriggerIsSpawnedWhereItIsWantedAndLeadsThere()
    {
        var (f, w, area, pc, _) = Start(); using var _f = f;
        var far = new Area { ResRef = "dm_far2", Width = 1, Height = 1 }; w.Register(far); w.Areas.Add(far);
        var landing = Waypoint(w, far, "dm_landing2", new Vector3(3, 3, 0));
        var at = pc.Position + new Vector3(5, 0, 0);
        var t = DMCreator.SpawnTransition(w, Ai, area, at, 2, landing);
        Assert.NotNull(t);
        Assert.Same(area, t!.Area); Assert.Equal(Trigger.TypeTransition, t.TriggerType); Assert.Equal("AreaTransition", t.Tag);
        Assert.Equal(4, t.Geometry.Count);
        Assert.Equal(4f, t.Geometry.Max(v => v.X) - t.Geometry.Min(v => v.X), 3);                                         // sides of twice the half size
        Assert.Same(landing, TransitionService.ResolveTarget(w, t));
        Assert.Equal("gate", DMCreator.SpawnTransition(w, Ai, area, at, 1, landing, "gate")!.Tag);
        Assert.Null(DMCreator.SpawnTransition(w, Ai, area, at, 0, landing));                                              // no size
        Assert.Null(DMCreator.SpawnTransition(w, Ai, area, at, 2, pc));                                                    // not a door or a waypoint
    }

    [DataFact]
    public void TheMoodOfAnAreaIsSetFromCSharpAndTheClientsToldAtOnce()
    {
        var (f, w, area, _, client) = Start(); using var _f = f;
        var env = AreaSettings.Of(w, area);
        Assert.True(DMActions.SetSky(w, Ai, area, 0)); // row 0 is no sky
        Notes(client, "area-skybox");
        Assert.True(DMActions.SetSky(w, Ai, area, 1));
        Assert.Equal(1, env.SkyBox);
        Assert.Single(Notes(client, "area-skybox"));
        Assert.False(DMActions.SetSky(w, Ai, area, -1));
        Assert.False(DMActions.SetSky(w, Ai, area, 99999));                                         // no such row of skyboxes.2da

        Assert.True(DMActions.SetLightDirection(w, Ai, area, 1, new Vector3(0, 0, 4)));
        Assert.True(env.SunDirectionSet); Assert.Equal(new Vector3(0, 0, 1), env.SunDirection);     // kept normalised
        Assert.True(DMActions.SetLightDirection(w, Ai, area, 0, new Vector3(1, 0, 0), 2f));
        Assert.True(env.MoonDirectionSet);
        Assert.Equal(2, Notes(client, "area-light-direction").Count);
        Assert.False(DMActions.SetLightDirection(w, Ai, area, 1, Vector3.Zero));
        Assert.False(DMActions.SetLightDirection(w, Ai, area, 2, Vector3.UnitX));
        Assert.False(DMActions.SetLightDirection(w, Ai, area, 1, new Vector3(float.NaN, 0, 1)));

        Assert.True(DMActions.SetMusic(w, Ai, area, 4, 5, 6));
        Assert.Equal((4, 5, 6), (env.MusicDay, env.MusicNight, env.MusicBattle));
        Assert.True(DMActions.SetMusic(w, Ai, area, -1, 7, -1));                                    // -1 leaves one
        Assert.Equal((4, 7, 6), (env.MusicDay, env.MusicNight, env.MusicBattle));
        Assert.False(DMActions.SetMusic(w, Ai, area, -1, -1, -1));
        Assert.False(DMActions.SetMusic(w, Ai, area, 99999, -1, -1));

        Assert.True(DMActions.SetAmbientSound(w, Ai, area, 3, 2));
        Assert.Equal((3, 2), (env.AmbientDay, env.AmbientNight));
        Assert.False(DMActions.SetAmbientSound(w, Ai, area, -1, -1));
        Assert.False(DMActions.SetAmbientSound(w, Ai, area, 99999, -1));

        // not a dungeon master
        var guest = f.Server.Sessions.First();
        Assert.False(DMActions.SetSky(w, guest, area, 2)); Assert.Equal(1, env.SkyBox);
        Assert.False(DMActions.SetMusic(w, guest, area, 9, 9, 9)); Assert.Equal(4, env.MusicDay);
    }
}
