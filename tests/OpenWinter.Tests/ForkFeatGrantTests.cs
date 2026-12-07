using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 380: fork_feat_grant, the speed/regen columns of fork_feat_gift, fork_sneak, fork_feat_ward and fork_rage.</summary>
public class ForkFeatGrantTests
{
    const int GrantFeat = 39021, GiftFeat = 39022, SneakFeat = 39023, WardFeat = 39024, RageFeat = 39025;

    static (ModuleTransitionTests.Fixture F, World W, Creature Pc) Setup()
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Kobold");
        var w = f.Server.World; w.EnableScripts();
        var src = new OpenWinter.Game.Persistence.MemorySource("feat380");
        void Table(string name, string text) => src.Set(OpenWinter.Aurora.Resources.ResKey.Of(name, OpenWinter.Aurora.Resources.ResType.TwoDA),
            System.Text.Encoding.UTF8.GetBytes("2DA V2.0\n\n" + text));
        Table("fork_feat_grant", $"  Feat Item Type Amount Cond\n0 {GrantFeat} AC deflection 2 ****\n1 {GrantFeat} Initiative untyped 4 ****\n2 {GrantFeat} Will morale 3 Wield:999\n");
        Table("fork_feat_gift", $"  Feat GrantFly GrantClimb Regen\n0 {GiftFeat} 30 20 2\n");
        Table("fork_sneak", $"  Feat DiceDiv Energy Immune\n0 {SneakFeat} 2 Positive 11,12\n");
        Table("fork_feat_ward", $"  Feat Kind Percent\n0 {WardFeat} SNEAK 100\n1 {WardFeat} CRIT 100\n");
        Table("fork_rage", $"  Feat Str Con Will AC Fatigue Duration Trigger\n0 {RageFeat} 4 2 1 -2 3 2 ****\n1 39026 7 0 0 0 0 0 Feat:99999\n");
        w.Resources.AddFirst(src); w.Resources.ClearCaches();
        return (f, w, session.Creature!);
    }

    [DataFact]
    public void AGrantTableGivesBonusesWhileTheFeatIsHeldAndTheWieldConditionHolds()
    {
        var (f, w, pc) = Setup(); using var fx = f;
        Assert.Equal(0, ForkBonuses.ToArmorClass(w, pc));
        pc.Feats.Add(GrantFeat);
        Assert.Equal(2, ForkBonuses.ToArmorClass(w, pc));
        Assert.Equal(4, ForkBonuses.ToInitiative(w, pc));
        Assert.Equal(0, ForkBonuses.ToSave(w, pc, 3));   // Will +3 needs a weapon of base item 999 in the main hand
        pc.Feats.Remove(GrantFeat);
        Assert.Equal(0, ForkBonuses.ToArmorClass(w, pc));
    }

    [DataFact]
    public void AHitPointConditionHoldsOnlyBelowThatManyForEachClassLevel()
    {
        var (f, w, pc) = Setup(); using var fx = f;
        int cls = pc.Classes[0].Class, levels = CreatureRules.ClassLevel(pc, cls);
        pc.CurrentHitPoints = 5 * levels;
        Assert.False(ForkBonuses.Holds(w, pc, $"HPBelow:{cls}:5"));
        pc.CurrentHitPoints = 5 * levels - 1;
        Assert.True(ForkBonuses.Holds(w, pc, $"HPBelow:{cls}:5"));
        Assert.False(ForkBonuses.Holds(w, pc, "HPBelow:250:5"));   // no level of that class
    }

    [DataFact]
    public void ATerrainConditionHoldsOnThatLandOnly()
    {
        var (f, w, pc) = Setup(); using var fx = f;
        Assert.False(ForkBonuses.Holds(w, pc, "Terrain:Forest"));
        pc.Area!.Locals.Strings["OW_TERRAIN"] = "Forest";
        Assert.True(ForkBonuses.Holds(w, pc, "Terrain:Forest"));
        Assert.False(ForkBonuses.Holds(w, pc, "Terrain:Frozen"));
    }

    [DataFact]
    public void AStackingFeatAddsToClassSourcesByTheFeatsCounted()
    {
        var (f, w, pc) = Setup(); using var fx = f;
        var src = new OpenWinter.Game.Persistence.MemorySource("stack637");
        src.Set(OpenWinter.Aurora.Resources.ResKey.Of("fork_feat_stack", OpenWinter.Aurora.Resources.ResType.TwoDA), System.Text.Encoding.UTF8.GetBytes(
            "2DA V2.0\n\n  Feat Kind Type Bypass Base PerFeat CountPrereq\n0 39031 Resist Fire **** 0 3 99999\n1 39031 Resist Acid **** 6 0 99999\n"));
        w.Resources.AddFirst(src); w.Resources.ClearCaches();
        pc.Feats.Add(39031);
        Assert.Equal(0, ForkFeatStack.Resistance(w, pc, 256));                              // fire: no feat counted
        Assert.Equal(6, ForkFeatStack.Resistance(w, pc, 16));                               // acid
        var warlock = new Effect { Type = EffectConstants.Of(w)["EFFECT_TYPE_DAMAGE_RESISTANCE"], Tag = "x " + ForkFeatStack.ClassSourceTag };
        warlock.Ints[0] = 16; warlock.Ints[1] = 5;
        pc.Effects.Add(warlock);
        Assert.Equal(11, ForkFeatStack.Resistance(w, pc, 16));                              // adds to the class's
        warlock.Tag = "spell";
        Assert.Equal(6, ForkFeatStack.Resistance(w, pc, 16));                               // not to a spell's
    }

    [DataFact]
    public void ACasterAlignRowCountsOnlyAgainstSourcesOfThatAlignment()
    {
        var (f, w, pc) = Setup(); using var fx = f;
        var src = new OpenWinter.Game.Persistence.MemorySource("align637");
        src.Set(OpenWinter.Aurora.Resources.ResKey.Of("fork_feat_save", OpenWinter.Aurora.Resources.ResType.TwoDA), System.Text.Encoding.UTF8.GetBytes(
            string.Join("\n", "2DA V2.0", "", "  Feat SaveType Bonus Pnp CasterAlign", "0 39032 **** 1 1 Good", "")));
        w.Resources.AddFirst(src); w.Resources.ClearCaches();
        pc.Feats.Add(39032);
        pc.GoodEvil = 100;
        Assert.Equal(1, CreatureRules.FeatSaveVersus(w, pc, pc));
        Assert.Equal(0, CreatureRules.FeatSaveBonus(w, pc, 3));                              // not a bonus against a kind of save
        pc.GoodEvil = 0;
        Assert.Equal(0, CreatureRules.FeatSaveVersus(w, pc, pc));
        Assert.Equal(0, CreatureRules.FeatSaveVersus(w, pc, null));
    }

    [DataFact]
    public void ACreatureBelongsToTheOrganisationsItsStringNames()
    {
        var (f, w, pc) = Setup(); using var fx = f;
        Assert.False(ForkOrganizations.Belongs(w, pc, "Zhent"));
        pc.Locals.Strings[ForkOrganizations.Local] = "Harpers; Zhent";
        Assert.True(ForkOrganizations.Belongs(w, pc, "zhent"));
        Assert.False(ForkOrganizations.Belongs(w, pc, "Red"));
    }

    [DataFact]
    public void AGiftGivesFlyAndClimbSpeedAndRegenerationAndTakesThemBackWithTheFeat()
    {
        var (f, w, pc) = Setup(); using var fx = f;
        pc.Feats.Add(GiftFeat);
        ForkFeatGifts.Sync(w, pc);
        Assert.Equal(30, pc.Locals.Ints.GetValueOrDefault("OW_FLY_SPEED"));
        Assert.Equal(20, pc.Locals.Ints.GetValueOrDefault(CreatureRules.ClimbSpeedLocal));
        Assert.Contains(pc.Effects, e => e.Tag == ForkFeatGifts.RegenTag && e.Ints[0] == 2);
        pc.Feats.Remove(GiftFeat);
        ForkFeatGifts.Sync(w, pc);
        Assert.Equal(0, pc.Locals.Ints.GetValueOrDefault("OW_FLY_SPEED"));
        Assert.DoesNotContain(pc.Effects, e => e.Tag == ForkFeatGifts.RegenTag);
    }

    [DataFact]
    public void ASneakFeatDividesTheDiceAndNamesAnEnergyAndSetsRacialImmunityAside()
    {
        var (f, w, pc) = Setup(); using var fx = f;
        Assert.Equal(6, ForkSneak.Dice(w, pc, 6));
        pc.Feats.Add(SneakFeat);
        Assert.Equal(3, ForkSneak.Dice(w, pc, 6));
        Assert.Equal(1, ForkSneak.Dice(w, pc, 1));
        var (div, type, immune) = ForkSneak.Of(w, pc);
        Assert.Equal((2, CombatK.DamagePositive), (div, type));
        Assert.Contains(11, immune!);
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.Equal(6, ForkSneak.Dice(w, pc, 6));
    }

    [DataFact]
    public void ASneakRowWithVsOnlyChangesTheBlowAgainstThoseRacesAndPerFixesTheDie()
    {
        var (f, w, pc) = Setup(); using var fx = f;
        var src = new OpenWinter.Game.Persistence.MemorySource("sneak450");
        src.Set(OpenWinter.Aurora.Resources.ResKey.Of("fork_sneak", OpenWinter.Aurora.Resources.ResType.TwoDA), System.Text.Encoding.UTF8.GetBytes(string.Join("\n", "2DA V2.0", "",
            "  Feat DiceDiv Energy Immune Vs Per Ranged Melee",
            $"0 {SneakFeat} 2 Positive 24 24 2 **** ****",
            $"1 39030 1 **** **** **** **** 1 -1", "")));
        w.Resources.AddFirst(src); w.Resources.ClearCaches();
        var undead = w.Creatures.FromBlueprint("nw_goblina")!; undead.Race = 24;
        var living = w.Creatures.FromBlueprint("nw_goblina")!; living.Race = 6;
        pc.Feats.Add(SneakFeat);
        Assert.Equal(3, ForkSneak.Dice(w, pc, 6, undead));                       // against the undead: half the dice
        Assert.Equal(6, ForkSneak.Dice(w, pc, 6, living));                       // against the living: as before
        Assert.Equal(CombatK.DamagePositive, ForkSneak.Of(w, pc, undead).Type);
        Assert.Equal(0, ForkSneak.Of(w, pc, living).Type);
        Assert.Equal(2, ForkSneak.PerDie(w, pc, undead));                        // two points a die
        Assert.Equal(0, ForkSneak.PerDie(w, pc, living));
        Assert.Contains(24, ForkSneak.Of(w, pc, living).Immune!);                // the immunity row is a race list by itself
        pc.Feats.Add(39030);
        Assert.Equal(7, ForkSneak.Dice(w, pc, 6, living, ranged: true));         // a ranged die more, none less in melee
        Assert.Equal(5, ForkSneak.Dice(w, pc, 6, living, ranged: false));
        Assert.Equal(1, ForkSneak.Dice(w, pc, 1, living, ranged: false));       // never below one
        src.Set(OpenWinter.Aurora.Resources.ResKey.Of("fork_sneak", OpenWinter.Aurora.Resources.ResType.TwoDA), System.Text.Encoding.UTF8.GetBytes(string.Join("\n", "2DA V2.0", "",
            "  Feat DiceDiv Energy Immune Vs Per Ranged Melee Self", $"0 {SneakFeat} 2 **** **** **** **** **** **** NotEvil", "")));
        w.Resources.ClearCaches();
        pc.GoodEvil = 80; Assert.Equal(3, ForkSneak.Dice(w, pc, 6, living));      // a creature that is not evil keeps the row
        pc.GoodEvil = 10; Assert.Equal((NwRules.AlignEvil, true), (CreatureRules.GoodEvil(pc.GoodEvil), OpenWinter.Game.Combat.CombatSystem.OfAlignment(pc, NwRules.AlignEvil))); Assert.Equal(6, ForkSneak.Dice(w, pc, 6, living));      // an evil one loses it
    }

    [DataFact]
    public void AWardFeatIgnoresSneakAndCriticalHitsAtItsPercent()
    {
        var (f, w, pc) = Setup(); using var fx = f;
        Assert.Equal(0, ForkSneak.Ward(w, pc, "SNEAK"));
        pc.Feats.Add(WardFeat);
        Assert.Equal(100, ForkSneak.Ward(w, pc, "sneak"));
        Assert.Equal(100, ForkSneak.Ward(w, pc, "CRIT"));
    }

    [DataFact]
    public void ARageRowAddsItsBonusesOnlyWhileRaging()
    {
        var (f, w, pc) = Setup(); using var fx = f;
        pc.Feats.Add(RageFeat);
        Assert.Equal(0, ForkBonuses.ToArmorClass(w, pc));
        Assert.Equal(0, ForkBonuses.ToSave(w, pc, 3));
        var rage = new Effect { Type = NwRules.EffectAcIncrease, SpellId = CreatureRules.BarbarianRageSpell, DurationType = 1, ExpiresAt = 100 };
        pc.Effects.Add(rage);
        Assert.Equal(-2, ForkBonuses.ToArmorClass(w, pc));
        Assert.Equal(1, ForkBonuses.ToSave(w, pc, 3));
        pc.Feats.Add(39026);                         // its row's Trigger (a feat nobody has) is not met: nothing from it
        Assert.Equal(4, ForkBonuses.ToAbility(w, pc, 0));
        Assert.Equal(2, ForkBonuses.ToAbility(w, pc, 2));
        ForkRage.Sync(w, pc);
        ForkRage.Sync(w, pc);                       // only once per rage
        Assert.Equal(112, rage.ExpiresAt);          // Duration 2: two rounds more
        pc.Effects.Remove(rage);
        ForkRage.Sync(w, pc);
        Assert.False(pc.Locals.Ints.ContainsKey(ForkRage.ExtendedLocal));
        Assert.Equal(2, pc.Effects.Count(e => e.Tag == ForkRage.FatigueTag));   // Fatigue 3: Str and Dex -2 for three rounds
        Assert.Equal(0, ForkBonuses.ToArmorClass(w, pc));
    }
}
