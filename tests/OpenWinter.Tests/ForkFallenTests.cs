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

/// <summary>Request 420: a fallen class loses its abilities and power points, takes no levels, keeps proficiency feats, and atonement restores it.</summary>
public class ForkFallenTests
{
    const int Psion = 4;

    static (ModuleTransitionTests.Fixture F, World W, Creature Pc) Setup()
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Fallen");
        var w = f.Server.World;
        var source = new MemorySource("fork fallen");
        void Table(string name, string text) =>
            source.Set(ResKey.Of(name, ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n" + text.Replace("\n", "\r\n")));
        Table("fork_psionics", $"  Class Book Powers Ability\n0 {Psion} f_book f_powers INT\n");
        var book = new StringBuilder("  Level PowersKnown MaxPowerLevel PowerPoints\n");
        for (int i = 1; i <= 12; i++) book.Append($"{i - 1} {i} {i} {Math.Min(5, (i + 1) / 2)} {10 * i}\n");
        Table("f_book", book.ToString());
        Table("f_powers", "  Level FeatID RealSpellID Discipline\n0 1 100 100 ****\n");
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        var pc = session.Creature!;
        pc.Abilities[NwRules.AbilityInt] = 18;
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = Psion, Level = 5 });
        CreatureRules.EnsureInit(w, pc);
        return (f, w, pc);
    }

    [DataFact]
    public void AFallenClassLosesItsPowerPointsAndManifesterLevel()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        int before = ForkPsionics.MaxPoints(w, pc);
        Assert.True(before > 0);
        Assert.True(ForkPsionics.ManifesterLevel(w, pc, Psion) > 0);
        ForkFallen.Set(pc, Psion, true);
        Assert.True(ForkFallen.Is(w, pc, Psion));
        Assert.Equal(0, ForkPsionics.ManifesterLevel(w, pc, Psion));
        Assert.Equal(0, ForkPsionics.MaxPoints(w, pc));
        Assert.Empty(ForkPsionics.ClassesOf(w, pc));
    }

    /// <summary>Player report 12-07: Practiced Manifester did nothing (psion 6 / ectopic 5 / fighter 1 showed 10, not 12).</summary>
    [DataFact]
    public void PracticedManifesterAddsUpToFourLevelsButNeverPastTheHitDice()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        const int psion = PrcPsionics.Psion;
        var source = new MemorySource("fork practiced");
        source.Set(ResKey.Of("fork_psionics", ResType.TwoDA), Encoding.ASCII.GetBytes($"2DA V2.0\r\n\r\n  Class Book Powers Ability\r\n0 {psion} f_book f_powers INT\r\n"));
        w.Resources.AddFirst(source); w.Resources.ClearCaches();
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = psion, Level = 6 });
        pc.Classes.Add(new CreatureClass { Class = 0, Level = 6 });
        int before = ForkPsionics.ManifesterLevel(w, pc, psion);
        Assert.Equal(6, before);
        pc.Feats.Add(24250);
        Assert.Equal(10, ForkPsionics.ManifesterLevel(w, pc, psion));
        pc.Classes[1].Level = 2;   // 8 Hit Dice: only 2 to make up
        Assert.Equal(8, ForkPsionics.ManifesterLevel(w, pc, psion));
        // PRC8's own psionics too
        pc.Classes[1].Level = 6;
        Assert.Equal(10, PrcPsionics.ManifesterLevel(w, pc, psion));
        pc.Feats.Remove(24250);
        Assert.Equal(6, PrcPsionics.ManifesterLevel(w, pc, psion));
    }

    [DataFact]
    public void AtonementBringsTheClassBack()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        int before = ForkPsionics.MaxPoints(w, pc);
        ForkFallen.Set(pc, Psion, true);
        ForkFallen.Set(pc, Psion, false);
        Assert.False(ForkFallen.Is(w, pc, Psion));
        Assert.Equal(before, ForkPsionics.MaxPoints(w, pc));
    }

    [DataFact]
    public void AFallenClassTakesNoMoreLevels()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        Assert.DoesNotContain(ProgressionRules.ClassErrors(w, pc, Psion, true), e => e.Message.Contains("fallen"));
        ForkFallen.Set(pc, Psion, true);
        Assert.Contains(ProgressionRules.ClassErrors(w, pc, Psion, true), e => e.Message.Contains("fallen"));
    }

    [DataFact]
    public void FeatsTheClassGrantsAreLostButProficienciesStay()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        var granted = ProgressionRules.ClassFeats(w, Psion).Where(p => p.Value.Granted > 0 && p.Value.Granted <= 5 && p.Key > 5 && p.Key != 44 && p.Key != 45 && p.Key != 46 && !ProgressionRules.IsUniversalClassFeat(w, p.Key)).Select(p => p.Key).ToList();
        ForkFallen.Set(pc, Psion, true);
        foreach (int feat in granted) Assert.True(ForkFallen.Lost(w, pc, feat));
        foreach (int prof in new[] { 2, 3, 4, 5, 44, 45, 46 }) Assert.False(ForkFallen.Lost(w, pc, prof));
        ForkFallen.Set(pc, Psion, false);
        foreach (int feat in granted) Assert.False(ForkFallen.Lost(w, pc, feat));
    }

    [DataFact]
    public void FeatsEveryClassTableGrantsStayWhenAClassFalls()
    {
        // Request 477: PRC puts the same general feats (1089 mount menu, 2468, 2884 ...) in every class's feat table; a fallen class does not
        // take those. "General" = both the fighter's and the rogue's table grant it. Tables of the test's own.
        var (f, w, pc) = Setup(); using var _ = f;
        const int Fighter = 4, Rogue = 8, Paladin = 6, Own = 6000, OnlyFighterAndPaladin = 5000, OnlyRogueList = 5001;
        var classes = w.Resources.TwoDA("classes");
        string Name(int cls) => classes.Get(cls, "FeatsTable").ToLowerInvariant();
        var src = new MemorySource("fallen general feats");
        void Feats(int cls, string rows) =>
            src.Set(ResKey.Of(Name(cls), ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n  FeatLabel FeatIndex List GrantedOnLevel OnMenu\r\n" + rows.Replace("|", "\r\n")));
        Feats(Fighter, $"0 a 1089 3 1 0|1 b 2468 3 1 0|2 c 2884 3 -1 0|3 d {OnlyFighterAndPaladin} 3 1 0|");
        Feats(Rogue, $"0 a 1089 3 1 0|1 b 2468 0 1 0|2 c 2884 3 1 0|3 d {OnlyRogueList} 3 1 0|");
        Feats(Paladin, $"0 a 1089 3 1 0|1 b 2468 3 1 0|2 c 2884 3 1 0|3 d {OnlyFighterAndPaladin} 3 1 0|4 e {Own} 3 1 0|");
        w.Resources.AddFirst(src);
        w.Resources.ClearCaches();
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = Paladin, Level = 5 });
        ForkFallen.Set(pc, Paladin, true);
        foreach (int general in new[] { 1089, 2468, 2884 })
        {
            Assert.True(ProgressionRules.IsUniversalClassFeat(w, general));
            Assert.False(ForkFallen.Lost(w, pc, general));
        }
        Assert.True(ForkFallen.Lost(w, pc, Own));                                    // the class's own feat goes
        Assert.False(ProgressionRules.IsUniversalClassFeat(w, OnlyFighterAndPaladin)); // granted by the fighter's table only (not the rogue's)
        Assert.True(ForkFallen.Lost(w, pc, OnlyFighterAndPaladin));
        Assert.False(ProgressionRules.IsUniversalClassFeat(w, OnlyRogueList));
    }

    [DataFact]
    public void AClassFeatRowCanBeForOneRuleSetOnly()
    {
        // Request 473: cls_feat_* optional column ForkRules, CLASSIC or PNP (empty, **** or no column: both).
        var (f, w, pc) = Setup(); using var _ = f;
        const int Fighter = 4;
        string name = w.Resources.TwoDA("classes").Get(Fighter, "FeatsTable").ToLowerInvariant();
        var src = new MemorySource("feat rules");
        void Feats(string header, string rows) =>
            src.Set(ResKey.Of(name, ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n  FeatLabel FeatIndex List GrantedOnLevel" + header + "\r\n" + rows.Replace("|", "\r\n")));
        Feats(" ForkRules", "0 a 7001 0 **** CLASSIC|1 b 7002 0 **** pnp|2 c 7003 0 **** ****|3 d 7004 0 **** |4 e 7005 3 2 CLASSIC|5 f 7006 3 2 PNP|");
        w.Resources.AddFirst(src);
        w.Resources.ClearCaches();
        bool Has(int feat) => ProgressionRules.ClassFeats(w, Fighter).ContainsKey(feat);
        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 0;
        Assert.False(Has(7001)); Assert.True(Has(7002));                         // PnP: the PNP row, not the CLASSIC one
        Assert.True(Has(7003)); Assert.True(Has(7004));                          // **** and empty: both
        Assert.False(Has(7005)); Assert.True(Has(7006));                         // a CLASSIC granted-on-level row is not given in PnP
        Assert.Equal(2, ProgressionRules.ClassFeats(w, Fighter)[7006].Granted);
        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;              // the same world, the other rules
        Assert.True(Has(7001)); Assert.False(Has(7002));
        Assert.True(Has(7003)); Assert.True(Has(7004));
        Assert.True(Has(7005)); Assert.False(Has(7006));
        // a table with no ForkRules column reads as before, in both rule sets
        Feats("", "0 a 7001 0 ****|1 b 7002 3 1|");
        w.Resources.ClearCaches();
        Assert.True(Has(7001)); Assert.True(Has(7002));
        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 0;
        Assert.True(Has(7001)); Assert.True(Has(7002));
    }

    [DataFact]
    public void TheClassicRulesNeverFall()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        ForkFallen.Set(pc, Psion, true);
        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        Assert.False(ForkFallen.Is(w, pc, Psion));
        Assert.True(ForkPsionics.ManifesterLevel(w, pc, Psion) >= 0);
    }
}
