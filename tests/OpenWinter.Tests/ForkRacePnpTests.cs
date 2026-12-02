using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Skills;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Race data that differs between the classic and the tabletop rules: the ForkPnp columns of racialtypes.2da and fork_race_pnp.2da.</summary>
public class ForkRacePnpTests
{
    const int Elf = 1, Fighter = 4, Rogue = 8, Wizard = 10, Toughness = 40;
    static readonly string[] Columns = { "ForkSwim", "ForkPnpSwim", "ForkPnpStrAdjust", "ForkPnpConAdjust", "ForkPnpIntAdjust", "ForkPnpFavored", "ForkLowLight", "ForkPnpLowLight", "ForkBlindsight", "ForkPnpBlindWater", "ForkPnpBreath", "ForkPnpDry" };

    static ResMan Base()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        return rm;
    }

    /// <summary>The stock racialtypes.2da with the fork's columns added; only the elf's row has values.</summary>
    static byte[] RaceTable(ResMan rm, string[] elf)
    {
        var lines = Encoding.Latin1.GetString(rm.Read("racialtypes", ResType.TwoDA)!).Replace("\r", "").Split('\n').ToList();
        int header = lines.FindIndex(1, l => l.Trim().Length > 0);
        lines[header] = lines[header].TrimEnd() + " " + string.Join(" ", Columns);
        for (int i = header + 1; i < lines.Count; i++)
        {
            if (lines[i].Trim().Length == 0) continue;
            bool isElf = lines[i].TrimStart().Split(' ', '\t')[0] == Elf.ToString();
            lines[i] = lines[i].TrimEnd() + " " + string.Join(" ", isElf ? elf : Columns.Select(_ => "****"));
        }
        return Encoding.Latin1.GetBytes(string.Join("\r\n", lines));
    }

    static World Make(bool classic, string? raceFeats = null)
    {
        var rm = Base();
        var source = new MemorySource("fork race pnp");
        //                                   swim  pnpSwim  pnpStr  pnpCon  pnpInt  pnpFavored
        source.Set(ResKey.Of("racialtypes", ResType.TwoDA), RaceTable(rm, new[] { "20", "0", "****", "0", "-2", Fighter.ToString(), "****", "2", "20", "1", "8", "2" }));
        if (raceFeats != null)
            source.Set(ResKey.Of("fork_race_pnp", ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n    Race Feat Op\r\n" + raceFeats));
        rm.AddFirst(source);
        var w = new World(rm);
        if (classic) w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        return w;
    }

    [DataTheory]
    [InlineData(false, NwRules.AbilityStr, 0)]      // blank column: the same as classic
    [InlineData(false, NwRules.AbilityCon, 0)]      // an explicit 0 replaces the elf's -2
    [InlineData(false, NwRules.AbilityInt, -2)]
    [InlineData(false, NwRules.AbilityDex, 2)]      // no tabletop column at all
    [InlineData(true, NwRules.AbilityCon, -2)]
    [InlineData(true, NwRules.AbilityInt, 0)]
    public void RacialAbilityAdjustmentFollowsTheRules(bool classic, int ability, int expected)
    {
        var w = Make(classic);
        Assert.Equal(expected, ProgressionRules.RacialAdjustment(w, Elf, ability));
        var c = new Creature { Race = Elf };
        c.Abilities[ability] = 10;
        Assert.Equal(10 + expected, CreatureRules.BaseAbility(w, c, ability));
    }

    [DataTheory]
    [InlineData(false, "1.0")]      // tabletop: the fighter is favoured, the two level 1 classes are level with each other
    [InlineData(true, "0.8")]       // classic: the wizard is favoured, the rogue lags the fighter
    public void FavoredClassFollowsTheRules(bool classic, string factor)
    {
        var w = Make(classic);
        var c = new Creature { Race = Elf };
        c.Classes.Add(new CreatureClass { Class = Fighter, Level = 3 });
        c.Classes.Add(new CreatureClass { Class = Rogue, Level = 1 });
        c.Classes.Add(new CreatureClass { Class = Wizard, Level = 1 });
        Assert.Equal(decimal.Parse(factor, System.Globalization.CultureInfo.InvariantCulture), CreatureRules.MulticlassXPFactor(w, c));
    }

    [DataTheory]
    [InlineData(false, 0)]
    [InlineData(true, 20)]
    public void SwimSpeedFollowsTheRules(bool classic, int feet) =>
        Assert.Equal(feet, CreatureRules.SwimSpeed(Make(classic), new Creature { Race = Elf }));

    [DataFact]
    public void RaceFeatsAreRemovedAndAddedOnlyUnderTabletopRules()
    {
        var plain = ProgressionRules.GrantedFeats(Make(false), Elf, Fighter, 1, true);
        var raceOnly = plain.Except(ProgressionRules.GrantedFeats(Make(false), Elf, Fighter, 1, false)).ToList();
        int removed = raceOnly[0];
        Assert.DoesNotContain(Toughness, plain);
        string table = $"0 {Elf} {removed} remove\r\n1 {Elf} {Toughness} add\r\n2 0 {raceOnly[1]} remove\r\n";   // row 2 is another race's

        var tabletop = ProgressionRules.GrantedFeats(Make(false, table), Elf, Fighter, 1, true);
        Assert.DoesNotContain(removed, tabletop);
        Assert.Contains(Toughness, tabletop);
        Assert.Contains(raceOnly[1], tabletop);
        Assert.Equal(plain.Count, tabletop.Count);

        Assert.Equal(plain, ProgressionRules.GrantedFeats(Make(true, table), Elf, Fighter, 1, true));
        Assert.DoesNotContain(Toughness, ProgressionRules.GrantedFeats(Make(false, table), Elf, Fighter, 2, false));
    }

    [DataTheory]
    [InlineData(false, NightSight.AdvancedLowLight, 0)]   // the blindsight only works in the water
    [InlineData(true, NightSight.LowLight, int.MaxValue)]
    public void SightFollowsTheRules(bool classic, NightSight sight, int blindsight)
    {
        var w = Make(classic);
        var c = new Creature { Race = Elf };
        c.Feats.Add(CreatureRules.FeatLowLightVision);
        Assert.Equal(sight, CreatureRules.NightSightOf(w, c));
        Assert.Equal(blindsight, CreatureRules.BlindsightFeet(w, c));
    }

    [DataTheory]
    [InlineData(false, Elf, 30)]             // out of the water only the race's own blindsight is gone
    [InlineData(false, 6, 30)]               // a race without any
    [InlineData(true, Elf, int.MaxValue)]
    [InlineData(true, 6, 0)]                 // Devil's Sight is a tabletop feat
    public void BlindsightFromElsewhereDoesNotNeedTheWater(bool classic, ushort race, int feet)
    {
        var w = Make(classic);
        var c = new Creature { Race = race };
        c.Effects.Add(new OpenWinter.Game.Scripting.Effect { Type = 1, Tag = ForkRaceFeats.BlindsightTag });
        Assert.Equal(feet, CreatureRules.BlindsightFeet(w, c));
    }

    [DataFact]
    public void BreathLastsTheRacesMultipleOfConstitution()
    {
        var w = Make(false);
        Assert.Equal(96, CreatureRules.BreathRounds(w, With(Elf, 12)));
        Assert.Equal(24, CreatureRules.BreathRounds(w, With(6, 12)));       // no column: twice
    }

    [DataTheory]
    [InlineData(false, 24)]
    [InlineData(true, 0)]
    public void OnlyTabletopRulesMakeARaceSuffocateOutOfTheWater(bool classic, int rounds)
    {
        var w = Make(classic);
        Assert.Equal(rounds, CreatureRules.DryRounds(w, With(Elf, 12)));
        Assert.Equal(0, CreatureRules.DryRounds(w, With(6, 12)));
    }

    [DataFact]
    public void SuffocatingTakesThreeFailedChecksAfterTheBreathRunsOut()
    {
        var w = Make(false);
        var c = With(Elf, 12);
        w.Register(c);
        c.MaxHitPoints = c.CurrentHitPoints = 8;
        var swimming = new SwimmingSystem(w);
        for (int i = 0; i < 24; i++) swimming.DryRound(c, 1);
        Assert.Equal(0, c.Locals.Ints.GetValueOrDefault(CreatureRules.LocalDrowning));
        swimming.DryRound(c, 20);
        Assert.Equal(0, c.Locals.Ints.GetValueOrDefault(CreatureRules.LocalDrowning));
        swimming.DryRound(c, 1);
        Assert.Equal(1, c.Locals.Ints.GetValueOrDefault(CreatureRules.LocalDrowning));
    }

    static Creature With(int race, int con)
    {
        var c = new Creature { Race = (ushort)race };
        c.Abilities[NwRules.AbilityCon] = con;
        return c;
    }

    [DataFact]
    public void AnAreaWithoutAirSuffocatesWhatBreathes()
    {
        var w = Make(false);
        var area = new OpenWinter.Game.Areas.Area { Width = 1, Height = 1 };
        w.Register(area); w.Areas.Add(area);
        area.Locals.Ints[SwimmingSystem.LocalNoAir] = 1;
        var c = With(6, 12); var dead = With(6, 12); dead.Race = 24;
        foreach (var x in new[] { c, dead }) { w.Register(x); x.MaxHitPoints = x.CurrentHitPoints = 8; w.AddToArea(x, area, default, 0); }
        c.Locals.Ints["OW_WATERBREATH"] = 1;                 // no help without water
        var swimming = new SwimmingSystem(w);
        swimming.Step(1);
        Assert.Equal(1, c.Locals.Ints.GetValueOrDefault(SwimmingSystem.LocalAirCount));
        Assert.False(dead.Locals.Ints.ContainsKey(SwimmingSystem.LocalAirCount));
        swimming.Step(1);                                     // the same round: counted once
        Assert.Equal(1, c.Locals.Ints.GetValueOrDefault(SwimmingSystem.LocalAirCount));
        for (int i = 1; i < 24; i++) swimming.AirlessRound(c, 1);
        Assert.Equal(0, c.Locals.Ints.GetValueOrDefault(CreatureRules.LocalDrowning));
        swimming.AirlessRound(c, 20);
        Assert.Equal(0, c.Locals.Ints.GetValueOrDefault(CreatureRules.LocalDrowning));
        swimming.AirlessRound(c, 1);
        Assert.Equal(1, c.Locals.Ints.GetValueOrDefault(CreatureRules.LocalDrowning));
        Assert.True(c.CurrentHitPoints <= 0);
        area.Locals.Ints.Remove(SwimmingSystem.LocalNoAir);   // air again: the count is forgotten
        swimming.Step(1);
        Assert.False(c.Locals.Ints.ContainsKey(SwimmingSystem.LocalAirCount));
        Assert.False(c.Locals.Ints.ContainsKey(CreatureRules.LocalDrowning));
        c.Locals.Ints[SwimmingSystem.LocalNoBreath] = 1;
        Assert.False(SwimmingSystem.Breathes(c));
    }
}
