using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 426: a breath that grows with Hit Dice (fork_breath), vision by Hit Dice (fork_visionhd), immunities of a feat (fork_feat_immune), the flight a feat gives (fork_feat_gift).</summary>
public class ForkDragonAspectTests
{
    const int Heart = 9500, Mind = 9501, Wings = 9502, Wings2 = 9503;

    static void Extra(ForkManeuversTests.Scene s, string name, string text)
    {
        var source = new MemorySource(name);
        source.Set(ResKey.Of(name, ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n" + text.Replace("\n", "\r\n")));
        s.W.Resources.AddFirst(source);
        s.W.Resources.ClearCaches();
    }

    static void Levels(Creature c, int level)
    {
        if (c.Classes.Count == 0) c.Classes.Add(new CreatureClass { Class = 4, Level = level });
        else { c.Classes[0].Level = level; while (c.Classes.Count > 1) c.Classes.RemoveAt(1); }
    }

    const string BreathRows = "   Label Feat Race Sub MinHD Shape LenPerHD LenMin LenMax Width Dice DicePer PerHD DamageTypes Save DC Cooldown\n"
        + "0  Aspect 9500 **** **** 3 Line 5 5 100 5 1d8 1d8 3 Acid;Cold;Electrical;Fire Reflex 15 1d4\n";

    static ScriptedDice Dice(params int[] rolls) => new(1, rolls.Concat(Enumerable.Repeat(1, 60)).ToArray());

    [DataFact]
    public void ABreathLineGrowsWithHitDiceAndHitsEveryoneInItOnce()
    {
        using var s = ForkManeuversTests.Grapples();
        Extra(s, "fork_breath", BreathRows);
        s.Pc.Feats.Add(Heart);
        Levels(s.Pc, 12);                                                       // 60 feet, 1 + 4 dice
        Assert.Equal(60, s.Combat.BreathFeet(s.Pc, "Aspect"));
        Levels(s.Pc, 40);
        Assert.Equal(100, s.Combat.BreathFeet(s.Pc, "Aspect"));                  // the cap
        Levels(s.Pc, 12);
        s.Pc.Facing = 0;
        var inLine = s.Foe(10f, 0);
        var farOff = s.Foe(25f, 0);                                              // 82 feet away
        var aside = s.Foe(10f, 3f);                                              // outside the 5 feet width
        var behind = s.Foe(-5f, 0);
        s.Combat.Dice = Dice(1, 1, 1, 1, 1, 2);                                  // 5 dice of 1, then 1d4 of cooldown (2 rounds)
        Assert.Equal(1, s.Combat.Breath(s.Pc, "Aspect", inLine));
        Assert.Equal(495, inLine.CurrentHitPoints);                              // failed the save (a natural 1)
        Assert.Equal(500, farOff.CurrentHitPoints);
        Assert.Equal(500, aside.CurrentHitPoints);
        Assert.Equal(500, behind.CurrentHitPoints);
        Assert.Equal(CombatSystem.BreathCooling, s.Combat.Breath(s.Pc, "Aspect", inLine));
        for (int i = 0; i < 130; i++) s.F.Server.Tick(.1f);                      // more than 2 rounds
        s.Combat.Dice = Dice(1, 1, 1, 1, 1, 2, 20, 20);
        Assert.Equal(1, s.Combat.Breath(s.Pc, "Aspect", inLine));
        Assert.Equal(495 - 5 / 2, inLine.CurrentHitPoints);                       // a save halves
    }

    [DataFact]
    public void TheDamageTypeComesFromTheArgumentOrTheLocalAndMustBeListed()
    {
        using var s = ForkManeuversTests.Grapples();
        Extra(s, "fork_breath", BreathRows.Replace("1d4", "****"));
        s.Pc.Feats.Add(Heart);
        Levels(s.Pc, 6);
        var foe = s.Foe(4f, 0);
        s.Combat.Dice = Dice();
        Assert.Equal(CombatSystem.BreathBadType, s.Combat.Breath(s.Pc, "Aspect", foe, CombatK.DamageSonic));
        Assert.Equal(CombatSystem.BreathNoRow, s.Combat.Breath(s.Pc, "Nothing", foe));
        Assert.Equal(1, s.Combat.Breath(s.Pc, "Aspect", foe, CombatK.DamageCold));
        Assert.Equal(CombatSystem.BreathNotAllowed, s.Combat.Breath(foe, "Aspect", s.Pc));
        s.Pc.Locals.Ints[CombatSystem.BreathTypeLocal] = CombatK.DamageFire;
        Assert.Equal(1, s.Combat.Breath(s.Pc, "Aspect", foe));
        Levels(s.Pc, 2);
        Assert.Equal(CombatSystem.BreathTooFewHd, s.Combat.Breath(s.Pc, "Aspect", foe));
        s.Classic();
        Assert.Equal(CombatSystem.BreathClassic, s.Combat.Breath(s.Pc, "Aspect", foe));
    }

    [DataFact]
    public void UsingTheFeatBreathesTheWayTheCreatureFaces()
    {
        using var s = ForkManeuversTests.Grapples();
        Extra(s, "fork_breath", BreathRows);
        s.Pc.Feats.Add(Heart);
        Levels(s.Pc, 9);
        s.Pc.Facing = 0;
        var foe = s.Foe(6f, 0);
        s.Combat.Dice = Dice();
        Assert.True(ForkManeuvers.Use(s.W, s.Pc, Heart, GameObject.InvalidId));
        Assert.True(foe.CurrentHitPoints < 500);
        Assert.False(ForkManeuvers.Use(s.W, s.Pc, 9999, GameObject.InvalidId));
    }

    const string VisionRows = "   Feat MinHD DarkVision LowLightMult BlindSense\n"
        + "0  9501 1 30 **** ****\n1  9501 6 60 **** ****\n2  9501 9 90 3 ****\n3  9501 12 120 4 ****\n4  9501 15 120 4 30\n";

    [DataFact]
    public void VisionGrowsInStagesWithHitDice()
    {
        using var s = ForkManeuversTests.Grapples();
        Extra(s, "fork_visionhd", VisionRows);
        var w = s.W; var pc = s.Pc;
        Assert.Equal((0, 0, 0), ForkSenses.Stage(w, pc));
        pc.Feats.Add(Mind);
        Levels(pc, 5);
        Assert.Equal((30, 0, 0), ForkSenses.Stage(w, pc));
        Assert.Equal(30, CreatureRules.DarkvisionFeetOf(w, pc));
        Assert.Equal(NightSight.Dark, CreatureRules.NightSightOf(w, pc));
        Assert.Equal(0, ForkSenses.PinpointFeet(w, pc));
        Levels(pc, 6);
        Assert.Equal(60, CreatureRules.DarkvisionFeetOf(w, pc));
        Levels(pc, 9);
        Assert.Equal(90, CreatureRules.DarkvisionFeetOf(w, pc));
        Assert.Equal(3, CreatureRules.LowLightScale(w, pc));
        Levels(pc, 12);
        Assert.Equal(120, CreatureRules.DarkvisionFeetOf(w, pc));
        Assert.Equal(4, CreatureRules.LowLightScale(w, pc));
        Assert.Equal(0, ForkSenses.PinpointFeet(w, pc));
        Levels(pc, 15);
        Assert.Equal(30, ForkSenses.PinpointFeet(w, pc));
        Assert.True(ForkSenses.LowLight(w, pc));
        s.Classic();
        Assert.Equal((0, 0, 0), ForkSenses.Stage(w, pc));
        Assert.Equal(0, ForkSenses.PinpointFeet(w, pc));
    }

    [DataFact]
    public void AFeatCanGiveAnImmunityFromAHitDieOn()
    {
        using var s = ForkManeuversTests.Grapples();
        Extra(s, "fork_feat_immune", "   Feat Immunity MinHD\n0  9501 PARALYSIS ****\n1  9501 SLEEP 5\n");
        var w = s.W; var pc = s.Pc;
        Levels(pc, 3);
        Assert.False(CreatureRules.IsImmune(w, pc, NwRules.ImmunityParalysis, null));
        pc.Feats.Add(Mind);
        Assert.True(CreatureRules.IsImmune(w, pc, NwRules.ImmunityParalysis, null));
        Assert.False(CreatureRules.IsImmune(w, pc, NwRules.ImmunitySleep, null));    // not before 5 Hit Dice
        Assert.False(CreatureRules.IsImmune(w, pc, NwRules.ImmunityPoison, null));
        Levels(pc, 5);
        Assert.True(CreatureRules.IsImmune(w, pc, NwRules.ImmunitySleep, null));
        s.Classic();
        Assert.False(CreatureRules.IsImmune(w, pc, NwRules.ImmunityParalysis, null));
    }

    [DataFact]
    public void AWingFeatGivesFlightGlideAndTheHitDiceThatTireOrFreeIt()
    {
        using var s = ForkManeuversTests.Grapples();
        Extra(s, "fork_feat_gift", "   Feat Land Fly Swim Climb DR GrantFly GrantFlyMan GrantGlide GrantFlyHD GrantFlyFreeHD\n"
            + "0  9502 **** **** **** **** **** 30 3 20 6 12\n1  9503 **** **** **** **** **** **** **** **** 8 14\n");
        var w = s.W; var pc = s.Pc;
        Levels(pc, 5);
        pc.Feats.Add(Wings);
        ForkFeatGifts.Sync(w, pc);
        var ints = pc.Locals.Ints;
        Assert.Equal((30, 3, 20, 6, 12), (ints["OW_FLY_SPEED"], ints["OW_FLY_MAN"], ints["OW_GLIDE"], ints["OW_FLY_HD"], ints["OW_FLY_FREE_HD"]));
        Assert.True(ForkFlight.Tires(pc));
        Assert.True(ForkFlight.SafeRounds(pc) >= 1);
        Levels(pc, 12);
        Assert.False(ForkFlight.Tires(pc));                                       // 12 Hit Dice: no fatigue
        pc.Feats.Add(Wings2);
        ForkFeatGifts.Sync(w, pc);
        Assert.Equal((6, 12), (ints["OW_FLY_HD"], ints["OW_FLY_FREE_HD"]));       // the smaller numbers win
        pc.Feats.Remove(Wings);
        ForkFeatGifts.Sync(w, pc);
        Assert.Equal((8, 14), (ints["OW_FLY_HD"], ints["OW_FLY_FREE_HD"]));
        Assert.False(ints.ContainsKey("OW_FLY_SPEED") && ints["OW_FLY_SPEED"] > 0);
        pc.Feats.Remove(Wings2);
        ForkFeatGifts.Sync(w, pc);
        Assert.False(ints.ContainsKey("OW_FLY_HD") || ints.ContainsKey("OW_GLIDE") || ints.ContainsKey("OW_FLY_FREE_HD"));
    }

    [DataFact]
    public void ABreathWithoutATargetGoesTheWayTheCreatureFacesAtAnyHeading()
    {
        using var s = ForkManeuversTests.Grapples();
        Extra(s, "fork_breath", BreathRows);
        s.Pc.Feats.Add(Heart);
        Levels(s.Pc, 12);
        s.Pc.Facing = MathF.PI / 2;                                              // radians: north
        var north = s.Foe(0f, 10f);
        var east = s.Foe(10f, 0f);
        s.Combat.Dice = Dice(1, 1, 1, 1, 1, 1);
        Assert.Equal(1, s.Combat.Breath(s.Pc, "Aspect"));
        Assert.True(north.CurrentHitPoints < 500);
        Assert.Equal(500, east.CurrentHitPoints);
    }
}
