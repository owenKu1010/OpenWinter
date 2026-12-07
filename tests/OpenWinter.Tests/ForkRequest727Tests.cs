using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 727: feat.2da prerequisites on the base Reflex and Will saves.</summary>
public class ForkRequest727Tests
{
    [DataFact]
    public void AFeatCanAskForABaseWillOrReflexSave()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var src = new MemorySource("feats727");
        src.Set(ResKey.Of("feat", ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\n\n  LABEL MinWillSave MinRefSave\n0 a 20 ****\n1 b 4 20\n"));
        w.Resources.AddFirst(src);
        w.Resources.ClearCaches();
        var pc = f.Join("Breather").Item1.Creature!;
        pc.Feats.Clear();
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = 2, Level = 5 });   // a cleric: base Will +4, Reflex +1

        string Errors(int feat) => string.Join(" ", ProgressionRules.FeatPrerequisiteErrors(w, pc, feat, []).Select(e => e.Message));
        Assert.Contains("base Will save of 20", Errors(0));
        Assert.DoesNotContain("base Will save", Errors(1));
        Assert.Contains("base Reflex save of 20", Errors(1));
    }

    [DataFact]
    public void AFeatCanAskForAnyTwoOfALongList()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var src = new MemorySource("feats736");
        src.Set(ResKey.Of("feat", ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\n\n  LABEL ForkAnyFeats ForkAnyCount\n0 a 2;3;4;5;6;7;8 2\n1 b 2;3;4;5;6;7;8 ****\n"));
        w.Resources.AddFirst(src);
        w.Resources.ClearCaches();
        var pc = f.Join("Lucky").Item1.Creature!;
        pc.Feats.Clear();

        bool Short(int feat) => ProgressionRules.FeatPrerequisiteErrors(w, pc, feat, pc.Feats.ToList()).Any(e => e.Message.Contains("requires one of") || e.Message.Contains("of these feats"));
        Assert.True(Short(0));
        Assert.True(Short(1));
        pc.Feats.Add(7);
        Assert.True(Short(0));
        Assert.False(Short(1));
        pc.Feats.Add(8);
        Assert.False(Short(0));
    }

    [DataFact]
    public void AFeatCanAskForRanksInAnyOneOfSeveralSkills()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var src = new MemorySource("feats739");
        src.Set(ResKey.Of("feat", ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\n\n  LABEL ForkReqSkillAny ForkReqSkillAnyRanks\n0 a 1;2;3 24\n"));
        w.Resources.AddFirst(src);
        w.Resources.ClearCaches();
        var pc = f.Join("Scholar").Item1.Creature!;
        for (int s = 0; s < pc.Skills.Length; s++) pc.Skills[s] = 0;

        bool Short() => ProgressionRules.FeatPrerequisiteErrors(w, pc, 0, []).Any(e => e.Message.Contains("one of these skills"));
        pc.Skills[2] = 23;
        Assert.True(Short());
        pc.Skills[3] = 24;
        Assert.False(Short());
    }
}
