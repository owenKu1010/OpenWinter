using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 780 (5): what a template takes away.</summary>
public class ForkTemplate780RemoveRaceTests
{
    [DataFact]
    public void SkillsSwimReductionPoolAndFeats()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var src = new MemorySource("template removals 780");
        src.Set(ResKey.Of(ForkTemplates.Table, ResType.TwoDA), System.Text.Encoding.UTF8.GetBytes(
            "2DA V2.0\n\n  Label LA Kind NoSkills SkillPool SwimSpeed DRSwap NoPsiPool NoOldNatural FeatBan\n0 Lost 0 2 1 Hide;Spot none good:evil 1 1 100-102;200\n\n"));
        w.Resources.AddFirst(src);
        w.Resources.ClearCaches();
        var pc = f.Join("Lost").Item1.Creature!;
        CreatureRules.EnsureInit(w, pc);
        pc.Locals.Ints["OW_SWIM"] = 30;
        const int hide = 5, listen = 6;
        pc.Skills[listen] = 4;

        Assert.Equal(ForkTemplates.Done, ForkTemplates.Apply(w, pc, "Lost"));
        ForkTemplates.Sync(w, pc);
        Assert.Equal(Math.Max(1, 2 + CreatureRules.AbilityModifier(w, pc, NwRules.AbilityInt)), CreatureRules.SkillRankBase(pc, hide));
        Assert.Equal(0, CreatureRules.SkillRankBase(pc, listen));
        Assert.Equal(0, CreatureRules.SwimSpeed(w, pc));
        Assert.True(ForkTemplates.NoOldNatural(pc) && ForkTemplates.NoPsiPool(pc));
        Assert.Equal(0, ForkPsionics.MaxPoints(w, pc));
        Assert.True(ForkTemplates.FeatBanned(w, pc, 101) && ForkTemplates.FeatBanned(w, pc, 200) && !ForkTemplates.FeatBanned(w, pc, 103));
        var evil = ForkTemplates.SwapReduction(pc, new ReductionBlow(0, true, BlowTraits.Evil));
        var good = ForkTemplates.SwapReduction(pc, new ReductionBlow(0, true, BlowTraits.Good));
        Assert.True((evil.Traits & BlowTraits.Good) != 0);
        Assert.Equal(BlowTraits.None, good.Traits & BlowTraits.Good);

        ForkTemplates.Remove(w, pc, "Lost");
        Assert.Equal(30, CreatureRules.SwimSpeed(w, pc));
    }
}
