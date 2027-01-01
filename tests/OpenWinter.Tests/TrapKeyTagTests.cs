using System.Numerics;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// The toolset's "Key tag" (GFF KeyName) is one field shared by GetLockKeyTag and GetTrapKeyTag. A trigger with
/// KeyName "8" is the henchman-interjection event trigger of XP1 (x0_evt_trigger); before the fix
/// GetTrapKeyTag read a TrapData.KeyTag that was never loaded and returned "", so x0_evt_trigger passed
/// MOD_EVENT_NUMBER 0 and the henchman's "I have something to say" reply 1 showed nothing after it.
/// </summary>
public class TrapKeyTagTests
{
    static string Xp1Path => Path.Combine(TestData.Paths.GameRoot, "data", "nwm", "XP1-Chapter 1.nwm");

    static World Xp1World()
    {
        var rm = ResMan.ForModule(TestData.Paths, Xp1Path);
        var world = new World(rm);
        world.EnableScripts();
        world.Register(world.Module);
        return world;
    }

    static (World World, Area Area) Hilltop()
    {
        var world = Xp1World();
        var area = new AreaLoader(world).Load("q1bhilltop");
        world.Areas.Add(area);
        return (world, area);
    }

    /// <summary>Calls an engine function the way a script would (see AbilityRequestTests).</summary>
    static object? Call(World world, string function, params object?[] args)
    {
        var host = world.Scripts!;
        var program = new NcsProgram("probe", [0x4e, 0x43, 0x53, 0x20, 0x56, 0x31, 0x2e, 0x30, 0x42, 0, 0, 0, 0, 0x20, 0]);
        return ((IScriptEngine)host).Call(new ScriptThread(host.VM, program, world.Module.Id), host.Definitions.ByName[function], args);
    }

    [DataFact]
    public void KeyTagIsTheObjectsKeyNameForTriggersDoorsAndPlaceables()
    {
        var (world, area) = Hilltop();
        var trigger = area.ObjectsOf<Trigger>().First(t => t.Tag == "Interjection" && t.KeyName == "8");
        var door = area.ObjectsOf<Door>().First();
        var placeable = area.ObjectsOf<Placeable>().First();

        // The area's own interjection trigger carries event number 8 in its KeyName (the GIT's KeyName field).
        Assert.Equal("8", Call(world, "GetTrapKeyTag", trigger.Id));
        Assert.Equal(trigger.KeyName, Call(world, "GetLockKeyTag", trigger.Id));
        Assert.Equal(door.KeyName, Call(world, "GetTrapKeyTag", door.Id));
        Assert.Equal(door.KeyName, Call(world, "GetLockKeyTag", door.Id));

        // Setters write the same field: trap and lock key tag never diverge.
        Call(world, "SetTrapKeyTag", door.Id, "DOORKEY");
        Assert.Equal("DOORKEY", door.KeyName);
        Assert.Equal("DOORKEY", Call(world, "GetTrapKeyTag", door.Id));
        Assert.Equal("DOORKEY", Call(world, "GetLockKeyTag", door.Id));

        Call(world, "SetTrapKeyTag", placeable.Id, "CHESTKEY");
        Assert.Equal("CHESTKEY", placeable.KeyName);
        Assert.Equal("CHESTKEY", Call(world, "GetLockKeyTag", placeable.Id));

        Call(world, "SetLockKeyTag", trigger.Id, "9");
        Assert.Equal("9", trigger.KeyName);
        Assert.Equal("9", Call(world, "GetTrapKeyTag", trigger.Id));
    }

    [DataFact]
    public void TheInterjectionTriggerGivesDornaHerEventNumber()
    {
        // As in the save "山顶村——西 测试": Dorna is the PC's henchman, standing a few steps from the Interjection trigger.
        var (world, area) = Hilltop();
        var pc = new Creature { Tag = "TRAPKEY_PC", MaxHitPoints = 30, CurrentHitPoints = 30 };
        world.AddToArea(pc, area, area.ObjectsOf<Trigger>().First(t => t.Tag == "Interjection" && t.KeyName == "8").Position, 0);
        var dorna = new Creature { Tag = "x0_hen_dor", MaxHitPoints = 30, CurrentHitPoints = 30 };
        world.AddToArea(dorna, area, pc.Position + new Vector3(1, 0, 0), 0);
        OpenWinter.Game.Society.AssociateService.Add(world, pc, dorna, OpenWinter.Game.Society.AssociateService.Henchman);

        var trigger = area.ObjectsOf<Trigger>().First(t => t.Tag == "Interjection" && t.KeyName == "8");
        world.RunEvent(trigger, "ScriptOnEnter", new EventContext().Set("Entering", pc.Id));
        // DoInterjection's DelayCommand(0.1, ActionStartConversation(oPC)) is queued on the henchman.
        for (int i = 0; i < 20; i++) world.Step(0.05f);

        Assert.Equal(1, pc.Locals.Ints["x0_hen_dor_INTJ"]);
        Assert.Equal(8, pc.Locals.Ints["x0_hen_dor_INTJ_SET"]);
    }
}
