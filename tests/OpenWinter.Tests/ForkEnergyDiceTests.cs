using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>接口 224: more or fewer dice on the next energy ability (CPsi Energy Manipulation).</summary>
public class ForkEnergyDiceTests
{
    const int Fire = 256, Slashing = 4, Burn = 10, Other = 11;

    static (World W, Creature Caster, Creature Foe, Creature Watcher) Make()
    {
        var rm = ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm"));
        var w = new World(rm);
        w.Register(w.Module);
        var area = new OpenWinter.Game.Areas.AreaLoader(w).Load("m0q1b");
        w.Areas.Add(area);
        Creature Put(float x)
        {
            var c = new Creature { RulesInitialised = true, CurrentHitPoints = 500, MaxHitPoints = 500, BaseHitPoints = 500, Race = 6 };
            for (int i = 0; i < 6; i++) c.Abilities[i] = 10;
            w.AddToArea(c, area, new(x, 15, 0), 0, exact: true, enterEvent: false);
            return c;
        }
        return (w, Put(30), Put(32), Put(33));
    }

    static int Hurt(World w, Creature caster, Creature foe, int amount, int type = Fire, int spell = Burn)
    {
        var k = EffectConstants.Of(w);
        var e = new Effect { Type = k.Damage, SpellId = spell, Creator = caster.Id };
        e.Ints[0] = amount;
        e.Ints[1] = type;
        int before = foe.CurrentHitPoints;
        w.System<EffectSystem>().Apply(e, k.Instant, foe, 0);
        return before - foe.CurrentHitPoints;
    }

    [DataFact]
    public void FewerDiceTakeTheirShareOffEveryTargetOfOneAbility()
    {
        var (w, caster, foe, watcher) = Make();
        var k = EffectConstants.Of(w);
        Assert.Equal(30, Hurt(w, caster, foe, 30));                                // nothing on it yet
        w.System<EffectSystem>().Apply(ForkEnergyDice.Make(w, -5, 0), k.Temporary, caster, 60);
        Assert.Equal(30, Hurt(w, caster, foe, 30));                                // no dice rolled: not variable damage
        Assert.Single(caster.Effects);
        ForkEnergyDice.NoteDice(w, caster.Id, 6, 10);
        Assert.Equal(30, Hurt(w, caster, foe, 30, Slashing));                      // not energy
        Assert.Equal(15, Hurt(w, caster, foe, 30));                                // 5 of 10 dice
        Assert.Empty(caster.Effects);
        Assert.Equal(10, Hurt(w, caster, watcher, 20));                            // the same ability's other target
        Assert.Equal(30, Hurt(w, caster, foe, 30, Fire, Other));                   // the next ability: used up
    }

    [DataFact]
    public void AWatcherInRangeAddsDiceToSomeoneElsesAbility()
    {
        var (w, caster, foe, watcher) = Make();
        var k = EffectConstants.Of(w);
        w.System<EffectSystem>().Apply(ForkEnergyDice.Make(w, 5, 2f), k.Temporary, watcher, 60);
        ForkEnergyDice.NoteDice(w, caster.Id, 6, 3);
        Assert.Equal(10, Hurt(w, caster, foe, 10));                                // 3 m away: too far
        Assert.Single(watcher.Effects);
        w.System<EffectSystem>().Apply(ForkEnergyDice.Make(w, 5, 4f), k.Temporary, watcher, 60);
        int dealt = Hurt(w, caster, foe, 10);
        Assert.InRange(dealt, 15, 40);                                             // 5d6 more
        Assert.Single(watcher.Effects);                                            // the short one stays
    }
}
