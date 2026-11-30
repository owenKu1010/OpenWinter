using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.WorldObjects;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>A scene added while the world is stepping (a script run from a creature's action calls CreateArea).</summary>
public class SceneInsertTests
{
    sealed class InsertScene(string source) : GameAction
    {
        public Area? Made;
        public override ActionStatus Step(World world, GameObject owner, float dt)
        {
            Made = AreaInstancing.Create(world, source, "scene_test", "");
            return ActionStatus.Done;
        }
    }

    [DataFact]
    public void ASceneCanBeInsertedFromAnActionDuringAStep()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Scout");
        var w = f.Server.World; var pc = session.Creature!;
        var action = new InsertScene(pc.Area!.ResRef);
        pc.Actions.Clear();
        pc.Actions.Add(action);
        int before = w.Areas.Count;
        for (int i = 0; i < 10; i++) f.Server.Tick(1f / GameServer.TickRate);    // threw "Collection was modified"
        Assert.NotNull(action.Made);
        Assert.Equal(before + 1, w.Areas.Count);
        Assert.Contains(action.Made!, w.Areas);
        AreaInstancing.Destroy(w, action.Made);
        Assert.Equal(before, w.Areas.Count);
    }
}
