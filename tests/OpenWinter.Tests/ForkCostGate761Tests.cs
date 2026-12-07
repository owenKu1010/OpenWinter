using OpenWinter.Game;
using OpenWinter.Game.Objects;
using Xunit;

namespace OpenWinter.Tests;

public class ForkCostGate761Tests
{
    sealed class Costly : GameAction
    {
        public int Ran, Cost;
        public override int TurnCost => Cost;
        public bool Cancelled;
        public override ActionStatus Step(World world, GameObject owner, float dt) { Ran++; return ActionStatus.Done; }
        public override void Cancel(World world, GameObject owner) => Cancelled = true;
    }

    [DataFact]
    public void ARefusedActionLeavesTheQueueAndTheNextOneGoes()                                      // request 761
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Caster");
        var w = f.Server.World;
        var pc = session.Creature!;
        pc.Actions.Clear();
        var first = new Costly { Cost = 1 };
        var second = new Costly();
        pc.Actions.Add(first);
        pc.Actions.Add(second);
        w.ActionCostGate = (_, a, cost) => cost == 1 ? "No standard action left." : null;
        ActionQueues.Step(w, pc, 0.1f);
        Assert.True(first.Cancelled);
        Assert.Equal(0, first.Ran);
        Assert.Equal(1, second.Ran);
        Assert.Empty(pc.Actions);
    }
}
