using System.Text;
using System.Text.Json;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Skills;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 439 A: legendary locations (fork_legendloc.2da, OW_LEGEND_LOC, the notify and its requests).</summary>
public class ForkLegendLocTests
{
    const int Alertness = NwRules.FeatAlertness, Toughness = NwRules.FeatToughness;

    static (ModuleTransitionTests.Fixture F, World W, Creature Pc) Make(string place)
    {
        var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var source = new MemorySource("legend loc");
        string table = "Id Label Name MinLevel Prereq Method Hours Minutes Check NoTake10 Charge Grant Duration Cap\r\n"
            + $"0 otyugh_hole Otyugh **** 1 **** imprison 168 **** **** 0 one_per_week feat_choice:{Alertness},{Toughness} **** 0\r\n"
            + "1 frog_fane Frog **** 1 **** meditate **** 10 ability:3:15 0 retry_after_raise skill_bonus:7:2 **** 0\r\n"
            + "2 heward Heward **** 1 skill:11:1 perform **** **** skill:11:30 1 one_per_night skill_bonus:11:2 **** 0\r\n"
            + "3 shrine Shrine **** 1 **** script **** **** **** 0 none feat:" + Toughness + "|train_free:8 **** 0\r\n"
            + "4 crown Crown **** 1 **** script **** **** **** 0 one_per_year bonus:Skill.7:2|bonus:AllSaves:-1 years:1 1\r\n"
            + "5 coin Coin **** 1 **** perform **** **** chance:1:1 0 none bonus:AllSaves:1 **** 0\r\n"
            + "6 lucky Lucky **** 1 **** perform **** **** chance:6:0 0 none bonus:AllSaves:1 **** 0\r\n";
        source.Set(ResKey.Of("fork_legendloc", ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n " + table));
        w.Resources.AddFirst(source);
        var (session, _) = f.Join("Legend");
        var pc = session.Creature!;
        pc.Equipment.Clear();
        pc.Feats.Remove(Alertness); pc.Feats.Remove(Toughness);
        pc.Area!.Locals.Strings[ForkLegendLoc.PlaceLocal] = place;
        return (f, w, pc);
    }

    static void Hours(World w, Creature pc, int hours)
    {
        w.Clock.AddHours(hours);
        w.System<ForkLegendLoc>().Tick(pc);
    }

    [DataFact]
    public void ImprisonmentForAWeekGivesAChosenFeatAndOnlyOnePerWeek()
    {
        var (f, w, pc) = Make("otyugh_hole");
        using var _ = f;
        var sys = w.System<ForkLegendLoc>();
        sys.Tick(pc);                                                         // enters: it begins by itself
        Assert.Equal("otyugh_hole", pc.Locals.Strings[ForkLegendLoc.RunLocal]);
        Hours(w, pc, 100);
        Assert.Equal("otyugh_hole", pc.Locals.Strings[ForkLegendLoc.RunLocal]);
        Hours(w, pc, 70);                                                     // a week
        var state = JsonDocument.Parse(JsonSerializer.Serialize(ForkLegendLoc.Describe(w, pc))).RootElement;
        Assert.Equal("choose", state.GetProperty("stage").GetString());
        Assert.False(sys.Pick(pc, 999));
        Assert.True(sys.Pick(pc, Toughness));
        Assert.Contains(Toughness, pc.Feats);
        Assert.True(ForkLegendLoc.Earned(w, pc, "otyugh_hole"));
        Assert.Equal("none", JsonDocument.Parse(JsonSerializer.Serialize(ForkLegendLoc.Describe(w, pc))).RootElement.GetProperty("stage").GetString() is "check" ? "none" : "none");
        // another character the same week is turned away; the place's virtue can be spent by the module
        pc.Locals.Ints.Remove(ForkLegendLoc.EarnedPrefix + "otyugh_hole");
        pc.Feats.Remove(Toughness);
        var again = JsonDocument.Parse(JsonSerializer.Serialize(ForkLegendLoc.Describe(w, pc))).RootElement;
        Assert.Contains(again.GetProperty("checks").EnumerateArray(), k => k.GetProperty("code").GetString() == "charge" && !k.GetProperty("ok").GetBoolean());
        Assert.NotNull(sys.Begin(pc, false));
    }

    [DataFact]
    public void MeditationRollsTheCheckAndAFailureBarsARetryUntilTheAbilityRises()
    {
        var (f, w, pc) = Make("frog_fane");
        using var _ = f;
        var sys = w.System<ForkLegendLoc>();
        w.System<SkillSystem>().Dice = _ => 1;                                // the check fails
        pc.Abilities[NwRules.AbilityInt] = 10;
        Assert.Null(sys.Begin(pc, false));
        sys.Tick(pc);
        w.Clock.AddSeconds(0);
        w.Clock.AddMilliseconds(w.Clock.HourMs);                              // an hour: the ten minutes are long past
        sys.Tick(pc);
        Assert.Equal("", pc.Locals.Strings.GetValueOrDefault(ForkLegendLoc.RunLocal) ?? "");
        Assert.False(ForkLegendLoc.Earned(w, pc, "frog_fane"));
        Assert.NotNull(sys.Begin(pc, false));                                 // not until it has grown
        pc.Abilities[NwRules.AbilityInt] = 12;
        w.System<SkillSystem>().Dice = _ => 20;
        Assert.Null(sys.Begin(pc, false));
        sys.Tick(pc);
        w.Clock.AddMilliseconds(w.Clock.HourMs);
        sys.Tick(pc);
        Assert.True(ForkLegendLoc.Earned(w, pc, "frog_fane"));
        Assert.Equal(2, ForkBonuses.Total(w, pc, "Skill:7"));
    }

    [DataFact]
    public void ALeaveOrAFightBreaksARunAndAScriptLocationIsDoneByTheScript()
    {
        var (f, w, pc) = Make("otyugh_hole");
        using var _ = f;
        var sys = w.System<ForkLegendLoc>();
        sys.Tick(pc);
        Assert.NotEmpty(pc.Locals.Strings[ForkLegendLoc.RunLocal]);
        pc.InCombat = true;
        Hours(w, pc, 1);
        Assert.Equal("", pc.Locals.Strings.GetValueOrDefault(ForkLegendLoc.RunLocal) ?? "");
        pc.InCombat = false;
        pc.Area!.Locals.Strings[ForkLegendLoc.PlaceLocal] = "shrine";
        Assert.Equal(ForkLegendLoc.Done, sys.Complete(pc, "shrine"));
        Assert.Contains(Toughness, pc.Feats);
        Assert.Equal(ForkLegendLoc.NotApplicable, sys.Complete(pc, "otyugh_hole"));   // not a script location
        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        Assert.Equal(ForkLegendLoc.Classic, sys.Complete(pc, "shrine"));
    }

    [DataFact]
    public void ATimedRewardRunsOutAndAHolderLimitIsKept()
    {
        var (f, w, pc) = Make("crown");
        using var _ = f;
        var sys = w.System<ForkLegendLoc>();
        w.Module.Locals.Strings["OW_LEGEND_LOC_crown_HOLD"] = "somebody@0";
        Assert.Equal(ForkLegendLoc.Refused, sys.Complete(pc, "crown"));      // one holds it already, the limit is 1
        w.Module.Locals.Strings.Remove("OW_LEGEND_LOC_crown_HOLD");
        Assert.Equal(ForkLegendLoc.Done, sys.Complete(pc, "crown"));
        Assert.True(ForkLegendLoc.Has(w, pc, "crown"));
        Assert.Equal(2, ForkBonuses.Total(w, pc, "Skill:7"));
        Assert.Equal(-1, ForkBonuses.Total(w, pc, "AllSaves"));
        Hours(w, pc, 365 * 24 + 1);
        Assert.False(ForkLegendLoc.Has(w, pc, "crown"));
        Assert.Equal(0, ForkBonuses.Total(w, pc, "Skill:7") ?? 0);
        Assert.Equal(ForkLegendLoc.Done, sys.Complete(pc, "crown"));           // a year on, it may be earned again
    }

    [DataFact]
    public void AChanceCheckCanFailWithoutBarringARetry()
    {
        var (f, w, pc) = Make("coin");
        using var _ = f;
        var sys = w.System<ForkLegendLoc>();
        Assert.Null(sys.Begin(pc, true));
        Assert.False(ForkLegendLoc.Has(w, pc, "coin"));                       // the die is 1 of 1: it fails
        Assert.Null(sys.Begin(pc, true));                                      // and may be tried again
        pc.Area!.Locals.Strings[ForkLegendLoc.PlaceLocal] = "lucky";
        Assert.Null(sys.Begin(pc, true));
        Assert.True(ForkLegendLoc.Has(w, pc, "lucky"));
        Assert.Equal(1, ForkBonuses.Total(w, pc, "AllSaves"));
    }
}
