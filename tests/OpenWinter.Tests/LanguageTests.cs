using OpenWinter.Game.Progression;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Languages: tabletop rules ask players for them; the classic switch doesn't.</summary>
public class LanguageTests
{
    [DataFact]
    public void ALanguageIsMissingOnlyUnderTabletopRulesUntilItIsLearnt()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Linguist");
        var w = f.Server.World; var pc = session.Creature!;
        const int Draconic = 0, Orc = 5;
        pc.Locals.Ints.Remove(ForkLanguages.Local);
        Assert.True(ForkLanguages.Missing(w, pc, Draconic));
        pc.Locals.Ints[ForkLanguages.Local] = 1 << Draconic;
        Assert.False(ForkLanguages.Missing(w, pc, Draconic));
        Assert.True(ForkLanguages.Missing(w, pc, Orc));
        const int ElfOrOrc = (1 << 1) | (1 << Orc);
        Assert.True(ForkLanguages.TooFew(w, pc, ElfOrOrc, 1));                              // Draconic isn't in the list
        pc.Locals.Ints[ForkLanguages.Local] |= 1 << Orc;
        Assert.False(ForkLanguages.TooFew(w, pc, ElfOrOrc, 1));
        Assert.True(ForkLanguages.TooFew(w, pc, ElfOrOrc, 2));
        pc.Locals.Ints[ForkLanguages.Local] = 1 << Draconic;
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.False(ForkLanguages.Missing(w, pc, Orc));
    }
}
