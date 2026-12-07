using System.Numerics;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>A native handler's burst reaches those around the point, its cone those before the caster.</summary>
public class ForkNativeShapeTests
{
    const int TestSpell = 7773;

    [DataFact]
    public void BurstAndConeReachWhomTheyShould()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Mind");
        var w = f.Server.World;
        var pc = session.Creature!;
        Creature At(Vector3 off)
        {
            var c = w.Creatures.FromBlueprint("nw_goblina")!;
            w.AddToArea(c, pc.Area!, pc.Position, 0);
            c.Position = pc.Position + off;
            return c;
        }
        Creature front = At(new Vector3(4, 0, 0)), side = At(new Vector3(0, 4, 0)), behind = At(new Vector3(-4, 0, 0)), far = At(new Vector3(30, 0, 0));
        var info = new SpellCastInfo { SpellId = TestSpell, CasterLevel = 5, TargetLocation = new Location(pc.Area!.Id, front.Position, 0) };
        pc.LastSpell = info;
        IReadOnlyList<GameObject> burst = [], cone = [];
        ForkNativeSpells.Register(ForkSystems.Templates, n => { burst = n.Burst(2f); cone = n.Cone(8f); return true; }, TestSpell);
        try
        {
            w.Module.Locals.Ints[ForkSystems.Variable(ForkSystems.Templates)] = ForkSystems.New;
            Assert.True(ForkNativeSpells.Handle(w, pc, info, 0));
        }
        finally { ForkNativeSpells.Unregister(TestSpell); }
        Assert.Contains(front, burst);
        Assert.DoesNotContain(side, burst);
        Assert.DoesNotContain(behind, burst);
        Assert.Contains(front, cone);
        Assert.DoesNotContain(side, cone);
        Assert.DoesNotContain(behind, cone);
        Assert.DoesNotContain(far, cone);
    }
}
