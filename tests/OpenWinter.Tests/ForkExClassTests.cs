using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>The alignment-lapse switch (<see cref="PnpRule.ExClassAlignment"/>, <see cref="ForkFallen.OutOfAlignment"/>).</summary>
public class ForkExClassTests
{
    static void Play(World w, bool on) =>
        w.PnpOff3Choice = World.PnpWith3(0, 0, 0, PnpRule.ExClassAlignment, leftOut: !on).Off3;

    static void Align(Creature c, int lawChaos, int goodEvil)
    {
        c.LawfulChaotic = lawChaos;
        c.GoodEvil = goodEvil;
    }

    [DataFact]
    public void AnExPaladinAndExDruidFall()
    {
        using var s = new ForkManeuversTests.Scene(false);
        s.Pc.Classes.Add(new CreatureClass { Class = NwRules.ClassPaladin, Level = 3 });
        s.Pc.Classes.Add(new CreatureClass { Class = NwRules.ClassDruid, Level = 1 });
        Align(s.Pc, 100, 0);   // lawful evil
        Play(s.W, false);
        Assert.False(ForkFallen.Is(s.W, s.Pc, NwRules.ClassPaladin));
        Play(s.W, true);
        Assert.True(ForkFallen.Is(s.W, s.Pc, NwRules.ClassPaladin));
        Assert.True(ForkFallen.Is(s.W, s.Pc, NwRules.ClassDruid));
        Align(s.Pc, 100, 100);   // lawful good: the paladin is whole, the druid still not
        Assert.False(ForkFallen.Is(s.W, s.Pc, NwRules.ClassPaladin));
        Assert.True(ForkFallen.Is(s.W, s.Pc, NwRules.ClassDruid));
    }

    [DataFact]
    public void ALawfulBarbarianLosesRageButHasNotFallen()
    {
        using var s = new ForkManeuversTests.Scene(false);
        s.Pc.Classes.Add(new CreatureClass { Class = NwRules.ClassBarbarian, Level = 3 });
        s.Pc.Feats.Add(ForkClassRules.FeatBarbarianRage);
        Align(s.Pc, 100, 50);
        Play(s.W, true);
        Assert.False(CreatureRules.HasFeat(s.W, s.Pc, ForkClassRules.FeatBarbarianRage, ignoreUses: true));
        Assert.False(ForkFallen.Is(s.W, s.Pc, NwRules.ClassBarbarian));
        Align(s.Pc, 50, 50);
        Assert.True(CreatureRules.HasFeat(s.W, s.Pc, ForkClassRules.FeatBarbarianRage, ignoreUses: true));
    }

    [DataFact]
    public void AClericTwoStepsFromTheDeityFalls()
    {
        using var s = new ForkManeuversTests.Scene(false);
        s.Pc.Classes.Add(new CreatureClass { Class = NwRules.ClassCleric, Level = 3 });
        s.Pc.Deity = "Pelor";
        Play(s.W, true);
        if (ForkDeity.AlignmentOf(s.W, s.Pc.Deity).Length == 0) return;   // this data has no fork_deity row for the god
        Align(s.Pc, 50, 100);    // neutral good, Pelor's own
        Assert.False(ForkFallen.Is(s.W, s.Pc, NwRules.ClassCleric));
        Align(s.Pc, 100, 50);    // lawful neutral: two steps
        Assert.True(ForkFallen.Is(s.W, s.Pc, NwRules.ClassCleric));
    }

    [DataFact]
    public void ClassesTheTableGivesNoRestrictionKeepTheirBooks()
    {
        using var s = new ForkManeuversTests.Scene(false);
        s.Pc.Classes.Add(new CreatureClass { Class = ForkFallen.ClassHolyLiberator, Level = 1 });
        Play(s.W, true);
        Align(s.Pc, 100, 100);   // lawful good: not chaotic good
        Assert.True(ForkFallen.Is(s.W, s.Pc, ForkFallen.ClassHolyLiberator));
        Align(s.Pc, 0, 100);
        Assert.False(ForkFallen.Is(s.W, s.Pc, ForkFallen.ClassHolyLiberator));
    }

    [DataFact]
    public void WithNoAtonementSpellTheAlignmentAloneBringsThePowersBack()
    {
        using var s = new ForkManeuversTests.Scene(false);
        s.Pc.Classes.Add(new CreatureClass { Class = NwRules.ClassPaladin, Level = 3 });
        Play(s.W, true);
        Align(s.Pc, 100, 0);
        ForkFallen.Look(s.W, s.Pc);
        Align(s.Pc, 100, 100);
        var spells = s.W.Resources.TwoDA("spells");
        bool atonement = Enumerable.Range(0, spells.RowCount).Any(i => spells.Get(i, "Label").Contains("Atonement", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(atonement, ForkFallen.Is(s.W, s.Pc, NwRules.ClassPaladin));
    }
}
