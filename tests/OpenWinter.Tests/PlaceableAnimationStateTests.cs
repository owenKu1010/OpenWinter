using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Scripting.Compiler;
using OpenWinter.Game.WorldObjects;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// A placeable's ANIMATION_PLACEABLE_OPEN / _CLOSE clips also carry its open state, as the original engine does:
/// BioWare's stock trap door (nw_o2_trapdoor) opens the hatch with PlayAnimation and reads GetIsOpen on the next
/// use, and Swordflight Ch 1's sewer grate (sob_jump_008) queues the same clip with ActionPlayAnimation and then
/// takes the transition only when GetIsOpen(OBJECT_SELF) reports open. No game data is needed: the clip numbers are
/// the engine's, not a module's.
/// </summary>
public sealed class PlaceableAnimationStateTests
{
    static World BareWorld()
    {
        var world = new World(new ResMan(new GamePaths("", "")));
        world.Register(world.Module);
        return world;
    }

    [Fact]
    public void ActionPlayAnimationOpensAndClosesThePlaceable()
    {
        var world = BareWorld();
        var grate = new Placeable { Appearance = 248, Useable = true };
        world.Register(grate);

        new AnimationAction { Animation = PlaceableAnimations.Open }.Step(world, grate, 1 / 30f);
        Assert.True(grate.IsOpen);
        Assert.True(DoorService.IsOpen(grate));

        new AnimationAction { Animation = PlaceableAnimations.Close }.Step(world, grate, 1 / 30f);
        Assert.False(grate.IsOpen);
        Assert.False(DoorService.IsOpen(grate));
    }

    [Fact]
    public void PlayAnimationScriptOpensAndClosesThePlaceable()
    {
        var world = BareWorld();
        var definitions = NssDefinitions.Parse("""
            int ANIMATION_PLACEABLE_OPEN = 202;
            int ANIMATION_PLACEABLE_CLOSE = 203;
            void PlayAnimation(int nAnimation, float fSpeed=1.0, float fSeconds=0.0);
            int GetIsOpen(object oObject);
            void SetLocalInt(object oObject, string sVarName, int nValue);
            """);
        world.EnableScripts(definitions);
        var grate = new Placeable { Appearance = 248, Useable = true };
        world.Register(grate);

        const string source = """
            void main()
            {
                PlayAnimation(ANIMATION_PLACEABLE_OPEN);
                SetLocalInt(OBJECT_SELF, "afterOpen", GetIsOpen(OBJECT_SELF));
                PlayAnimation(ANIMATION_PLACEABLE_CLOSE);
                SetLocalInt(OBJECT_SELF, "afterClose", GetIsOpen(OBJECT_SELF));
            }
            """;
        var code = NssCompiler.Compile(source, "placeable_animation", definitions, _ => null, out var error);
        Assert.True(code != null, error);
        world.Scripts!.Register("placeable_animation", new NcsProgram("placeable_animation", code!));

        world.Scripts.Run("placeable_animation", grate.Id);

        Assert.Equal(1, grate.Locals.Ints["afterOpen"]);
        Assert.Equal(0, grate.Locals.Ints["afterClose"]);
        Assert.False(grate.IsOpen);
    }

    [Fact]
    public void TheClipsLeaveOtherObjectKindsAlone()
    {
        var world = BareWorld();
        var door = new Door { Appearance = 0, IsOpen = false };
        world.Register(door);

        new AnimationAction { Animation = PlaceableAnimations.Open }.Step(world, door, 1 / 30f);

        Assert.False(door.IsOpen);
    }
}
