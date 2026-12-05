using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 432 items 1 and 5: the touch ward against conjured creatures, and what Raise Dead costs.</summary>
public class ForkRaiseContactTests
{
    [DataFact]
    public void AConjuredCreatureOfTheWardedAlignmentCannotTouchTheBearer()
    {
        using var s = new ForkManeuversTests.Scene();
        var foe = s.Foe(1.2f, 0);
        foe.GoodEvil = 0;
        s.Pc.Locals.Ints[CombatSystem.WardSummonedLocal] = NwRules.AlignEvil;
        Assert.True(s.Combat.ContactBarred(foe, s.Pc) == false);                 // not conjured
        foe.Locals.Ints[CombatSystem.ConjuredLocal] = 1;
        Assert.True(s.Combat.ContactBarred(foe, s.Pc));
        foe.GoodEvil = 100;                                                      // a good one is not kept off
        Assert.False(s.Combat.ContactBarred(foe, s.Pc));
        foe.GoodEvil = 0;
        s.Classic();
        Assert.False(s.Combat.ContactBarred(foe, s.Pc));
    }

    [DataFact]
    public void ACircleKeepsAConjuredCreatureFromTouchingWhoStandsInIt()
    {
        using var s = new ForkManeuversTests.Scene();
        var foe = s.Foe(1.2f, 0);
        foe.GoodEvil = 0;
        foe.Locals.Ints[CombatSystem.ConjuredLocal] = 1;
        ForkWards.Add(s.W, s.Pc, new ForkWards.Ward { Tag = "circle", Feet = 10, Align = ForkWards.Evil, SummonedOnly = true });
        Assert.True(s.Combat.ContactBarred(foe, s.Pc));
        ForkWards.Remove(s.W, s.Pc, "circle");
        Assert.False(s.Combat.ContactBarred(foe, s.Pc));
    }

    [DataFact]
    public void LosingALevelIsRecordedAndHowLongDeadAndSpellLossAreCounted()
    {
        using var s = new ForkManeuversTests.Scene();
        var neg = s.W.System<ForkNegativeLevelSystem>();
        Assert.Equal(0, neg.LoseLevels(s.Pc, 0));
        int level = s.Pc.TotalLevel;
        int lost = neg.LoseLevels(s.Pc, 1);
        if (level > 1) { Assert.Equal(1, lost); Assert.Equal(level - 1, s.Pc.TotalLevel); }
        else { Assert.Equal(-1, lost); Assert.Contains(s.Pc.Effects, e => e.Tag == ForkNegativeLevelSystem.ConLossTag); }

        Assert.Equal(-1, ForkRaiseDead.DeadDays(s.W, s.Pc));
        s.Pc.IsDead = true;
        s.Pc.Locals.Floats[HitPoints.DiedAt] = (float)(s.W.GameTime - 2.5 * 24 * s.W.Clock.HourMs / 1000.0);
        Assert.Equal(2, ForkRaiseDead.DeadDays(s.W, s.Pc));
        s.Pc.IsDead = false;

        s.Pc.Classes.Clear();
        var cc = new CreatureClass { Class = 10, Level = 5 };           // wizard
        cc.Memorized[1].Add((10, 0, true));
        cc.Memorized[1].Add((11, 0, true));
        s.Pc.Classes.Add(cc);
        Assert.Equal(0, ForkRaiseDead.SpellLoss(s.W, s.Pc, 0));
        Assert.Equal(2, ForkRaiseDead.SpellLoss(s.W, s.Pc, 100));
        Assert.All(cc.Memorized[1], m => Assert.False(m.Ready));
    }

    [DataFact]
    public void ARaisedCreatureHasAsManyHitPointsAsHitDice()
    {
        using var s = new ForkManeuversTests.Scene();
        s.Pc.MaxHitPoints = 80;
        s.Pc.CurrentHitPoints = 1;
        int levels = Math.Max(1, s.Pc.TotalLevel);
        Assert.Equal(Math.Min(levels, CreatureRules.MaxHitPoints(s.W, s.Pc)), ForkRaiseDead.RaisedHitPoints(s.W, s.Pc));
        s.Pc.IsDead = true;
        Assert.Equal(0, ForkRaiseDead.RaisedHitPoints(s.W, s.Pc));
        s.Pc.IsDead = false;
        s.Classic();
        Assert.Equal(-1, ForkRaiseDead.RaisedHitPoints(s.W, s.Pc));
    }
}
