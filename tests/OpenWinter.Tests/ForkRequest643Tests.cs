using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 643: a quickened breath weapon, and energy dice on a natural weapon.</summary>
public class ForkRequest643Tests
{
    static World With(params (string Table, string Body)[] tables)
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var source = new MemorySource("r643");
        foreach (var (table, body) in tables)
            source.Set(ResKey.Of(table, ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n" + body));
        rm.AddFirst(source);
        return new World(rm);
    }

    [DataFact]
    public void ABiteDealsTheEnergyWhileTheRageLasts()
    {
        var w = With((ForkNaturalEnergy.Table, "   Local Kind Dice Type TypeLocal While\r\n0  ZH_FURIOUS_INHALE bite 2d6 Fire ZH_FURIOUS_TYPE rage\r\n"));
        var c = new Creature();
        c.Locals.Ints["ZH_FURIOUS_INHALE"] = 1;
        var bite = new Item { BaseItem = 72 };
        bite.Locals.Strings[ForkTemplates.HitKindLocal] = "bite";
        var claw = new Item { BaseItem = 71 };
        claw.Locals.Strings[ForkTemplates.HitKindLocal] = "claw";
        var rage = new Effect { SpellId = CreatureRules.BarbarianRageSpell };
        c.Effects.Add(rage);

        Assert.Empty(ForkNaturalEnergy.Hit(w, c, claw, true, new RandomDice()));
        var fire = Assert.Single(ForkNaturalEnergy.Hit(w, c, bite, true, new RandomDice()));
        Assert.Equal((CombatK.DamageFire, true), (fire.Type, fire.Amount is >= 2 and <= 12));
        c.Locals.Ints["ZH_FURIOUS_TYPE"] = CombatK.DamageCold;
        Assert.Equal(CombatK.DamageCold, Assert.Single(ForkNaturalEnergy.Hit(w, c, bite, true, new RandomDice())).Type);

        c.Effects.Remove(rage);
        ForkNaturalEnergy.Sync(w, c);
        Assert.False(c.Locals.Ints.ContainsKey("ZH_FURIOUS_INHALE"));
    }

    [DataFact]
    public void AQuickenedBreathIsASwiftActionUnlessMaximized()
    {
        var w = With(("spells", "   Label ForkBreath\r\n0  Breath 1\r\n1  Other ****\r\n"));
        var c = new Creature();
        Assert.False(ForkQuickBreath.Applies(w, c, 0));
        c.Locals.Ints[ForkQuickBreath.On] = 1;
        Assert.True(ForkQuickBreath.Applies(w, c, 0));
        Assert.False(ForkQuickBreath.Applies(w, c, 1));
        c.Locals.Ints[ForkQuickBreath.Maximize] = 1;
        Assert.False(ForkQuickBreath.Applies(w, c, 0));
    }
}
