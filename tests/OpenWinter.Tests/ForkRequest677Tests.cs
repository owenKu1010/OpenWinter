using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Players;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 677: a veiled object, and who sees through it.</summary>
public class ForkRequest677Tests
{
    [DataFact]
    public void AVeiledThingLooksElseUntilItIsTakenOffAndOneWhoSeesThroughIsHurt()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Doubter").Item1.Creature!;
        var w = f.Server.World;
        if (!w.System<OpenWinter.Game.Skills.SkillSystem>().PnpRules) return;
        var chest = new Placeable { Appearance = 1, Name = new LocString("Chest"), CurrentHitPoints = 10, HitPoints = 10 };
        w.Register(chest);
        Assert.True(ForkVeil.Apply(w, chest, null, 5, "Barrel", 30, 7, 5, 0));
        Assert.Equal(5, chest.Appearance);
        Assert.Equal("Barrel", chest.DisplayName(w.Resources.Talk));
        int hp = pc.CurrentHitPoints;
        Assert.False(ForkVeil.Interact(w, pc, chest, _ => 0));     // a natural 1 fails
        Assert.False(ForkVeil.Interact(w, pc, chest, _ => 19));    // one try only
        Assert.Equal(hp, pc.CurrentHitPoints);
        Assert.True(ForkVeil.Apply(w, chest, null, 5, "Barrel", 30, 7, 1, 0));   // a new veil, a new try
        Assert.True(ForkVeil.Interact(w, pc, chest, n => n - 1));   // a natural 20, and 6 on the die
        Assert.True(ForkVeil.SawThrough(pc, chest));
        Assert.True(pc.CurrentHitPoints < hp);
        Assert.Contains("Chest", ForkVeil.Note(pc, chest));
        Assert.True(ForkVeil.Remove(w, chest));
        Assert.Equal(1, chest.Appearance);
        Assert.Equal("Chest", chest.DisplayName(w.Resources.Talk));
        Assert.Empty(chest.Effects);
    }

    [DataFact]
    public void ASeveredHandIsASmallCreatureAndGivesTheHitPointsBackWhenItReturns()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Warlock").Item1.Creature!;
        var w = f.Server.World;
        if (!w.System<OpenWinter.Game.Skills.SkillSystem>().PnpRules) return;
        int before = CreatureRules.MaxHitPoints(w, pc);
        var hand = ForkSeveredPart.Sever(w, pc, ForkSeveredPart.Hand, 7);
        Assert.NotNull(hand);
        Assert.Equal(5, hand!.MaxHitPoints);
        Assert.Equal(20, CreatureRules.ArmorClass(w, hand).Total);
        Assert.Equal(Math.Max(1, before - 5), CreatureRules.MaxHitPoints(w, pc));
        Assert.Null(ForkSeveredPart.Sever(w, pc, ForkSeveredPart.Hand, 7));   // only the one
        Assert.True(ForkSeveredPart.Control(w, pc, ForkSeveredPart.Hand));
        Assert.True(hand.HasPlayer);
        Assert.True(ForkSeveredPart.Rejoin(w, pc, hand));
        Assert.True(pc.HasPlayer);
        Assert.Null(ForkSeveredPart.PartOf(w, pc, ForkSeveredPart.Hand));
        Assert.Equal(before, CreatureRules.MaxHitPoints(w, pc));
    }
}
