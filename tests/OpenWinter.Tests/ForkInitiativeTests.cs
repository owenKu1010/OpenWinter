using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>接口 202: initiative bonus effects that last, stack by type and go away.</summary>
public class ForkInitiativeTests
{
    [DataFact]
    public void InitiativeBonusEffectsStackByTypeAndExpire()
    {
        var rm = ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm"));
        var w = new World(rm);
        w.Register(w.Module);
        var area = new OpenWinter.Game.Areas.AreaLoader(w).Load("m0q1b");
        w.Areas.Add(area);
        var c = new Creature { RulesInitialised = true, CurrentHitPoints = 10, MaxHitPoints = 10, BaseHitPoints = 10, Race = 6 };
        for (int i = 0; i < 6; i++) c.Abilities[i] = 10;
        w.AddToArea(c, area, new(30, 15, 0), 0, exact: true, enterEvent: false);
        var combat = w.System<CombatSystem>();
        var fx = w.System<EffectSystem>();
        var k = EffectConstants.Of(w);
        int plain = combat.Initiative(c);

        fx.Apply(ForkInitiative.Make(w, 2, 1), k.Temporary, c, 7);       // morale +2, for 7 seconds
        fx.Apply(ForkInitiative.Make(w, 3, 1), k.Temporary, c, 60);      // morale +3: only the higher counts
        fx.Apply(ForkInitiative.Make(w, 2, 0), k.Permanent, c, 0);       // untyped +2 stacks
        Assert.Equal(plain + 5, combat.Initiative(c));
        var penalty = ForkInitiative.Make(w, -1, 1);
        penalty.Tag = "SLOW";
        fx.Apply(penalty, k.Permanent, c, 0);                             // penalties add up whatever the type
        Assert.Equal(plain + 4, combat.Initiative(c));
        Assert.Contains(c.Effects, e => e.Type == k.Icon && e.Ints[0] == 0);
        Assert.Equal(0, fx.IconFor(c.Effects.First(e => e.Tag == "SLOW")));   // shows nothing

        foreach (var e in c.Effects.Where(e => e.Tag == "SLOW").ToList()) fx.Remove(c, e);
        Assert.Equal(plain + 5, combat.Initiative(c));
        for (int i = 0; i < 62; i++) w.Step(1f);
        Assert.Equal(plain + 2, combat.Initiative(c));
    }
}
