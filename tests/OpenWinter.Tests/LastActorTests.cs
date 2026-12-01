using System.Numerics;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Scripting.Compiler;
using OpenWinter.Game.WorldObjects;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>GetLastUsedBy and its siblings outside their own event (parity suites click_lastused, last_actor).</summary>
public sealed class LastActorTests
{
    static (World World, Area Area, Door Door, Creature A, Creature B) Make()
    {
        var resources = new ResMan(TestData.Paths);
        resources.AddBaseGame();
        var world = new World(resources);
        world.Register(world.Module);
        world.EnableScripts();
        var area = new Area { ResRef = "lastactor", Width = 2, Height = 2 };
        world.Register(area);
        world.Areas.Add(area);
        var door = new Door { Tag = "EXIT" };
        world.AddToArea(door, area, new Vector3(10, 10, 0), 0);
        var a = new Creature { Tag = "A" };
        var b = new Creature { Tag = "B" };
        world.AddToArea(a, area, new Vector3(10, 8, 0), 0);
        world.AddToArea(b, area, new Vector3(10, 12, 0), 0);
        const string source = "void main(){SetLocalObject(OBJECT_SELF,\"used\",GetLastUsedBy());SetLocalObject(OBJECT_SELF,\"opened\",GetLastOpenedBy());SetLocalObject(OBJECT_SELF,\"closed\",GetLastClosedBy());}";
        var bytes = NssCompiler.Compile(source, "test_last", world.Scripts!.Definitions, _ => null, out var error);
        Assert.True(bytes != null, error);
        world.Scripts.Register("test_last", new NcsProgram("test_last", bytes!));
        return (world, area, door, a, b);
    }

    [DataFact]
    public void ADoorsOnClickSeesWhoOpenedItAsItsLastUser()
    {
        var (world, _, door, a, b) = Make();
        door.Scripts["OnClick"] = "test_last";
        DoorService.Open(world, door, a);
        world.System<TransitionService>().Transition(b, door);
        Assert.Equal(a.Id, door.Locals.Objects["used"]);
        Assert.Equal(a.Id, door.Locals.Objects["opened"]);
    }

    [DataFact]
    public void ClosingADoorIsNotAUse()
    {
        var (world, _, door, a, b) = Make();
        DoorService.Open(world, door, a);
        DoorService.Close(world, door, b);
        world.Scripts!.Run("test_last", door.Id, new EventContext());
        Assert.Equal(a.Id, door.Locals.Objects["used"]);
        Assert.Equal(a.Id, door.Locals.Objects["opened"]);
        Assert.Equal(b.Id, door.Locals.Objects["closed"]);
    }

    [DataFact]
    public void APlaceableRemembersItsLastUser()
    {
        var (world, area, _, a, b) = Make();
        var lever = new Placeable { Tag = "LEVER", Useable = true };
        world.AddToArea(lever, area, new Vector3(5, 5, 0), 0);
        DoorService.Use(world, lever, a);
        DoorService.Use(world, lever, b);
        world.Scripts!.Run("test_last", lever.Id, new EventContext());
        Assert.Equal(b.Id, lever.Locals.Objects["used"]);
    }
}
