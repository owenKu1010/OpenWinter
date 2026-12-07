using System.Numerics;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 573: Combat Awareness (PHB2 p.76) shows the exact hit points of an adjacent creature to a viewer in combat focus.</summary>
public class ForkCombatAwarenessTests
{
    [DataFact]
    public void OnlyAFocusedViewerWithTheFeatSeesTheExactHitPointsOfAnAdjacentCreature()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Kith");
        var w = f.Server.World; var pc = session.Creature!;
        var foe = w.Creatures.FromBlueprint("x0_wyrmling_red")!;
        w.AddToArea(foe, pc.Area!, pc.Position + new Vector3(1.5f, 0, 0), 0);
        Assert.False(ForkCombatFocus.SeesExactHitPoints(w, pc, foe));                       // no new version, no feat, no focus

        w.Module.Locals.Ints[ForkSystems.Variable(ForkCombatFocus.System)] = ForkSystems.New;
        pc.Feats.Add(ForkCombatFocus.FeatAwareness);
        Assert.False(ForkCombatFocus.SeesExactHitPoints(w, pc, foe));                       // not in focus
        pc.Locals.Floats[ForkCombatFocus.UntilLocal] = (float)w.Time + 60;
        Assert.True(ForkCombatFocus.SeesExactHitPoints(w, pc, foe));
        Assert.False(ForkCombatFocus.SeesExactHitPoints(w, pc, pc));                        // not itself

        foe.Position = pc.Position + new Vector3(4f, 0, 0);                                 // over 7.5 feet away
        Assert.False(ForkCombatFocus.SeesExactHitPoints(w, pc, foe));
        foe.Position = pc.Position + new Vector3(1.5f, 1.5f, 0);                            // the diagonal square
        Assert.True(ForkCombatFocus.SeesExactHitPoints(w, pc, foe));

        pc.Feats.Remove(ForkCombatFocus.FeatAwareness);
        Assert.False(ForkCombatFocus.SeesExactHitPoints(w, pc, foe));
    }
}
