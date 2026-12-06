using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 557: diseases by data and bleeding wounds.</summary>
public class ForkDiseaseWoundTests
{
    [DataFact]
    public void ADiseaseByDataTakesHoldAndAWoundBleedsUntilHealed()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Plague");
        var w = f.Server.World;
        var pc = session.Creature!;
        var src = new MemorySource("dis557");
        src.Set(ResKey.Of(ForkDisease.Table, ResType.TwoDA), Encoding.UTF8.GetBytes(
            "2DA V2.0\n\n   Id Name Dc DcSub Incu Interval Cures Type_1 Dam_1 Dice_1 Script Zero\n0 1001 Hunger 14 16 48 12 0 4 1 6 **** wendigo\n"));
        w.Resources.AddFirst(src); w.Resources.ClearCaches();

        var d = ForkDisease.Get(w, 1001)!;
        Assert.Equal((14, 16, 48, 12, 0), (d.Dc, d.DcSub, d.IncuHours, d.IntervalHours, d.Cures));
        Assert.Equal(4, d.Damage[0].Ability);
        Assert.Null(ForkDisease.Get(w, 987654));

        var fx = w.System<EffectSystem>();
        fx.Dice = n => 0;                                   // every save rolls a 1: it fails
        var k = EffectConstants.Of(w);
        var e = new Effect { Type = k["EFFECT_TYPE_DISEASE"], SubType = k.Supernatural, Creator = pc.Id, SpellId = -1 };
        e.Ints[0] = 1001; e.Ints[5] = 14;
        fx.Apply(e, k.Permanent, pc, 0);
        Assert.Contains(pc.Effects, x => x.Type == k["EFFECT_TYPE_DISEASE"] && x.Ints[0] == 1001);

        ForkDisease.GiveCare(pc, 12); ForkDisease.GiveCare(pc, 9);
        Assert.Equal(12, ForkDisease.TakeCare(pc));
        Assert.Equal(0, ForkDisease.Care(pc));

        int hp = HitPoints.Current(pc);
        Assert.True(ForkWound.Start(w, pc, pc.Id, 3));
        Assert.True(ForkWound.Start(w, pc, pc.Id, 2));
        Assert.Equal(5, ForkWound.Total(pc));
        foreach (var wound in pc.Effects.Where(x => x.Tag == ForkWound.Tag).ToList()) ForkWound.Bleed(w, pc, wound);
        Assert.Equal(hp - 5, HitPoints.Current(pc));

        var heal = new Effect { Type = k.Heal, SubType = k.Magical, Creator = pc.Id, SpellId = -1 };
        heal.Ints[0] = 4;
        fx.Apply(heal, k.Instant, pc, 0);
        Assert.Equal(0, ForkWound.Total(pc));
        Assert.True(ForkWound.Start(w, pc, pc.Id, 1));
        Assert.Equal(1, ForkWound.Stop(w, pc));
    }
}
