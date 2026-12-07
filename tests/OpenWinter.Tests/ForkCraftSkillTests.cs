using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Skills;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 625: a Use Magic Device check in place of a spell the making of an item needs (CAr p.8).</summary>
public class ForkCraftSkillTests
{
    const int Feat = 39080;

    [DataFact]
    public void TheCheckStandsInForAnArcaneSpellOnceAndAFailureWaitsForALevel()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Imbuer").Item1.Creature!;
        var w = f.Server.World;
        var source = new MemorySource("r625");
        source.Set(ResKey.Of(ForkCraftSkill.Table, ResType.TwoDA), Encoding.ASCII.GetBytes(
            $"2DA V2.0\r\n\r\n   Feat Class MinLevel Skill DcArcane DcDivine ForkSystemOnly\r\n0  {Feat} **** **** UseMagicDevice 15 25 ****\r\n"));
        w.Resources.AddFirst(source);
        var spells = w.Resources.TwoDA("spells");
        int arcane = -1, divine = -1;
        for (int s = 0; s < spells.RowCount && (arcane < 0 || divine < 0); s++)
        {
            bool wiz = spells.GetInt(s, "Wiz_Sorc", -1) >= 0 || spells.GetInt(s, "Bard", -1) >= 0;
            bool div = spells.GetInt(s, "Cleric", -1) >= 0 || spells.GetInt(s, "Druid", -1) >= 0 || spells.GetInt(s, "Ranger", -1) >= 0 || spells.GetInt(s, "Paladin", -1) >= 0;
            if (wiz && arcane < 0) arcane = s;
            else if (div && !wiz && divine < 0) divine = s;
        }
        Assert.True(arcane >= 0 && divine >= 0);
        Assert.Equal(-1, ForkCraftSkill.For(w, pc, arcane).Skill);                        // no feat, no way
        pc.Feats.Add(Feat);
        var (skill, dc) = ForkCraftSkill.For(w, pc, arcane);
        Assert.Equal(SkillIds.UseMagicDevice, skill);
        Assert.True(dc is >= 15 and <= 24);
        Assert.InRange(ForkCraftSkill.For(w, pc, divine).Dc, 25, 34);
        var jobs = w.System<ItemCreationJobs>();
        Assert.False(jobs.CanCast(pc, arcane));                                          // no ranks in the skill
        pc.Skills[skill] = 30;
        Assert.True(jobs.CanCast(pc, arcane));
        w.System<SkillSystem>().Dice = _ => 1;                                           // a one every time
        pc.Skills[skill] = 20;                                                           // 1 + 20 is short of the DC, taking 20 is not
        Assert.True(jobs.CanCast(pc, arcane));                                           // looking rolls nothing
        Assert.False(ForkCraftSkill.Supply(w, pc, arcane, consume: true));               // the real check fails
        Assert.True(ForkCraftSkill.Locked(pc, arcane));
        Assert.False(jobs.CanCast(pc, arcane));                                          // locked until a level is gained
        pc.Locals.Ints.Remove(ForkCraftSkill.FailPrefix + arcane);
        w.System<SkillSystem>().Dice = _ => 20;
        Assert.True(ForkCraftSkill.Supply(w, pc, arcane, consume: true));
    }
}
