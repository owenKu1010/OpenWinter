using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>U line: ordinary items made with the Craft skill (MundaneCraft), PHB 3.5 Craft; 專案資料/k2_audit/製作規則-原書條文.md R79-R84.</summary>
public class MundaneCraftTests
{
    const int Longsword = 1;

    static World Make()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame();
        var w = new World(rm);
        w.Register(w.Module);
        return w;
    }

    static Creature Maker(World w, int craftWeapon = 10)
    {
        var maker = new Creature();
        w.Register(maker);
        var area = new Area(); w.Register(area); w.Areas.Add(area);
        w.AddToArea(maker, area, new System.Numerics.Vector3(10, 10, 0), 0, exact: true, enterEvent: false);
        maker.Skills = new int[40];
        maker.Skills[MundaneCraft.SkillWeapon] = craftWeapon;
        return maker;
    }

    [Fact]
    public void ALongswordIsAMartialWeaponAtDc15AndItsMaterialsCostAThird()
    {
        var w = Make();
        var maker = Maker(w); maker.Gold = 1000;
        w.Module.Locals.Ints[ItemCrafting.VarTime] = 1;
        var plan = MundaneCraft.Evaluate(w, maker, "item:1", "", false, false);
        Assert.Empty(plan.Problems);
        Assert.Equal(15, plan.Dc);
        Assert.Equal((int)Math.Ceiling(plan.PriceGp / 3m), plan.RawGp);
        Assert.True(plan.Weeks >= 1);
    }

    [Fact]
    public void RaisingTheDcByTenCostsNothingButNeedsTheSkill()
    {
        var w = Make();
        var maker = Maker(w); maker.Gold = 1000;
        w.Module.Locals.Ints[ItemCrafting.VarTime] = 1;
        var plain = MundaneCraft.Evaluate(w, maker, "item:1", "", false, false);
        var hurry = MundaneCraft.Evaluate(w, maker, "item:1", "", false, true);
        Assert.Equal(plain.Dc + 10, hurry.Dc);
        Assert.True(hurry.Weeks <= plain.Weeks);
    }

    [Fact]
    public void AWeekAddsResultTimesDcAndAMissByFiveRuinsHalfTheMaterials()
    {
        var w = Make();
        var maker = Maker(w, 10); maker.Gold = 100;
        var job = new MundaneCraftJobs.Job { Maker = maker.Id, Key = "item:1", Skill = MundaneCraft.SkillWeapon, Dc = 15, PriceSp = 1000, RawGp = 40 };
        MundaneCraft.Week(w, maker, job, 10);   // 10 + rank 10 = 20 >= 15
        Assert.True(job.ProgressSp >= 20 * 15 - 15 * 3);   // result times DC (a skill bonus may add)
        int before = job.ProgressSp;
        MundaneCraft.Week(w, maker, job, 1);   // 11 : misses 15 by 4, nothing happens
        Assert.Equal(before, job.ProgressSp);
        Assert.Equal(100, maker.Gold);
        maker.Skills[MundaneCraft.SkillWeapon] = 0;
        MundaneCraft.Week(w, maker, job, 5);   // 5 : misses by 10, half of 40 gold is ruined
        Assert.Equal(before, job.ProgressSp);
        Assert.Equal(80, maker.Gold);
    }

    [Fact]
    public void TheMasterworkPartComesAfterTheItem()
    {
        var job = new MundaneCraftJobs.Job { PriceSp = 100, MasterworkGp = 300, ProgressSp = 100 };
        Assert.False(MundaneCraft.Advance(job));
        Assert.Equal(1, job.Component);
        Assert.Equal(0, job.ProgressSp);
        job.ProgressSp = 3000;
        Assert.True(MundaneCraft.Advance(job));
    }

    [Fact]
    public void WithoutTheTimeRuleTheWorkIsOneCheckAndTheItemAppears()
    {
        var w = Make();
        var maker = Maker(w, 30); maker.Gold = 1000;
        w.Module.Locals.Ints[ItemCrafting.VarTime] = 0;
        Assert.True(MundaneCraft.Begin(w, maker, "item:1", "", false, false));
        Assert.Contains(w.Inventory.AllItems(maker), i => i.BaseItem == Longsword);
        Assert.True(maker.Gold < 1000);
    }

    [Fact]
    public void WithTheTimeRuleTheRawMaterialsArePaidAndAJobIsKept()
    {
        var w = Make();
        var maker = Maker(w, 10); maker.Gold = 1000;
        w.Module.Locals.Ints[ItemCrafting.VarTime] = 1;
        int raw = MundaneCraft.Evaluate(w, maker, "item:1", "", false, false).RawGp;
        Assert.True(MundaneCraft.Begin(w, maker, "item:1", "", false, false));
        Assert.Equal(1000 - raw, maker.Gold);
        Assert.Single(w.System<MundaneCraftJobs>().Of(maker));
    }

    [Fact]
    public void AMasterworkWeaponAddsThreeHundredGoldAtDcTwenty()
    {
        var w = Make();
        var maker = Maker(w, 30); maker.Gold = 5000;
        w.Module.Locals.Ints[ItemCrafting.VarTime] = 1;
        var plain = MundaneCraft.Evaluate(w, maker, "item:1", "", false, false);
        var mw = MundaneCraft.Evaluate(w, maker, "item:1", "", true, false);
        Assert.Equal(300, mw.MasterworkGp);
        Assert.Equal(20, mw.MasterworkCheckDc);
        Assert.True(mw.RawGp > plain.RawGp);
    }
}
