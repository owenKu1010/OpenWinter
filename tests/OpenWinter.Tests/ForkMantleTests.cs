using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 356: primary and secondary mantles limit which powers an ardent may take.</summary>
public class ForkMantleTests
{
    const int Psion = 4, Primary = 28020, Secondary = 28021;

    static (ModuleTransitionTests.Fixture F, World W, Creature Pc) Setup(string powers, string extra = "")
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Mantles");
        var w = f.Server.World;
        var source = new MemorySource("fork mantles");
        void Table(string name, string text) =>
            source.Set(ResKey.Of(name, ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n" + text.Replace("\n", "\r\n")));
        Table("fork_psionics", $"  Class Book Powers Ability MantlePrimary MantleSwap MantleDeity\n0 {Psion} m_book m_powers INT 1 {(extra.Length > 0 ? extra : "**** ****")}\n");
        Table("fork_deitymantle", "  Deity Feat\n0 Moradin 28020\n1 Moradin 28022\n2 Kord 28021\n");
        var book = new StringBuilder("  Level PowersKnown MaxPowerLevel PowerPoints\n");
        for (int i = 1; i <= 12; i++) book.Append($"{i - 1} {i} {i} {Math.Min(5, (i + 1) / 2)} {10 * i}\n");
        Table("m_book", book.ToString());
        Table("m_powers", "  Level FeatID RealSpellID Discipline\n" + powers);
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        var pc = session.Creature!;
        pc.Abilities[NwRules.AbilityInt] = 18;
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = Psion, Level = 5 });
        pc.Feats.Add(Primary); pc.Feats.Add(Secondary);
        pc.Deity = "Kord";
        CreatureRules.EnsureInit(w, pc);
        return (f, w, pc);
    }

    static List<int> Offered(World w, Creature pc) =>
        ForkPsionics.PickFor(w, pc, Psion)?.Choices.Values.SelectMany(l => l).OrderBy(x => x).ToList() ?? new List<int>();

    [DataFact]
    public void ASecondaryMantlesPowerWaitsUntilThePrimaryOnesOutnumberIt()
    {
        var (f, w, pc) = Setup("0 1 100 100 28020\n1 1 101 101 28020\n2 1 102 102 28020\n3 1 200 200 28021\n4 1 201 201 28021\n"); using var _ = f;
        Assert.Equal(new[] { Primary }, ForkMantles.Primary(w, pc, Psion));
        Assert.Equal(new[] { 100, 101, 102 }, Offered(w, pc));                               // nothing known: secondary is barred
        pc.Classes[0].KnownSpells[1].AddRange(new[] { 100, 101 });
        Assert.Equal(new[] { 102, 200, 201 }, Offered(w, pc));                               // 2 primary, 0 secondary
        pc.Classes[0].KnownSpells[1].Clear();
        pc.Classes[0].KnownSpells[1].AddRange(new[] { 100, 200 });
        Assert.Equal(new[] { 101, 102 }, Offered(w, pc));                                    // 1 and 1: the secondary must wait
        Assert.True(ForkMantles.May(w, pc, Psion, 101, new[] { 100, 200 }));
        Assert.False(ForkMantles.May(w, pc, Psion, 201, new[] { 100, 200 }));
    }

    [DataFact]
    public void ASecondaryPowerIsAllowedWhenItIsTheOnlyChoice()
    {
        var (f, w, pc) = Setup("0 1 100 100 28020\n1 1 101 101 28020\n2 1 200 200 28021\n3 1 201 201 28021\n4 1 202 202 28021\n"); using var _ = f;
        pc.Classes[0].KnownSpells[1].AddRange(new[] { 100, 101, 200, 201 });                 // 2 and 2: barred, but nothing else is left
        Assert.Equal(new[] { 202 }, Offered(w, pc));
    }

    [DataFact]
    public void TheMarkedPrimaryMantlesOverrideTheOrderTheyWereTakenIn()
    {
        var (f, w, pc) = Setup("0 1 100 100 28020\n1 1 200 200 28021\n"); using var _ = f;
        pc.Locals.Strings[ForkMantles.PrimaryLocalPrefix + Psion] = Secondary.ToString();
        Assert.Equal(new[] { Secondary }, ForkMantles.Primary(w, pc, Psion));
        Assert.True(ForkMantles.May(w, pc, Psion, 200, Array.Empty<int>()));
        Assert.False(ForkMantles.May(w, pc, Psion, 100, Array.Empty<int>()));
    }

    [DataFact]
    public void ASecondaryMantleOnlyNeedsItsOwnCountBelowThePrimaryOnes()
    {
        var (f, w, pc) = Setup("0 1 100 100 28020\n1 1 101 101 28020\n2 1 200 200 28021\n3 1 300 300 28022\n"); using var _ = f;
        pc.Feats.Add(28022);
        pc.Classes[0].KnownSpells[1].AddRange(new[] { 100, 101, 200 });                       // primary 2; secondary 1 and 0
        Assert.True(ForkMantles.May(w, pc, Psion, 300, new[] { 100, 101, 200 }));
        Assert.True(ForkMantles.May(w, pc, Psion, 200, new[] { 100, 101, 200 }));
        Assert.False(ForkMantles.May(w, pc, Psion, 200, new[] { 100, 200, 300 }));            // primary 1 only
    }

    [DataFact]
    public void ThePrimaryAndSecondaryMantleTradePlacesAtTheSwapLevels()
    {
        var (f, w, pc) = Setup("0 1 100 100 28020\n1 1 101 101 28020\n2 1 200 200 28021\n3 1 201 201 28021\n4 1 202 202 28021\n", "8,15 ****"); using var _ = f;
        Assert.Equal(new[] { 8, 15 }, ForkMantles.SwapLevels(w, Psion));
        Assert.True(ForkMantles.CanSwap(w, pc, Psion, 8));
        Assert.False(ForkMantles.CanSwap(w, pc, Psion, 9));
        Assert.Null(ForkMantles.Swap(w, pc, Psion, Primary, Secondary));
        Assert.Equal(new[] { Secondary }, ForkMantles.Primary(w, pc, Psion));
        Assert.Equal(new[] { Primary }, ForkMantles.Secondary(w, pc, Psion));
        Assert.NotNull(ForkMantles.Swap(w, pc, Psion, Primary, Secondary));                  // no longer primary
    }

    [DataFact]
    public void ANewlySwappedInMantleThatTrailsIsTheOnlyOneToTakeFrom()
    {
        var (f, w, pc) = Setup("0 1 100 100 28020\n1 1 101 101 28020\n2 1 102 102 28020\n3 1 200 200 28021\n4 1 201 201 28021\n5 1 202 202 28021\n"); using var _ = f;
        var known = new[] { 100, 101, 102, 200 };                                             // primary 3, secondary 1
        Assert.Null(ForkMantles.Swap(w, pc, Psion, Primary, Secondary));                      // the new primary has 1, the old has 3
        Assert.True(ForkMantles.May(w, pc, Psion, 201, known));
        Assert.False(ForkMantles.May(w, pc, Psion, 102, known));
    }

    [DataFact]
    public void ADivineMindsMantlesComeFromItsDeity()
    {
        var (f, w, pc) = Setup("0 1 100 100 28020\n1 1 200 200 28021\n", "**** 1"); using var _ = f;
        Assert.True(ForkMantles.ByDeity(w, Psion));
        Assert.Equal(new[] { Secondary }, ForkMantles.OfDeity(w, "kord"));
        Assert.True(ForkMantles.DeityAllows(w, pc, Psion, Secondary));
        Assert.False(ForkMantles.DeityAllows(w, pc, Psion, Primary));
        Assert.True(ForkMantles.DeityAllows(w, pc, Psion, 12345));                            // not a mantle of the class
        pc.Deity = "";
        Assert.False(ForkMantles.DeityAllows(w, pc, Psion, Secondary));
    }

    [DataFact]
    public void ADivineMindWithNoDeityIsAnExDivineMindAndWholeAgainWhenItHasOne()
    {
        var (f, w, pc) = Setup("0 1 100 100 28020\n1 1 200 200 28021\n", "**** 1"); using var _ = f;
        Assert.False(ForkFallen.Is(w, pc, Psion));                                             // it follows kord
        pc.Deity = "";
        Assert.True(ForkFallen.Is(w, pc, Psion));                                              // no deity: it has lost the class's abilities
        Assert.True(ForkFallen.Any(w, pc));
        pc.Deity = "kord";
        Assert.False(ForkFallen.Is(w, pc, Psion));                                             // atoned: whole again
        pc.Deity = "";
        w.Module.Locals.Ints[OpenWinter.Game.Skills.SkillSystem.ClassicRulesVariable] = 1;
        Assert.False(ForkFallen.Is(w, pc, Psion));                                             // classic rules know no fall
    }
}
