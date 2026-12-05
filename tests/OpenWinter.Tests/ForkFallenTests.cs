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
        var granted = ProgressionRules.ClassFeats(w, Psion).Where(p => p.Value.Granted > 0 && p.Value.Granted <= 5 && p.Key > 5 && p.Key != 44 && p.Key != 45 && p.Key != 46).Select(p => p.Key).ToList();
        ForkFallen.Set(pc, Psion, true);
        foreach (int feat in granted) Assert.True(ForkFallen.Lost(w, pc, feat));
        foreach (int prof in new[] { 2, 3, 4, 5, 44, 45, 46 }) Assert.False(ForkFallen.Lost(w, pc, prof));
        ForkFallen.Set(pc, Psion, false);
        foreach (int feat in granted) Assert.False(ForkFallen.Lost(w, pc, feat));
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
