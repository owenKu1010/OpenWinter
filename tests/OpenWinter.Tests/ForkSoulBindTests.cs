using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>接口 205: a soul held in a gem by Soul Bind can't be raised until the gem is gone or its spell dispelled.</summary>
public class ForkSoulBindTests
{
    static (World W, Creature Corpse, Item Gem) Make()
    {
        var rm = ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm"));
        var w = new World(rm);
        w.Register(w.Module);
        var area = new OpenWinter.Game.Areas.AreaLoader(w).Load("m0q1b");
        w.Areas.Add(area);
        var c = new Creature { RulesInitialised = true, CurrentHitPoints = 10, MaxHitPoints = 10, BaseHitPoints = 10, Race = 6 };
        w.AddToArea(c, area, new(30, 15, 0), 0, exact: true, enterEvent: false);
        c.IsDead = true;
        c.CurrentHitPoints = -10;
        var gem = new Item();
        w.Register(gem);
        return (w, c, gem);
    }

    static void Raise(World w, Creature c)
    {
        var k = EffectConstants.Of(w);
        w.System<EffectSystem>().Apply(new Effect { Type = k.Resurrection }, k.Instant, c, 0);
    }

    [DataFact]
    public void ABoundSoulComesBackOnlyOnceItsGemIsDestroyed()
    {
        var (w, c, gem) = Make();
        c.Locals.Ints[ForkSoulBind.LocalBound] = 1;                 // set by the script alone
        c.Locals.Objects[ForkSoulBind.LocalGem] = gem.Id;
        Raise(w, c);
        Assert.True(c.IsDead);
        Assert.True(ForkSoulBind.IsBound(w, c));
        w.Destroy(gem);
        for (int i = 0; i < 3 && !gem.IsDestroyed; i++) w.Step(0.1f);
        Assert.False(ForkSoulBind.IsBound(w, c));
        Assert.False(c.Locals.Ints.ContainsKey(ForkSoulBind.LocalBound));
        Assert.True(c.IsDead);                                        // freed, still dead
        Raise(w, c);
        Assert.False(c.IsDead);
    }

    [DataFact]
    public void DispellingTheGemFreesTheSoul()
    {
        var (w, c, gem) = Make();
        var k = EffectConstants.Of(w);
        Assert.True(ForkSoulBind.Bind(w, c, gem, new Effect { CasterLevel = 13, SpellId = 20223 }));
        var held = Assert.Single(gem.Effects);
        Assert.Equal(k.Magical, held.SubType);
        Assert.Equal(13, held.CasterLevel);
        Raise(w, c);
        Assert.True(c.IsDead);
        w.System<EffectSystem>().Remove(gem, held);                   // as a dispel would
        Assert.False(ForkSoulBind.IsBound(w, c));
        Raise(w, c);
        Assert.False(c.IsDead);
    }

    [DataFact]
    public void ADestroyedSoulStaysHeldWithNoGem()
    {
        var w = new World(new OpenWinter.Aurora.Resources.ResMan(TestData.Paths));
        var c = new Creature();
        w.Register(c);
        Assert.False(ForkSoulBind.IsBound(w, c));
        c.Locals.Ints[ForkSoulBind.LocalDestroyed] = 1;
        Assert.True(ForkSoulBind.IsBound(w, c));
        Assert.True(ForkSoulBind.IsBound(w, c));
    }
}
