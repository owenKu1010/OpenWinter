using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Feats that add speed and stacking damage reduction, and the class prerequisites ALIGNMENT, DR and ABILITY.</summary>
public class FeatGiftTests
{
    const int Gift = 1;

    static void Tables(World w, params (string Name, string Text)[] tables)
    {
        var source = new MemorySource("gifts");
        foreach (var (name, text) in tables)
            source.Set(ResKey.Of(name, ResType.TwoDA), Encoding.UTF8.GetBytes(("2DA V2.0||" + text).Replace("|", "\r\n")));
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
    }

    [DataFact]
    public void AFeatAddsSpeedAndReductionThatStacks()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        Tables(w, (ForkFeatGifts.Table, "   Feat Land Fly Swim Climb DR|0 1 10 20 10 10 ****|1 1 **** **** **** **** 2|"));
        var (session, _) = f.Join("Drake");
        var pc = session.Creature!;
        pc.MaxHitPoints = pc.CurrentHitPoints = 100;
        pc.Feats.Remove(Gift);
        int land = CreatureRules.LandSpeedFeet(w, pc);
        Assert.Equal(0, CreatureRules.SwimSpeed(w, pc));
        HitPoints.Damage(w, pc, pc.Id, 10, 1);
        Assert.Equal(90, pc.CurrentHitPoints);

        pc.Feats.Add(Gift);
        Assert.Equal(land + 10, CreatureRules.LandSpeedFeet(w, pc));
        Assert.Equal(0, CreatureRules.SwimSpeed(w, pc));           // only a speed it has
        pc.Locals.Ints["OW_SWIM"] = 20;
        Assert.Equal(30, CreatureRules.SwimSpeed(w, pc));
        HitPoints.Damage(w, pc, pc.Id, 10, 1);                     // 2/– from the feat
        Assert.Equal(82, pc.CurrentHitPoints);
        HitPoints.Damage(w, pc, pc.Id, 10, 8);                     // not physical: no reduction
        Assert.Equal(72, pc.CurrentHitPoints);
        Assert.Equal(2, ForkFeatGifts.Reduction(w, pc, 0));
    }

    [DataFact]
    public void ClassesAskForAnAlignmentAReductionAndAScore()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var classes = w.Resources.TwoDA("classes");
        int cls = Enumerable.Range(0, classes.RowCount).First(r => classes.Get(r, "PreReqTable").Length > 0);
        Tables(w, (classes.Get(cls, "PreReqTable"), "   LABEL ReqType ReqParam1 ReqParam2|0 a ALIGNMENT LG;NG ****|1 b DR 5 0|2 c ABILITY 1 15|"),
            (ForkFeatGifts.Table, "   Feat Land Fly Swim Climb DR|0 1 **** **** **** **** 5|"));
        var (session, _) = f.Join("Watcher");
        var pc = session.Creature!;
        pc.Feats.Remove(Gift);
        pc.LawfulChaotic = 50; pc.GoodEvil = 50;
        pc.Abilities[NwRules.AbilityDex] = 14;
        var errors = ProgressionRules.PrerequisiteErrors(w, pc, cls).Select(e => e.Message).ToList();
        Assert.Equal(3, errors.Count);
        Assert.Contains(errors, e => e.Contains("LG or NG"));
        Assert.Contains(errors, e => e.Contains("damage reduction 5/magic"));
        Assert.Contains(errors, e => e.Contains("DEX 15"));

        pc.GoodEvil = 80;                                          // neutral good
        pc.Feats.Add(Gift);
        pc.Abilities[NwRules.AbilityDex] = 15;
        Assert.Empty(ProgressionRules.PrerequisiteErrors(w, pc, cls));
        pc.LawfulChaotic = 10;                                     // chaotic good
        Assert.Single(ProgressionRules.PrerequisiteErrors(w, pc, cls));

        var shown = ProgressionRules.Requirements(w, cls);
        Assert.Contains(shown, r => r.Kind == "alignment" && r.Value == (1 | 8));
        Assert.Contains(shown, r => r.Kind == "reduction" && r.Value == 5);
        Assert.Contains(shown, r => r.Kind == "ability" && r.Key == "1" && r.Value == 15);
    }
}
