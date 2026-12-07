using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Progression;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 609: fork_feat_conceal, fork_hide_rule, and the feat-given tremorsense and telepathy.</summary>
public class ForkHideSenseRowsTests
{
    const int Feat = 39060, Wizard = 10;

    [DataFact]
    public void AFeatsConcealmentHoldsWhereTheLightIsPoor()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Shade").Item1.Creature!;
        var w = f.Server.World;
        var rm = w.Resources;
        var source = new MemorySource("r609c");
        source.Set(ResKey.Of(ForkFeatConceal.Table, ResType.TwoDA), Encoding.ASCII.GetBytes($"2DA V2.0\r\n\r\n   Feat Percent Light MinHD\r\n0  {Feat} 20 Dim ****\r\n1  {Feat} 10 Any ****\r\n"));
        rm.AddFirst(source);
        Assert.Equal(0, ForkFeatConceal.Of(w, pc));                                       // no feat
        pc.Feats.Add(Feat);
        pc.Area!.Locals.Ints[ForkLightLevel.AreaLocal] = ForkLightLevel.Bright;
        Assert.Equal(10, ForkFeatConceal.Of(w, pc));                                       // bright light: the Any row only
        pc.Area.Locals.Ints[ForkLightLevel.AreaLocal] = ForkLightLevel.Dim;
        Assert.Equal(20, ForkFeatConceal.Of(w, pc));
    }

    [DataFact]
    public void AFeatsPlaceDecidesWhereItHidesInPlainSight()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Stalker").Item1.Creature!;
        var w = f.Server.World;
        var source = new MemorySource("r609h");
        source.Set(ResKey.Of(ForkHideRule.Table, ResType.TwoDA), Encoding.ASCII.GetBytes($"2DA V2.0\r\n\r\n   Feat Place MinHD\r\n0  {Feat} Dim ****\r\n"));
        w.Resources.AddFirst(source);
        pc.Feats.Add(Feat);
        pc.Area!.Locals.Ints[ForkLightLevel.AreaLocal] = ForkLightLevel.Bright;
        Assert.False(ForkHideRule.HidesInPlainSight(w, pc));
        pc.Area.Locals.Ints[ForkLightLevel.AreaLocal] = ForkLightLevel.Dim;
        Assert.True(ForkHideRule.HidesInPlainSight(w, pc));
    }

    [DataFact]
    public void AFeatGivesTremorsenseAndTelepathyAndAnEffectTagDoesToo()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var source = new MemorySource("r609g");
        source.Set(ResKey.Of(ForkFeatGifts.Table, ResType.TwoDA), Encoding.ASCII.GetBytes($"2DA V2.0\r\n\r\n   Feat Land Fly Swim Climb DR GrantTremor GrantTelepathy\r\n0  {Feat} **** **** **** **** **** 30 100\r\n"));
        rm.AddFirst(source);
        var w = new World(rm);
        var pc = new Creature { Race = 6 };
        pc.Classes.Add(new CreatureClass { Class = 10, Level = 5 });
        for (int a = 0; a < 6; a++) pc.Abilities[a] = 10;
        w.Register(pc);
        pc.MaxHitPoints = pc.CurrentHitPoints = 20;
        pc.RulesInitialised = true;
        pc.Feats.Add(Feat);
        ForkFeatGifts.Sync(w, pc);
        Assert.Equal(30, pc.Locals.Ints[ForkBurrow.TremorLocal]);
        Assert.Equal(100, pc.Locals.Ints[ForkLanguages.TelepathyName]);
        Assert.Equal(30, ForkSenses.Named(pc, ForkBurrow.TremorLocal));
        pc.Feats.Remove(Feat);
        ForkFeatGifts.Sync(w, pc);
        Assert.False(pc.Locals.Ints.ContainsKey(ForkBurrow.TremorLocal));                // only what it gave goes
    }
}
