using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Game;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Requests;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

public class ForkTouchstoneTests
{
    [DataFact]
    public void TravellingLinksFillsTheUsesAndTheyRunOut()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Stone");
        var w = f.Server.World; w.EnableScripts();
        var pc = session.Creature!;
        var feats = w.Resources.TwoDA("feat");
        int row = feats.RowCount - 1;
        Assert.Equal(ForkTouchstone.Error.NoFeat, ForkTouchstone.Travel(w, pc, 5));
        var source = new MemorySource("touchstone");
        source.Set(ResKey.Of("feat", ResType.TwoDA), Encoding.Latin1.GetBytes($"2DA V2.0\n\n LABEL\n{string.Join('\n', Enumerable.Range(0, 20).Select(i => i + (i == 19 ? " ZH_Touchstone" : " x" + i)))}\n"));
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        Assert.Equal(19, ForkTouchstone.FeatId(w));
        pc.Feats.Add(19);
        w.Inventory.AddGold(pc, 1000);
        CreatureRules.SetXP(w, pc, 500);
        int gold = pc.Gold, xp = pc.Experience;
        var result = ForkTouchstone.Travel(w, pc, 5);                 // the crypt asks only for a prayer
        Assert.True(result is ForkTouchstone.Error.None, $"{result} (XP {xp})");
        Assert.Equal(gold - ForkTouchstone.TravelGold - ForkTouchstone.LinkGold, pc.Gold);
        Assert.Equal("Crypt of Badr al-Mosak", ForkTouchstone.Linked(pc)!.Name);
        Assert.Equal(2, pc.Locals.Ints[ForkTouchstone.UsesLocal]);
        pc.Locals.Ints[ForkTouchstone.SiteLocal] = 4;
        pc.Locals.Ints[ForkTouchstone.UsesLocal] = 1;
        Assert.Equal(ForkTouchstone.Error.None, ForkTouchstone.UseHigher(w, pc));
        Assert.Contains(pc.Effects, e => e.Tag == ForkTouchstone.EffectTag);
        Assert.Equal(ForkTouchstone.Error.NoUses, ForkTouchstone.UseHigher(w, pc));
        pc.Feats.Add(19);                                              // taken twice: a second link beside the first
        Assert.Equal(2, ForkTouchstone.Links(w, pc));
        Assert.Equal(ForkTouchstone.Error.None, ForkTouchstone.Travel(w, pc, 5));
        Assert.Equal(4, ForkTouchstone.Linked(pc)!.Id);
        Assert.Equal(5, ForkTouchstone.Linked(pc, 1)!.Id);
    }
}
