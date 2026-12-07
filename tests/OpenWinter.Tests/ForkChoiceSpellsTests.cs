using System.Numerics;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>The choice spells done by the engine instead of PRC8's conversations (<see cref="ForkChoiceSpells"/>).</summary>
public class ForkChoiceSpellsTests
{
    [Fact]
    public void AWishReachesOneLevelLessIntoASchoolGivenUp()
    {
        Assert.Equal(6, ForkChoiceSpells.WishableLevel(6, -1, barred: false));
        Assert.Equal(-1, ForkChoiceSpells.WishableLevel(6, -1, barred: true));
        Assert.Equal(5, ForkChoiceSpells.WishableLevel(-1, 5, barred: false));
        Assert.Equal(-1, ForkChoiceSpells.WishableLevel(-1, 5, barred: true));
        Assert.Equal(-1, ForkChoiceSpells.WishableLevel(7, 6, barred: false));
        Assert.Equal(5, ForkChoiceSpells.WishableLevel(7, 5, barred: false));
    }

    [Fact]
    public void TheMartyrGivesAtLeastTwentyAndAtMostAll()
    {
        Assert.Empty(ForkChoiceSpells.MartyrAmounts(19));
        Assert.Equal([20], ForkChoiceSpells.MartyrAmounts(20));
        Assert.Equal([20, 30, 40, 45], ForkChoiceSpells.MartyrAmounts(45));
    }

    static void Choose(ForkManeuversTests.Scene s, int index) => Assert.True(ForkPrompt.AnswerChoice(s.Pc, ForkPrompt.LastId, index, cancel: false));

    [DataFact]
    public void TrueResurrectionAsksWhichDeadAllyAndRaisesItWhole()
    {
        using var s = new ForkManeuversTests.Scene(false);
        var ally = s.Spawn(2, 0);
        ally.Master = s.Pc.Id;
        CreatureRules.EnsureInit(s.W, ally);
        ally.IsDead = true;
        ally.CurrentHitPoints = -10;
        Assert.Contains(ally, ForkChoiceSpells.DeadAllies(s.W, s.Pc));

        Assert.True(ForkNativeSpells.Handle(s.W, s.Pc, new SpellCastInfo { SpellId = ForkChoiceSpells.TrueResurrection, CasterLevel = 17 }, 0));
        Assert.True(ally.IsDead);   // nothing until the player picks
        Choose(s, 0);
        Assert.False(ally.IsDead);
        Assert.Equal(HitPoints.Maximum(ally), HitPoints.Current(ally));
    }

    [DataFact]
    public void ThePrcVersionKeepsItsScript()
    {
        using var s = new ForkManeuversTests.Scene(false);
        s.W.Module.Locals.Ints[ForkSystems.Variable(ForkSystems.ChoiceSpells)] = ForkSystems.Prc;
        foreach (int spell in new[] { ForkChoiceSpells.TrueResurrection, ForkChoiceSpells.Gate, ForkChoiceSpells.BloodOfTheMartyr })
            Assert.False(ForkNativeSpells.Handle(s.W, s.Pc, new SpellCastInfo { SpellId = spell, CasterLevel = 17 }, 0));
    }

    [DataFact]
    public void LimitedWishOpensItsOwnWindow()
    {
        using var s = new ForkManeuversTests.Scene(false);
        int before = ForkChoiceSpells.LastWishId;
        Assert.True(ForkNativeSpells.Handle(s.W, s.Pc, new SpellCastInfo { SpellId = ForkChoiceSpells.LimitedWish, CasterLevel = 13 }, 0));
        Assert.True(ForkChoiceSpells.LastWishId > before);
        s.W.Module.Locals.Ints[ForkSystems.Variable(ForkSystems.ChoiceSpells)] = ForkSystems.Prc;
        Assert.False(ForkNativeSpells.Handle(s.W, s.Pc, new SpellCastInfo { SpellId = ForkChoiceSpells.LimitedWish, CasterLevel = 13 }, 0));
    }

    /// <summary>700: an item's XP was paid when it was made.</summary>
    [DataFact]
    public void AWishFromAnItemCostsTheCasterNoXp()
    {
        using var s = new ForkManeuversTests.Scene(false);
        s.Pc.Player!.IsDM = false;
        CreatureRules.SetXP(s.W, s.Pc, CreatureRules.XPForLevel(s.W, s.Pc.TotalLevel) + 5000);
        int xp = s.Pc.Experience;
        var scroll = new SpellCastInfo { SpellId = ForkChoiceSpells.LimitedWish, CasterLevel = 13, CastItem = s.Make(1).Id };
        Assert.True(ForkNativeSpells.Handle(s.W, s.Pc, scroll, 0));
        Assert.True(ForkChoiceSpells.Answer(s.W, s.Pc, ForkChoiceSpells.LastWishId, -1, s.Pc, null, cancel: false));
        Assert.Equal(xp, s.Pc.Experience);
        Assert.True(ForkNativeSpells.Handle(s.W, s.Pc, new SpellCastInfo { SpellId = ForkChoiceSpells.LimitedWish, CasterLevel = 13 }, 0));
        Assert.True(ForkChoiceSpells.Answer(s.W, s.Pc, ForkChoiceSpells.LastWishId, -1, s.Pc, null, cancel: false));
        if (ForkPreCast.Pays(s.W, s.Pc)) Assert.Equal(xp - ForkChoiceSpells.WishXp, s.Pc.Experience);
    }

    [DataFact]
    public void AGrantedWishCannotBeAnsweredAgain()
    {
        using var s = new ForkManeuversTests.Scene(false);
        s.W.Module.Locals.Ints[ForkSystems.Variable(ForkSystems.Components)] = ForkSystems.Prc;   // no XP bill for the new character
        ForkChoiceSpells.Ask(s.W, s.Pc, -1, 13);
        int id = ForkChoiceSpells.LastWishId;
        Assert.True(ForkChoiceSpells.Answer(s.W, s.Pc, id, -1, s.Pc, null, cancel: false));
        Assert.False(ForkChoiceSpells.Answer(s.W, s.Pc, id, -1, null, null, cancel: true));
    }

    [DataFact]
    public void AStaleOrUnknownWishAnswerDoesNothing()
    {
        using var s = new ForkManeuversTests.Scene(false);
        ForkChoiceSpells.Ask(s.W, s.Pc, -1, 13);
        int id = ForkChoiceSpells.LastWishId;
        Assert.False(ForkChoiceSpells.Answer(s.W, s.Pc, id + 1, -1, s.Pc, null, cancel: false));
        Assert.False(ForkChoiceSpells.Answer(s.W, s.Pc, id, 999999, s.Pc, null, cancel: false));   // not on the list
        Assert.True(ForkChoiceSpells.Answer(s.W, s.Pc, id, -1, null, null, cancel: true));
        Assert.False(ForkChoiceSpells.Answer(s.W, s.Pc, id, -1, s.Pc, null, cancel: false));       // already answered
    }
}
