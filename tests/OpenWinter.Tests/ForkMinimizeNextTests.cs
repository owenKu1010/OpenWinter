using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>接口 236: the next variable effect on oneself at its minimum (CPsi Energy Dampening).</summary>
public class ForkMinimizeNextTests
{
    const int Fire = 256, Burn = 10, Other = 11;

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

    static Effect Spell(World w, Creature caster, int type, int amount, int excess, int spell)
    {
        var e = new Effect { Type = type, SpellId = spell, Creator = caster.Id, DiceExcess = excess };
        e.Ints[0] = amount;
        e.Ints[1] = Fire;
        return e;
    }

    static int Hurt(World w, Creature caster, Creature foe, int amount, int excess, int spell = Burn)
    {
        var k = EffectConstants.Of(w);
        int before = foe.CurrentHitPoints;
        w.System<EffectSystem>().Apply(Spell(w, caster, k.Damage, amount, excess, spell), k.Instant, foe, 0);
        return before - foe.CurrentHitPoints;
    }

    [DataFact]
    public void TheDiceOfTheNextSpellOnTheCreatureCountAsOnes()
    {
        var (w, caster, foe, watcher) = Make();
        var k = EffectConstants.Of(w);
        Assert.Equal(25, Hurt(w, caster, foe, 25, 20));                            // nothing on it yet
        w.System<EffectSystem>().Apply(ForkMinimizeNext.Make(w), k.Temporary, foe, 12);
        Assert.Equal(25, Hurt(w, caster, foe, 25, 0));                             // no dice rolled: left alone
        Assert.Single(foe.Effects);
        Assert.Equal(5, Hurt(w, caster, foe, 25, 20));                             // 5d6 that came to 25: 5
        Assert.Empty(foe.Effects);
        Assert.Equal(6, Hurt(w, caster, foe, 10, 4));                              // the same spell's other damage on it
        Assert.Equal(25, Hurt(w, caster, watcher, 25, 20));                        // the spell's other targets roll as usual
        Assert.Equal(25, Hurt(w, caster, foe, 25, 20, Other));                     // the next spell: used up
    }

    [DataFact]
    public void HealingIsMinimizedTooAndScriptDiceAreTallied()
    {
        var (w, caster, foe, _) = Make();
        var k = EffectConstants.Of(w);
        foe.CurrentHitPoints = 400;
        w.System<EffectSystem>().Apply(ForkMinimizeNext.Make(w), k.Temporary, foe, 12);
        w.System<EffectSystem>().Apply(Spell(w, caster, k.Heal, 18, 15, Burn), k.Instant, foe, 0);
        Assert.Equal(403, foe.CurrentHitPoints);                                   // 3d8 that came to 18: 3
        Assert.Empty(foe.Effects);

        ForkMinimizeNext.NoteRoll(w, caster.Id, 5, 22);                            // d6(5) → 22: 17 above the minimum
        ForkMinimizeNext.NoteRoll(w, caster.Id, 1, 1);                             // a 1: nothing
        ForkMinimizeNext.NoteRoll(w, caster.Id, 2, 7);                             // d4(2) → 7: 5 more
        Assert.Equal(22, ForkMinimizeNext.Take(w, caster.Id));
        Assert.Equal(0, ForkMinimizeNext.Take(w, caster.Id));                      // started again
    }

    [DataFact]
    public void AnAreaReachMinimizesTheSameSpellForCreaturesNearTheBearer()
    {
        var (w, caster, foe, watcher) = Make();
        var k = EffectConstants.Of(w);
        w.System<EffectSystem>().Apply(ForkMinimizeNext.Make(w, 2), k.Temporary, foe, 12);   // 2 feet: the watcher, a metre away, is out of it
        Assert.Equal(5, Hurt(w, caster, foe, 25, 20));
        Assert.Equal(25, Hurt(w, caster, watcher, 25, 20));
        w.System<EffectSystem>().Apply(ForkMinimizeNext.Make(w, 10), k.Temporary, foe, 12);  // 10 feet: it is in
        Assert.Equal(5, Hurt(w, caster, foe, 25, 20, Other));
        Assert.Equal(5, Hurt(w, caster, watcher, 25, 20, Other));
        Assert.Equal(25, Hurt(w, caster, watcher, 25, 20, Burn));                           // another spell: not covered
    }
}
