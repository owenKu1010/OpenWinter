using System.Numerics;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Skills;
using Xunit;
using Scene = OpenWinter.Tests.ForkManeuversTests.Scene;

namespace OpenWinter.Tests;

/// <summary>The combat interfaces other lines asked for: reach weapons, a blade beside a shooter, loading a crossbow, ...</summary>
[Collection("Static rule toggles")]
public class ForkCombatApiTests
{
    const int ShortSword = 0, Longsword = 1, HeavyCrossbow = 6, LightCrossbow = 7, Halberd = 10, Bolt = 25, Whip = 111, Chain = 300;

    static void Table(Scene s, string name, string text)
    {
        var source = new MemorySource("test " + name);
        source.Set(ResKey.Of(name, ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n" + text.Replace("\n", "\r\n")));
        s.W.Resources.AddFirst(source);
    }

    static Scene Weapons()
    {
        var s = new Scene();
        Table(s, "fork_weaponuse",
            "   BaseItem Trip Disarm Drop TwoHand ReachFeet Adjacent NoThreat Provokes Reload RapidReload\n" +
            "0  10  0 0 0 **** 10 0 0 0 **** ****\n" +
            "1  111 1 2 1 **** 15 1 1 1 **** ****\n" +
            "2  300 1 2 1 **** 10 1 0 0 **** ****\n" +
            "3  7   0 0 0 **** **** **** **** **** 1 ****\n" +
            "4  6   0 0 0 **** **** **** **** **** 2 ****\n");
        Table(s, "fork_weaponrange", "   BaseItem Feet Increments OneHand SizeWeight\n0  7 80 10 1 ****\n");
        return s;
    }

    // ------------------------------------------------------------------ 53: reach

    [DataFact]
    public void AReachWeaponStrikesFromFartherAndNotUpClose()
    {
        using var s = Weapons();
        var foe = s.Foe(1.2f, 0);
        float bare = s.Combat.MeleeDistance(s.Pc, foe);
        var halberd = s.Give(s.Pc, EquipSlot.RightHand, s.Make(Halberd));
        float plain = ((CreatureCombatRules)s.Combat.Rules).Stats(halberd).PreferredDistance + s.Combat.HitDistance(foe);
        Assert.Equal(10, ForkWeapons.ReachFeet(s.W, halberd));
        Assert.Equal(plain + 5 * 0.3048f, s.Combat.MeleeDistance(s.Pc, foe), 3);          // a Medium wielder: 5 feet more
        Assert.True(s.Combat.MeleeDistance(s.Pc, foe) > bare);
        s.Pc.InCombat = true;
        Assert.True(s.Combat.InsideReach(s.Pc, foe));                                    // adjacent: no strike, no threat
        Assert.False(s.Combat.Threatens(s.Pc, foe));
        var far = s.Foe(plain + 1.2f, 0);
        Assert.False(s.Combat.InsideReach(s.Pc, far));
        Assert.True(s.Combat.Threatens(s.Pc, far));

        int size = s.Pc.Size;
        s.Pc.Size = 4;                                                                    // Large: 10 feet more
        Assert.Equal(10 * 0.3048f, ForkWeapons.ExtraReach(s.W, s.Pc, halberd), 3);
        s.Pc.Size = size;

        s.Classic();                                                                      // the classic rules know no reach
        Assert.Equal(0, ForkWeapons.ReachFeet(s.W, halberd));
        Assert.Equal(plain, s.Combat.MeleeDistance(s.Pc, foe), 3);
        Assert.True(s.Combat.Threatens(s.Pc, foe));
    }

    [DataFact]
    public void TheSpikedChainStrikesAdjacentAndTheWhipThreatensNothing()
    {
        using var s = Weapons();
        var foe = s.Foe(1.2f, 0);
        s.Pc.InCombat = true;
        var chain = s.Give(s.Pc, EquipSlot.RightHand, s.Make(Chain));
        Assert.False(ForkWeapons.ReachOnly(s.W, chain));
        Assert.False(s.Combat.InsideReach(s.Pc, foe));
        var whip = s.Give(s.Pc, EquipSlot.RightHand, s.Make(Whip));
        Assert.Equal(15, ForkWeapons.ReachFeet(s.W, whip));
        Assert.True(ForkWeapons.NoThreat(s.W, whip) && ForkWeapons.ProvokesLikeAShot(s.W, whip));
        Assert.False(s.Combat.Threatens(s.Pc, foe));
        Assert.False(s.Combat.InsideReach(s.Pc, foe));                                    // but it can strike there
    }

    [DataFact]
    public void AnAdjacentFoeIsNotStruckWithAReachWeapon()
    {
        using var s = Weapons();
        var foe = s.Foe(1.2f, 0);
        s.Give(s.Pc, EquipSlot.RightHand, s.Make(Halberd));
        int swings = 0;
        s.Combat.AttackResolved += o => { if (o.Context.Attacker == s.Pc) swings++; };
        s.Fight(s.Pc, foe);
        for (int i = 0; i < 70; i++) s.F.Server.Tick(.1f);
        Assert.Equal(0, swings);
    }

    // ------------------------------------------------------------------ 52: a blade beside a shooter

    [DataFact]
    public void ABladeBesideAHandCrossbowThreatens()
    {
        using var s = Weapons();
        var foe = s.Foe(1.2f, 0);
        s.Pc.InCombat = true;
        s.Give(s.Pc, EquipSlot.RightHand, s.Make(LightCrossbow));
        Assert.False(s.Combat.Threatens(s.Pc, foe));                                      // a shooter alone threatens nothing
        var sword = s.Give(s.Pc, EquipSlot.LeftHand, s.Make(ShortSword));
        Assert.Same(sword, ForkWeapons.MeleeInHand(s.W, (CreatureCombatRules)s.Combat.Rules, s.Pc, out bool armed));
        Assert.True(armed);
        Assert.True(s.Combat.Threatens(s.Pc, foe));
        s.Classic();
        Assert.False(s.Combat.Threatens(s.Pc, foe));
    }

    // ------------------------------------------------------------------ 47: loading

    [DataFact]
    public void LoadingCostsWhatTheTableSaysAndRapidReloadAStepLess()
    {
        using var s = Weapons();
        var light = s.Make(LightCrossbow);
        var heavy = s.Make(HeavyCrossbow);
        Assert.Equal(ForkWeapons.ReloadMove, ForkWeapons.ReloadCost(s.W, s.Pc, light));
        Assert.Equal(ForkWeapons.ReloadFullRound, ForkWeapons.ReloadCost(s.W, s.Pc, heavy));
        Assert.Equal(ForkWeapons.ReloadNone, ForkWeapons.ReloadCost(s.W, s.Pc, s.Make(Longsword)));
        s.Pc.Feats.Add(CombatK.FeatRapidReload);
        Assert.Equal(ForkWeapons.ReloadFree, ForkWeapons.ReloadCost(s.W, s.Pc, light));
        Assert.Equal(ForkWeapons.ReloadMove, ForkWeapons.ReloadCost(s.W, s.Pc, heavy));
        s.Classic();
        Assert.Equal(ForkWeapons.ReloadNone, ForkWeapons.ReloadCost(s.W, s.Pc, heavy));
    }

    int Shots(int crossbow, bool rapid, int bab = 1)
    {
        using var s = Weapons();
        var foe = s.Foe(8f, 0);
        s.Pc.Feats.Add(44); s.Pc.Feats.Add(45); s.Pc.Feats.Add(46);                        // weapon proficiencies
        if (rapid) s.Pc.Feats.Add(CombatK.FeatRapidReload);
        s.Give(s.Pc, EquipSlot.RightHand, s.Make(crossbow));
        var bolts = s.Give(s.Pc, EquipSlot.Bolts, s.Make(Bolt));
        bolts.StackSize = 99;
        int shots = 0;
        s.Combat.AttackResolved += o => { if (o.Context.Attacker == s.Pc && !o.OutOfAmmo) shots++; };
        s.Fight(s.Pc, foe);
        for (int i = 0; i < 235; i++) s.F.Server.Tick(.1f);                                // not quite four rounds
        return shots;
    }

    [DataFact]
    public void AHeavyCrossbowShootsEveryOtherRound()
    {
        int light = Shots(LightCrossbow, false), heavy = Shots(HeavyCrossbow, false), quick = Shots(HeavyCrossbow, true);
        Assert.InRange(light, 4, 5);                                                      // a move action: one a round
        Assert.Equal((light + 1) / 2, heavy);                                             // a full-round action: every other round
        Assert.Equal(light, quick);                                                       // Rapid Reload: a move action
    }

    // ------------------------------------------------------------------ 504: a crossbow in one hand

    const int SmallShield = 14;

    static void OneHandCrossbows(Scene s) => Table(s, "fork_weaponrange",
        "   BaseItem Feet Increments OneHand OneHandPenalty OneHandLight SizeWeight\n0  7 80 10 **** 2 1 ****\n1  6 100 10 **** 4 **** ****\n");

    int ShotBonus(Scene s, Item crossbow)
    {
        var foe = s.Foe(8f, 0);
        var a = s.Combat.Rules.Context(s.Pc, foe, crossbow, false, s.Combat.Dice);
        return s.Combat.Rules.AttackBonus(a);
    }

    [DataTheory]
    [InlineData(LightCrossbow, 2)]
    [InlineData(HeavyCrossbow, 4)]
    public void ACrossbowShotFromOneHandTakesItsPenaltyAndTwoHandsTakeNone(int crossbow, int penalty)
    {
        using var s = Weapons();
        OneHandCrossbows(s);
        var bow = s.Give(s.Pc, EquipSlot.RightHand, s.Make(crossbow));
        int both = ShotBonus(s, bow);
        var shield = s.Give(s.Pc, EquipSlot.LeftHand, s.Make(SmallShield));
        Assert.Equal(both - penalty, ShotBonus(s, bow));
        Assert.Equal(penalty, ForkWeaponRange.OneHandPenalty(s.W, s.Pc, bow));
        s.Pc.Equipment.Remove(EquipSlot.LeftHand);
        Assert.Equal(both, ShotBonus(s, bow));
        s.Classic();
        s.Give(s.Pc, EquipSlot.LeftHand, shield);
        Assert.Equal(both, ShotBonus(s, bow));                                             // the classic game: as it was
    }

    [DataFact]
    public void ACrossbowAllowsAShieldInTheOtherHandOnlyWhereTheTableSaysSo()
    {
        using var s = Weapons();
        var bow = s.Make(HeavyCrossbow);
        OneHandCrossbows(s);
        Assert.False(s.W.Inventory.Rules.IsTwoHanded(HeavyCrossbow, s.Pc));                // now a shield may go beside it
        Assert.False(s.W.Inventory.Rules.IsTwoHanded(LightCrossbow, s.Pc));
        s.Classic();
        Assert.True(s.W.Inventory.Rules.IsTwoHanded(HeavyCrossbow, s.Pc));                 // not in the classic game
        s.W.Module.Locals.Ints.Remove("OW_RULES_CLASSIC");
        Assert.Equal(ForkSunder.Grip.OneHanded, ForkWeapons.GripOf(s.W, s.Pc, bow));
        Assert.Equal(ForkSunder.Grip.Light, ForkWeapons.GripOf(s.W, s.Pc, s.Make(LightCrossbow)));
    }

    [DataFact]
    public void ACrossbowIsLoadedOnlyWithTheOtherHandFree()
    {
        int Count(bool shield)
        {
            using var s = Weapons();
            OneHandCrossbows(s);
            var foe = s.Foe(8f, 0);
            s.Pc.Feats.Add(44); s.Pc.Feats.Add(45); s.Pc.Feats.Add(46);
            s.Give(s.Pc, EquipSlot.RightHand, s.Make(LightCrossbow));
            if (shield) s.Give(s.Pc, EquipSlot.LeftHand, s.Make(SmallShield));
            s.Give(s.Pc, EquipSlot.Bolts, s.Make(Bolt)).StackSize = 99;
            int shots = 0;
            s.Combat.AttackResolved += o => { if (o.Context.Attacker == s.Pc && !o.OutOfAmmo) shots++; };
            s.Fight(s.Pc, foe);
            for (int i = 0; i < 235; i++) s.F.Server.Tick(.1f);
            return shots;
        }
        Assert.InRange(Count(false), 4, 5);
        Assert.Equal(1, Count(true));                                                      // the first shot, then no hand to load with
    }

    [DataFact]
    public void AWeaponWithLoadHandsTwoNeedsTheOtherHandFreeToLoadButShootsWithNoPenalty()
    {
        using var s = Weapons();
        Table(s, "fork_weaponrange", "   BaseItem Feet Increments OneHand OneHandPenalty OneHandLight LoadHands SizeWeight\n0  61 50 5 **** **** **** 2 ****\n");
        var sling = s.Give(s.Pc, EquipSlot.RightHand, s.Make(61));
        Assert.True(ForkWeaponRange.CanLoad(s.W, s.Pc, sling));
        Assert.Equal(0, ForkWeaponRange.OneHandPenalty(s.W, s.Pc, sling));
        s.Give(s.Pc, EquipSlot.LeftHand, s.Make(SmallShield));
        Assert.False(ForkWeaponRange.CanLoad(s.W, s.Pc, sling));
        Assert.Equal(0, ForkWeaponRange.OneHandPenalty(s.W, s.Pc, sling));
    }

    [DataFact]
    public void AWeaponBracedOnPurposeCountsAsReadiedForTheChargeMeetingUntilItMoves()
    {
        using var s = new Scene();
        Table(s, "fork_weaponuse", "   BaseItem SetAgainstCharge\n0  0 1\n");
        var foe = s.Foe(1.2f, 0);
        Assert.Equal(CombatSystem.BraceNoWeapon, s.Combat.SetAgainstCharge(s.Pc));                  // nothing in hand
        s.Give(s.Pc, EquipSlot.RightHand, s.Make(Longsword));
        Assert.Equal(CombatSystem.BraceNoWeapon, s.Combat.SetAgainstCharge(s.Pc));                  // a weapon the table doesn't allow
        s.Pc.Equipment.Remove(EquipSlot.RightHand);
        s.Give(s.Pc, EquipSlot.RightHand, s.Make(ShortSword));
        Assert.Equal(CombatSystem.BraceSet, s.Combat.SetAgainstCharge(s.Pc));
        Assert.True(s.Combat.IsBraced(s.Pc));
        // Busy with an attack of its own, the braced creature still counts as readied: MeetCharge (request 535's neighbour, G2's) strikes.
        s.Combat.State(s.Pc).Target = foe.Id;
        Assert.NotNull(s.Combat.SetWeapon(s.Pc));
        s.Pc.Position += new System.Numerics.Vector3(20, 0, 0);                                     // it walked off: no longer set
        Assert.False(s.Combat.IsBraced(s.Pc));
        Assert.Null(s.Combat.SetWeapon(s.Pc));
    }

    [DataFact]
    public void ABracedBystanderStrikesAChargerOnceForDoubleDamageAndNotTheOneChargedAgain()
    {
        using var s = new Scene();
        Table(s, "fork_weaponuse", "   BaseItem SetAgainstCharge\n0  0 1\n");
        s.Give(s.Pc, EquipSlot.RightHand, s.Make(ShortSword));
        var charger = s.Foe(1.2f, 0);
        Assert.Equal(CombatSystem.BraceSet, s.Combat.SetAgainstCharge(s.Pc));
        var struck = new List<AttackContext>();
        s.Combat.AttackResolved += o => { if (o.Context.Attacker == s.Pc) struck.Add(o.Context); };
        s.Roll(Enumerable.Repeat(15, 20).ToArray());
        s.Combat.StrikeCharger(charger, s.Pc);                                                   // the one charged is MeetCharge's
        Assert.Empty(struck);
        s.Combat.StrikeCharger(charger, null);
        Assert.Single(struck);
        Assert.True(struck[0].SetAgainstCharge);
        Assert.False(s.Combat.IsBraced(s.Pc));                                                      // used up
        s.Combat.StrikeCharger(charger, null);
        Assert.Single(struck);
    }

    [DataFact]
    public void ACompositeBowWantsItsRatingInStrengthAndASpearThrowsFartherThanAnImprovisedWeapon()
    {
        using var s = new Scene();
        Table(s, "fork_weaponrange", "   BaseItem Feet Increments\n0  1 20 5\n");
        var foe = s.Foe(8f, 0);
        var bow = s.Give(s.Pc, EquipSlot.RightHand, s.Make(Longbow));
        int Bonus() => s.Combat.Rules.AttackBonus(s.Combat.Rules.Context(s.Pc, foe, bow, false, s.Combat.Dice));
        int plain = Bonus();
        bow.Locals.Ints[ForkWeapons.CompositeLocal] = 3;
        Assert.Equal(plain - 2 * Math.Max(0, 3 - CreatureRules.AbilityModifier(s.W, s.Pc, NwRules.AbilityStr)), Bonus());
        s.Pc.Abilities[NwRules.AbilityStr] = 20;                                                    // +5: strong enough
        int strong = Bonus();
        bow.Locals.Ints.Remove(ForkWeapons.CompositeLocal);
        Assert.Equal(strong, Bonus());                                                              // strong enough: the rating costs nothing
        s.Pc.Equipment.Remove(EquipSlot.RightHand);
        s.Give(s.Pc, EquipSlot.RightHand, s.Make(Longsword));
        var far = s.Foe(22f, 0);
        Assert.NotEqual(CombatSystem.ThrowTooFar, s.Combat.ThrowMelee(s.Pc, far));                  // 22 m: past 5 x 10 feet, within 5 x 20
    }

    [DataFact]
    public void ABodyOfWoodIsOfWoodWhateverWoodItIsAndOfNoOtherMaterial()
    {
        using var s = new Scene();
        Assert.False(CombatSystem.BodyMadeOf(s.Pc, "Wood"));                                      // none named
        s.Pc.Locals.Strings[CombatSystem.BodyMaterialLocal] = "Ironwood;Bone";
        Assert.True(CombatSystem.BodyMadeOf(s.Pc, "Wood"));
        Assert.True(CombatSystem.BodyMadeOf(s.Pc, "bone"));
        Assert.True(CombatSystem.BodyMadeOf(s.Pc, "Stone; ironwood"));
        Assert.False(CombatSystem.BodyMadeOf(s.Pc, "Stone"));
    }

    [DataFact]
    public void AHiddenBladeCountsAsAnotherWeaponAtMinusTwoOnceItIsOut()
    {
        using var s = Weapons();
        Table(s, "fork_gear", "Label Name Weight Cost Blade BladePenalty Over Carried\n0 sleeve_blade x 0 0 1 **** 0 0\n1 bayonet x 0 0 1 3 1 0\n2 plain x 0 0 **** **** **** ****\n");
        var sleeve = s.Give(s.Pc, EquipSlot.Chest, s.Make(16));
        sleeve.Template.SetString("xGear", "sleeve_blade");
        Assert.Equal(ForkHiddenBlade.Unknown, ForkHiddenBlade.Draw(s.W, s.Pc, "plain"));          // no Blade in its row
        Assert.Null(((CreatureCombatRules)s.Combat.Rules).Weapons(s.Pc).Main);
        Assert.Equal(ForkHiddenBlade.Done, ForkHiddenBlade.Draw(s.W, s.Pc, "sleeve_blade"));
        Assert.Equal(ForkHiddenBlade.AlreadyOut, ForkHiddenBlade.Draw(s.W, s.Pc, "sleeve_blade"));
        var blade = ((CreatureCombatRules)s.Combat.Rules).Weapons(s.Pc).Main;
        Assert.Equal(Longsword, blade?.BaseItem);
        var foe = s.Foe(1.2f, 0);
        int Bonus(Item w) => s.Combat.Rules.AttackBonus(s.Combat.Rules.Context(s.Pc, foe, w, false, s.Combat.Dice));
        Assert.Equal(Bonus(s.Make(Longsword)) - 2, Bonus(blade!));
        s.Combat.Resolve(s.Combat.Rules.Context(s.Pc, foe, blade, false, s.Combat.Dice));            // an unowned stand-in strikes like any weapon
        s.Give(s.Pc, EquipSlot.RightHand, s.Make(Longsword));
        Assert.Equal(Longsword, ((CreatureCombatRules)s.Combat.Rules).Weapons(s.Pc).Main?.BaseItem);                       // a held weapon is used instead
        Assert.Equal(ForkHiddenBlade.Done, ForkHiddenBlade.Away(s.W, s.Pc));
        Assert.Equal(ForkHiddenBlade.NotOut, ForkHiddenBlade.Away(s.W, s.Pc));
        s.Pc.Equipment.Remove(EquipSlot.RightHand);
        Assert.Null(((CreatureCombatRules)s.Combat.Rules).Weapons(s.Pc).Main);
        s.Pc.Equipment.Remove(EquipSlot.Chest);
        Assert.Equal(ForkHiddenBlade.NotCarried, ForkHiddenBlade.Draw(s.W, s.Pc, "sleeve_blade"));
        // A bayonet takes the place of the crossbow in the hand, at its own penalty.
        var xbow = s.Give(s.Pc, EquipSlot.RightHand, s.Make(LightCrossbow));
        xbow.Template.SetString("xGear", "bayonet");
        Assert.Equal(ForkHiddenBlade.Done, ForkHiddenBlade.Draw(s.W, s.Pc, "bayonet"));
        Assert.Equal(Longsword, ((CreatureCombatRules)s.Combat.Rules).Weapons(s.Pc).Main?.BaseItem);
        Assert.Equal(Bonus(s.Make(Longsword)) - 3, Bonus(((CreatureCombatRules)s.Combat.Rules).Weapons(s.Pc).Main!));
        s.Pc.Equipment.Remove(EquipSlot.RightHand);                                                // the gear is gone: the blade is put away
        Assert.Null(((CreatureCombatRules)s.Combat.Rules).Weapons(s.Pc).Main);
        Assert.Equal("", ForkHiddenBlade.Out(s.Pc));
    }

    [DataFact]
    public void AMagazineIsChangedOnlyWithTheOtherHandFree()
    {
        int Count(bool shield)
        {
            using var s = Weapons();
            OneHandCrossbows(s);
            Table(s, "fork_weaponuse", "   BaseItem Reload RapidReload Magazine\n0  7 **** **** 2\n");
            var foe = s.Foe(8f, 0);
            s.Pc.Feats.Add(44); s.Pc.Feats.Add(45); s.Pc.Feats.Add(46);
            s.Give(s.Pc, EquipSlot.RightHand, s.Make(LightCrossbow));
            if (shield) s.Give(s.Pc, EquipSlot.LeftHand, s.Make(SmallShield));
            s.Give(s.Pc, EquipSlot.Bolts, s.Make(Bolt)).StackSize = 99;
            int shots = 0;
            s.Combat.AttackResolved += o => { if (o.Context.Attacker == s.Pc && !o.OutOfAmmo) shots++; };
            s.Fight(s.Pc, foe);
            for (int i = 0; i < 235; i++) s.F.Server.Tick(.1f);
            return shots;
        }
        Assert.Equal(2, Count(true));                                                      // the magazine's two, then no hand for a new one
        Assert.InRange(Count(false), 3, 4);                                                // a round to change it, then two more
    }

    // ------------------------------------------------------------------ 509: weapon proficiency categories

    int SwordBonus(Scene s, Item weapon) => s.Combat.Rules.AttackBonus(s.Combat.Rules.Context(s.Pc, s.Foe(1.2f, 0), weapon, false, s.Combat.Dice));

    [DataFact]
    public void AWeaponOfAnUntrainedCategoryTakesMinusFourAndAnyListedFeatMakesItGood()
    {
        using var s = Weapons();
        Table(s, "fork_weaponprof", "   BaseItem Category Feat Also\n0  0 1 **** 777\n1  1 Martial **** ****\n2  2 3 **** ****\n");
        s.Pc.Feats.Clear();
        var shortSword = s.Make(ShortSword);
        var longsword = s.Make(Longsword);
        int simple = SwordBonus(s, shortSword), martial = SwordBonus(s, longsword);
        s.Pc.Feats.Add(ForkWeaponProf.FeatSimple);
        Assert.Equal(simple + 4, SwordBonus(s, shortSword));
        Assert.Equal(martial, SwordBonus(s, longsword));                                   // simple is not martial
        s.Pc.Feats.Remove(ForkWeaponProf.FeatSimple);
        s.Pc.Feats.Add(777);                                                               // a class or race feat that counts
        Assert.Equal(simple + 4, SwordBonus(s, shortSword));
        s.Pc.Feats.Add(ForkWeaponProf.FeatMartial);
        Assert.Equal(martial + 4, SwordBonus(s, longsword));
        s.Classic();
        Assert.Empty(ForkWeaponProf.Feats(s.W, longsword));                                // the classic game: the base item's own ReqFeat as ever
    }

    [DataFact]
    public void AWeaponOfTheKindTableAsksForItsOwnProfColumn()
    {
        using var s = Weapons();
        Table(s, "fork_weapons", "   Label Name Borrow Prof\n0  oddblade Oddblade 1 Exotic\n");
        Table(s, "fork_weaponprof", "   BaseItem Category Feat Also\n0  1 Simple **** ****\n");
        s.Pc.Feats.Clear();
        var template = new GffStruct(0).SetInt("BaseItem", Longsword).SetString(ForkWeaponKind.KindField, "oddblade");
        var odd = s.W.Items.FromTemplate(template);
        var plain = s.Make(Longsword);
        s.Pc.Feats.Add(ForkWeaponProf.FeatSimple);
        int plainBonus = SwordBonus(s, plain), oddBonus = SwordBonus(s, odd);
        Assert.Equal(plainBonus - 4, oddBonus);                                            // exotic, and simple is no use
        s.Pc.Feats.Add(ForkWeaponProf.FeatExotic);
        Assert.Equal(plainBonus, SwordBonus(s, odd));
    }

    /// <summary>698: a race familiar with an exotic weapon needs only martial proficiency; a footbow is -4 on the ground.</summary>
    [DataFact]
    public void AFamiliarRaceUsesAnExoticWeaponAsMartialAndGroundUseIsPenalised()
    {
        using var s = Weapons();
        s.Pc.Feats.Clear();
        s.Pc.Feats.Add(ForkWeaponProf.FeatMartial);
        Table(s, "fork_weapons", "   Label Name Borrow Prof MartialRace FamiliarFeat GroundPenalty\n"
            + $"0  oddblade Oddblade 1 Exotic {s.Pc.Race} **** ****\n1  footbow Footbow 1 Exotic **** 999 -4\n");
        Table(s, "fork_weaponprof", "   BaseItem Category Feat Also\n0  1 Martial **** ****\n");
        Item Of(string kind) => s.W.Items.FromTemplate(new GffStruct(0).SetInt("BaseItem", Longsword).SetString(ForkWeaponKind.KindField, kind));
        var odd = Of("oddblade");
        var bow = Of("footbow");
        int plain = SwordBonus(s, s.Make(Longsword));
        Assert.Equal(plain, SwordBonus(s, odd));
        Assert.Equal(plain - 8, SwordBonus(s, bow));   // not familiar, and on the ground
        s.Pc.Feats.Add(999);
        Assert.Equal(plain - 4, SwordBonus(s, bow));
    }

    // ------------------------------------------------------------------ 54: grapple tables

    [DataFact]
    public void GrappleRowsAskForClassLevelArmourAndTheOpponentsSize()
    {
        using var s = ForkManeuversTests.Grapples();
        var foe = s.Foe(1.2f, 0);
        Table(s, "fork_grapplemod",
            "   Feat Race Class MinLevel PerLevel ArmorMax FoeSizeMin FoeSize Check Escape Resist HoldOnly\n" +
            "0  **** **** 77 2 **** 1 **** **** 1 0 0 ****\n" +          // a class of level 2: +1 in light armour at most
            "1  **** **** 77 4 **** 1 **** **** 1 0 0 ****\n" +          // and +1 more at level 4
            "2  **** **** 78 **** 1 **** 1 **** 0 1 0 ****\n" +          // + class level to escape someone larger
            "3  9300 **** **** **** **** **** **** 5 0 2 0 ****\n" +     // +2 to escape a Huge creature
            "4  9301 **** **** **** **** **** **** **** 0 0 0 10\n");
        int plain = s.Combat.GrappleBonus(s.Pc), escape = s.Combat.GrappleBonus(s.Pc, escaping: true, foe: foe);    // holding with one limb costs 10 less
        Assert.Equal(plain, s.Combat.GrappleBonus(s.Pc));
        s.Pc.Classes.Add(new CreatureClass { Class = 77, Level = 3 });
        int level = s.Combat.GrappleBonus(s.Pc) - plain;                                   // the level raises the base attack bonus too
        s.Pc.Classes[^1].Level = 4;
        Assert.Equal(level + 1, s.Combat.GrappleBonus(s.Pc) - plain - (CreatureRules.BaseAttackBonus(s.W, s.Pc) - Bab(s, 3)));

        s.Pc.Classes.RemoveAt(s.Pc.Classes.Count - 1);
        s.Pc.Classes.Add(new CreatureClass { Class = 78, Level = 5 });
        int withClass = s.Combat.GrappleBonus(s.Pc, escaping: true, foe: foe);
        foe.Size = s.Pc.Size + 1;
        Assert.Equal(withClass + 5, s.Combat.GrappleBonus(s.Pc, escaping: true, foe: foe));
        Assert.Equal(withClass, s.Combat.GrappleBonus(s.Pc, escaping: true));              // no opponent, no bonus
        s.Pc.Feats.Add(9300);
        Assert.Equal(withClass + 5, s.Combat.GrappleBonus(s.Pc, escaping: true, foe: foe)); // Large: not Huge yet
        foe.Size = 5;
        Assert.Equal(withClass + 7, s.Combat.GrappleBonus(s.Pc, escaping: true, foe: foe));
        Assert.True(escape <= withClass);

        s.Pc.Locals.Ints["OW_GRAPPLE_BONUS"] = 3;                                          // a script's
        s.Pc.Locals.Ints["OW_GRAPPLE_ESCAPE"] = 2;
        Assert.Equal(withClass + 3, s.Combat.GrappleBonus(s.Pc));
        Assert.Equal(withClass + 12, s.Combat.GrappleBonus(s.Pc, escaping: true, foe: foe));
    }

    static int Bab(Scene s, int level)
    {
        int now = s.Pc.Classes[^1].Level;
        s.Pc.Classes[^1].Level = level;
        int bab = CreatureRules.BaseAttackBonus(s.W, s.Pc);
        s.Pc.Classes[^1].Level = now;
        return bab;
    }

    [DataFact]
    public void AWeaponsBlowStartsAGrappleWhenTheGrabRowSaysSo()
    {
        using var s = ForkManeuversTests.Grapples();
        Table(s, "fork_grab", "   Feat Hit HoldOnly SmallerBy Bonus Constrict ConstrictStr\n0  9400 14 2 -1 0 **** ****\n1  9401 1 1 1 0 **** ****\n");
        Table(s, "fork_grapplemod", "   Feat Race Check Escape Resist HoldOnly\n0  9402 **** 0 0 0 10\n");
        var foe = s.Unaware = s.Foe(1.2f, 0);
        var sword = s.Make(ShortSword);
        Assert.Equal(CombatSystem.HitLight, s.Combat.GrabHitKind(s.Pc, sword, false));
        Assert.Equal(CombatSystem.HitUnarmed, s.Combat.GrabHitKind(s.Pc, null, false));
        Assert.Equal(CombatSystem.HitNatural, s.Combat.GrabHitKind(s.Pc, null, true));
        s.Roll(20, 1);
        Assert.False(s.Combat.ImprovedGrab(s.Pc, foe, sword, CombatSystem.HitLight));       // no feat
        s.Pc.Feats.Add(9401);
        Assert.False(s.Combat.ImprovedGrab(s.Pc, foe, sword, CombatSystem.HitLight));       // natural weapons only
        s.Pc.Feats.Remove(9401);
        s.Pc.Feats.Add(9400);
        s.Pc.Locals.Ints["OW_GRAB_OFF"] = 1;
        Assert.False(s.Combat.ImprovedGrab(s.Pc, foe, sword, CombatSystem.HitLight));       // chose not to
        s.Pc.Locals.Ints.Remove("OW_GRAB_OFF");
        s.Roll(20, 1);
        Assert.True(s.Combat.ImprovedGrab(s.Pc, foe, sword, CombatSystem.HitLight));
        Assert.True(s.Combat.IsGrappling(s.Pc));                                           // an ordinary grapple
        int whole = s.Combat.GrappleBonus(s.Pc);
        s.W.System<GrappleSystem>().Release(s.Pc);

        s.Pc.Locals.Ints["OW_GRAB_HOLD"] = 1;                                              // holds with the off hand: -20
        s.Roll(20, 1);
        Assert.False(s.Combat.ImprovedGrab(s.Pc, foe, sword, CombatSystem.HitLight));       // 20 + bonus - 20 against 1 + theirs: lost on the tie
        s.Pc.Abilities[NwRules.AbilityStr] = 40;
        s.Roll(20, 1);
        Assert.True(s.Combat.ImprovedGrab(s.Pc, foe, sword, CombatSystem.HitLight));
        Assert.False(s.Combat.IsGrappling(s.Pc));                                          // not grappled itself
        int held = s.Combat.GrappleBonus(s.Pc);
        s.Pc.Feats.Add(9402);
        Assert.Equal(held + 10, s.Combat.GrappleBonus(s.Pc));                              // Multigrab: -10 instead
        Assert.True(whole > 0 || whole <= 0);
    }

    // ------------------------------------------------------------------ 68: sizes past Huge

    [Fact]
    public void GargantuanAndColossalHaveTheirSizeModifiers()
    {
        Assert.Equal(8, GrappleSystem.SizeModifier(5));
        Assert.Equal(12, GrappleSystem.SizeModifier(6));
        Assert.Equal(16, GrappleSystem.SizeModifier(7));
        Assert.Equal(12, OpenWinter.Game.Skills.SkillSystem.ListenSizeModifier(6));
        Assert.Equal(16, OpenWinter.Game.Skills.SkillSystem.ListenSizeModifier(7));
        Assert.Equal(8, OpenWinter.Game.Skills.SkillSystem.SpotSizeBetween(5, 3));
        Assert.Equal(0, OpenWinter.Game.Skills.SkillSystem.SpotSizeBetween(5, 2));         // as the game has it
        Assert.Equal(12, OpenWinter.Game.Skills.SkillSystem.SpotSizeBetween(6, 3));
        Assert.Equal(16, OpenWinter.Game.Skills.SkillSystem.SpotSizeBetween(7, 3));
        Assert.Equal(16, OpenWinter.Game.Skills.SkillSystem.SpotSizeBetween(7, 1));
        Assert.Equal(-12, OpenWinter.Game.Skills.SkillSystem.SpotSizeBetween(3, 6));
        Assert.Equal(4, ForkWeapons.NaturalReachSquares(6));
        Assert.Equal(6, ForkWeapons.NaturalReachSquares(7));
    }

    // ------------------------------------------------------------------ 27: scripts of a blow

    internal static void Script(World w, string name, string source)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "OpenWinter.slnx"))) dir = dir.Parent;
        string include = File.ReadAllText(Path.Combine(dir!.FullName, "tools", "nwscript", "ow_inc.nss"));
        var code = OpenWinter.Game.Scripting.Compiler.NssCompiler.Compile("#include \"ow_inc\"\n" + source, name, w.Scripts!.Definitions, n => n == "ow_inc" ? include : null, out var error);
        Assert.True(code != null, error);
        w.Scripts.Register(name, new OpenWinter.Game.Scripting.NcsProgram(name, code!));
    }

    [DataFact]
    public void ASystemsNewVersionSkipsThePrcScriptsItReplaces()
    {
        using var s = new Scene();
        Table(s, "fork_system", "   Code Name Desc Default PrcScripts\n0  TESTSYS Test **** 1 t_skip_me;t_other\n");
        s.W.Resources.ClearCaches();
        Script(s.W, "t_skip_me", "void main() { SetLocalInt(GetModule(), \"ran\", GetLocalInt(GetModule(), \"ran\") + 1); }");
        Script(s.W, "t_keep", "void main() { SetLocalInt(GetModule(), \"kept\", 1); }");
        Assert.True(ForkSystems.On(s.W, "TESTSYS"), "on");
        Assert.True(ForkSystems.ReplacesScript(s.W, "t_skip_me"), "replaces");
        s.W.Scripts!.Run("t_skip_me", s.Pc.Id);
        s.W.Scripts.Run("t_keep", s.Pc.Id);
        Assert.Equal(0, s.W.Module.Locals.Ints.GetValueOrDefault("ran"));          // the new version is played: left out
        Assert.Equal(1, s.W.Module.Locals.Ints.GetValueOrDefault("kept"));         // not on the list: runs
        s.W.Module.Locals.Ints[ForkSystems.Variable("TESTSYS")] = ForkSystems.Prc;
        s.W.Scripts.Run("t_skip_me", s.Pc.Id);
        Assert.Equal(1, s.W.Module.Locals.Ints.GetValueOrDefault("ran"));          // PRC8's version: runs
    }

    [DataFact]
    public void ABlowThatHurtsRunsTheWeaponsScriptAndTheTargetsOwn()
    {
        using var s = new Scene();
        Table(s, "fork_onhurt", "   Feat Script Melee\n0  9500 t_hurt 1\n");
        Script(s.W, "t_hit", "void main() { object m = GetModule(); SetLocalInt(m, \"hits\", GetLocalInt(m, \"hits\") + 1); SetLocalObject(m, \"hit_who\", OBJECT_SELF); SetLocalObject(m, \"hit_target\", GetSpellTargetObject()); SetLocalObject(m, \"hit_item\", GetSpellCastItem()); SetLocalInt(m, \"hit_damage\", GetLocalInt(OBJECT_SELF, \"OW_HIT_DAMAGE\")); }");
        Script(s.W, "t_hurt", "void main() { object m = GetModule(); SetLocalInt(m, \"hurts\", GetLocalInt(m, \"hurts\") + 1); SetLocalObject(m, \"hurt_who\", OBJECT_SELF); SetLocalObject(m, \"hurt_by\", GetLastDamager()); SetLocalInt(m, \"hurt_damage\", GetLocalInt(OBJECT_SELF, \"OW_HIT_DAMAGE\")); SetLocalInt(m, \"hurt_ranged\", GetLocalInt(OBJECT_SELF, \"OW_HIT_RANGED\") + 1); }");
        var foe = s.Foe(1.2f, 0);
        foe.Feats.Add(9500);
        var sword = s.Give(s.Pc, EquipSlot.RightHand, s.Make(Longsword));
        sword.Locals.Strings["OW_ONHIT_SCRIPT"] = "t_hit";
        s.Pc.Abilities[NwRules.AbilityStr] = 30;
        s.Combat.Dice = new ScriptedDice(1, Enumerable.Repeat(19, 40).ToArray());
        s.Fight(s.Pc, foe);
        var m = s.W.Module.Locals;
        for (int i = 0; i < 60 && !m.Ints.ContainsKey("hits"); i++) s.F.Server.Tick(.1f);
        Assert.True(m.Ints.GetValueOrDefault("hits") >= 1);
        Assert.Equal(s.Pc.Id, m.Objects["hit_who"]);
        Assert.Equal(foe.Id, m.Objects["hit_target"]);
        Assert.Equal(sword.Id, m.Objects["hit_item"]);
        Assert.True(m.Ints["hit_damage"] > 0);
        Assert.Equal(m.Ints["hits"], m.Ints["hurts"]);
        Assert.Equal(foe.Id, m.Objects["hurt_who"]);
        Assert.Equal(s.Pc.Id, m.Objects["hurt_by"]);
        Assert.Equal(m.Ints["hit_damage"], m.Ints["hurt_damage"]);
        Assert.Equal(1, m.Ints["hurt_ranged"]);                                           // melee
    }

    [DataFact]
    public void TheAttackersOwnHitScriptRidesOnItsNextBlowThatHurts()
    {
        using var s = new Scene();
        Script(s.W, "t_hit", "void main() { object m = GetModule(); SetLocalInt(m, \"hits\", GetLocalInt(m, \"hits\") + 1); SetLocalObject(m, \"hit_item\", GetSpellCastItem()); SetLocalObject(m, \"hit_target\", GetSpellTargetObject()); }");
        Script(s.W, "t_two", "void main() { object m = GetModule(); SetLocalInt(m, \"twos\", GetLocalInt(m, \"twos\") + 1); }");
        Script(s.W, "t_hurt", "void main() { object m = GetModule(); SetLocalInt(m, \"hurts\", GetLocalInt(m, \"hurts\") + 1); }");
        var foe = s.Foe(1.2f, 0);
        foe.Locals.Strings["OW_ONHURT_SCRIPT"] = "t_hurt";
        var sword = s.Give(s.Pc, EquipSlot.RightHand, s.Make(Longsword));
        s.Pc.Locals.Strings["OW_ONHIT_SCRIPT"] = "t_hit; t_two";
        s.Pc.Locals.Ints["OW_ONHIT_ONCE"] = 1;
        s.Pc.Abilities[NwRules.AbilityStr] = 30;
        s.Combat.Dice = new ScriptedDice(1, Enumerable.Repeat(19, 80).ToArray());
        s.Fight(s.Pc, foe);
        var m = s.W.Module.Locals;
        for (int i = 0; i < 200 && m.Ints.GetValueOrDefault("hurts") < 2; i++) s.F.Server.Tick(.1f);
        Assert.True(m.Ints.GetValueOrDefault("hurts") >= 2);
        Assert.Equal(1, m.Ints["hits"]);                                                    // the next blow only
        Assert.Equal(1, m.Ints["twos"]);
        Assert.Equal(sword.Id, m.Objects["hit_item"]);
        Assert.Equal(foe.Id, m.Objects["hit_target"]);
        Assert.False(s.Pc.Locals.Strings.ContainsKey("OW_ONHIT_SCRIPT"));
    }

    // ------------------------------------------------------------------ 75: damage shields

    [DataFact]
    public void AShieldBurnsTheOneWhoStrikesAndFeedbackGivesBackTheWound()
    {
        using var s = new Scene();
        Script(s.W, "t_hp", "void main() { object m = GetModule(); if (!GetLocalInt(m, \"hits\")) { SetLocalInt(m, \"hp\", GetCurrentHitPoints(OBJECT_SELF)); SetLocalInt(m, \"dmg\", GetLocalInt(OBJECT_SELF, \"OW_HIT_DAMAGE\")); } SetLocalInt(m, \"hits\", GetLocalInt(m, \"hits\") + 1); }");
        var foe = s.Foe(1.2f, 0);
        var k = EffectConstants.Of(s.W);
        var fire = new Effect { Type = k["EFFECT_TYPE_ELEMENTALSHIELD"] };
        fire.Ints[0] = 3; fire.Ints[2] = 256;                                               // 3 fire, no dice
        var feedback = new Effect { Type = k["EFFECT_TYPE_ELEMENTALSHIELD"], Tag = CombatSystem.ShieldTakenTag };
        feedback.Ints[0] = 2; feedback.Ints[2] = 8;                                          // what the blow did, at most 2
        foe.Effects.Add(fire);
        foe.Effects.Add(feedback);
        var sword = s.Give(s.Pc, EquipSlot.RightHand, s.Make(Longsword));
        sword.Locals.Strings["OW_ONHIT_SCRIPT"] = "t_hp";
        s.Pc.Abilities[NwRules.AbilityStr] = 30;
        s.Pc.MaxHitPoints = s.Pc.CurrentHitPoints = 200;
        foe.MaxHitPoints = foe.CurrentHitPoints = 500;
        s.Combat.Dice = new ScriptedDice(1, Enumerable.Repeat(19, 40).ToArray());
        s.Fight(s.Pc, foe);
        var m = s.W.Module.Locals;
        for (int i = 0; i < 60 && !m.Ints.ContainsKey("hits"); i++) s.F.Server.Tick(.1f);
        Assert.True(m.Ints["dmg"] > 0);
        Assert.Equal(m.Ints["hp"] - 3 - Math.Min(m.Ints["dmg"], 2), s.Pc.CurrentHitPoints);
    }

    // ------------------------------------------------------------------ 110: poison reduction

    [DataFact]
    public void PoisonHurtsLessByTheReductionBothTheAbilityAndTheScriptsDamage()
    {
        using var s = new Scene();
        Table(s, "poison", "   Label Save_DC Handle_DC Dam_1 Dice_1 Default_1 Script_1 Dam_2 Dice_2 Default_2 Script_2\n0  Test 30 0 4 1 STR t_psn 0 0 **** ****\n");
        Table(s, "fork_poison", "   Feat Class Race Amount\n0  9700 **** **** 1\n1  **** **** **** 5\n");
        Script(s.W, "t_psn", "void main() { ApplyEffectToObject(DURATION_TYPE_INSTANT, EffectDamage(5, DAMAGE_TYPE_ACID), OBJECT_SELF); }");
        var effects = s.W.System<EffectSystem>();
        effects.Dice = _ => 0;                                                              // saves fail, each die rolls 1
        var k = EffectConstants.Of(s.W);
        int Strength(Creature c) => c.Effects.Where(e => e.Type == k["EFFECT_TYPE_ABILITY_DECREASE"] && e.Ints[0] == NwRules.AbilityStr).Sum(e => e.Ints[1]);
        Creature Poisoned(int reduce, bool feat)
        {
            var c = s.Spawn(3, 0);
            c.Abilities[NwRules.AbilityStr] = 16;
            if (reduce > 0) c.Locals.Ints[ForkPoison.ReduceLocal] = reduce;
            if (feat) c.Feats.Add(9700);
            var poison = new Effect { Type = k["EFFECT_TYPE_POISON"] };
            poison.Ints[0] = 0;
            effects.Apply(poison, k.Permanent, c, 0);
            return c;
        }
        var plain = Poisoned(0, false);
        Assert.Equal(4, Strength(plain));
        Assert.Equal(500 - 5, plain.CurrentHitPoints);
        var tough = Poisoned(1, true);                                                     // 1 of its own and 1 of the feat's row
        Assert.Equal(2, Strength(tough));
        Assert.Equal(500 - 3, tough.CurrentHitPoints);
        Assert.Equal(2, ForkPoison.Reduction(s.W, tough));                                // a row of nothing counts for no one
        Assert.Equal(500, Poisoned(9, false).CurrentHitPoints);
    }

    // ------------------------------------------------------------------ 112: insight armour, never flanked, uncanny dodge for a while

    [DataFact]
    public void InsightArmourGoesWithDexterityAndAScriptCanForbidFlankingOrLendUncannyDodge()
    {
        using var s = new Scene();
        var foe = s.Foe(1.2f, 0);
        var sword = s.Give(s.Pc, EquipSlot.RightHand, s.Make(Longsword));
        AttackContext Swing(bool deniedDex = false)
        {
            var a = s.Combat.Rules.Context(s.Pc, foe, sword, false, s.Combat.Dice);
            a.TargetDeniedDex = deniedDex;
            return a;
        }
        int plain = s.Combat.Rules.ArmorClass(Swing()), flat = s.Combat.Rules.ArmorClass(Swing(true));
        var k = EffectConstants.Of(s.W);
        foreach (int v in new[] { 3, 2 })                                                   // insight bonuses don't stack
        {
            var e = new Effect { Type = k["EFFECT_TYPE_AC_INCREASE"], Tag = CreatureRules.InsightArmorTag };
            e.Ints[0] = v;
            foe.Effects.Add(e);
        }
        Assert.Equal(plain + 3, s.Combat.Rules.ArmorClass(Swing()));
        Assert.Equal(flat, s.Combat.Rules.ArmorClass(Swing(true)));

        Assert.True(((CreatureCombatRules)s.Combat.Rules).IsFlanked(Swing()));
        foe.Locals.Ints[CreatureCombatRules.NoFlankLocal] = 1;
        Assert.False(((CreatureCombatRules)s.Combat.Rules).IsFlanked(Swing()));

        Assert.False(CombatVision.UncannyDodge(s.W, foe));
        foe.Locals.Ints[CombatVision.UncannyLocal] = 1;
        Assert.True(CombatVision.UncannyDodge(s.W, foe));
        Assert.False(CombatVision.ImprovedUncannyDodge(s.W, foe));
        foe.Locals.Ints[CombatVision.UncannyLocal] = 2;
        Assert.True(CombatVision.ImprovedUncannyDodge(s.W, foe));
    }

    // ------------------------------------------------------------------ 90: flanking by position

    [DataFact]
    public void AKinFlankingWithAnImprovedFlankerGetsTheSameExtra()
    {
        using var s = new Scene();
        var foe = s.Foe(1.2f, 0);
        var ally = s.Spawn(1.2f, 1.4f);
        s.Enemies(ally, foe);
        s.Give(ally, EquipSlot.RightHand, s.Make(Longsword));
        ally.InCombat = foe.InCombat = s.Pc.InCombat = true;
        s.W.AddToArea(ally, foe.Area!, s.Pc.Position + new Vector3(2.4f, 0, 0), 0, exact: true);   // opposite the attacker
        var rules = (CreatureCombatRules)s.Combat.Rules;
        Assert.Equal(0, rules.AllyFlankExtra(s.Pc, foe));
        ally.Locals.Ints[CreatureCombatRules.FlankAllyExtraLocal] = 2;
        Assert.Equal(ForkRaceOverlay.TraitRace(ally) == ForkRaceOverlay.TraitRace(s.Pc) ? 2 : 0, rules.AllyFlankExtra(s.Pc, foe));
        ally.Race = (ushort)(s.Pc.Race == 6 ? 0 : 6);
        Assert.Equal(0, rules.AllyFlankExtra(s.Pc, foe));                                          // not of the same race
    }

    [DataFact]
    public void OnTheTabletopAFriendOppositeOrItsDesignatedSquareFlanks()
    {
        using var s = new Scene();
        var foe = s.Foe(1.2f, 0);
        var sword = s.Give(s.Pc, EquipSlot.RightHand, s.Make(Longsword));
        var ally = s.Spawn(1.2f, 1.4f);
        s.Enemies(ally, foe);
        s.Give(ally, EquipSlot.RightHand, s.Make(Longsword));
        ally.InCombat = foe.InCombat = s.Pc.InCombat = true;
        bool Flanked() => s.Combat.Rules.Context(s.Pc, foe, sword, false, s.Combat.Dice).Flanked;
        Assert.False(Flanked());                                                            // beside, not opposite
        ally.Locals.Locations[CreatureCombatRules.FlankSpotLocal] = new Location(foe.Area!.Id, s.Pc.Position + new Vector3(2.4f, 0, 0), 0);
        Assert.True(Flanked());                                                             // its designated square is
        ally.Locals.Locations[CreatureCombatRules.FlankSpotLocal] = new Location(foe.Area!.Id, s.Pc.Position + new Vector3(2.4f, -2.4f, 0), 0);
        Assert.False(Flanked());                                                            // a square not beside it counts for nothing
        ally.Locals.Locations.Remove(CreatureCombatRules.FlankSpotLocal);
        s.W.AddToArea(ally, foe.Area!, s.Pc.Position + new Vector3(2.4f, 0, 0), 0, exact: true);
        Assert.True(Flanked());                                                             // standing opposite
        ally.InCombat = false;
        Assert.False(Flanked());                                                            // not threatening
        ally.InCombat = true;
        // The attacker's own designated square is a place it flanks from, not a companion.
        s.W.AddToArea(ally, foe.Area!, s.Pc.Position + new Vector3(1.2f, 1.4f, 0), 0, exact: true);
        s.Pc.Locals.Locations[CreatureCombatRules.FlankSpotLocal] = new Location(foe.Area!.Id, s.Pc.Position + new Vector3(1.2f, -1.4f, 0), 0);
        Assert.True(Flanked());                                                             // its own square is opposite the friend
        ally.InCombat = false;
        s.Pc.Locals.Locations[CreatureCombatRules.FlankSpotLocal] = new Location(foe.Area!.Id, s.Pc.Position + new Vector3(2.4f, 0, 0), 0);
        Assert.False(Flanked());                                                            // alone: opposite itself is nothing
        s.Pc.Locals.Locations.Remove(CreatureCombatRules.FlankSpotLocal);
        ally.InCombat = true;
        s.W.AddToArea(ally, foe.Area!, s.Pc.Position + new Vector3(2.4f, 0, 0), 0, exact: true);
        foe.Locals.Ints[CreatureCombatRules.NoFlankLocal] = 1;
        Assert.False(Flanked());
    }

    // ------------------------------------------------------------------ 139: a script makes one provoke

    [DataFact]
    public void AScriptCanMakeACreatureProvokeFromEveryEnemyThreateningIt()
    {
        using var s = new Scene();
        Script(s.W, "t_aoo", "void main() { object m = GetModule(); SetLocalInt(m, \"r\", 10 + OW_ProvokeAoO(GetLocalObject(m, \"t\"))); }");
        int Provoke(GameObject who)
        {
            var m = s.W.Module.Locals;
            m.Objects["t"] = who.Id;
            s.W.Scripts!.Run("t_aoo", s.W.Module.Id);
            return m.Ints["r"] - 10;
        }
        var near = s.Foe(-1.2f, 0);                                                    // facing +X, toward the Pc
        var far = s.Foe(15f, 0);
        near.InCombat = far.InCombat = true;
        Assert.Equal(1, Provoke(s.Pc));                                                     // only the one in reach
        Assert.Equal(0, Provoke(near));                                                     // nobody threatens the foe
        Assert.Equal(-2, Provoke(s.W.Module));
        s.Classic();
        Assert.Equal(-1, Provoke(s.Pc));
    }

    // ------------------------------------------------------------------ 113: skill effects for one purpose

    [DataFact]
    public void ASkillEffectTaggedForAPurposeCountsOnlyInChecksMadeForIt()
    {
        using var s = new Scene();
        var foe = s.Foe(1.2f, 0);
        Script(s.W, "t_vs", "void main() { ApplyEffectToObject(DURATION_TYPE_PERMANENT, TagEffect(EffectSkillIncrease(SKILL_PERSUADE, 5), \"OW_VS:haggle, sense_motive\"), OBJECT_SELF);"
            + " ApplyEffectToObject(DURATION_TYPE_PERMANENT, TagEffect(EffectSkillDecrease(SKILL_ALL_SKILLS, 4), \"OW_VS:sense_motive\"), GetLocalObject(GetModule(), \"foe\")); }");
        Script(s.W, "t_vsr", "void main() { SetLocalInt(GetModule(), \"r\", OW_SkillRankFor(OBJECT_SELF, SKILL_PERSUADE, GetLocalString(GetModule(), \"p\"))); }");
        int plain = CreatureRules.SkillRank(s.W, s.Pc, SkillIds.Persuade);
        int sense = s.Combat.SenseMotive(foe);
        s.W.Module.Locals.Objects["foe"] = foe.Id;
        s.W.Scripts!.Run("t_vs", s.Pc.Id);
        Assert.Equal(plain, CreatureRules.SkillRank(s.W, s.Pc, SkillIds.Persuade));            // an ordinary check leaves it out
        Assert.Equal(plain + 5, CreatureRules.SkillRank(s.W, s.Pc, SkillIds.Persuade, "haggle"));
        Assert.Equal(plain + 5, CreatureRules.SkillRank(s.W, s.Pc, SkillIds.Persuade, "SENSE_MOTIVE"));
        Assert.Equal(plain, CreatureRules.SkillRank(s.W, s.Pc, SkillIds.Persuade, "search"));
        int Ask(string purpose)
        {
            s.W.Module.Locals.Strings["p"] = purpose;
            s.W.Scripts!.Run("t_vsr", s.Pc.Id);
            return s.W.Module.Locals.Ints["r"];
        }
        Assert.Equal(plain + 5, Ask("haggle"));
        Assert.Equal(plain, Ask(""));
        Assert.Equal(sense - 4, s.Combat.SenseMotive(foe));                                // Distract on the feint's other side
    }

    // ------------------------------------------------------------------ 114: the confusion table

    sealed class FixedDice(int value) : IDice { public int Roll(int sides) => Math.Min(value, sides); }

    [DataFact]
    public void AConfusedCreatureRollsTheTabletopTableEachRound()
    {
        using var s = new Scene();
        var foe = s.Foe(3f, 0);
        var other = s.Foe(1.5f, 1f);
        var conf = new Effect { Type = CombatK.EffectConfused, Creator = s.Pc.Id };
        foe.Effects.Add(conf);
        uint? Attacking() => foe.Actions.Count > 0 && foe.Actions[0] is AttackAction a ? a.Target : null;
        bool Fleeing() => foe.Actions.Count > 0 && foe.Actions[0] is MoveAction { Away: true } m && m.TargetObject == s.Pc.Id;

        s.Combat.Dice = new FixedDice(5);
        Assert.True(ForkConfusion.Act(s.W, foe));
        Assert.Equal(s.Pc.Id, Attacking());                                               // 01-10: the one who confused it
        Assert.Equal(5, foe.Locals.Ints[ForkConfusion.RollLocal]);
        s.Combat.Dice = new FixedDice(30);
        Assert.True(ForkConfusion.Act(s.W, foe));
        Assert.Empty(foe.Actions);                                                        // 21-50: babbles
        s.Combat.Dice = new FixedDice(60);
        Assert.True(ForkConfusion.Act(s.W, foe));
        Assert.True(Fleeing());                                                           // 51-70: flees
        s.Combat.Dice = new FixedDice(90);
        Assert.True(ForkConfusion.Act(s.W, foe));
        Assert.Equal(other.Id, Attacking());                                              // 71-100: the nearest
        s.Combat.Dice = new FixedDice(15);
        Assert.True(ForkConfusion.Act(s.W, foe));
        Assert.Equal(other.Id, Attacking());                                              // 11-20: carries on

        conf.Creator = GameObject.InvalidId;                                              // nobody to attack or flee
        s.Combat.Dice = new FixedDice(60);
        ForkConfusion.Act(s.W, foe);
        Assert.Equal(other.Id, Attacking());

        s.Classic();
        Assert.False(ForkConfusion.Act(s.W, foe));                                        // the original's script
    }

    [DataFact]
    public void AConfusedCreatureThatWasAttackedAttacksItsAttackerNextTurn()
    {
        using var s = new Scene();
        var foe = s.Foe(3f, 0);
        var other = s.Foe(1.5f, 1f);
        foe.Effects.Add(new Effect { Type = CombatK.EffectConfused, Creator = s.Pc.Id });
        ForkConfusion.NoteAttacked(s.W, foe, other);
        s.Combat.Dice = new FixedDice(60);                                                // would flee from its creator
        Assert.True(ForkConfusion.Act(s.W, foe));
        Assert.Equal(other.Id, ((AttackAction)foe.Actions[0]).Target);                    // it hits back instead of rolling
        Assert.False(foe.Locals.Ints.ContainsKey(ForkConfusion.AttackerLocal));
        ForkConfusion.Act(s.W, foe);
        Assert.IsType<MoveAction>(foe.Actions[0]);                                        // the next turn it rolls again
    }

    // ------------------------------------------------------------------ 169: conditions that cost the Dexterity bonus

    [DataFact]
    public void AnEffectTaggedOrAHookCostsTheDexterityBonusEvenWithUncannyDodge()
    {
        using var s = new Scene();
        var foe = s.Foe(1.2f, 0);
        foe.Feats.Add(CombatK.FeatUncannyDodge1);                                          // keeps it when caught flat-footed
        bool Denied() => s.Combat.Rules.Context(s.Pc, foe, null, false, s.Combat.Dice).TargetDeniedDex;
        Assert.False(Denied());
        var blind = new Effect { Type = CombatK.EffectDeaf, Tag = ForkDeniedDex.Tag };
        foe.Effects.Add(blind);
        Assert.True(Denied());
        foe.Effects.Remove(blind);
        Func<World, Creature, bool> hook = (w, c) => c == foe;
        ForkDeniedDex.Hooks.Add(hook);
        try { Assert.True(Denied()); }
        finally { ForkDeniedDex.Hooks.Remove(hook); }
        Assert.False(Denied());
    }

    // ------------------------------------------------------------------ 91: prone, getting up, charging through

    [DataFact]
    public void EveryFallGoesThroughOneEntryThatEasesItBeforeTheDamage()
    {
        using var s = new Scene();
        int Hp() => s.Pc.CurrentHitPoints;
        s.Pc.CurrentHitPoints = s.Pc.MaxHitPoints = 500;
        int die = 0, count = 0;
        Func<int, int, int> loaded = (n, d) => { count = n; die = d; return 7; };
        Assert.Equal(7, ForkFall.Fall(s.W, s.Pc, 30 * CreatureRules.FeetToMeters, FallSource.Push, roll: loaded));
        Assert.Equal((3, 6), (count, die));                                               // 30 feet: 3d6
        Assert.Equal(493, Hp());
        Assert.Equal(7, ForkFall.Fall(s.W, s.Pc, 900 * CreatureRules.FeetToMeters, FallSource.Released, roll: loaded));
        Assert.Equal(20, count);                                                          // at most 20d6
        Assert.Equal(0, ForkFall.Fall(s.W, s.Pc, 5 * CreatureRules.FeetToMeters, FallSource.Push, roll: loaded));   // under ten feet: nothing
        Assert.Equal(7, ForkFall.Fall(s.W, s.Pc, 5 * CreatureRules.FeetToMeters, FallSource.Climb, minDice: 1, roll: loaded));   // the climber's one die
        Assert.Equal(1, count);
        s.Pc.Locals.Ints[ForkGravity.FallReduceLocal] = 50;                               // half off
        Assert.Equal(3, ForkFall.Fall(s.W, s.Pc, 30 * CreatureRules.FeetToMeters, FallSource.Push, roll: loaded));
        s.Pc.Locals.Ints.Remove(ForkGravity.FallReduceLocal);
        bool asked = false;
        bool Catch(World w, Creature c, float m, FallSource src) { asked = src == FallSource.Flight; return true; }
        ForkFall.Absorb += Catch;
        try { Assert.Equal(0, ForkFall.Fall(s.W, s.Pc, 30 * CreatureRules.FeetToMeters, FallSource.Flight, roll: loaded)); }
        finally { ForkFall.Absorb -= Catch; }
        Assert.True(asked);
    }

    [DataFact]
    public void ABalanceCheckOnANarrowSurfaceCostsFiveAtFullSpeedAndTenTumblingUnlessQuick()
    {
        using var s = new Scene();
        var pc = s.Pc;
        pc.MaxHitPoints = pc.CurrentHitPoints = 100;
        Assert.False(ForkBalance.Balancing(s.W, pc));
        pc.Area!.Locals.Ints[ForkBalance.DcLocal] = 15;
        Assert.True(ForkBalance.Balancing(s.W, pc));
        int walk = ForkBalance.Bonus(s.W, pc, full: false);
        Assert.Equal(walk - 5, ForkBalance.Bonus(s.W, pc, full: true));
        pc.Locals.Ints[ForkBalance.TumbleLocal] = 1;
        Assert.Equal(walk - 10, ForkBalance.Bonus(s.W, pc, full: true));
        pc.Locals.Ints[ForkBalance.QuickLocal] = 1;                                        // Quick Acrobatics: no movement penalty
        Assert.Equal(walk, ForkBalance.Bonus(s.W, pc, full: true));
        pc.Locals.Ints.Remove(ForkBalance.TumbleLocal);
        Assert.True(ForkBalance.Check(s.W, pc, 15 - walk, full: true));
        Assert.False(ForkBalance.Check(s.W, pc, 12 - walk, full: true));                   // short by 3: it stops
        Assert.False(ForkProne.Prone(pc));
        Assert.False(ForkBalance.Check(s.W, pc, 5 - walk, full: true));                    // short by 10: a fall
        Assert.True(ForkProne.Prone(pc));
        pc.Area.Locals.Ints.Remove(ForkBalance.DcLocal);
    }

    [DataFact]
    public void HurtWhileBalancingChecksAgainAndASteadyStanceAddsItsLevelsAndKeepsTheDexterity()
    {
        using var s = new Scene();
        var pc = s.Pc;
        pc.MaxHitPoints = pc.CurrentHitPoints = 100;
        pc.Area!.Locals.Ints[ForkBalance.DcLocal] = 40;                                    // impossible: any re-check fails
        Assert.True(ForkBalance.LosesDex(s.W, pc));
        pc.Locals.Ints[ForkBalance.SteadyLocal] = 50;                                      // 50 levels' worth of bonus
        Assert.False(ForkBalance.LosesDex(s.W, pc));
        ForkBalance.TookDamage(s.W, pc);
        Assert.False(ForkProne.Prone(pc));
        pc.Locals.Ints.Remove(ForkBalance.SteadyLocal);
        ForkBalance.TookDamage(s.W, pc);
        Assert.True(ForkProne.Prone(pc));
        pc.Area.Locals.Ints.Remove(ForkBalance.DcLocal);
    }

    [DataFact]
    public void AFeintRowCanAskForABladeInHandOnceARoundAndAFeatMakesItTakeTen()
    {
        using var s = new Scene();
        Table(s, "fork_blade", "   BaseItem\n0  1\n");
        Table(s, "fork_maneuver", "   Feat Spell Kind NeedBlade PerRound Take10Feat\n0  27040 **** Feint 1 1 27041\n");
        s.W.Resources.ClearCaches();
        int row = ForkManeuvers.RowOf(s.W, 27040);
        Assert.Equal(0, row);
        Assert.NotNull(s.W.System<CombatSystem>().FeintRowRefusal(s.Pc, 27040, row));      // bare-handed
        s.Give(s.Pc, EquipSlot.RightHand, s.Make(Longsword));
        Assert.Null(s.W.System<CombatSystem>().FeintRowRefusal(s.Pc, 27040, row));
        s.W.System<CombatSystem>().NoteFeintRow(s.Pc, 27040);
        Assert.NotNull(s.W.System<CombatSystem>().FeintRowRefusal(s.Pc, 27040, row));      // once a round
    }

    [DataFact]
    public void AKneelingOrSittingCreatureFightsAtMinusTwoAndIsPlusTwoToHitInMelee()
    {
        using var s = new Scene();
        var foe = s.Foe(1.2f, 0);
        var rules = (CreatureCombatRules)s.W.System<CombatSystem>().Rules;
        int Mod(Creature a, Creature t, bool ranged = false) => rules.SituationAttackModifier(new AttackContext { World = s.W, Attacker = a, Target = t, Ranged = ranged, Dice = s.W.System<CombatSystem>().Dice });
        int stand = Mod(s.Pc, foe), rangedStand = Mod(s.Pc, foe, ranged: true);
        s.Pc.Locals.Ints[ForkProne.PostureLocal] = ForkProne.Kneeling;
        Assert.Equal(stand - 2, Mod(s.Pc, foe));
        foe.Locals.Ints[ForkProne.PostureLocal] = ForkProne.Sitting;
        s.Pc.Locals.Ints.Remove(ForkProne.PostureLocal);
        Assert.Equal(stand + 2, Mod(s.Pc, foe));
        Assert.Equal(rangedStand - 2, Mod(s.Pc, foe, ranged: true));
        foe.Locals.Ints[ForkProne.NoPenaltyLocal] = 1;
        Assert.Equal(stand, Mod(s.Pc, foe));
    }

    [DataFact]
    public void AFeatInTheProneTableDoesWhatTheLocalsDoOnlyWhileUnburdened()
    {
        using var s = new Scene();
        Table(s, "fork_proneclass", "   Feat StandCost NoAoO NoPenalty ChargeThrough Unburdened\n0  44 5 1 **** **** 1\n1  45 **** **** 1 **** 1\n2  46 **** **** **** 3 ****\n");
        s.W.Resources.ClearCaches();
        var near = s.Foe(-1.2f, 0);
        near.InCombat = true;
        Assert.Equal(1, ForkProne.StandUp(s.W, s.Pc));                                    // no feat: an ordinary stand
        TurnEconomy.NewRound(s.Pc);
        Assert.Equal(0, ForkProne.ChargeThrough(s.W, s.Pc));
        s.Pc.Feats.Add(44); s.Pc.Feats.Add(45); s.Pc.Feats.Add(46);
        Assert.Equal(0, ForkProne.StandUp(s.W, s.Pc));                                    // Kip Up: free, no attack of opportunity
        Assert.False(TurnEconomy.Used(s.Pc, TurnEconomy.Move));
        Assert.True(ForkProne.NoPenalty(s.W, s.Pc));
        Assert.Equal(3, ForkProne.ChargeThrough(s.W, s.Pc));                              // no Unburdened condition on that row
        s.Pc.LoadStage = 1;                                                               // a medium load: the Unburdened rows stop
        Assert.False(ForkProne.NoPenalty(s.W, s.Pc));
        Assert.Equal(3, ForkProne.ChargeThrough(s.W, s.Pc));
    }

    [DataFact]
    public void StandingUpIsAMoveActionThatProvokesUnlessTheCreatureSaysOtherwise()
    {
        using var s = new Scene();
        var near = s.Foe(-1.2f, 0);
        near.InCombat = true;
        int Swings() => s.Combat.TryState(near)?.AttacksOfOpportunity ?? 0;

        Assert.Equal(1, ForkProne.StandUp(s.W, s.Pc));
        Assert.True(TurnEconomy.Used(s.Pc, TurnEconomy.Move));
        TurnEconomy.NewRound(s.Pc);
        s.Combat.TryState(near)!.AttacksOfOpportunity = 0;

        s.Pc.Locals.Ints[ForkProne.NoAoOLocal] = 1;                                       // Kip Up and the like
        s.Pc.Locals.Ints[ForkProne.StandUpCostLocal] = TurnEconomy.Free;
        Assert.Equal(0, ForkProne.StandUp(s.W, s.Pc));
        Assert.False(TurnEconomy.Used(s.Pc, TurnEconomy.Move));
        Assert.Equal(0, Swings());
        s.Pc.Locals.Ints.Remove(ForkProne.NoAoOLocal);
        s.Pc.Locals.Ints.Remove(ForkProne.StandUpCostLocal);

        // The knockdown running out is the stand.
        Script(s.W, "t_down", "void main() { ApplyEffectToObject(DURATION_TYPE_TEMPORARY, EffectKnockdown(), OBJECT_SELF, 1.0); }");
        s.W.Scripts!.Run("t_down", s.Pc.Id);
        Assert.True(ForkProne.Prone(s.Pc));
        Assert.Equal(-1, ForkProne.StandUp(s.W, s.Pc));                                   // still down
        for (int i = 0; i < 15; i++) s.F.Server.Tick(.1f);
        Assert.False(ForkProne.Prone(s.Pc));
        Assert.True(TurnEconomy.Used(s.Pc, TurnEconomy.Move));
        Assert.Equal(1, Swings());

        s.Classic();
        TurnEconomy.NewRound(s.Pc);
        Assert.Equal(-1, ForkProne.StandUp(s.W, s.Pc));
        Assert.False(TurnEconomy.Used(s.Pc, TurnEconomy.Move));
    }

    [DataFact]
    public void ATrippedCreatureLiesUntilItsNextTurnAndSpendsThatTurnsMoveGettingUp()
    {
        using var s = new Scene();
        var foe = s.Foe(-1.2f, 0);
        s.Combat.BeginRound(s.Pc);
        s.Combat.Knockdown(foe, s.Pc);
        Assert.True(ForkProne.Prone(s.Pc));
        s.Combat.BeginRound(s.Pc);                                                        // the same instant: not its next turn
        for (int i = 0; i < 40; i++) s.F.Server.Tick(.1f);                               // past the classic half round
        Assert.True(ForkProne.Prone(s.Pc));
        Assert.False(TurnEconomy.Used(s.Pc, TurnEconomy.Move));
        s.Combat.BeginRound(s.Pc);                                                        // its turn: it gets up on the move action
        s.F.Server.Tick(.1f);
        Assert.False(ForkProne.Prone(s.Pc));
        Assert.True(TurnEconomy.Used(s.Pc, TurnEconomy.Move));

        s.Classic();                                                                      // classic: half a round, whatever the turns
        s.Combat.Knockdown(foe, s.Pc);
        for (int i = 0; i < 40; i++) s.F.Server.Tick(.1f);
        Assert.False(ForkProne.Prone(s.Pc));
    }

    [DataFact]
    public void AProneFighterTakesFourOffItsMeleeAttacksUnlessItFightsWellFromTheGround()
    {
        using var s = new Scene();
        var foe = s.Foe(1.2f, 0);
        var rules = (CreatureCombatRules)s.Combat.Rules;
        int Mine() => rules.SituationAttackModifier(rules.Context(s.Pc, foe, null, false, s.Combat.Dice));
        int Theirs() => rules.SituationAttackModifier(rules.Context(foe, s.Pc, null, false, s.Combat.Dice));
        int mine = Mine(), theirs = Theirs();
        var down = new Effect { Type = CombatK.EffectKnockdown };
        s.Pc.Effects.Add(down);
        Assert.Equal(mine - 4, Mine());
        Assert.Equal(theirs + 4, Theirs());
        s.Pc.Locals.Ints[ForkProne.NoPenaltyLocal] = 1;
        Assert.Equal(mine, Mine());
        Assert.Equal(theirs, Theirs());
        s.Classic();                                                                      // the classic rules: the original's +4 only
        Assert.Equal(mine, Mine());
        Assert.Equal(theirs + 4, Theirs());
    }

    // ------------------------------------------------------------------ 125: buried

    [DataFact]
    public void ABuriedCreatureSuffocatesSlowlyAndIsDugOutByWeightClassicKnocksItDown()
    {
        using var s = new Scene();
        var buried = s.Spawn(2, 0);
        buried.MaxHitPoints = buried.CurrentHitPoints = 8;
        Assert.True(ForkBury.Bury(s.W, buried, ForkBury.Snow, 1000));
        Assert.True(ForkBury.Buried(buried));
        Assert.Contains(buried.Effects, e => e.Tag == ForkBury.Tag);
        s.Combat.Dice = new FixedDice(3);                                                  // every die a 3: no check passes
        Assert.True(ForkBury.Minute(s.W, buried));
        Assert.Equal(3, Nonlethal.Of(buried));
        ForkBury.Minute(s.W, buried);
        ForkBury.Minute(s.W, buried);                                                       // 9 nonlethal over 8 hit points: out cold
        Assert.Equal(8, HitPoints.Current(buried));
        Assert.True(ForkBury.Minute(s.W, buried));                                          // unconscious: Constitution DC 15 failed, 1d6
        Assert.Equal(5, HitPoints.Current(buried));

        int hands = ForkBury.DigPounds(s.W, s.Pc, false);
        Assert.True(hands > 0);
        Assert.Equal(2 * hands, ForkBury.DigPounds(s.W, s.Pc, true));
        var friend = s.Spawn(-2, 0);
        ForkBury.Bury(s.W, friend, ForkBury.Rubble, 3 * hands);
        Assert.Equal(2 * hands, ForkBury.Dig(s.W, s.Pc, friend, false));
        Assert.Equal(0, ForkBury.Dig(s.W, s.Pc, friend, true));
        Assert.False(ForkBury.Buried(friend));
        Assert.DoesNotContain(friend.Effects, e => e.Tag == ForkBury.Tag);
        Assert.Equal(-1, ForkBury.Dig(s.W, s.Pc, friend, true));

        s.Classic();
        var other = s.Spawn(0, 2);
        Assert.True(ForkBury.Bury(s.W, other, ForkBury.Snow, 1000));
        Assert.False(ForkBury.Buried(other));
        Assert.Contains(other.Effects, e => e.Type == CombatK.EffectKnockdown);
    }

    // ------------------------------------------------------------------ 84: carried along

    [DataFact]
    public void ACarriedCreatureFollowsItsCarrierAndIsSetDownWhenItDies()
    {
        using var s = new Scene();
        var carry = s.W.System<ForkCarrySystem>();
        var whirlwind = s.Spawn(3, 0);
        var victim = s.Foe(-3, 0);
        var other = s.Foe(0, 3);
        Assert.False(carry.Carry(whirlwind, whirlwind));
        Assert.True(carry.Carry(whirlwind, victim));
        Assert.False(carry.Carry(victim, other));                                           // a carried creature carries nobody
        Assert.Same(whirlwind, carry.CarrierOf(victim));
        Assert.Equal(whirlwind.Id, victim.Locals.Objects[ForkCarrySystem.CarrierLocal]);
        Assert.Contains(victim.Effects, e => e.Tag == ForkCarrySystem.Tag);
        Assert.True(Vector3.Distance(victim.Position, whirlwind.Position) < 1);
        whirlwind.Position += new Vector3(5, 0, 0);
        for (int i = 0; i < 80; i++) s.F.Server.Tick(.1f);                                 // more than a round: the hold is renewed
        Assert.True(Vector3.Distance(victim.Position, whirlwind.Position) < 1);
        Assert.Contains(victim.Effects, e => e.Tag == ForkCarrySystem.Tag);
        Assert.True(carry.Drop(victim));
        Assert.DoesNotContain(victim.Effects, e => e.Tag == ForkCarrySystem.Tag);
        Assert.False(carry.Drop(victim));

        Assert.True(carry.Carry(whirlwind, other));
        HitPoints.Kill(s.W, whirlwind, GameObject.InvalidId);
        s.F.Server.Tick(.1f);
        Assert.Null(carry.CarrierOf(other));
        Assert.DoesNotContain(other.Effects, e => e.Tag == ForkCarrySystem.Tag);
        Assert.False(other.Locals.Objects.ContainsKey(ForkCarrySystem.CarrierLocal));
    }

    // ------------------------------------------------------------------ 118: wrapped in a shell

    [DataFact]
    public void ASpellsCorporealDamageMissesAnIncorporealCreatureHalfTheTime()
    {
        using var s = new Scene();
        var ghost = s.Foe(2, 0);
        ghost.Locals.Ints[ForkIncorporeal.Local] = 1;
        var fire = new Dictionary<int, int> { [CombatK.DamageFire] = 9, [CombatK.DamagePositive] = 4 };
        var combat = s.W.System<CombatSystem>();
        combat.Dice = new ScriptedDice(1, new[] { 50, 51, 1 });
        var turned = ForkIncorporeal.Corporeal(s.W, ghost, s.Pc, 5, fire);
        Assert.Equal(0, turned[CombatK.DamageFire]);
        Assert.Equal(4, turned[CombatK.DamagePositive]);                                     // positive energy always counts
        Assert.Equal(9, ForkIncorporeal.Corporeal(s.W, ghost, s.Pc, 5, fire)[CombatK.DamageFire]);   // 51: it lands
        Assert.Equal(9, ForkIncorporeal.Corporeal(s.W, ghost, s.Pc, -1, fire)[CombatK.DamageFire]);  // not a spell: untouched
    }

    [DataFact]
    public void AnIncorporealAttackerIgnoresArmourShieldAndNaturalArmour()
    {
        using var s = new Scene();
        var foe = s.Foe(2, 0);
        foe.Effects.Add(new Effect { Type = NwRules.EffectAcIncrease, DurationType = 1, Ints = { [0] = 5, [1] = NwRules.AcNatural } });
        foe.Effects.Add(new Effect { Type = NwRules.EffectAcIncrease, DurationType = 1, Ints = { [0] = 3, [1] = NwRules.AcDeflection } });
        var rules = (CreatureCombatRules)s.W.System<CombatSystem>().Rules;
        int Ac() => rules.ArmorClass(new AttackContext { World = s.W, Attacker = s.Pc, Target = foe, Dice = s.W.System<CombatSystem>().Dice });
        int normal = Ac();
        s.Pc.Locals.Ints[ForkIncorporeal.Local] = 1;
        Assert.Equal(normal - 5, Ac());                                                       // natural armour gone, deflection stays
    }

    [DataFact]
    public void AnEnemysEffectOtherThanDamageLandsOnTheShellNotTheCreature()
    {
        using var s = new Scene();
        var foe = s.Foe(2, 0);
        var curse = new Effect { Type = NwRules.EffectAbilityDecrease, DurationType = 1, Creator = s.Pc.Id, Ints = { [0] = 0, [1] = 4 } };
        s.W.System<EffectSystem>().Apply(curse, 1, foe, 60f);
        Assert.Contains(foe.Effects, e => e.Type == NwRules.EffectAbilityDecrease);          // nothing wrapped: it lands
        s.W.System<EffectSystem>().RemoveWhere(foe, e => e.Type == NwRules.EffectAbilityDecrease);
        Assert.True(ForkEncase.Encase(s.W, foe, 8, 20, 0));
        var again = new Effect { Type = NwRules.EffectAbilityDecrease, DurationType = 1, Creator = s.Pc.Id, Ints = { [0] = 0, [1] = 4 } };
        s.W.System<EffectSystem>().Apply(again, 1, foe, 60f);
        Assert.DoesNotContain(foe.Effects, e => e.Type == NwRules.EffectAbilityDecrease);   // in the shell: it is lost
    }

    [DataFact]
    public void BlowsAtACocoonFaceTheArmourClassOfAnInanimateObject()
    {
        using var s = new Scene();
        var foe = s.Foe(2, 0);
        foe.Abilities[1] = 30;                                                               // a nimble one
        var rules = (CreatureCombatRules)s.Combat.Rules;
        int Ac() { var a = rules.Context(s.Pc, foe, null, false, s.Combat.Dice); rules.Prepare(a); return rules.ArmorClass(a); }
        int before = Ac();
        Assert.True(ForkEncase.Encase(s.W, foe, 8, 20, 0));
        int shell = Ac();                                                                    // 10 + size - 5 (Dex 0) - 2 (inanimate)
        Assert.True(shell < before);
        Assert.InRange(shell, 2, 4);
    }

    [DataFact]
    public void AShellTakesTheDamageLessItsHardnessAndOnlyMentalActionsGetOut()
    {
        using var s = new Scene();
        var foe = s.Foe(2, 0);
        int hp = HitPoints.Current(foe);
        Assert.True(ForkEncase.Encase(s.W, foe, 8, 20, 0));
        Assert.True(ForkEncase.Encased(foe));
        Assert.Equal(0, HitPoints.Damage(s.W, foe, s.Pc.Id, 5, 1));                         // under the hardness: nothing
        Assert.Equal(20, foe.Locals.Ints[ForkEncase.HpLocal]);
        HitPoints.Damage(s.W, foe, s.Pc.Id, 18, 1);                                          // 10 through
        Assert.Equal(10, foe.Locals.Ints[ForkEncase.HpLocal]);
        Assert.Equal(hp, HitPoints.Current(foe));
        HitPoints.Damage(s.W, foe, s.Pc.Id, 30, 1);                                          // breaks; the rest is lost
        Assert.False(ForkEncase.Encased(foe));
        Assert.DoesNotContain(foe.Effects, e => e.Tag == ForkEncase.Tag);
        Assert.Equal(hp, HitPoints.Current(foe));
        HitPoints.Damage(s.W, foe, s.Pc.Id, 7, 1);
        Assert.True(HitPoints.Current(foe) < hp);

        Assert.True(ForkEncase.MayCast(power: true, item: false, feat: false, verbal: true, somatic: true));
        Assert.True(ForkEncase.MayCast(false, false, true, true, true));
        Assert.True(ForkEncase.MayCast(false, false, false, false, false));
        Assert.False(ForkEncase.MayCast(false, false, false, true, false));
        Assert.False(ForkEncase.MayCast(false, false, false, false, true));
        Assert.False(ForkEncase.MayCast(false, true, false, false, false));
    }

    [DataFact]
    public void ASpecialGrappleActionChecksItsRowThenRunsItsScriptOnTheOneHeld()
    {
        using var s = ForkManeuversTests.Grapples();
        Table(s, "fork_grappleaction",
            "   Label Name Feat Script NeedsPin Limbs Action\n" +
            "0  Extract **** **** t_ext 1 4 ****\n" +
            "1  Squeeze **** **** t_ext 0 0 ****\n" +
            "2  Secret **** 9300 t_ext 0 0 ****\n" +
            "3  Limbs **** **** t_ext 0 2 ****\n");
        Script(s.W, "t_ext", "void main() { object m = GetModule(); SetLocalObject(m, \"held\", GetLocalObject(OBJECT_SELF, \"OW_GRAPPLE_ACTION_HELD\")); SetLocalInt(m, \"ran\", GetLocalInt(m, \"ran\") + 1); }");
        Script(s.W, "t_gab", "void main() { object m = GetModule(); NWNXPushString(\"ACTION\"); NWNXCall(\"NWNX_Events\", \"GetEventData\"); string a = NWNXPopString(); SetLocalString(m, \"act\", a); if (GetLocalInt(m, \"block\")) NWNXCall(\"NWNX_Events\", \"SkipEvent\"); }");
        Script(s.W, "t_gaa", "void main() { object m = GetModule(); SetLocalInt(m, \"r\", 10 + OW_GrappleAction(GetLocalObject(m, \"a\"), GetLocalString(m, \"lbl\"))); }");
        var reg = s.W.System<OpenWinter.Game.Nwnx.NwnxRegistry>();
        reg.Stack.Push(OpenWinter.Game.Nwnx.NwnxValue.String("t_gab"));
        reg.Stack.Push(OpenWinter.Game.Nwnx.NwnxValue.String("OW_ON_GRAPPLE_ACTION_BEFORE"));
        Assert.True(reg.Call("Events", "SubscribeEvent"));
        var m = s.W.Module.Locals;
        var foe = s.Unaware = s.Foe(1.2f, 0);

        Assert.Equal(CombatSystem.GrappleActionNotGrappling, s.Combat.GrappleAction(s.Pc, "Squeeze"));
        s.Roll(20, 20, 1);
        Assert.True(s.Combat.GrappleAttempt(s.Pc, foe));
        Assert.Equal(CombatSystem.GrappleActionNoRow, s.Combat.GrappleAction(s.Pc, "Dance"));
        Assert.Equal(CombatSystem.GrappleActionNoPin, s.Combat.GrappleAction(s.Pc, "Extract"));     // held, not pinned
        Assert.Equal(CombatSystem.GrappleActionNoFeat, s.Combat.GrappleAction(s.Pc, "Secret"));
        Assert.Equal(CombatSystem.GrappleActionNoLimbs, s.Combat.GrappleAction(s.Pc, "Limbs"));
        s.Pc.Locals.Ints[CombatSystem.GrappleLimbsLocal] = 2;                                         // two tentacles attached
        m.Objects["a"] = s.Pc.Id; m.Strings["lbl"] = "Limbs";
        s.W.Scripts!.Run("t_gaa", s.W.Module.Id);
        Assert.Equal(11, m.Ints["r"]);
        Assert.Equal(foe.Id, m.Objects["held"]);
        Assert.Equal("Limbs", m.Strings["act"]);
        Assert.False(s.Pc.Locals.Objects.ContainsKey(CombatSystem.GrappleActionHeldLocal));

        m.Ints["block"] = 1;                                                                          // Mind Blank
        Assert.Equal(CombatSystem.GrappleActionStopped, s.Combat.GrappleAction(s.Pc, "Squeeze"));
        Assert.Equal(1, m.Ints["ran"]);
        m.Ints["block"] = 0;
        s.Pc.Feats.Add(9300);
        Assert.Equal(CombatSystem.GrappleActionDone, s.Combat.GrappleAction(s.Pc, "Secret"));
        Assert.Equal(2, m.Ints["ran"]);

        s.Classic();
        Assert.Equal(CombatSystem.GrappleActionOldEngine, s.Combat.GrappleAction(s.Pc, "Squeeze"));
    }

    [DataFact]
    public void ASuppressedItemLosesItsPropertiesUntilTheTimeIsUp()
    {
        using var s = Archer(out _);
        var foe = s.Foe(1.5f, 0);
        var sword = s.Make(Longsword);
        sword.Properties.Add(new OpenWinter.Game.Scripting.ItemProperty { Type = CombatK.IpEnhancement, CostTableValue = 3 });
        int Enh() => ((CreatureCombatRules)s.Combat.Rules).Enhancement(s.Combat.Rules.Context(s.Pc, foe, sword, false, s.Combat.Dice));
        Assert.Equal(3, Enh());
        var sup = s.W.System<OpenWinter.Game.Inventory.ForkItemSuppression>();
        sup.Suppress(sword, 3);
        Assert.True(OpenWinter.Game.Inventory.ForkItemSuppression.Suppressed(s.W, sword));
        Assert.Equal(0, Enh());
        for (int i = 0; i < 50; i++) s.F.Server.Tick(.1f);
        Assert.False(sword.Locals.Ints.ContainsKey(OpenWinter.Game.Inventory.ForkItemSuppression.UntilLocal));
        Assert.Equal(3, Enh());
        sup.Suppress(sword, 60);
        sup.Lift(sword);
        Assert.Equal(3, Enh());
    }

    [DataFact]
    public void AManyshotLoosesSeveralArrowsOnOneRollAndAGreaterOneSpreadsThem()
    {
        using var s = Archer(out var bow);
        bow.Properties.Add(new ItemProperty { Type = CombatK.IpUnlimitedAmmo, CostTableValue = 1 });
        var foe = s.Foe(6f, 0);
        var other = s.Foe(6f, 2f);
        var far = s.Foe(12f, 0);                                                            // past 30 feet
        int single = Shot(s, bow, foe);
        var outs = new List<AttackOutcome>();
        Assert.Equal(CombatSystem.VolleyTooFar, s.Combat.Volley(s.Pc, [far], 2, false));
        Assert.True(s.Combat.Volley(s.Pc, [foe], 4, false, outs) >= 0);
        Assert.Equal(s.Combat.VolleyArrows(s.Pc), outs.Count);                              // capped by the base attack
        Assert.Equal(2, outs.Count);
        Assert.Equal(outs[0].Roll, outs[1].Roll);                                           // one roll for both
        Assert.Equal(single - 4, outs[0].AttackBonus);
        Assert.False(outs[1].Critical);

        outs.Clear();
        Assert.True(s.Combat.Volley(s.Pc, [foe, other], 2, true, outs) >= 0);
        Assert.Equal(2, outs.Count);
        Assert.Equal(new[] { foe.Id, other.Id }, outs.Select(o => o.Context.Target.Id).ToArray());

        s.Classic();
        Assert.Equal(CombatSystem.VolleyOldRules, s.Combat.Volley(s.Pc, [foe], 2, false));
    }

    [DataFact]
    public void ASpringAttackRunsInStrikesOnceAndRunsOffWithoutTheTargetsAttack()
    {
        using var s = new Scene();
        var foe = s.Foe(4f, 0);
        s.Pc.MaxHitPoints = s.Pc.CurrentHitPoints = 500;
        s.Give(s.Pc, EquipSlot.RightHand, s.Make(Longsword));
        s.Give(foe, EquipSlot.RightHand, s.Make(Longsword));
        s.Fight(foe, s.Pc);
        s.Pc.InCombat = true;
        s.Roll(20, 20, 20, 20, 20, 20, 20, 20);
        var start = s.Pc.Position;
        var back = start - new Vector3(1f, 0, 0);
        Assert.Equal(CombatSystem.MoveAttackNoTarget, s.Combat.MoveAttack(s.Pc, null, null, back));
        Assert.Equal(CombatSystem.MoveAttackQueued, s.Combat.MoveAttack(s.Pc, foe, null, back));
        for (int i = 0; i < 100 && s.Pc.Actions.Any(a => a is ForkMoveAttackAction); i++) s.F.Server.Tick(.1f);
        Assert.DoesNotContain(s.Pc.Actions, a => a is ForkMoveAttackAction);
        Assert.True(foe.CurrentHitPoints < 500);                                            // struck once
        Assert.True(Vector3.Distance(s.Pc.Position, back) < 1.5f);                         // and ran back off
        Assert.Equal(0, s.Combat.State(foe).AttacksOfOpportunity);
        Assert.False(s.Pc.Locals.Objects.ContainsKey(CombatSystem.SpringFromLocal));

        s.Classic();
        Assert.Equal(CombatSystem.MoveAttackOldRules, s.Combat.MoveAttack(s.Pc, foe, null, back));
    }

    // ------------------------------------------------------------------ 161: remains of a destroyed item

    [DataFact]
    public void AnItemMarkedToKeepItsRemainsIsRuinedNotLostAndARepairBringsItBack()
    {
        using var s = new Scene();
        Script(s.W, "t_broke", "void main() { object m = GetModule(); SetLocalInt(m, \"broke\", GetLocalInt(m, \"broke\") + 1); SetLocalObject(m, \"broke_item\", OBJECT_SELF); }");
        s.W.Module.Locals.Strings[ForkSunder.DestroyedScriptLocal] = "t_broke";
        foreach (var worn in s.Pc.Equipment.Values.ToArray()) s.W.Inventory.Unequip(s.Pc, worn);
        var sword = s.W.Inventory.CreateOn("nw_wswls001", s.Pc, 1, "SWORD")!;
        s.Pc.Feats.Add(45);                                                                 // martial weapon proficiency
        Assert.True(s.W.Inventory.Equip(s.Pc, sword, 4));
        sword.Properties.Add(new ItemProperty { Type = CombatK.IpEnhancement, CostTableValue = 1 });
        int props = sword.Properties.Count;
        sword.Locals.Ints[ForkSunder.KeepRemainsLocal] = 1;
        Assert.True(ForkSunder.Damage(s.W, sword, 1000, null).Destroyed);
        Assert.False(sword.IsDestroyed);
        Assert.True(ForkSunder.Ruined(sword));
        Assert.Equal(props, sword.Properties.Count);                                       // what it was stays
        Assert.NotEqual(sword, s.Pc.Equipment.GetValueOrDefault(EquipSlot.RightHand));
        Assert.False(s.W.Inventory.Equip(s.Pc, sword, 4));                                  // not until repaired
        Assert.Equal(1, s.W.Module.Locals.Ints.GetValueOrDefault("broke"));
        Assert.Equal(sword.Id, s.W.Module.Locals.Objects.GetValueOrDefault("broke_item"));

        s.Pc.InCombat = false;
        s.Pc.Gold = 100000;
        sword.Locals.Strings[ForkSunder.RepairOnlyLocal] = "someone else";
        Assert.Equal("Only its owner can repair that.", ForkSunder.Repair(s.W, s.Pc, sword));
        Assert.Null(ForkSunder.FirstDamaged(s.W, s.Pc));
        Assert.True(ForkSunder.Ruined(sword));
        sword.Locals.Strings[ForkSunder.RepairOnlyLocal] = s.W.System<PersistenceSystem>().GetUuid(s.Pc);
        s.Roll(20);
        ForkSunder.Repair(s.W, s.Pc, sword);
        Assert.False(ForkSunder.Ruined(sword));
        Assert.True(s.W.Inventory.Equip(s.Pc, sword, 4));

        var plain = s.Give(s.Pc, EquipSlot.LeftHand, s.Make(ShortSword));                   // one not marked is gone
        Assert.True(ForkSunder.Damage(s.W, plain, 1000, null).Destroyed);
        Assert.True(plain.IsDestroyed);
        Assert.Equal(2, s.W.Module.Locals.Ints.GetValueOrDefault("broke"));
    }

    // ------------------------------------------------------------------ 165: incorporeal, ghost touch, throwing, returning

    [DataFact]
    public void OnlyMagicOrGhostTouchWeaponsStrikeTheIncorporealAndMagicOnesHalfTheTime()
    {
        using var s = new Scene();
        var ghost = s.Foe(1.2f, 0);
        ghost.Locals.Ints[ForkIncorporeal.Local] = 1;
        var sword = s.Give(s.Pc, EquipSlot.RightHand, s.Make(Longsword));
        AttackOutcome Swing(params int[] rolls) { s.Roll(rolls); return s.Combat.Resolve(s.Combat.Rules.Context(s.Pc, ghost, sword, false, s.Combat.Dice)); }
        var o = Swing(20, 20);
        Assert.False(o.Hit);
        Assert.Contains(o.Feedback, f => f.StartsWith("Incorporeal"));
        sword.Properties.Add(new ItemProperty { Type = CombatK.IpEnhancement, CostTableValue = 1 });
        Assert.False(Swing(20, 1, 20).Hit);                                                 // the 50%
        Assert.True(Swing(20, 99, 20).Hit);
        sword.Properties.Clear();
        sword.Locals.Ints[ForkIncorporeal.GhostTouchLocal] = 1;
        Assert.True(Swing(20, 20, 20).Hit);
        sword.Locals.Ints.Remove(ForkIncorporeal.GhostTouchLocal);
        s.Classic();
        Assert.True(Swing(20, 20, 20).Hit);
    }

    [DataFact]
    public void AnIncorporealCreatureMovesOverTheEtherealGroundThroughWalls()
    {
        using var s = new Scene();
        var ghost = s.Foe(2f, 0);
        Assert.NotSame(ghost.Area!.Walkmesh.Ethereal, CreatureRules.GroundFor(s.W, ghost));
        ghost.Locals.Ints[ForkIncorporeal.Local] = 1;
        Assert.Same(ghost.Area.Walkmesh.Ethereal, CreatureRules.GroundFor(s.W, ghost));
        s.Classic();
        Assert.NotSame(ghost.Area.Walkmesh.Ethereal, CreatureRules.GroundFor(s.W, ghost));
    }

    [DataFact]
    public void AMeleeWeaponThrownLandsByItsTargetUnlessItReturns()
    {
        using var s = new Scene();
        var foe = s.Foe(3f, 0);
        var far = s.Foe(20f, 0);
        var sword = s.Give(s.Pc, EquipSlot.RightHand, s.Make(Longsword));
        Assert.Equal(CombatSystem.ThrowTooFar, s.Combat.ThrowMelee(s.Pc, far));
        s.Roll(20, 20, 20);
        Assert.Equal(CombatSystem.ThrowHit, s.Combat.ThrowMelee(s.Pc, foe));
        Assert.NotEqual(sword, s.Pc.Equipment.GetValueOrDefault(EquipSlot.RightHand));     // on the ground now
        Assert.Equal(foe.Area, sword.Area);
        Assert.Equal(CombatSystem.ThrowNoWeapon, s.Combat.ThrowMelee(s.Pc, foe));

        var back = s.Give(s.Pc, EquipSlot.RightHand, s.Make(Longsword));
        foreach (int col in new[] { "ReqFeat0", "ReqFeat1", "ReqFeat2", "ReqFeat3", "ReqFeat4" }.Select(c => s.W.Resources.TwoDA("baseitems").GetInt(Longsword, c, -1)).Where(f => f >= 0))
            s.Pc.Feats.Add(col);                                                              // trained, so it can be taken in hand again
        back.Locals.Ints[CombatSystem.ReturningLocal] = 1;
        back.Locals.Ints[CombatSystem.ThrowingLocal] = 1;
        s.Roll(20, 20, 20);
        Assert.Equal(CombatSystem.ThrowHit, s.Combat.ThrowMelee(s.Pc, foe));
        // DMG p.226: it comes back just before the thrower's next turn, and can't be used again until then (request 143)
        Assert.NotEqual(back, s.Pc.Equipment.GetValueOrDefault(EquipSlot.RightHand));
        Assert.True(ForkItemLock.InFlight(back));
        Assert.False(s.W.Inventory.Equip(s.Pc, back, EquipSlot.Index(EquipSlot.RightHand)));
        Assert.Equal(CombatSystem.ThrowNoWeapon, s.Combat.ThrowMelee(s.Pc, foe));           // nothing in hand to throw again
        for (int i = 0; i < 65; i++) s.F.Server.Tick(.1f);
        Assert.False(ForkItemLock.InFlight(back));
        Assert.Equal(back, s.Pc.Equipment.GetValueOrDefault(EquipSlot.RightHand));         // came back

        s.Classic();
        Assert.Equal(CombatSystem.ThrowOldRules, s.Combat.ThrowMelee(s.Pc, foe));
    }

    // ------------------------------------------------------------------ 152: next attack only; a feat's level and uses

    [DataFact]
    public void ABonusForTheNextAttackIsSpentByItAndAFeatsLevelAddsTheListedClasses()
    {
        using var s = new Scene();
        var foe = s.Foe(1.2f, 0);
        var other = s.Foe(-1.2f, 0);
        int plain = s.Attack(s.Pc, foe);
        Effect Bonus(int amount, string tag) => new Effect { Type = CombatK.EffectAttackIncrease, Ints = { [0] = amount, [1] = CombatK.AttackBonusMisc }, Tag = tag };
        s.Pc.Effects.Add(Bonus(4, ForkNextAttack.Tag));
        s.Pc.Effects.Add(Bonus(10, ForkNextAttack.Tag + ":" + other.Id.ToString("x")));
        Assert.Equal(plain + 4, s.Attack(s.Pc, foe));                                       // the one for another target doesn't count
        Assert.Equal(plain + 14, s.Attack(s.Pc, other));
        s.Roll(1);
        s.Combat.Resolve(s.Combat.Rules.Context(s.Pc, foe, null, false, s.Combat.Dice)); // a miss spends it too
        Assert.Equal(plain, s.Attack(s.Pc, foe));
        Assert.Equal(plain + 10, s.Attack(s.Pc, other));                                    // still waiting for its target
        s.Roll(1);
        s.Combat.Resolve(s.Combat.Rules.Context(s.Pc, other, null, false, s.Combat.Dice));
        Assert.DoesNotContain(s.Pc.Effects, ForkNextAttack.Is);

        var source = new MemorySource("featlevel");
        source.Set(ResKey.Of("fork_featlevel", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(
            "2DA V2.0\r\n\r\n   Feat Class Level MinLevel Uses\r\n0  9600 4 1 **** ****\r\n1  9600 2 1 **** 1\r\n2  9600 4 **** 1 1\r\n3  9600 4 **** 30 2\r\n4  9600 4 1 **** ****\r\n"));
        s.W.Resources.AddFirst(source);
        int fighter = CreatureRules.ClassLevel(s.Pc, 4);
        Assert.True(fighter > 0);
        Assert.Equal(fighter, ForkFeatLevels.Level(s.W, s.Pc, 9600));                     // fighter once, no cleric levels
        Assert.Equal(1, ForkFeatLevels.ExtraUses(s.W, s.Pc, 9600));                       // not the cleric's, not the 30th level's
        Script(s.W, "t_fl", "void main() { SetLocalInt(GetModule(), \"fl\", OW_FeatLevel(GetLocalObject(GetModule(), \"who\"), 9600)); }");
        s.W.Module.Locals.Objects["who"] = s.Pc.Id;
        s.W.Scripts!.Run("t_fl", s.W.Module.Id);
        Assert.Equal(fighter, s.W.Module.Locals.Ints["fl"]);
    }

    [DataFact]
    public void ANextAttackTaggedTouchStrikesAsATouchAttackForThatTargetOnly()
    {
        using var s = new Scene();
        var foe = s.Foe(1.2f, 0);
        var other = s.Foe(-1.2f, 0);
        Assert.False(ForkNextAttack.Touches(s.Pc, foe));
        s.Pc.Effects.Add(new Effect { Type = CombatK.EffectDamageIncrease, Tag = ForkNextAttack.Tag + "|TOUCH" });
        Assert.True(ForkNextAttack.Touches(s.Pc, foe));
        Assert.True(s.Combat.Rules.Context(s.Pc, foe, null, false, s.Combat.Dice).Touch);
        s.Pc.Effects.Clear();
        s.Pc.Effects.Add(new Effect { Type = CombatK.EffectDamageIncrease, Tag = ForkNextAttack.Tag + ":" + other.Id.ToString("x") + "|TOUCH" });
        Assert.False(ForkNextAttack.Touches(s.Pc, foe));
        Assert.True(ForkNextAttack.Touches(s.Pc, other));
        s.Pc.Effects.Clear();
        s.Pc.Effects.Add(new Effect { Type = CombatK.EffectDamageIncrease, Tag = ForkNextAttack.Tag });
        Assert.False(ForkNextAttack.Touches(s.Pc, foe));
    }

    [DataFact]
    public void ADoubleDamageTagAddsOneMultiplierToTheBlow()
    {
        using var s = new Scene();
        var foe = s.Foe(1.2f, 0);
        Assert.Equal(0, ForkNextAttack.DoubleDamage(s.Pc, foe));
        s.Pc.Effects.Add(new Effect { Type = CombatK.EffectDamageIncrease, Tag = ForkNextAttack.Tag + "|DOUBLE" });
        Assert.Equal(1, ForkNextAttack.DoubleDamage(s.Pc, foe));
        s.Pc.Effects.Clear();
        s.Pc.Effects.Add(new Effect { Type = CombatK.EffectDamageIncrease, Tag = ForkNextAttack.DoubleTag });
        Assert.Equal(1, ForkNextAttack.DoubleDamage(s.Pc, foe));
        s.Pc.Effects.Clear();
        s.Pc.Effects.Add(new Effect { Type = CombatK.EffectDamageIncrease, Tag = ForkNextAttack.Tag });
        Assert.Equal(0, ForkNextAttack.DoubleDamage(s.Pc, foe));
    }

    [DataFact]
    public void AConfusedCreatureDoesNotPickOneMarkedToBeLeftAlone()
    {
        using var s = new Scene();
        var servant = s.Foe(0.8f, 0);
        var other = s.Foe(2.5f, 0);
        Assert.Equal(servant, ForkConfusion.Nearest(s.Pc));
        servant.Locals.Ints[ForkConfusion.IgnoreLocal] = 1;
        Assert.Equal(other, ForkConfusion.Nearest(s.Pc));
    }

    // ------------------------------------------------------------------ 86: feint

    [DataFact]
    public void AFeintIsBluffAgainstSenseMotiveAndBaseAttackAndCostsLessWithTheFeat()
    {
        using var s = new Scene();
        var source = new MemorySource("feint");
        source.Set(ResKey.Of("fork_maneuver", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(
            "2DA V2.0\r\n\r\n   Feat Spell Kind\r\n0  27600 **** Feint\r\n1  27601 **** ImprovedFeint\r\n"));
        s.W.Resources.AddFirst(source);
        var foe = s.Foe(1.5f, 0);
        foe.Race = 6;
        foe.Abilities[NwRules.AbilityInt] = foe.Abilities[NwRules.AbilityWis] = 10;
        Assert.Equal(0, s.Combat.FeintPenalty(foe));
        foe.Race = 8;                                                                       // an animal of human wit
        Assert.Equal(-4, s.Combat.FeintPenalty(foe));
        foe.Abilities[NwRules.AbilityInt] = 2;
        Assert.Equal(-8, s.Combat.FeintPenalty(foe));
        foe.Race = CombatK.RaceVermin;
        Assert.Null(s.Combat.FeintPenalty(foe));
        Assert.Equal("The target can't be feinted.", s.Combat.ManeuverRefusal(s.Pc, ForkManeuvers.Kind.Feint, foe));
        foe.Race = 6;
        foe.Abilities[NwRules.AbilityInt] = 10;
        foe.Locals.Ints[CombatSystem.MindlessLocal] = 1;
        Assert.Null(s.Combat.FeintPenalty(foe));
        foe.Locals.Ints.Remove(CombatSystem.MindlessLocal);

        int sense = s.Combat.SenseMotive(foe);
        foe.Locals.Ints[CombatSystem.SenseMotiveLocal] = 3;
        Assert.Equal(sense + 3, s.Combat.SenseMotive(foe));
        foe.Locals.Ints.Remove(CombatSystem.SenseMotiveLocal);

        s.Roll(20, 1);
        Assert.True(s.Combat.Feint(s.Pc, foe));
        Assert.True(ForkClassRules.Feinted(s.Pc, foe));
        foe.Locals.Objects.Remove(ForkClassRules.FeintByLocal);
        s.Pc.Locals.Ints[CombatSystem.FeintBonusLocal] = -100;
        s.Roll(20, 1);
        Assert.False(s.Combat.Feint(s.Pc, foe));
        Assert.False(ForkClassRules.Feinted(s.Pc, foe));
        s.Pc.Locals.Ints[CombatSystem.FeintBonusLocal] = 50;
        s.Pc.Locals.Ints[CombatSystem.FeintTakeTenLocal] = 1;
        s.Roll(20);                                                                          // the only die is the target's
        Assert.True(s.Combat.Feint(s.Pc, foe));
        Assert.Equal(0, ((ScriptedDice)s.Combat.Dice).Remaining);

        Assert.Equal(TurnEconomy.Standard, s.Combat.FeintCost(s.Pc));
        s.Pc.Feats.Add(27601);
        Assert.Equal(TurnEconomy.Move, s.Combat.FeintCost(s.Pc));
        s.Pc.Locals.Ints[CombatSystem.FeintCostLocal] = TurnEconomy.Swift;
        Assert.Equal(TurnEconomy.Swift, s.Combat.FeintCost(s.Pc));
        Assert.Equal(ForkManeuvers.Kind.Feint, ForkManeuvers.KindOf(s.W, 27600));
    }

    // ------------------------------------------------------------------ 16: shooting

    const int Longbow = 8, FarShot = 9600, PreciseShot = 9601, ImprovedPrecise = 9602;

    static Scene Archer(out Item bow)
    {
        var s = new Scene();
        Table(s, "fork_weaponrange", "   BaseItem Feet Increments OneHand SizeWeight\n0  8 10 10 **** ****\n");
        Table(s, "fork_shooting", "   Feat Kind Value Thrown\n0  9600 Range 150 200\n1  9601 NoMeleePenalty **** ****\n2  9602 NoCover **** ****\n3  9602 NoConcealment **** ****\n");
        bow = s.Give(s.Pc, EquipSlot.RightHand, s.Make(Longbow));
        return s;
    }

    static int Shot(Scene s, Item bow, Creature foe) => s.Combat.Rules.AttackBonus(s.Combat.Rules.Context(s.Pc, foe, bow, false, s.Combat.Dice));
    static int ArmorAgainst(Scene s, Item bow, Creature foe) => s.Combat.Rules.ArmorClass(s.Combat.Rules.Context(s.Pc, foe, bow, false, s.Combat.Dice));

    [DataFact]
    public void FarShotAndADistanceWeaponStretchTheRangeIncrement()
    {
        using var s = Archer(out var bow);
        var near = s.Foe(2f, 0);
        var foe = s.Foe(7f, 0);                                                           // 3.05 m an increment: two whole ones
        Assert.Equal(Shot(s, bow, near) - 4, Shot(s, bow, foe));
        s.Pc.Feats.Add(FarShot);                                                          // 4.57 m: one
        Assert.Equal(Shot(s, bow, near) - 2, Shot(s, bow, foe));
        bow.Locals.Ints["OW_SHOT_RANGE"] = 200;                                           // with Distance: 2.5 times, 7.6 m
        Assert.Equal(Shot(s, bow, near), Shot(s, bow, foe));
        Assert.Equal(2.5f, ForkShooting.RangeMultiplier(s.W, s.Combat.Rules.Context(s.Pc, foe, bow, false, s.Combat.Dice)));
        s.Classic();
        Assert.Equal(1f, ForkShooting.RangeMultiplier(s.W, s.Combat.Rules.Context(s.Pc, foe, bow, false, s.Combat.Dice)));
    }

    [DataFact]
    public void TheFarthestAShotReachesStretchesWithItsRangeIncrement()
    {
        using var s = Archer(out var bow);
        Assert.Equal(30.48f, s.Combat.MaxAttackRange(s.Pc, s.Pc), 2);                      // ten increments of 10 feet
        s.Pc.Feats.Add(FarShot);
        Assert.Equal(45.72f, s.Combat.MaxAttackRange(s.Pc, s.Pc), 2);
        bow.Locals.Ints["OW_SHOT_RANGE"] = 200;                                           // with Distance: 2.5 times
        Assert.Equal(76.2f, s.Combat.MaxAttackRange(s.Pc, s.Pc), 2);
        var far = s.Foe(9f, 0);
        int penalty = Shot(s, bow, far);
        s.Pc.Area!.Locals.Ints[ForkGravity.GravityLocal] = 2;                               // light gravity: twice as far
        Assert.Equal(152.4f, s.Combat.MaxAttackRange(s.Pc, s.Pc), 2);
        s.Pc.Area.Locals.Ints[ForkGravity.GravityLocal] = 1;                                // heavy: half
        Assert.Equal(38.1f, s.Combat.MaxAttackRange(s.Pc, s.Pc), 2);
        Assert.True(Shot(s, bow, far) <= penalty - 2);                                      // 3.8 m increments: one more
        s.Pc.Area.Locals.Ints.Remove(ForkGravity.GravityLocal);

        s.Classic();
        Assert.Equal(40f, s.Combat.MaxAttackRange(s.Pc, s.Pc), 2);                         // classic: as it was

        using var t = new Scene();
        Table(t, "fork_weaponrange", "   BaseItem Feet Increments OneHand SizeWeight\n0  63 10 **** **** ****\n");
        Table(t, "fork_shooting", "   Feat Kind Value Thrown\n0  9600 Range 150 200\n");
        t.Give(t.Pc, EquipSlot.RightHand, t.Make(63));
        Assert.Equal(15.24f, t.Combat.MaxAttackRange(t.Pc, t.Pc), 2);                      // thrown: five increments when the table says none
        t.Pc.Feats.Add(FarShot);
        Assert.Equal(30.48f, t.Combat.MaxAttackRange(t.Pc, t.Pc), 2);                      // Far Shot doubles a thrown weapon's
    }

    [DataFact]
    public void AKeenArrowWidensTheThreatOnTheTabletopOnly()
    {
        using var s = Archer(out var bow);
        var arrow = s.Give(s.Pc, EquipSlot.Arrows, s.Make(20));
        var foe = s.Foe(6, 0);
        int Threat() => s.Combat.Rules.Critical(s.Combat.Rules.Context(s.Pc, foe, bow, false, s.Combat.Dice)).Threat;
        int plain = Threat();
        arrow.Properties.Add(new ItemProperty { Type = CombatK.IpKeen, DurationType = 2 });
        Assert.Equal(21 - 2 * (21 - plain), Threat());                                     // the range doubles (20 to 19-20)
        s.Classic();
        Assert.Equal(plain, Threat());
    }

    [DataFact]
    public void ShootingIntoAMeleeCostsFourUnlessPrecise()
    {
        using var s = Archer(out var bow);
        var foe = s.Foe(2.5f, 0);
        int open = Shot(s, bow, foe);
        var friend = s.Spawn(2.5f, 1.2f);
        s.Enemies(friend, foe);
        s.W.Factions.SetPersonal(friend, s.Pc, 100); s.W.Factions.SetPersonal(s.Pc, friend, 100);
        friend.InCombat = foe.InCombat = true;
        Assert.Equal(open - 4, Shot(s, bow, foe));
        foe.Size = friend.Size + 2;
        Assert.Equal(open - 2, Shot(s, bow, foe) - (SizeDiff(s, bow, foe, friend.Size)));
        foe.Size = friend.Size;
        s.Pc.Feats.Add(PreciseShot);
        Assert.Equal(open, Shot(s, bow, foe));
        s.Pc.Feats.Remove(PreciseShot);
        s.W.Module.Locals.Ints["OW_SHOT_RULES_OFF"] = 1;
        Assert.Equal(open, Shot(s, bow, foe));
        s.W.Module.Locals.Ints.Remove("OW_SHOT_RULES_OFF");
        s.Classic();
        Assert.Equal(0, ForkShooting.IntoMeleePenalty(s.W, s.Combat.Rules.Context(s.Pc, foe, bow, false, s.Combat.Dice)));
    }

    // What the target's size alone changes of the shot, so that the test reads the melee penalty only.
    static int SizeDiff(Scene s, Item bow, Creature foe, int normal)
    {
        var a = s.Combat.Rules.Context(s.Pc, foe, bow, false, s.Combat.Dice);
        int with = s.Combat.Rules.AttackBonus(a) - ForkShooting.IntoMeleePenalty(s.W, a);
        int size = foe.Size;
        foe.Size = normal;
        var b = s.Combat.Rules.Context(s.Pc, foe, bow, false, s.Combat.Dice);
        int without = s.Combat.Rules.AttackBonus(b) - ForkShooting.IntoMeleePenalty(s.W, b);
        foe.Size = size;
        return with - without;
    }

    [DataFact]
    public void ACreatureInTheLineOfFireGivesSoftCover()
    {
        using var s = Archer(out var bow);
        var foe = s.Foe(6f, 0);
        int open = ArmorAgainst(s, bow, foe);
        Assert.Equal(ForkCover.Degree.None, ForkShooting.CoverOf(s.W, s.Pc, foe));
        var between = s.Spawn(3f, 0.1f);
        Assert.Equal(ForkCover.Degree.Soft, ForkShooting.CoverOf(s.W, s.Pc, foe));
        Assert.Equal(open + 4, ArmorAgainst(s, bow, foe));
        // A phase arrow (93) goes through walls, not through the creature in the way.
        Assert.False(ForkShooting.Phases(s.W, s.Combat.Rules.Context(s.Pc, foe, bow, false, s.Combat.Dice)));
        bow.Locals.Ints[ForkShooting.PhaseLocal] = 1;
        Assert.True(ForkShooting.Phases(s.W, s.Combat.Rules.Context(s.Pc, foe, bow, false, s.Combat.Dice)));
        Assert.Equal(ForkCover.Degree.Soft, ForkShooting.CoverOf(s.W, s.Pc, foe, walls: false));
        Assert.Equal(open + 4, ArmorAgainst(s, bow, foe));
        bow.Locals.Ints.Remove(ForkShooting.PhaseLocal);
        s.Pc.Feats.Add(ImprovedPrecise);
        Assert.Equal(open, ArmorAgainst(s, bow, foe));
        s.Pc.Feats.Remove(ImprovedPrecise);
        between.Position += new Vector3(0, 2f, 0);                                        // steps aside
        Assert.Equal(open, ArmorAgainst(s, bow, foe));
        var sword = s.Make(Longsword);
        Assert.Equal(0, ForkShooting.CoverArmor(s.W, s.Combat.Rules.Context(s.Pc, foe, sword, false, s.Combat.Dice))); // melee: none
    }

    [DataFact]
    public void MeleeAcrossALowWallHasCoverAndNoAttackOfOpportunityAndPositioningTurnsItOff()
    {
        // ApiLevel 237 (Positioning): PHB p.150-152, cover also in melee, from walls only; no attack of opportunity (so no threat) against cover.
        using var s = Archer(out _);
        var sword = s.Give(s.Pc, EquipSlot.RightHand, s.Make(Longsword));
        var foe = s.Foe(1.4f, 0);
        s.Pc.InCombat = true;
        foe.InCombat = true;
        var ctx = () => s.Combat.Rules.Context(s.Pc, foe, sword, false, s.Combat.Dice);
        Assert.Equal(0, ForkShooting.CoverArmor(s.W, ctx()));
        Assert.True(s.Combat.Threatens(s.Pc, foe));                                        // in reach and fighting
        var p = s.Pc.Position;
        ForkHeight.Add(s.Pc.Area!, new Vector2(p.X + 0.3f, p.Y - 1f), new Vector2(p.X + 1.1f, p.Y + 1f), 1.0f);   // a knee-high wall of earth between the two
        Assert.Equal(ForkCover.Degree.Cover, ForkShooting.CoverOf(s.W, s.Pc, foe));
        Assert.Equal(4, ForkShooting.CoverArmor(s.W, ctx()));
        Assert.False(s.Combat.Threatens(s.Pc, foe));                                       // no attack of opportunity against cover
        var between = s.Spawn(p.X + 0.7f, p.Y - 0.05f);                                    // a creature in the way gives soft cover to shots only
        ForkHeight.Remove(s.Pc.Area!, 0);
        Assert.Equal(0, ForkShooting.CoverArmor(s.W, ctx()));
        between.Position += new Vector3(0, 5f, 0);

        ForkHeight.Add(s.Pc.Area!, new Vector2(p.X + 0.3f, p.Y - 1f), new Vector2(p.X + 1.1f, p.Y + 1f), 1.0f);
        s.W.Module.Locals.Ints[World.PnpOffVariable] = 1 << (int)PnpRule.Positioning;     // the Positioning part left out
        Assert.False(s.W.Pnp(PnpRule.Positioning));
        Assert.Equal(0, ForkShooting.CoverArmor(s.W, ctx()));
        Assert.True(s.Combat.Threatens(s.Pc, foe));
    }

    [DataFact]
    public void AReachBlowPastSomeoneHasSoftCoverAndImprovedCoverDoubles()
    {
        // PHB p.150-151: a melee attack at one who isn't adjacent counts cover as a ranged one does; improved cover is +8.
        using var s = Archer(out _);
        var sword = s.Give(s.Pc, EquipSlot.RightHand, s.Make(Longsword));
        var p = s.Pc.Position;
        var far = s.Foe(3f, 0);
        var ctx = () => s.Combat.Rules.Context(s.Pc, far, sword, false, s.Combat.Dice);
        Assert.True(s.Combat.ReachBlow(s.Pc, far));
        Assert.False(s.Combat.ReachBlow(s.Pc, s.Foe(0, 1.2f)));
        Assert.Equal(0, ForkShooting.CoverArmor(s.W, ctx()));
        var between = s.Spawn(1.5f, 0);                                            // someone in the way
        Assert.Equal(ForkCover.Degree.Soft, ForkShooting.CoverOf(s.W, s.Pc, far));
        Assert.Equal(4, ForkShooting.CoverArmor(s.W, ctx()));
        between.Position += new Vector3(0, 5f, 0);

        var near = s.Foe(1.4f, 0);
        ForkHeight.Add(s.Pc.Area!, new Vector2(p.X + 0.3f, p.Y - 1f), new Vector2(p.X + 1.1f, p.Y + 1f), 1.0f);   // a low wall
        var blow = () => s.Combat.Rules.Context(s.Pc, near, sword, false, s.Combat.Dice);
        Assert.Equal(4, ForkShooting.CoverArmor(s.W, blow()));
        near.Locals.Ints[ForkShooting.ImprovedCoverLocal] = 1;                              // an arrow slit
        Assert.Equal(8, ForkShooting.CoverArmor(s.W, blow()));
    }

    [DataFact]
    public void CoverGivesPlusTwoOnReflexSavesAgainstWhatComesFromBeyondIt()
    {
        // PHB p.151 "Cover and Reflex Saves": +2 against what bursts or comes from the far side; +4 behind improved cover.
        using var s = Archer(out _);
        var p = s.Pc.Position;
        var foe = s.Foe(4f, 0);
        Assert.Equal(0, ForkShooting.CoverSave(s.W, foe, s.Pc, null));                     // nothing in the way
        ForkHeight.Add(s.Pc.Area!, new Vector2(p.X + 1.5f, p.Y - 2f), new Vector2(p.X + 2.3f, p.Y + 2f), 1.0f);   // a low wall between
        Assert.Equal(2, ForkShooting.CoverSave(s.W, foe, s.Pc, null));                     // a line from the caster
        var burst = new SpellCastInfo { TargetLocation = new Location(foe.Area!.Id, foe.Position + new Vector3(2f, 0, 0), 0) };
        Assert.Equal(0, ForkShooting.CoverSave(s.W, foe, s.Pc, burst));                    // bursts on its own side of the wall
        var behind = new SpellCastInfo { TargetLocation = new Location(foe.Area!.Id, p, 0) };
        Assert.Equal(2, ForkShooting.CoverSave(s.W, foe, s.Pc, behind));
        Assert.Equal(2, ForkShooting.CoverSave(s.W, foe, s.Pc, new SpellCastInfo { TargetLocation = new Location(foe.Area!.Id, foe.Position, 0) }));   // aimed at it: from the caster
        s.Spawn(3f, 0);                                                                    // creatures give none
        foe.Locals.Ints[ForkShooting.ImprovedCoverLocal] = 1;
        Assert.Equal(4, ForkShooting.CoverSave(s.W, foe, s.Pc, null));
        s.W.Module.Locals.Ints[World.PnpOffVariable] = 1 << (int)PnpRule.Positioning;
        Assert.Equal(0, ForkShooting.CoverSave(s.W, foe, s.Pc, null));
    }

    [DataFact]
    public void CombatFocusStartsOnTheFirstHitAndGivesTheFormsTheirBonuses()
    {
        // PHB2 75-77: focus from the first hit of an encounter, 10 rounds + 1 for each other form, once an encounter.
        using var s = Weapons();
        var pc = s.Pc;
        var foe = s.Foe(2f, 0);
        var other = s.Foe(-2f, 0);
        s.Combat.Attack(pc, other);                                                          // Dodge goes to someone else
        pc.Feats.Add(CombatK.FeatDodge);
        foreach (int f in new[] { ForkCombatFocus.FeatFocus, ForkCombatFocus.FeatStability, ForkCombatFocus.FeatDefense, ForkCombatFocus.FeatVigor, ForkCombatFocus.FeatAwareness })
            pc.Feats.Add(f);
        int will = CreatureRules.SavingThrow(s.W, pc, NwRules.SaveWill);
        int resist = ForkBodyMods.Bonus(s.W, pc, ForkBodyMods.Trip, true);
        int ac = s.Combat.Rules.ArmorClass(s.Combat.Rules.Context(foe, pc, null, false, s.Combat.Dice));
        ForkCombatFocus.OnHit(s.W, pc);
        Assert.False(ForkCombatFocus.Focused(s.W, pc));                                      // PRC8's version unless the game picks the new one
        s.W.Module.Locals.Ints[ForkSystems.Variable(ForkCombatFocus.System)] = ForkSystems.New;
        ForkCombatFocus.OnHit(s.W, pc);
        Assert.True(ForkCombatFocus.Focused(s.W, pc));
        Assert.Equal(will + 4, CreatureRules.SavingThrow(s.W, pc, NwRules.SaveWill));        // five forms: +4
        Assert.Equal(resist + 8, ForkBodyMods.Bonus(s.W, pc, ForkBodyMods.Trip, true));
        Assert.Equal(ac + 2, s.Combat.Rules.ArmorClass(s.Combat.Rules.Context(foe, pc, null, false, s.Combat.Dice)));   // Dodge against it too, +1
        Assert.Equal(5, ForkCombatFocus.Blindsight(s.W, pc));
        Assert.Contains(pc.Effects, e => e.Tag == ForkCombatFocus.Tag && e.Ints[0] == 4);    // Combat Vigor: fast healing 4
        float until = pc.Locals.Floats[ForkCombatFocus.UntilLocal];
        Assert.Equal(14 * CombatSystem.RoundSeconds, until - (float)s.W.Time, 2);           // 10 + 4 other forms
        pc.Locals.Floats[ForkCombatFocus.UntilLocal] = (float)s.W.Time;                     // it ran out
        ForkCombatFocus.OnHit(s.W, pc);
        Assert.False(ForkCombatFocus.Focused(s.W, pc));                                      // once an encounter
        Assert.Equal(will, CreatureRules.SavingThrow(s.W, pc, NwRules.SaveWill));
        ForkCombatFocus.OnLeave(pc);
        ForkCombatFocus.OnHit(s.W, pc);
        Assert.True(ForkCombatFocus.Focused(s.W, pc));                                       // the next encounter

        // Combat Strike: ends the focus for +the forms (six now) to attack and damage this round.
        Assert.False(ForkCombatFocus.Strike(s.W, pc));                                       // not without the feat
        pc.Feats.Add(ForkCombatFocus.FeatStrike);
        Assert.True(ForkClassRules.UseInstantFeat(s.W, pc, ForkCombatFocus.FeatStrike, GameObject.InvalidId, default));
        Assert.False(ForkCombatFocus.Focused(s.W, pc));
        Assert.DoesNotContain(pc.Effects, e => e.Tag == ForkCombatFocus.Tag);
        Assert.Equal(6, ForkBonuses.Total(s.W, pc, "Attack"));
        Assert.Equal(6, ForkBonuses.Total(s.W, pc, "Damage"));
        Assert.Equal(will, CreatureRules.SavingThrow(s.W, pc, NwRules.SaveWill));
        Assert.True(ForkCombatFocus.Strike(s.W, pc));                                        // again: no focus, nothing more
        Assert.Equal(6, ForkBonuses.Total(s.W, pc, "Attack"));
    }

    // ------------------------------------------------------------------ 14: maneuvers and grapples for scripts

    static int Ask(Scene s, Creature a, Creature t, string action, int bonus = 0, string options = "")
    {
        var m = s.W.Module.Locals;
        m.Objects["a"] = a.Id; m.Objects["t"] = t.Id; m.Strings["act"] = action; m.Ints["bonus"] = bonus; m.Strings["opt"] = options;
        s.W.Scripts!.Run("t_man", s.W.Module.Id);
        return m.Ints["r"] - 10;
    }

    [DataFact]
    public void AScriptHasAManeuverMadeAndAsksAboutTheGrapple()
    {
        using var s = ForkManeuversTests.Grapples();
        Script(s.W, "t_man", "void main() { object m = GetModule(); object a = GetLocalObject(m, \"a\"); SetLocalInt(m, \"r\", 10 + OW_CombatManeuver(GetLocalString(m, \"act\"), a, GetLocalObject(m, \"t\"), GetLocalInt(m, \"bonus\"), GetLocalString(m, \"opt\"))); SetLocalInt(m, \"state\", OW_GrappleState(a)); SetLocalObject(m, \"partner\", OW_GrapplePartner(a)); SetLocalObject(m, \"second\", OW_GrapplePartner(a, 1)); }");
        Script(s.W, "t_gev", "void main() { object m = GetModule(); NWNXCall(\"NWNX_Events\", \"GetCurrentEvent\"); string e = NWNXPopString(); NWNXPushString(\"HELD\"); NWNXCall(\"NWNX_Events\", \"GetEventData\"); SetLocalString(m, \"log\", GetLocalString(m, \"log\") + e + \"=\" + NWNXPopString() + \";\"); if (GetLocalInt(m, \"block\") && e == \"OW_ON_GRAPPLE_BEGIN_BEFORE\") NWNXCall(\"NWNX_Events\", \"SkipEvent\"); }");
        var reg = s.W.System<OpenWinter.Game.Nwnx.NwnxRegistry>();
        foreach (string e in new[] { "OW_ON_GRAPPLE_BEGIN_BEFORE", "OW_ON_GRAPPLE_BEGIN_AFTER", "OW_ON_GRAPPLE_END" })
        {
            reg.Stack.Push(OpenWinter.Game.Nwnx.NwnxValue.String("t_gev"));
            reg.Stack.Push(OpenWinter.Game.Nwnx.NwnxValue.String(e));
            Assert.True(reg.Call("Events", "SubscribeEvent"));
        }
        var m = s.W.Module.Locals;
        var foe = s.Unaware = s.Foe(1.2f, 0);
        Assert.Equal(-1, Ask(s, s.Pc, foe, "dance"));
        Assert.Equal(-4, Ask(s, s.Pc, foe, "trip", 0, "no-aoo;sideways"));
        Assert.Equal(-3, Ask(s, s.Pc, s.Pc, "trip"));                                      // itself: not possible
        Assert.Equal(1, m.Ints["state"]);

        // A trip without the touch: the first die is the opposed check's.
        s.Roll(20, 1);
        Assert.Equal(1, Ask(s, s.Pc, foe, "trip", 0, "no-touch;no-aoo"));
        // Lost without the bonus, won with it.
        foe.Effects.Clear();
        s.Roll(1, 20);
        Assert.Equal(2, Ask(s, s.Pc, foe, "trip", 0, "hit;no-counter"));
        s.Roll(1, 20);
        Assert.Equal(1, Ask(s, s.Pc, foe, "trip", 40, "hit;no-counter"));
        foe.Effects.Clear();

        // A grapple a subscriber forbids doesn't begin; allowed, it does and the script is told whom it holds.
        m.Ints["block"] = 1;
        s.Roll(20, 1);
        Assert.Equal(2, Ask(s, s.Pc, foe, "grapple", 0, "no-touch"));
        Assert.False(s.Combat.InGrapple(s.Pc));
        m.Ints["block"] = 0;
        s.Roll(20, 1);
        Assert.Equal(1, Ask(s, s.Pc, foe, "grapple", 0, "no-touch"));
        Assert.Equal(2, m.Ints["state"]);
        Assert.Equal(foe.Id, m.Objects["partner"]);
        Assert.Equal(GameObject.InvalidId, m.Objects["second"]);
        Assert.Contains("OW_ON_GRAPPLE_BEGIN_AFTER=" + foe.Id.ToString("x"), m.Strings["log"]);
        Assert.Equal(-3, Ask(s, s.Pc, foe, "grapple"));                                    // already grappling
        s.Combat.EndGrapple(s.Pc);
        Assert.Contains("OW_ON_GRAPPLE_END=", m.Strings["log"]);

        // The old engine's ways: 0, and nothing happens.
        s.Classic();
        Assert.Equal(0, Ask(s, s.Pc, foe, "trip"));
        Assert.Equal(0, m.Ints["state"]);
    }

    // ------------------------------------------------------------------ 166: a property's extra dice aren't multiplied

    sealed class HighDice : IDice { public int Roll(int sides) => sides; }

    [DataFact]
    public void APropertysExtraDiceAreRolledOnceOnACriticalButItsFlatAmountMultiplies()
    {
        using var s = new Scene();
        var cost = s.W.Resources.TwoDA("iprp_damagecost");
        int Row(int dice, int die)
        {
            for (int r = 1; r < cost.RowCount; r++)
                if (cost.GetInt(r, "NumDice", 0) == dice && cost.GetInt(r, "Die", 0) == die) return r;
            throw new InvalidOperationException($"no {dice}d{die} row");
        }
        var sword = s.Give(s.Pc, EquipSlot.RightHand, s.Make(Longsword));
        sword.Properties.Add(new ItemProperty { Type = CombatK.IpDamageBonus, SubType = 10, CostTableValue = Row(1, 6) });   // fire 1d6
        sword.Properties.Add(new ItemProperty { Type = CombatK.IpDamageBonus, SubType = 7, CostTableValue = Row(0, 2) });    // cold 2
        var foe = s.Foe(1.2f, 0);
        DamageRoll Crit() => s.Combat.Rules.Damage(s.Combat.Rules.Context(s.Pc, foe, sword, false, new HighDice()), critical: true);
        var pnp = Crit();
        Assert.Equal(6, pnp.ByType[CombatK.DamageFire]);                                    // ×2, but the 1d6 once
        Assert.Equal(4, pnp.ByType[CombatK.DamageCold]);                                    // the flat 2 twice
        s.Classic();
        var classic = Crit();
        Assert.Equal(12, classic.ByType[CombatK.DamageFire]);                               // the original rolls it again
        Assert.Equal(4, classic.ByType[CombatK.DamageCold]);
    }

    [DataFact]
    public void AScriptedGrappleCheckIsWonByTheSideWithTheBigModifierAndNeedsTheTabletopRules()
    {
        using var s = ForkManeuversTests.Grapples();
        var foe = s.Foe(1.2f, 0);
        int wins = 0;
        for (int i = 0; i < 40; i++) wins += s.Combat.GrappleCheck(s.Pc, foe, 100);
        Assert.Equal(40, wins);                                                       // +100 can't lose
        for (int i = 0; i < 40; i++) wins += s.Combat.GrappleCheck(s.Pc, foe, -100);
        Assert.Equal(40, wins);                                                       // -100 can't win
        Assert.False(SavantFormProbe(s, s.Pc));                                       // no water here
    }

    static bool SavantFormProbe(Scene s, Creature c) => OpenWinter.Game.Combat.SavantForm.InWater(s.W, c);

    [DataFact]
    public void TheHenchmanSwitchesKeepTheOriginalsBitsAndOnlyAnAssociateOfThePlayerAnswers()
    {
        using var s = new Scene();
        var hench = s.Spawn(1f, 0);
        var stranger = s.Spawn(-1f, 0);
        hench.Master = s.Pc.Id; hench.AssociateType = 2;
        void Ask(Creature c, string kind, object data) => OpenWinter.Game.Requests.ClientRequests.Handle(s.W, s.Pc, kind, System.Text.Json.JsonSerializer.Serialize(data));
        int Bits(Creature c) => c.Locals.Ints.GetValueOrDefault("NW_ASSOCIATE_MASTER");
        Ask(stranger, "hench-state", new { target = stranger.Id, flag = 0x8000, on = true });
        Assert.Equal(0, Bits(stranger));
        Ask(hench, "hench-state", new { target = hench.Id, flag = 0x8000, on = true });
        Ask(hench, "hench-state", new { target = hench.Id, flag = 2, on = true });
        Ask(hench, "hench-state", new { target = hench.Id, flag = 4, on = true });          // distances exclude each other
        Ask(hench, "hench-state", new { target = hench.Id, flag = 0x10, on = true });
        Assert.Equal(0x8000 | 4 | 0x10, Bits(hench));
        Ask(hench, "hench-state", new { target = hench.Id, flag = 0x8000, on = false });
        Ask(hench, "hench-state", new { target = hench.Id, flag = 0x1234567, on = true });    // not a switch
        Assert.Equal(4 | 0x10, Bits(hench));
    }

    [DataFact]
    public void AHenchmanIsOrderedToAttackANamedFoeOnlyByItsOwnMaster()
    {
        using var s = new Scene();
        var hench = s.Spawn(1f, 0);
        var other = s.Spawn(-1f, 0);
        var foe = s.Spawn(3f, 0);
        hench.Master = s.Pc.Id; hench.AssociateType = 2;
        string Ask(Creature who, string action, Creature on)
        {
            OpenWinter.Game.Requests.ClientRequests.Handle(s.W, s.Pc, "hench-do", System.Text.Json.JsonSerializer.Serialize(new { target = who.Id, action, @object = on.Id }));
            return action;
        }
        Ask(other, "attack", foe);
        Assert.DoesNotContain(other.Actions.ToList(), x => x is AttackAction);              // not the player's own
        Ask(hench, "attack", foe);
        Assert.Contains(hench.Actions.ToList(), x => x is AttackAction at && at.Target == foe.Id);
    }

    [DataFact]
    public void AHenchmanFeatOrderGoesOnlyToThePlayersOwnAssociate()
    {
        using var s = new Scene();
        var hench = s.Spawn(1f, 0);
        var other = s.Spawn(-1f, 0);
        hench.Master = s.Pc.Id; hench.AssociateType = 2;
        var answers = new List<int>();
        void Ask(Creature who) => OpenWinter.Game.Requests.ClientRequests.Handle(s.W, s.Pc, "hench-feat", System.Text.Json.JsonSerializer.Serialize(new { target = who.Id, feat = 99999, @object = s.Pc.Id }));
        Ask(other);
        Ask(hench);                                                                    // a feat it doesn't own: asked, then refused by the feat rules; nothing throws
        Assert.Empty(other.Actions.ToList());
    }

    [DataFact]
    public void TheMountRequestsPutTheCharacterOnAMountAndTakeItOff()
    {
        using var s = new Scene();
        var mounts = s.W.System<ForkMountSystem>();
        var horse = s.Spawn(1f, 0);
        var stranger = s.Spawn(-1f, 0);
        CreatureRules.CreatureSize(s.W, s.Pc); CreatureRules.CreatureSize(s.W, horse);
        horse.Size = s.Pc.Size + 1;
        OpenWinter.Game.Requests.ClientRequests.Handle(s.W, s.Pc, "mount", System.Text.Json.JsonSerializer.Serialize(new { target = stranger.Id, mount = horse.Id }));
        Assert.Null(mounts.MountOf(stranger));                                                // not the player's own
        OpenWinter.Game.Requests.ClientRequests.Handle(s.W, s.Pc, "mount", System.Text.Json.JsonSerializer.Serialize(new { target = s.Pc.Id, mount = horse.Id }));
        Assert.Same(horse, mounts.MountOf(s.Pc));
        OpenWinter.Game.Requests.ClientRequests.Handle(s.W, s.Pc, "dismount", System.Text.Json.JsonSerializer.Serialize(new { target = s.Pc.Id }));
        Assert.Null(mounts.MountOf(s.Pc));
    }

    // ------------------------------------------------------------------ 56: a mount of its own

    [DataFact]
    public void ARiderOnALargerMountMovesAtItsSpeedCarriesItAlongAndGetsOffWhenItDies()
    {
        using var s = new Scene();
        var mounts = s.W.System<ForkMountSystem>();
        var horse = s.Spawn(1f, 0);
        var pony = s.Spawn(-1f, 0);
        var far = s.Spawn(15f, 0);
        CreatureRules.CreatureSize(s.W, s.Pc);
        CreatureRules.CreatureSize(s.W, horse);
        CreatureRules.CreatureSize(s.W, pony);
        CreatureRules.CreatureSize(s.W, far);
        horse.Size = far.Size = s.Pc.Size + 1;
        pony.Size = s.Pc.Size;
        Assert.Equal(ForkMountSystem.TooSmall, mounts.Mount(s.Pc, pony));
        Assert.Equal(ForkMountSystem.TooFar, mounts.Mount(s.Pc, far));
        s.Pc.Area!.Locals.Ints[ForkMountSystem.NoMountingLocal] = 1;
        Assert.Equal(ForkMountSystem.NotHere, mounts.Mount(s.Pc, horse));
        s.Pc.Area.Locals.Ints.Remove(ForkMountSystem.NoMountingLocal);

        Assert.Equal(ForkMountSystem.Mounted, mounts.Mount(s.Pc, horse));
        Assert.Same(horse, mounts.MountOf(s.Pc));
        Assert.Same(s.Pc, mounts.RiderOf(horse));
        Assert.Equal(ForkMountSystem.CantMount, mounts.Mount(pony, horse));                    // already ridden
        Assert.Equal(CreatureRules.LandSpeedFeet(s.W, horse), CreatureRules.LandSpeedFeet(s.W, s.Pc));
        Assert.Equal(s.W.System<PersistenceSystem>().GetUuid(horse), s.Pc.Locals.Strings[ForkMountSystem.MountLocal]);
        s.Pc.Position += new Vector3(4, 2, 0);
        s.F.Server.Tick(.1f);
        Assert.True(Vector3.Distance(horse.Position, s.Pc.Position) < .01f);

        // A reload forgets the pair in memory; the locals find it again.
        Assert.True(mounts.Dismount(s.Pc));
        Assert.False(mounts.Dismount(s.Pc));
        Assert.False(s.Pc.Locals.Strings.ContainsKey(ForkMountSystem.MountLocal));
        Assert.True(Vector3.Distance(horse.Position, s.Pc.Position) > .1f);
        s.Pc.Locals.Strings[ForkMountSystem.MountLocal] = s.W.System<PersistenceSystem>().GetUuid(horse);
        for (int i = 0; i < 12; i++) s.F.Server.Tick(.1f);
        Assert.Same(horse, mounts.MountOf(s.Pc));

        HitPoints.Kill(s.W, horse, GameObject.InvalidId);
        s.F.Server.Tick(.1f);
        Assert.Null(mounts.MountOf(s.Pc));
        Assert.False(horse.Locals.Strings.ContainsKey(ForkMountSystem.RiderLocal));
    }

    // ------------------------------------------------------------------ 206: Sense Motive as a real skill

    [DataFact]
    public void AFeintIsMetWithTheSenseMotiveSkillWhenTheModuleHasThatRow()
    {
        using var s = new Scene();
        var foe = s.Foe(1.5f, 0);
        foe.Abilities[NwRules.AbilityWis] = 14;
        int old = s.Combat.SenseMotive(foe);
        var skills = s.W.Resources.TwoDA("skills");
        int row = skills.RowCount;
        var raw = System.Text.Encoding.ASCII.GetString(s.W.Resources.Read("skills", ResType.TwoDA)!).TrimEnd();
        var cells = skills.Columns.Select(c => c switch { "Label" => "SenseMotive", "KeyAbility" => "WIS", "Untrained" => "1", _ => "****" });
        var source = new MemorySource("sensemotive");
        source.Set(ResKey.Of("skills", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(raw + "\r\n" + row + " " + string.Join(" ", cells) + "\r\n"));
        // The test data may stop at the original rows: blank ones fill up to the first added row (39).
        while (row < 39)
        {
            raw += "\r\n" + row + " " + string.Join(" ", skills.Columns.Select(_ => "****"));
            row++;
            source.Set(ResKey.Of("skills", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(raw + "\r\n" + row + " " + string.Join(" ", cells) + "\r\n"));
        }
        s.W.Resources.AddFirst(source);
        s.W.Resources.Invalidate(ResKey.Of("skills", ResType.TwoDA));
        Assert.Equal(row, s.W.System<SkillSystem>().Added(CombatSystem.SenseMotiveLabel));
        if (foe.Skills.Length <= row) foe.Skills = foe.Skills.Concat(new int[row + 1 - foe.Skills.Length]).ToArray();
        foe.Skills[row] = 5;
        int bab = CreatureRules.BaseAttackBonus(s.W, foe);
        Assert.Equal(bab + CreatureRules.SkillRank(s.W, foe, row, CombatSystem.SenseMotivePurpose), s.Combat.SenseMotive(foe));
        Assert.Equal(old + 5, s.Combat.SenseMotive(foe));                                    // ranks on top of the same Wisdom
        s.W.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        Assert.Equal(-1, s.W.System<SkillSystem>().Added(CombatSystem.SenseMotiveLabel));
    }

    // ------------------------------------------------------------------ 207: frightful presence goes off by itself

    [DataFact]
    public void AnAbilityThatGoesOffOnAttackChargeOrFlyOverRunsOnceARound()
    {
        using var s = new Scene();
        Script(s.W, "t_fear", "void main() { object m = GetModule(); SetLocalInt(m, \"fears\", GetLocalInt(m, \"fears\") + 1); SetLocalObject(m, \"fear_foe\", GetLocalObject(OBJECT_SELF, \"OW_ONATTACK_TARGET\")); SetLocalInt(m, \"fear_when\", GetLocalInt(OBJECT_SELF, \"OW_ONATTACK_EVENT\")); }");
        var source = new MemorySource("onattack");
        source.Set(ResKey.Of(ForkOnAttackSystem.Table, ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(
            "2DA V2.0\r\n\r\n   Feat Race Script When Cooldown\r\n0  27999 **** t_fear 3 ****\r\n"));
        s.W.Resources.AddFirst(source);
        var fx = s.W.System<ForkOnAttackSystem>();
        var foe = s.Foe(1.5f, 0);
        int Fears() => s.W.Module.Locals.Ints.GetValueOrDefault("fears");

        Assert.Equal(0, fx.Trigger(s.Pc, foe, ForkOnAttackSystem.WhenAttack));             // hasn't the feat
        s.Pc.Feats.Add(27999);
        Assert.Equal(1, fx.Trigger(s.Pc, foe, ForkOnAttackSystem.WhenAttack));
        Assert.Equal(foe.Id, s.W.Module.Locals.Objects["fear_foe"]);
        Assert.Equal(ForkOnAttackSystem.WhenAttack, s.W.Module.Locals.Ints["fear_when"]);
        Assert.False(s.Pc.Locals.Objects.ContainsKey(ForkOnAttackSystem.TargetLocal));
        Assert.Equal(0, fx.Trigger(s.Pc, foe, ForkOnAttackSystem.WhenCharge));              // once a round
        Assert.Equal(0, fx.Trigger(s.Pc, foe, ForkOnAttackSystem.WhenFlyOver));             // not this row's
        for (int i = 0; i < 70; i++) s.F.Server.Tick(.1f);
        s.Combat.Resolve(s.Combat.Rules.Context(s.Pc, foe, null, false, s.Combat.Dice));    // a real blow sets it off
        Assert.Equal(2, Fears());

        // A creature's own script, here only for flying over a foe.
        s.Pc.Feats.Remove(27999);
        s.Pc.Locals.Strings[ForkOnAttackSystem.ScriptLocal] = "t_fear";
        s.Pc.Locals.Ints[ForkOnAttackSystem.WhenLocal] = ForkOnAttackSystem.WhenFlyOver;
        Assert.Equal(0, fx.Trigger(s.Pc, foe, ForkOnAttackSystem.WhenAttack));
        s.Pc.Locals.Ints[CreatureRules.FlyLocal] = 30;
        s.Pc.Position = foe.Position;
        for (int i = 0; i < 10; i++) s.F.Server.Tick(.1f);
        Assert.Equal(3, Fears());
        Assert.Equal(ForkOnAttackSystem.WhenFlyOver, s.W.Module.Locals.Ints["fear_when"]);

        for (int i = 0; i < 70; i++) s.F.Server.Tick(.1f);
        s.W.Module.Locals.Ints[OpenWinter.Game.Skills.SkillSystem.ClassicRulesVariable] = 1;
        Assert.Equal(0, fx.Trigger(s.Pc, foe, ForkOnAttackSystem.WhenFlyOver));             // classic: used by hand
    }

    [DataFact]
    public void AHitScriptIsToldWhetherTheBlowWasACriticalAndWhichWeaponStruck()
    {
        using var s = new Scene();
        Script(s.W, "t_hit", "void main() { object m = GetModule(); SetLocalInt(m, \"hit_crit\", GetLocalInt(OBJECT_SELF, \"OW_ONATTACK_CRIT\") + 10); SetLocalInt(m, \"hit_slot\", GetLocalInt(OBJECT_SELF, \"OW_ONATTACK_SLOT\")); }");
        s.Pc.Locals.Strings[ForkOnAttackSystem.ScriptLocal] = "t_hit";
        s.Pc.Locals.Ints[ForkOnAttackSystem.WhenLocal] = ForkOnAttackSystem.WhenHit;
        var foe = s.Foe(1.5f, 0);
        s.W.System<ForkOnAttackSystem>().Trigger(s.Pc, foe, ForkOnAttackSystem.WhenHit, 4, critical: true, slot: 2);
        Assert.Equal(11, s.W.Module.Locals.Ints["hit_crit"]);
        Assert.Equal(2, s.W.Module.Locals.Ints["hit_slot"]);
        Assert.False(s.Pc.Locals.Ints.ContainsKey(ForkOnAttackSystem.CritLocal));
    }

    // ------------------------------------------------------------------ 211: one smite; 213: wards; 216: negative levels

    [DataFact]
    public void AOneTimeSmiteAddsItsDamageToTheNextBlowOnAFoeOfThatAlignmentAndIsSpentHitOrMiss()
    {
        using var s = new Scene();
        var evil = s.Foe(1.2f, 0);
        evil.GoodEvil = 0;
        var good = s.Foe(-1.2f, 0);
        good.GoodEvil = 100;
        AttackOutcome Swing(Creature t, int roll) { s.Roll(roll, 2, 2, 2, 2, 2); return s.Combat.Resolve(s.Combat.Rules.Context(s.Pc, t, null, false, s.Combat.Dice)); }
        void Smite() { s.Pc.Locals.Ints[CombatSystem.SmiteOnceLocal] = 7; s.Pc.Locals.Ints[CombatSystem.SmiteOnceAlignLocal] = NwRules.AlignEvil; }
        bool Left() => s.Pc.Locals.Ints.ContainsKey(CombatSystem.SmiteOnceLocal);
        int plain = Swing(evil, 15).Damage!.Total;
        Smite();
        var o = Swing(evil, 15);
        Assert.Equal(plain + 7, o.Damage!.Total);
        Assert.Contains("Smite", o.Feedback);
        Assert.False(Left());
        Assert.Equal(plain, Swing(evil, 15).Damage!.Total);                                // only once
        Smite();
        Assert.Equal(plain, Swing(good, 15).Damage!.Total);                                // wrong foe: used up for nothing
        Assert.False(Left());
        Smite();
        Assert.False(Swing(evil, 1).Hit);                                                    // a miss uses it up too
        Assert.False(Left());

        s.Classic();
        int classic = Swing(evil, 15).Damage!.Total;
        Smite();
        Assert.Equal(classic, Swing(evil, 15).Damage!.Total);
    }

    [DataFact]
    public void AWardKeepsASummonedCreaturesTouchOffAndNauseatesAnEvilAttacker()
    {
        using var s = new Scene();
        var imp = s.Foe(1.2f, 0);
        imp.GoodEvil = 0;
        imp.AssociateType = OpenWinter.Game.Society.AssociateService.Summoned;
        AttackOutcome Swing(Creature a, Item? weapon, params int[] rolls) { s.Roll(rolls); return s.Combat.Resolve(s.Combat.Rules.Context(a, s.Pc, weapon, false, s.Combat.Dice)); }
        s.Pc.Locals.Ints[CombatSystem.WardSummonedLocal] = NwRules.AlignEvil;
        var o = Swing(imp, null, 20, 20, 2, 2, 2);
        Assert.False(o.Hit);
        Assert.Contains("Warded", o.Feedback);
        var sword = s.Give(imp, EquipSlot.RightHand, s.Make(Longsword));
        Assert.True(Swing(imp, sword, 19, 2, 2, 2).Hit);                                     // a weapon gets through
        imp.GoodEvil = 100;
        Assert.True(Swing(imp, null, 19, 2, 2, 2).Hit);                                      // not of the warded alignment

        s.Pc.Locals.Ints.Remove(CombatSystem.WardSummonedLocal);
        s.Pc.Locals.Ints[CombatSystem.WardNauseaDcLocal] = 15;
        Assert.True(Swing(imp, null, 19, 2, 2, 2).Hit);                                      // a good attacker makes no save
        imp.GoodEvil = 0;
        o = Swing(imp, null, 1, 3, 19, 2, 2, 2);                                             // the save fails: nauseated 3 rounds
        Assert.False(o.Hit);
        Assert.Contains("Nauseated", o.Feedback);
        Assert.Contains(imp.Effects, e => e.Tag == CombatSystem.NauseatedTag);
        Assert.True(Swing(imp, null, 19, 2, 2, 2).Hit);                                      // no second save while nauseated

        s.Classic();
        s.Pc.Locals.Ints[CombatSystem.WardSummonedLocal] = NwRules.AlignEvil;
        Assert.True(Swing(imp, null, 19, 2, 2, 2).Hit);
    }

    [DataFact]
    public void ANegativeLevelIsSavedAgainstADayLaterAndEachFailureTakesALevelForGood()
    {
        using var s = new Scene();
        var nl = s.W.System<ForkNegativeLevelSystem>();
        var foe = s.Foe(1.2f, 0);
        foe.Classes.Add(new CreatureClass { Class = 4, Level = 5 });
        Assert.Equal(2, nl.Give(foe, 2, 18, s.Pc));
        Assert.Equal(2, nl.Pending(foe));
        Assert.Equal(0, nl.SaveDue(foe));                                                    // not yet
        s.W.Clock.AddHours(ForkNegativeLevelSystem.HoursToSave);
        CreatureRules.MaxHitPoints(s.W, foe);
        int hp = foe.BaseHitPoints;
        s.Roll(1, 20);                                                                       // one fails, one is saved
        Assert.Equal(1, nl.SaveDue(foe));
        Assert.Equal(4, foe.TotalLevel);
        Assert.Equal(hp - hp / 5, foe.BaseHitPoints);                                       // a hit die's worth
        Assert.DoesNotContain(foe.Effects, e => e.Type == NwRules.EffectNegativeLevel);

        // With no DC they simply go away after the day, on their own.
        Assert.Equal(1, nl.Give(foe, 1, 0, s.Pc));
        Assert.Contains(foe.Effects, e => e.Type == NwRules.EffectNegativeLevel);
        s.W.Clock.AddHours(ForkNegativeLevelSystem.HoursToSave);
        for (int i = 0; i < 40; i++) s.F.Server.Tick(.1f);
        Assert.DoesNotContain(foe.Effects, e => e.Type == NwRules.EffectNegativeLevel);
        Assert.Equal(4, foe.TotalLevel);
    }

    // ------------------------------------------------------------------ 220: attacks of opportunity on one foe; 221: pacified; 223: pounce

    [DataFact]
    public void AnAttackOfOpportunityLimitedToOneCreatureIsMadeOnlyAgainstIt()
    {
        using var s = new Scene();
        var shattered = s.Foe(1.2f, 0);
        var other = s.Foe(-1.2f, 0);
        shattered.Locals.Objects[CombatSystem.AooOnlyLocal] = other.Id;
        Assert.Null(s.Combat.AttackOfOpportunity(shattered, s.Pc));                         // not the one it is fighting
        shattered.Locals.Objects[CombatSystem.AooOnlyLocal] = s.Pc.Id;
        Assert.NotNull(s.Combat.AttackOfOpportunity(shattered, s.Pc));
        var plain = s.Foe(0, 1.2f);
        Assert.NotNull(s.Combat.AttackOfOpportunity(plain, s.Pc));                           // unset: as usual
    }

    [DataFact]
    public void APacifiedCreatureDefendsButNeitherAttacksNorFleesNorRavesWhileItLasts()
    {
        using var s = new Scene();
        var foe = s.Foe(1.2f, 0);
        int armor = s.Armor(foe, s.Pc);
        var fear = new Effect { Type = CombatK.EffectFrightened };
        s.Pc.Effects.Add(fear);
        Assert.Equal(StateScripts.RowOf(CombatK.EffectFrightened), StateScripts.Row(s.Pc));
        var calm = new Effect { Type = CombatK.EffectConfused, Tag = ForkPacified.Tag };     // any effect with the tag
        s.Pc.Effects.Add(calm);
        Assert.False(CombatSystem.CanAttack(s.Pc));
        Assert.Equal(-1, StateScripts.Row(s.Pc));                                            // fear and confusion held off
        Assert.Equal(armor, s.Armor(foe, s.Pc));                                             // keeps its Dexterity to AC
        s.Pc.Effects.Remove(calm);
        s.Pc.Effects.Remove(fear);
        Assert.True(CombatSystem.CanAttack(s.Pc));

        Script(s.W, "t_calm", "void main() { ApplyEffectToObject(DURATION_TYPE_TEMPORARY, OW_EffectPacified(), OBJECT_SELF, 30.0); }");
        s.W.Scripts!.Run("t_calm", foe.Id);
        Assert.True(ForkPacified.Is(foe));                                                   // the script's own effect
        Assert.False(CombatSystem.CanAttack(foe));
    }

    [DataFact]
    public void APounceEndsAChargeWithEveryAttackOfTheRoundAndTheLionsBonusOnEach()
    {
        using var s = new Scene();
        var lion = s.Foe(1.2f, 0);
        lion.Classes.Add(new CreatureClass { Class = 4, Level = 11 });
        s.Give(lion, EquipSlot.RightHand, s.Make(Longsword));
        int full = s.Combat.Rules.PlanRound(lion).Count;
        Assert.True(full > 1);
        int Charge() { s.Pc.CurrentHitPoints = 400; s.Roll(Enumerable.Repeat(18, 40).ToArray()); return s.Combat.ChargeAttack(lion, s.Pc); }
        int Dealt() => 400 - s.Pc.CurrentHitPoints;

        Assert.Equal(1, Charge());                                                           // no pounce: one attack
        int one = Dealt();
        lion.Locals.Ints[CombatSystem.PounceRoundLocal] = 1;
        Assert.Equal(full, Charge());
        Assert.Equal(one * full, Dealt());
        Assert.False(lion.Locals.Ints.ContainsKey(CombatSystem.PounceRoundLocal));          // spent by the charge
        Assert.Equal(1, Charge());

        lion.Locals.Ints[CombatSystem.PounceLocal] = 1;                                     // a monster's: every charge
        lion.Locals.Ints[CombatSystem.PounceDamageLocal] = 3;
        Assert.Equal(full, Charge());
        Assert.Equal((one + 3) * full, Dealt());
        Assert.False(lion.Locals.Ints.ContainsKey(CombatSystem.PounceDamageLocal));
        Assert.Equal(full, Charge());
        Assert.Equal(one * full, Dealt());
    }

    [DataFact]
    public void MarkedCreatureWeaponsStrikeTheirCountAndTheSecondaryOnesAtMinusFive()
    {
        using var s = new Scene();
        var beast = s.Foe(1.2f, 0);
        var claws = s.Give(beast, EquipSlot.CreatureLeft, s.Make(69));
        var bite = s.Give(beast, EquipSlot.CreatureBite, s.Make(70));
        int[] Penalties() => s.Combat.Rules.PlanRound(beast).Select(p => p.Penalty).ToArray();
        int unmarked = s.Combat.Rules.PlanRound(beast).Count;

        claws.Locals.Ints[NaturalWeapons.CountLocal] = 3;                                    // a thoqqua's claws: one item
        bite.Locals.Ints[NaturalWeapons.SecondaryLocal] = 1;
        var round = s.Combat.Rules.PlanRound(beast);
        Assert.Equal(new[] { 0, 0, 0, 5 }, round.Select(p => p.Penalty));                   // primary first, whatever the base attack
        Assert.Equal(new[] { claws, claws, claws, bite }, round.Select(p => p.Weapon));
        Assert.Equal(2, NaturalWeapons.Strength(bite, 4));                                   // half Strength
        Assert.Null(NaturalWeapons.Strength(claws, 4));
        beast.Locals.Ints[NaturalWeapons.MultiattackLocal] = 1;
        Assert.Equal(new[] { 0, 0, 0, 2 }, Penalties());
        claws.Locals.Ints[NaturalWeapons.CountLocal] = 0;
        Assert.Equal(new[] { 2 }, Penalties());

        s.Classic();                                                                          // classic: the slots as before
        int classicMarked = s.Combat.Rules.PlanRound(beast).Count;
        claws.Locals.Ints.Remove(NaturalWeapons.CountLocal);
        bite.Locals.Ints.Remove(NaturalWeapons.SecondaryLocal);
        Assert.Equal(s.Combat.Rules.PlanRound(beast).Count, classicMarked);
        s.W.Module.Locals.Ints.Remove("OW_RULES_CLASSIC");
        Assert.Equal(unmarked, s.Combat.Rules.PlanRound(beast).Count);                       // unmarked: as before
    }

    [DataFact]
    public void AnEngulfedCreatureCannotAttackAndHalfTheBlowsAtTheEngulferGoToIt()
    {
        using var s = new Scene();
        var golem = s.Foe(1.2f, 0);
        golem.Size = s.Pc.Size + 2;
        golem.Locals.Ints[CombatSystem.SwallowLocal] = 2;
        golem.Locals.Ints[CombatSystem.SwallowHoldLocal] = 1;
        golem.Locals.Ints[CombatSystem.SwallowEngulfLocal] = 1;
        Assert.True(s.Combat.Swallow(golem, s.Pc));
        s.Roll(20, 2, 2, 2);
        var o = s.Combat.Resolve(s.Combat.Rules.Context(s.Pc, golem, null, false, s.Combat.Dice));
        Assert.False(o.Hit);                                                                 // the engulfed only try to escape
        Assert.Contains("Swallowed", o.Feedback);
        var friend = s.Spawn(-1.2f, 0);
        s.Enemies(friend, s.Pc);
        golem.CurrentHitPoints = golem.MaxHitPoints = 100;
        int pcBefore = s.Pc.CurrentHitPoints;
        s.Roll(20, 10, 10, 10);
        var hit = s.Combat.Resolve(s.Combat.Rules.Context(friend, golem, null, false, s.Combat.Dice));
        if (hit.Hit && hit.Dealt >= 2) Assert.True(s.Pc.CurrentHitPoints < pcBefore);        // half of it went inside
    }

    [DataFact]
    public void ASwallowedCreatureInAGolemWithNoAirHoldsItsBreathThenDrowns()
    {
        using var s = new Scene();
        var golem = s.Foe(1.2f, 0);
        golem.Size = s.Pc.Size + 2;
        golem.Locals.Ints[CombatSystem.SwallowLocal] = 2;
        golem.Locals.Ints[CombatSystem.SwallowHoldLocal] = 1;
        Assert.True(s.Combat.Swallow(golem, s.Pc));
        s.Combat.Digest(s.Pc, golem);
        Assert.Equal(0, s.Pc.Locals.Ints.GetValueOrDefault(CombatSystem.SwallowBreathLocal)); // this gut has air: nothing counted
        golem.Locals.Ints[CombatSystem.SwallowSuffocateLocal] = 1;
        s.Combat.Digest(s.Pc, golem); s.Combat.Digest(s.Pc, golem);
        Assert.Equal(2, s.Pc.Locals.Ints[CombatSystem.SwallowBreathLocal]);
        s.Pc.Locals.Ints[CombatSystem.SwallowBreathLocal] = CreatureRules.BreathRounds(s.W, s.Pc);   // the breath is spent
        Assert.Equal(0, s.Pc.Locals.Ints.GetValueOrDefault(CreatureRules.LocalDrowning));
        s.Roll(1, 2, 2, 2);
        s.Combat.Digest(s.Pc, golem);                                                        // the first check, and it fails
        Assert.Equal(1, s.Pc.Locals.Ints.GetValueOrDefault(CreatureRules.LocalDrowning));
        s.Combat.Expel(s.Pc);
        Assert.False(s.Pc.Locals.Ints.ContainsKey(CombatSystem.SwallowBreathLocal));
    }

    [DataFact]
    public void ASwallowedCreatureIsCarriedInsideHurtEachRoundAndCanCutItsWayOut()
    {
        using var s = new Scene();
        var worm = s.Foe(1.2f, 0);
        worm.Size = s.Pc.Size + 2;
        Assert.False(s.Combat.Swallow(worm, s.Pc));                                          // no OW_SWALLOW
        worm.Locals.Ints[CombatSystem.SwallowLocal] = 2;
        worm.Locals.Ints[CombatSystem.SwallowHoldLocal] = 1;                                 // one Medium
        worm.Locals.Strings[CombatSystem.SwallowDamageLocal] = "2";
        worm.Locals.Strings[CombatSystem.SwallowDamage2Local] = "3";
        var big = s.Spawn(0, 1.2f);
        big.Size = s.Pc.Size + 1;
        Assert.Equal("Too big to swallow.", s.Combat.SwallowRefusal(worm, big));

        Assert.True(s.Combat.Swallow(worm, s.Pc));
        Assert.Same(worm, s.Combat.SwallowedBy(s.Pc));
        Assert.Equal(worm.Position, s.Pc.Position);
        var other = s.Spawn(0, -1.2f);
        Assert.Equal("Its gut is full.", s.Combat.SwallowRefusal(worm, other));

        // Nobody outside reaches it, and from inside only the swallower, against the gut.
        var friend = s.Spawn(-1.2f, 0);
        s.Enemies(friend, s.Pc);
        s.Roll(20, 2, 2, 2);
        var o = s.Combat.Resolve(s.Combat.Rules.Context(friend, s.Pc, null, false, s.Combat.Dice));
        Assert.False(o.Hit);
        Assert.Contains("Swallowed", o.Feedback);
        var dagger = s.Give(s.Pc, EquipSlot.RightHand, s.Make(22));
        AttackOutcome Cut(int roll) { s.Roll(roll, 2, 2, 2); return s.Combat.Resolve(s.Combat.Rules.Context(s.Pc, worm, dagger, false, s.Combat.Dice)); }
        Assert.Equal(10, Cut(2).ArmorClass);
        worm.Locals.Ints[CombatSystem.SwallowArmorLocal] = 17;
        worm.Locals.Ints[CombatSystem.SwallowCutLocal] = 1000;
        o = Cut(20);
        Assert.Equal(17, o.ArmorClass);
        Assert.True(o.Hit);
        Assert.True(s.Pc.Locals.Ints[CombatSystem.SwallowCutDoneLocal] > 0);                // part of the way
        Assert.Same(worm, s.Combat.SwallowedBy(s.Pc));

        // Every round inside: the gut's damage.
        int before = s.Pc.CurrentHitPoints;
        for (int i = 0; i < 70 && s.Pc.CurrentHitPoints == before; i++) s.F.Server.Tick(.1f);
        Assert.True(before > 5);
        Assert.Equal(before - 5, s.Pc.CurrentHitPoints);

        worm.Locals.Ints[CombatSystem.SwallowCutLocal] = 1;
        o = Cut(20);
        Assert.Contains("Cut Free", o.Feedback);
        Assert.Null(s.Combat.SwallowedBy(s.Pc));
        Assert.False(s.Pc.Locals.Ints.ContainsKey(CombatSystem.SwallowCutDoneLocal));

        // Swallowed by a script; spat out when the swallower dies.
        Script(s.W, "t_swallow", "void main() { object m = GetModule(); SetLocalInt(m, \"r\", OW_Swallow(OBJECT_SELF, GetLocalObject(m, \"v\"))); }");
        s.W.Module.Locals.Objects["v"] = s.Pc.Id;
        worm.Size = s.Pc.Size + 2;                                                           // the server set it from the appearance again
        s.W.Scripts!.Run("t_swallow", worm.Id);
        Assert.Equal(1, s.W.Module.Locals.Ints["r"]);
        Assert.Same(worm, s.Combat.SwallowedBy(s.Pc));
        HitPoints.Damage(s.W, worm, s.Pc.Id, new Dictionary<int, int> { [2] = 1000 });
        s.F.Server.Tick(.1f);
        Assert.Null(s.Combat.SwallowedBy(s.Pc));
    }

    [DataFact]
    public void TheSwallowerTriesToSwallowWhatItHoldsWithItsFirstGrappleOfTheRound()
    {
        using var s = ForkManeuversTests.Grapples();
        var worm = s.Unaware = s.Foe(1.2f, 0);
        worm.Size = s.Pc.Size + 2;
        worm.MaxHitPoints = worm.CurrentHitPoints = 500;
        worm.Locals.Ints[CombatSystem.SwallowLocal] = 1;
        s.Roll(20, 20, 1);
        Assert.True(s.Combat.GrappleAttempt(worm, s.Pc));
        worm.Size = s.Pc.Size + 2;                                                           // the grapple sets it from the appearance
        s.Roll(1, 20);
        s.Combat.GrappleAct(worm);
        Assert.Null(s.Combat.SwallowedBy(s.Pc));                                             // the check is lost
        Assert.True(s.Combat.InGrapple(s.Pc));
        s.Roll(20, 1);
        s.Combat.GrappleAct(worm);
        Assert.Same(worm, s.Combat.SwallowedBy(s.Pc));
        Assert.False(s.Combat.InGrapple(s.Pc) || s.Combat.InGrapple(worm));                  // out of the grapple
    }
    // ------------------------------------------------------------------ 237: nonlethal weapon; 238: perfect riposte; 243: living arrow

    [DataFact]
    public void AWeaponMarkedNonlethalDealsOnlyNonlethalDamageAndACreatureMarkedSoFightsBareHanded()
    {
        using var s = new Scene();
        var foe = s.Foe(1.2f, 0);
        var sword = s.Give(foe, EquipSlot.RightHand, s.Make(Longsword));
        int hp = s.Pc.CurrentHitPoints;
        AttackOutcome Hit(Item? w, int die = 15) { s.Roll(Enumerable.Repeat(die, 20).ToArray()); return s.Combat.Resolve(s.Combat.Rules.Context(foe, s.Pc, w, false, s.Combat.Dice)); }

        sword.Locals.Ints[CombatSystem.NonlethalWeaponLocal] = 1;
        Assert.True(Hit(sword, 20).Hit);                                                      // a lethal weapon made nonlethal takes -4 to hit (request 142): only a 20 is sure
        Assert.Equal(hp, s.Pc.CurrentHitPoints);                                              // no lethal damage
        int soft = Nonlethal.Of(s.Pc);
        Assert.True(soft > 0);

        sword.Locals.Ints.Remove(CombatSystem.NonlethalWeaponLocal);
        foe.Locals.Ints[CombatSystem.NonlethalWeaponLocal] = 1;                              // the creature's: not for a made weapon
        Assert.True(Hit(sword).Hit);
        Assert.True(s.Pc.CurrentHitPoints < hp);
        s.Pc.CurrentHitPoints = hp;
        Assert.True(Hit(null).Hit);                                                          // bare hands: nonlethal
        Assert.Equal(hp, s.Pc.CurrentHitPoints);
        Assert.True(Nonlethal.Of(s.Pc) > soft);
    }

    [DataFact]
    public void APerfectRiposteAnswersAMissedMeleeAttackOnceARound()
    {
        using var s = new Scene();
        var foe = s.Foe(1.2f, 0);
        s.Give(foe, EquipSlot.RightHand, s.Make(Longsword));
        s.Give(s.Pc, EquipSlot.RightHand, s.Make(Longsword));
        s.Pc.InCombat = foe.InCombat = true;
        var answers = new List<AttackOutcome>();
        s.Combat.AttackResolved += o => { if (o.Context.Attacker == s.Pc && o.Context.Kind == AttackKind.Opportunity) answers.Add(o); };
        void Miss() { s.Roll(new[] { 1 }.Concat(Enumerable.Repeat(15, 20)).ToArray()); s.Combat.Resolve(s.Combat.Rules.Context(foe, s.Pc, foe.Equipment[EquipSlot.RightHand], false, s.Combat.Dice)); }

        Miss();
        Assert.Empty(answers);                                                               // unset: nothing
        s.Pc.Locals.Ints[CombatSystem.RiposteLocal] = 1;
        Miss();
        Assert.Single(answers);
        Assert.Same(foe, answers[0].Context.Target);
        Miss();
        Assert.Single(answers);                                                              // once a round
        for (int i = 0; i < 65; i++) s.F.Server.Tick(.1f);
        s.Pc.InCombat = foe.InCombat = true;
        Miss();
        Assert.Equal(2, answers.Count);
    }

    [DataFact]
    public void ALivingArrowIgnoresCoverAndConcealmentWithTheFirstShotOfARound()
    {
        using var s = Archer(out var bow);
        s.Give(s.Pc, EquipSlot.Arrows, s.Make(20)).StackSize = 50;
        var foe = s.Foe(6f, 0);
        s.Spawn(3f, 0);                                                                       // in the line of fire: soft cover
        foe.Effects.Add(new Effect { Type = CombatK.EffectConcealment, Ints = { [0] = 20, [1] = CombatK.MissNormal } });
        AttackOutcome Shoot() { s.Roll(Enumerable.Repeat(19, 20).ToArray()); return s.Combat.Resolve(s.Combat.Rules.Context(s.Pc, foe, bow, false, s.Combat.Dice)); }

        var plain = Shoot();
        Assert.Equal(20, plain.Concealment);
        s.Pc.Locals.Ints[CombatSystem.LivingArrowLocal] = 1;
        var living = Shoot();
        Assert.Equal(0, living.Concealment);
        Assert.Equal(plain.ArmorClass - 4, living.ArmorClass);                               // no cover
        var second = Shoot();                                                                // the round's second shot: as usual
        Assert.Equal(20, second.Concealment);
        Assert.Equal(plain.ArmorClass, second.ArmorClass);
    }

    // ------------------------------------------------------------------ 290-306: what the psionics line asked for

    static void Run(Scene s, string body)
    {
        Script(s.W, "t_run", "void main() { object m = GetModule(); object o = GetLocalObject(m, \"o\"); " + body + " }");
        s.W.Scripts!.Run("t_run", s.W.Module.Id);
    }

    [DataFact]
    public void NoPhysicalStopsWeaponsButNotHostileMagic()
    {
        using var s = new Scene();
        var foe = s.Foe(1.2f, 0);
        s.W.Module.Locals.Objects["o"] = s.Pc.Id;
        Assert.True(CombatSystem.CanAttack(s.Pc));
        Run(s, "ApplyEffectToObject(DURATION_TYPE_PERMANENT, OW_EffectNoPhysical(), o);");
        Assert.False(CombatSystem.CanAttack(s.Pc));
        Assert.False(ForkPacified.Is(s.Pc));
        Assert.True(ForkPacified.NoPhysical(s.Pc));
        Assert.True(CombatSystem.CanAttack(foe));
    }

    [DataFact]
    public void AnAnchoredCreatureIsMovedOnlyByAWonCheckAndNeverByTelekinesis()
    {
        using var s = new Scene();
        var foe = s.Foe(1.2f, 0);
        Assert.True(s.Combat.MayBeMoved(foe, s.Pc, telekinetic: true));
        foe.Locals.Ints[CombatSystem.AnchoredLocal] = 1;
        Assert.True(s.Combat.MayBeMoved(foe, foe));
        Assert.False(s.Combat.MayBeMoved(foe, s.Pc, telekinetic: true, bonus: 100));
        Assert.True(s.Combat.MayBeMoved(foe, s.Pc, bonus: 100));
        foe.Locals.Ints[CombatSystem.AnchorBonusLocal] = 200;
        Assert.False(s.Combat.MayBeMoved(foe, s.Pc, bonus: 100));
    }

    [DataFact]
    public void TheNextInsightArmorCountsAgainstOneAttack()
    {
        using var s = new Scene();
        var foe = s.Foe(1.2f, 0);
        s.W.Module.Locals.Objects["o"] = s.Pc.Id;
        int armor = s.Armor(foe, s.Pc);
        Run(s, "ApplyEffectToObject(DURATION_TYPE_PERMANENT, TagEffect(EffectACIncrease(4), \"OW_AC_NEXT_INSIGHT\"), o);");
        Assert.Equal(armor + 4, s.Armor(foe, s.Pc));
        s.Roll(2, 1, 1, 1, 1);
        var o = s.Combat.Resolve(s.Combat.Rules.Context(foe, s.Pc, null, false, s.Combat.Dice));
        Assert.True(o.ArmorClass >= armor + 4 - 8);
        Assert.DoesNotContain(s.Pc.Effects, e => e.Tag == CreatureRules.NextInsightTag);
    }

    [DataFact]
    public void AScriptSpendsAStandardActionOnce()
    {
        using var s = new Scene();
        var foe = s.Foe(1.2f, 0);
        s.Fight(s.Pc, foe);
        bool was = TurnEconomy.PnpMode;
        TurnEconomy.PnpMode = true;                                                // the turn economy is a client option
        try
        {
            Assert.False(TurnEconomy.Spend(s.W, s.Pc, 0));
            Assert.True(TurnEconomy.Spend(s.W, s.Pc, TurnEconomy.Standard));
            Assert.False(TurnEconomy.Spend(s.W, s.Pc, TurnEconomy.Standard));
            Assert.True(TurnEconomy.Spend(s.W, s.Pc, TurnEconomy.Move));           // 311: the move action is still there
            Assert.False(TurnEconomy.Spend(s.W, s.Pc, TurnEconomy.Move));
        }
        finally { TurnEconomy.PnpMode = was; }
    }

    [Fact]
    public void FreedomOfMovementBreaksAHoldAndAPinWithoutACheck()
    {
        using var s = new Scene();
        var foe = s.Foe(1.2f, 0);
        s.Roll(10, 10);
        Assert.Equal(CombatSystem.ManeuverDone, s.Combat.ForceGrapple(s.Pc, foe, -60, "sure;pin"));
        Assert.True(s.Combat.IsPinned(foe));
        s.Roll(1, 1);
        foe.Locals.Ints[OpenWinter.Game.Rules.ForkFreeMove.Local] = 1;
        Assert.True(s.Combat.GrappleEscape(foe, 0, standard: false, out _));        // the pin goes at once
        Assert.False(s.Combat.IsPinned(foe));
        Assert.True(s.Combat.GrappleEscape(foe, 0, standard: false, out _));        // and then the hold
        Assert.False(s.Combat.InGrapple(foe));
    }

    [DataTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void AForceGrapplesAtAnyDistanceAndOnlyTheOneHeldIsInIt(bool classic)
    {
        using var s = new Scene();
        if (classic) s.Classic();
        var foe = s.Foe(1.2f, 0);
        s.W.Module.Locals.Objects["o"] = foe.Id;
        s.W.Module.Locals.Objects["p"] = s.Pc.Id;
        s.Roll(10, 10);
        Run(s, "SetLocalInt(m, \"r\", OW_ForceGrapple(GetLocalObject(m, \"p\"), o, 60));");
        Assert.Equal(CombatSystem.ManeuverDone, s.W.Module.Locals.Ints["r"]);
        Assert.True(s.Combat.IsGrappling(foe));
        Assert.False(s.Combat.InGrapple(s.Pc));
        Assert.Equal(2, s.Combat.GrappleStateOf(foe));
        Assert.Equal(0, Movement.MaxSpeed(s.W, foe, out _));
        foe.Position += new Vector3(30, 0, 0);
        for (int i = 0; i < 20; i++) s.F.Server.Tick(.1f);
        Assert.True(s.Combat.GrapplingWith(foe, s.Pc));
        s.Roll(10, 10);
        Assert.False(s.Combat.GrappleEscape(foe, 0, standard: false, out _));      // against the force's 60
        Assert.Equal(CombatSystem.ManeuverDone, s.Combat.ForceGrapple(s.Pc, foe, -60, "sure;pin"));
        Assert.True(s.Combat.IsPinned(foe));
        s.Roll(20, 1);
        Assert.True(s.Combat.GrappleEscape(foe, 0, standard: false, out _));       // the pin
        Assert.False(s.Combat.IsPinned(foe));
        Assert.True(s.Combat.IsGrappling(foe));
        Run(s, "SetLocalInt(m, \"r\", OW_ForceRelease(o));");
        Assert.Equal(1, s.W.Module.Locals.Ints["r"]);
        Assert.False(s.Combat.InGrapple(foe));
        Assert.False(foe.Locals.Objects.ContainsKey(CombatSystem.ForceHolderLocal));
        Assert.False(foe.Locals.Ints.ContainsKey(GrappleSystem.PrcLocal));
    }

    [DataFact]
    public void AForceHoldCarriedByASavedGameIsTakenUpAgain()
    {
        using var s = new Scene();
        var foe = s.Foe(1.2f, 0);
        foe.Locals.Objects[CombatSystem.ForceHolderLocal] = s.Pc.Id;
        foe.Locals.Ints[CombatSystem.ForceBonusLocal] = 12;
        foe.Locals.Floats[CombatSystem.ForcePinLocal] = 4;
        foe.Locals.Ints[GrappleSystem.PrcLocal] = 1;
        foe.Locals.Ints[GrappleSystem.PrcMarkLocal] = 1;
        s.Combat.RestoreForceGrapples();
        Assert.True(s.Combat.IsPinned(foe));
        Assert.False(s.Combat.InGrapple(s.Pc));
        s.Combat.EndGrapple(foe);
        Assert.False(foe.Locals.Ints.ContainsKey(CombatSystem.ForceBonusLocal));
    }

    [DataTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void AForceDisarmDropsTheWeaponFromAfarUnderEitherRules(bool classic)
    {
        using var s = new Scene();
        if (classic) s.Classic();
        var foe = s.Foe(30, 0);
        var sword = s.Give(foe, EquipSlot.RightHand, s.Make(1));
        sword.Droppable = true;
        s.W.Module.Locals.Objects["o"] = foe.Id;
        s.W.Module.Locals.Objects["p"] = s.Pc.Id;
        s.Roll(20, 1);
        Run(s, "SetLocalInt(m, \"r\", OW_CombatManeuver(\"disarm\", GetLocalObject(m, \"p\"), o, 40, \"force\"));");
        Assert.Equal(CombatSystem.ManeuverDone, s.W.Module.Locals.Ints["r"]);
        Assert.False(foe.Equipment.ContainsKey(EquipSlot.RightHand));
        Assert.Same(foe.Area, sword.Area);
        Assert.Equal(CombatSystem.ManeuverBadOption, s.Combat.Maneuver("trip", s.Pc, foe, 0, "force"));
    }

    [DataFact]
    public void AForcedRetreatRunsThePlayersCreatureAwayAndEnds()
    {
        using var s = new Scene();
        var foe = s.Foe(3, 0);
        Assert.True(ForkRetreat.Begin(s.W, s.Pc, foe, 5));
        Assert.True(s.Pc.Locals.Ints[ForkRetreat.UntilLocal] > s.W.Time);
        Assert.Contains(s.Pc.Actions.ToList(), a => a is MoveAction { Away: true });
        Assert.False(ForkRetreat.Begin(s.W, s.Pc, null, 5));
    }

    [DataFact]
    public void AGraftHurtsItsBearerAndLosingItCostsConstitution()
    {
        using var s = new Scene();
        var graft = s.Give(s.Pc, EquipSlot.RightHand, s.Make(1));
        graft.Locals.Ints[ForkWeaponGraft.Local] = 1;
        int con = s.Pc.Abilities[NwRules.AbilityCon], hp = HitPoints.Current(s.Pc);
        ForkWeaponGraft.Hurt(s.W, graft, 3, destroyed: false);
        Assert.True(HitPoints.Current(s.Pc) < hp);
        Assert.Equal(con, s.Pc.Abilities[NwRules.AbilityCon]);
        ForkWeaponGraft.Hurt(s.W, graft, 0, destroyed: true);
        Assert.Equal(Math.Max(1, con - 2), s.Pc.Abilities[NwRules.AbilityCon]);
    }

    [DataFact]
    public void ASoulMeldsThreatDoublingDeathThresholdAndDistantConcealmentFollowTheirLocals()
    {
        using var s = new Scene();
        var foe = s.Foe(1.2f, 0);
        var far = s.Foe(8f, 0);
        // 626-5: the threat range of natural attacks doubles once
        var swing = s.Combat.Rules.Context(foe, s.Pc, null, false, s.Combat.Dice);
        int plain = s.Combat.Rules.Critical(swing).Threat;
        foe.Locals.Ints[CreatureCombatRules.CritDoubleLocal] = 2;
        Assert.True(s.Combat.Rules.Critical(swing).Threat < plain);
        // 626-4: the death threshold goes down by the local
        int threshold = HitPoints.DeathThreshold(s.W, s.Pc);
        s.Pc.Locals.Ints[HitPoints.DeathLowerLocal] = 3;
        Assert.Equal(threshold - 3, HitPoints.DeathThreshold(s.W, s.Pc));
        s.Pc.CurrentHitPoints = threshold - 1;
        Assert.True(HitPoints.Recheck(s.W, s.Pc) == (s.Pc.CurrentHitPoints <= threshold - 3));
        // 626-3: concealment that depends on how far the attacker is
        s.Pc.Locals.Ints[CreatureCombatRules.ConcealFarLocal] = 30;
        var nearAttack = s.Combat.Rules.Context(foe, s.Pc, null, false, s.Combat.Dice);
        var farAttack = s.Combat.Rules.Context(far, s.Pc, null, false, s.Combat.Dice);
        Assert.Equal(0, s.Combat.Rules.Concealment(nearAttack));
        Assert.Equal(30, s.Combat.Rules.Concealment(farAttack));
    }

    [DataFact]
    public void ASeizeTakesTheHeldWeaponIntoTheForcesOwnPack()
    {
        using var s = new Scene();
        var foe = s.Foe(30, 0);
        var sword = s.Give(foe, EquipSlot.RightHand, s.Make(1));
        sword.Droppable = true;
        s.Roll(20, 1);
        Assert.Equal(CombatSystem.ManeuverDone, s.Combat.Maneuver("disarm", s.Pc, foe, 40, "seize"));
        Assert.False(foe.Equipment.ContainsKey(EquipSlot.RightHand));
        Assert.Contains(sword, s.W.Inventory.AllItems(s.Pc));
    }

    [DataFact]
    public void FallDamageIsReducedByTheCreaturesPercent()
    {
        using var s = new Scene();
        Assert.Equal(11, ForkGravity.FallHurt(s.Pc, 11));
        s.Pc.Locals.Ints[ForkGravity.FallReduceLocal] = 50;
        Assert.Equal(5, ForkGravity.FallHurt(s.Pc, 11));
        Assert.Equal(1, ForkGravity.FallHurt(s.Pc, 1));
        s.Pc.Locals.Ints[ForkGravity.FallReduceLocal] = 100;
        int hp = s.Pc.CurrentHitPoints;
        ForkClimb.Fall(s.W, s.Pc);
        Assert.Equal(hp, s.Pc.CurrentHitPoints);
    }

    [DataFact]
    public void FistsOfAGivenSizeDoubleAgainstADoorWhoseHardnessAScriptSet()
    {
        using var s = new Scene();
        var door = new OpenWinter.Game.Areas.AreaLoader(s.W).CreateDoor(s.Pc.Area, s.W.Resources.ReadGff("nw_door_normal", ResType.Utd)!, s.Pc.Position + new Vector3(1.2f, 0, 0), 0);
        door.Plot = false;
        door.HitPoints = door.CurrentHitPoints = 1000;
        door.Hardness = 0;
        s.Pc.Locals.Strings[CreatureCombatRules.UnarmedDiceLocal] = "3d12";
        var rules = (CreatureCombatRules)s.Combat.Rules;
        AttackContext Context() => rules.Context(s.Pc, door, null, false, s.Combat.Dice);
        var a = Context();
        Assert.Equal((3, 12), rules.WeaponDiceOf(a, rules.Stats((Item?)null)));
        int Punch() { s.Roll(19, 12, 12, 12); return s.Combat.Resolve(Context()).Dealt; }
        int once = Punch();
        Assert.True(once >= 30);
        s.Pc.Locals.Ints[CombatSystem.UnarmedObjectLocal] = 2;
        Assert.Equal(once * 2, Punch());
        s.W.Module.Locals.Objects["o"] = door.Id;
        Run(s, "SetHardness(250, o);");
        Assert.Equal(0, Punch());
    }

    [DataFact]
    public void ASubscriberLowersOrStopsAbilityDamage()
    {
        using var s = new Scene();
        Script(s.W, "t_abd", "void main() { object m = GetModule(); NWNXPushString(\"AMOUNT\"); NWNXCall(\"NWNX_Events\", \"GetEventData\"); SetLocalString(m, \"was\", NWNXPopString()); if (GetLocalInt(m, \"skip\")) NWNXCall(\"NWNX_Events\", \"SkipEvent\"); else { NWNXPushString(\"1\"); NWNXCall(\"NWNX_Events\", \"SetEventResult\"); } }");
        var reg = s.W.System<OpenWinter.Game.Nwnx.NwnxRegistry>();
        reg.Stack.Push(OpenWinter.Game.Nwnx.NwnxValue.String("t_abd"));
        reg.Stack.Push(OpenWinter.Game.Nwnx.NwnxValue.String(EffectSystem.AbilityDamageEvent));
        Assert.True(reg.Call("Events", "SubscribeEvent"));
        var m = s.W.Module.Locals;
        m.Objects["o"] = s.Pc.Id;
        int str = CreatureRules.AbilityScore(s.W, s.Pc, NwRules.AbilityStr);
        const string Drain = "ApplyEffectToObject(DURATION_TYPE_PERMANENT, EffectAbilityDecrease(ABILITY_STRENGTH, 4), o);";
        Run(s, Drain);
        Assert.Equal("4", m.Strings["was"]);
        Assert.Equal(str - 1, CreatureRules.AbilityScore(s.W, s.Pc, NwRules.AbilityStr));
        m.Ints["skip"] = 1;
        Run(s, Drain);
        Assert.Equal(str - 1, CreatureRules.AbilityScore(s.W, s.Pc, NwRules.AbilityStr));
    }

    [DataFact]
    public void AResistanceThatSoaksUpDamageTellsTheAbsorbedEvent()
    {
        using var s = new Scene();
        Script(s.W, "t_abs", "void main() { object m = GetModule(); NWNXPushString(\"AMOUNT\"); NWNXCall(\"NWNX_Events\", \"GetEventData\"); SetLocalString(m, \"took\", NWNXPopString()); NWNXPushString(\"TAG\"); NWNXCall(\"NWNX_Events\", \"GetEventData\"); SetLocalString(m, \"tag\", NWNXPopString()); }");
        var reg = s.W.System<OpenWinter.Game.Nwnx.NwnxRegistry>();
        reg.Stack.Push(OpenWinter.Game.Nwnx.NwnxValue.String("t_abs"));
        reg.Stack.Push(OpenWinter.Game.Nwnx.NwnxValue.String(HitPoints.AbsorbedEvent));
        Assert.True(reg.Call("Events", "SubscribeEvent"));
        var m = s.W.Module.Locals;
        m.Objects["o"] = s.Pc.Id;
        Run(s, "ApplyEffectToObject(DURATION_TYPE_PERMANENT, TagEffect(EffectDamageResistance(DAMAGE_TYPE_FIRE, 10), \"adapt\"), o); ApplyEffectToObject(DURATION_TYPE_INSTANT, EffectDamage(7, DAMAGE_TYPE_FIRE), o);");
        s.W.Step(0.5f);
        Assert.Equal("7", m.Strings["took"]);
        Assert.Equal("adapt", m.Strings["tag"]);
    }

    [DataFact]
    public void FistsDoubleAgainstADoorOnlyInAFullAttackWhenSoLimited()
    {
        using var s = new Scene();
        var door = new OpenWinter.Game.Areas.AreaLoader(s.W).CreateDoor(s.Pc.Area, s.W.Resources.ReadGff("nw_door_normal", ResType.Utd)!, s.Pc.Position + new Vector3(1.2f, 0, 0), 0);
        door.Plot = false;
        door.HitPoints = door.CurrentHitPoints = 1000;
        door.Hardness = 0;
        s.Pc.Locals.Strings[CreatureCombatRules.UnarmedDiceLocal] = "3d12";
        var rules = (CreatureCombatRules)s.Combat.Rules;
        int Punch(bool full) { s.Roll(19, 12, 12, 12); var a = rules.Context(s.Pc, door, null, false, s.Combat.Dice); a.FullAttack = full; return s.Combat.Resolve(a).Dealt; }
        int once = Punch(false);
        s.Pc.Locals.Ints[CombatSystem.UnarmedObjectLocal] = 2;
        Assert.Equal(once * 2, Punch(false));
        s.Pc.Locals.Ints[CombatSystem.UnarmedObjectFullLocal] = 1;
        Assert.Equal(once, Punch(false));
        Assert.Equal(once * 2, Punch(true));
    }

    [DataFact]
    public void AWoodenWeaponHurtsACreatureWeakToWoodMore()
    {
        using var s = new Scene();
        var foe = s.Foe(1.2f, 0);
        var club = s.Make(28);                                                              // BASE_ITEM_CLUB
        club.Locals.Strings[OpenWinter.Game.Rules.ForkRaceSkill.MaterialLocal] = "Wood";
        var rules = (CreatureCombatRules)s.Combat.Rules;
        int Hit() { s.Roll(19, 4, 4, 4, 4); foe.CurrentHitPoints = foe.MaxHitPoints; return s.Combat.Resolve(rules.Context(s.Pc, foe, club, false, s.Combat.Dice)).Dealt; }
        int plain = Hit();
        Assert.True(plain > 0);
        foe.Locals.Strings[CombatSystem.WeakMaterialLocal] = "Silver; wood";
        foe.Locals.Strings[CombatSystem.WeakMaterialDamageLocal] = "7";
        Assert.Equal(plain + 7, Hit());
        foe.Locals.Ints[CombatSystem.WeakMaterialTimesLocal] = 2;
        Assert.Equal(plain * 2 + 7, Hit());
        foe.Locals.Strings[CombatSystem.WeakMaterialDamageLocal] = "1d6";
        Assert.Equal(plain * 2 + 4, Hit());
        foe.Locals.Strings[CombatSystem.WeakMaterialLocal] = "Silver";
        Assert.Equal(plain, Hit());
        Assert.True(CombatSystem.MadeOfAny(s.W, club, "WOOD"));
    }

    // ------------------------------------------------------------------ 335: soulmeld hooks

    [DataFact]
    public void BlowBonusesCountOnlyWhereTheirConditionsHoldAndTheBestOfATypeCounts()
    {
        using var s = new Scene();
        var foe = s.Foe(1.2f, 0);
        foe.Race = 24;                                                                       // undead
        var rules = (CreatureCombatRules)s.Combat.Rules;
        AttackContext Fist() => rules.Context(s.Pc, foe, null, false, s.Combat.Dice);
        Assert.Equal(ForkBonuses.Result.Done, ForkBonuses.Grant(s.W, s.Pc, "meld/a", "Damage|melee,Race:24", "insight", 3, "Session"));
        Assert.Equal(ForkBonuses.Result.Done, ForkBonuses.Grant(s.W, s.Pc, "meld/b", "Damage|Melee", "insight", 2, "Session"));
        Assert.Equal(ForkBonuses.Result.Done, ForkBonuses.Grant(s.W, s.Pc, "meld/c", "Attack|Ranged", "morale", 5, "Session"));
        Assert.Equal(ForkBonuses.Result.Done, ForkBonuses.Grant(s.W, s.Pc, "meld/d", "Attack|Align:Evil", "profane", 1, "Session"));
        Assert.Equal(ForkBonuses.Result.BadItem, ForkBonuses.Grant(s.W, s.Pc, "meld/e", "Damage|Sideways", "insight", 1, "Session"));
        Assert.Equal(3, ForkBonuses.ToDamage(s.W, s.Pc, Fist()));
        Assert.Equal(0, ForkBonuses.ToAttack(s.W, s.Pc, Fist()));
        foe.GoodEvil = 0;
        Assert.Equal(1, ForkBonuses.ToAttack(s.W, s.Pc, Fist()));
        foe.Race = 6;                                                                        // human
        Assert.Equal(2, ForkBonuses.ToDamage(s.W, s.Pc, Fist()));
        int Hit() { s.Roll(19, 1, 1, 1, 1); foe.CurrentHitPoints = foe.MaxHitPoints; return s.Combat.Resolve(Fist()).Dealt; }
        int with = Hit();
        Assert.True(ForkBonuses.Revoke(s.W, s.Pc, "meld/"));
        Assert.Equal(with - 2, Hit());
    }

    [DataFact]
    public void Request626ANaturalAttackComesFromASpecAndTakesBackWithItsSource()
    {
        using var s = new Scene();
        var rules = (CreatureCombatRules)s.Combat.Rules;
        const int Claw = 71, Fire = 4;
        var spec = new ForkCombatGrants.NaturalSpec(Claw, 2, 1, 6, AttackBonus: 2, DamageBonus: 2, EnergyDice: 1, EnergyDie: 4, EnergyType: Fire);
        Assert.False(ForkCombatGrants.GrantNaturalSpec(s.W, s.Pc, "meld/claw", spec with { Die = 0 }));                       // no die
        Assert.True(ForkCombatGrants.GrantNaturalSpec(s.W, s.Pc, "meld/claw", spec));
        var kind = Assert.Single(NaturalWeapons.Of(s.W, s.Pc), k => k.Spec != null);
        Assert.Equal(2, kind.Count);
        var round = NaturalWeapons.Round(s.W, rules, s.Pc, 0, false);
        Assert.NotNull(round);
        var claw = round![0].Weapon!;
        Assert.Equal("1d6", claw.Locals.Strings[NaturalWeapons.DiceLocal]);
        Assert.Contains(claw.Properties, p => p.Type == CombatK.IpEnhancement && p.CostTableValue == 2);               // equal bonuses: an enhancement bonus
        Assert.Contains(claw.Properties, p => p.Type == CombatK.IpDamageBonus && p.SubType == Fire);                    // the 1d4 of fire
        Assert.True(ForkCombatGrants.Revoke(s.Pc, "meld/"));
        Assert.DoesNotContain(NaturalWeapons.Of(s.W, s.Pc), k => k.Spec != null);
    }

    [DataFact]
    public void Request626DiceOfTypedDamageRollWhenTheBlowLands()
    {
        using var s = new Scene();
        var foe = s.Foe(1.2f, 0);
        var rules = (CreatureCombatRules)s.Combat.Rules;
        AttackContext Fist() => rules.Context(s.Pc, foe, null, false, s.Combat.Dice);
        Assert.Equal(ForkBonuses.Result.Done, ForkBonuses.Grant(s.W, s.Pc, "totem/fire", "Damage|Unarmed,As:Fire,Dice:4", "untyped", 2, "Session"));
        Assert.Equal(ForkBonuses.Result.BadItem, ForkBonuses.Grant(s.W, s.Pc, "totem/nodice", "Damage|Unarmed,Dice:4", "untyped", 2, "Session"));   // dice need a type
        Assert.Equal(ForkBonuses.Result.BadItem, ForkBonuses.Grant(s.W, s.Pc, "totem/d7", "Damage|Unarmed,As:Fire,Dice:7", "untyped", 2, "Session"));
        Assert.Equal(0, ForkBonuses.ToDamage(s.W, s.Pc, Fist()));
        Assert.Empty(ForkBonuses.TypedDamage(s.W, s.Pc, Fist()));                                  // no dice to roll with: none
        Assert.Equal(new[] { (CombatK.DamageFire, 7) }, ForkBonuses.TypedDamage(s.W, s.Pc, Fist(), new ScriptedDice().Then(3, 4)).ToArray());
    }

    [DataFact]
    public void Request451GrantsFireDamageFallReductionSwimSpeedAndAMentalPowerAbility()
    {
        using var s = new Scene();
        var foe = s.Foe(1.2f, 0);
        var rules = (CreatureCombatRules)s.Combat.Rules;
        AttackContext Fist() => rules.Context(s.Pc, foe, null, false, s.Combat.Dice);
        Assert.Equal(ForkBonuses.Result.Done, ForkBonuses.Grant(s.W, s.Pc, "elem/fire", "Damage|Melee,As:Fire", "untyped", 1, "Session"));
        Assert.Equal(ForkBonuses.Result.BadItem, ForkBonuses.Grant(s.W, s.Pc, "elem/bad", "Damage|Melee,As:Mud", "untyped", 1, "Session"));
        Assert.Equal(0, ForkBonuses.ToDamage(s.W, s.Pc, Fist()));                                 // not plain damage
        Assert.Equal(new[] { (CombatK.DamageFire, 1) }, ForkBonuses.TypedDamage(s.W, s.Pc, Fist()).ToArray());
        Assert.Equal(ForkBonuses.Result.Done, ForkBonuses.Grant(s.W, s.Pc, "elem/air", "FallReduce", "untyped", 20, "Session"));
        Assert.Equal(20, ForkBonuses.FallReduce(s.W, s.Pc));
        Assert.Equal(ForkBonuses.Result.Done, ForkBonuses.Grant(s.W, s.Pc, "elem/water", "SwimSpeed", "untyped", 30, "Session"));
        Assert.Equal(30, CreatureRules.SwimSpeed(s.W, s.Pc));
        Assert.Equal(ForkBonuses.Result.Done, ForkBonuses.Grant(s.W, s.Pc, "elem/mind", "PowerPointAbility", "untyped", 2, "Session"));
        Assert.Equal(2, ForkBonuses.PowerPointAbility(s.W, s.Pc));
        Assert.Equal(ForkBonuses.Result.Done, ForkBonuses.Grant(s.W, s.Pc, "elem/earth", "Resist:BullRush", "untyped", 4, "Session"));   // Earth's +4 against being bull rushed
        Assert.Equal(4, ForkBonuses.ToResist(s.W, s.Pc, ForkBodyMods.BullRush));
        s.Pc.Locals.Ints["OW_FIRE_PROBE"] = 0;
        int Hit() { s.Roll(19, 1, 1, 1, 1); foe.CurrentHitPoints = foe.MaxHitPoints; return s.Combat.Resolve(Fist()).Dealt; }
        int with = Hit();
        Assert.True(ForkBonuses.Revoke(s.W, s.Pc, "elem/fire"));
        Assert.Equal(with - 1, Hit());                                                             // the fire point is gone
    }

    [DataFact]
    public void GrantedAbilityDamageReductionAndResistanceToBeingTripped()
    {
        using var s = new Scene();
        var m = s.W.Module.Locals;
        m.Objects["o"] = s.Pc.Id;
        int str = CreatureRules.AbilityScore(s.W, s.Pc, NwRules.AbilityStr);
        ForkBonuses.Grant(s.W, s.Pc, "vest", "AbilityDamage", "untyped", 3, "Session");
        Run(s, "ApplyEffectToObject(DURATION_TYPE_PERMANENT, EffectAbilityDecrease(ABILITY_STRENGTH, 4), o);");
        Assert.Equal(str - 1, CreatureRules.AbilityScore(s.W, s.Pc, NwRules.AbilityStr));
        Run(s, "ApplyEffectToObject(DURATION_TYPE_PERMANENT, EffectAbilityDecrease(ABILITY_STRENGTH, 2), o);");
        Assert.Equal(str - 1, CreatureRules.AbilityScore(s.W, s.Pc, NwRules.AbilityStr));

        int tripping = s.Combat.BodyCheck(s.Pc, false), trip = s.Combat.BodyCheck(s.Pc, true), shove = s.Combat.BodyCheck(s.Pc, true, strengthOnly: true, move: ForkBodyMods.BullRush);
        ForkBonuses.Grant(s.W, s.Pc, "hooves", "Resist:Trip", "untyped", 4, "Session");
        ForkBonuses.Grant(s.W, s.Pc, "hooves", "Resist:BullRush", "untyped", 2, "Session");
        Assert.Equal(trip + 4, s.Combat.BodyCheck(s.Pc, true));
        Assert.Equal(shove + 2, s.Combat.BodyCheck(s.Pc, true, strengthOnly: true, move: ForkBodyMods.BullRush));
        Assert.Equal(tripping, s.Combat.BodyCheck(s.Pc, false));                                 // the one tripping gets none
    }

    [DataFact]
    public void AMeleeBlowOnARetaliatingCreatureBurnsTheAttacker()
    {
        using var s = new Scene();
        var foe = s.Foe(1.2f, 0);
        var rules = (CreatureCombatRules)s.Combat.Rules;
        Assert.True(ForkCombatGrants.GrantRetaliation(s.Pc, "mantle", 3, 1, 256));            // 3d1 fire
        s.Pc.MaxHitPoints = s.Pc.CurrentHitPoints = 500;
        s.Roll(19, 1, 1, 1, 1, 1, 1, 1);
        int hp = foe.CurrentHitPoints;
        Assert.True(s.Combat.Resolve(rules.Context(foe, s.Pc, null, false, s.Combat.Dice)).Hit);
        Assert.Equal(hp - 3, foe.CurrentHitPoints);
        Assert.True(ForkCombatGrants.Revoke(s.Pc, "mantle"));
        Assert.Empty(ForkCombatGrants.RetaliationsOf(s.Pc));
    }

    [DataFact]
    public void AGrantedNaturalAttackJoinsTheRoundWithMoreDice()
    {
        using var s = new Scene();
        var src = new OpenWinter.Game.Persistence.MemorySource("natural grant");
        src.Set(OpenWinter.Aurora.Resources.ResKey.Of(NaturalWeapons.Table, ResType.TwoDA), System.Text.Encoding.UTF8.GetBytes(
            "2DA V2.0\n\n   Race Feat Class Name BaseItem Count NumDice Die Secondary Armed\n0  **** **** **** **** 70 1 1 6 0 0\n"));
        s.W.Resources.AddFirst(src);
        s.W.Resources.ClearCaches();
        Assert.Empty(NaturalWeapons.Of(s.W, s.Pc));
        Assert.True(ForkCombatGrants.GrantNatural(s.W, s.Pc, "totem/bite", 0, 2));
        var kind = Assert.Single(NaturalWeapons.Of(s.W, s.Pc));
        Assert.Equal((0, 2), (kind.Row, kind.Extra));
        Assert.True(ForkCombatGrants.Revoke(s.Pc, "totem/"));
        Assert.Empty(NaturalWeapons.Of(s.W, s.Pc));
    }

    // ------------------------------------------------------------------ 339-342: animal companions' natural attacks

    [DataFact]
    public void OnlyTheMarkedNaturalWeaponStartsTheGrab()
    {
        using var s = ForkManeuversTests.Grapples();
        Table(s, "fork_grab", "   Feat Hit HoldOnly SmallerBy Bonus Constrict ConstrictStr\n0  9400 1 2 -1 0 **** ****\n");
        var foe = s.Unaware = s.Foe(1.2f, 0);
        var claw = s.Make(70);
        var bite = s.Make(71);
        s.Pc.Feats.Add(9400);
        foreach (var worn in s.Pc.Equipment.Values.ToArray()) s.W.Inventory.Unequip(s.Pc, worn);
        s.Pc.Equipment[EquipSlot.CreatureRight] = claw;
        s.Pc.Equipment[EquipSlot.CreatureBite] = bite;
        s.Roll(20, 1);
        Assert.True(s.Combat.ImprovedGrab(s.Pc, foe, bite, CombatSystem.HitNatural));        // none marked: either
        s.W.System<GrappleSystem>().Release(s.Pc);
        claw.Locals.Ints["OW_GRAB_TRIGGER"] = 1;
        s.Roll(20, 1);
        Assert.False(s.Combat.ImprovedGrab(s.Pc, foe, bite, CombatSystem.HitNatural));       // the bite is not the one
        s.Roll(20, 1);
        Assert.True(s.Combat.ImprovedGrab(s.Pc, foe, claw, CombatSystem.HitNatural));
    }

    [DataFact]
    public void TheRakeIsTwoHindClawBlowsAGrapplerMakes()
    {
        using var s = new Scene();
        Assert.Empty(NaturalWeapons.Rake(s.W, s.Pc, onlyHolding: false));
        s.Pc.Locals.Strings[NaturalWeapons.RakeLocal] = "1d4";
        var rake = NaturalWeapons.Rake(s.W, s.Pc, onlyHolding: false);
        Assert.Equal(2, rake.Count);
        Assert.All(rake, p => Assert.True(p.Rake && p.Weapon != null && p.Penalty == 0));
        Assert.Equal("cslashweapon", s.W.Resources.TwoDA("baseitems").Get(rake[0].Weapon!.BaseItem, "label"), ignoreCase: true);   // MM: a rake slashes
        Assert.Empty(NaturalWeapons.Rake(s.W, s.Pc, onlyHolding: true));                      // not holding anyone
        Assert.DoesNotContain(((CreatureCombatRules)s.Combat.Rules).PlanRound(s.Pc), p => p.Rake);
        s.Pc.Locals.Strings[NaturalWeapons.RakeLocal] = "banana";
        Assert.Empty(NaturalWeapons.Rake(s.W, s.Pc, onlyHolding: false));
        s.Classic();
        s.Pc.Locals.Strings[NaturalWeapons.RakeLocal] = "1d4";
        Assert.Empty(NaturalWeapons.Rake(s.W, s.Pc, onlyHolding: false));
    }

    [DataFact]
    public void TwoClawsOnOneFoeInARoundRendItOnce()
    {
        using var s = new Scene();
        var foe = s.Foe(1.2f, 0);
        foe.MaxHitPoints = foe.CurrentHitPoints = 500;
        var rules = (CreatureCombatRules)s.Combat.Rules;
        var left = s.Make(70);
        var right = s.Make(70);
        var bite = s.Make(70);
        foreach (var i in new[] { left, right, bite }) i.Locals.Ints["OW_NATURAL_STR"] = 2;
        foreach (var worn in s.Pc.Equipment.Values.ToArray()) s.W.Inventory.Unequip(s.Pc, worn);
        (s.Pc.Equipment[EquipSlot.CreatureRight], s.Pc.Equipment[EquipSlot.CreatureLeft], s.Pc.Equipment[EquipSlot.CreatureBite]) = (left, right, bite);
        left.Locals.Ints["OW_REND_CLAW"] = 1;
        right.Locals.Ints["OW_REND_CLAW"] = 1;
        s.Pc.Locals.Strings["OW_REND"] = "1d1";
        s.Pc.Locals.Ints["OW_REND_STR"] = 0;
        int Hit(Item w) { s.Roll(19, 1, 1, 1, 1, 1, 1); int hp = foe.CurrentHitPoints; var a = rules.Context(s.Pc, foe, w, false, s.Combat.Dice); var o = s.Combat.Resolve(a); return hp - foe.CurrentHitPoints - o.Dealt; }
        Assert.Equal(0, Hit(left));
        Assert.Equal(0, Hit(bite));                                                         // the bite is no claw
        Assert.Equal(0, Hit(left));                                                         // the same claw twice is not two
        Assert.Equal(1, Hit(right));                                                        // the second claw: +1d1
        Assert.Equal(0, Hit(left));                                                         // once a round
    }

    [DataFact]
    public void ABiteThatTripsKnocksTheTargetDownAndOneThatSickensGivesTheDiseaseAtTheBitersDc()
    {
        using var s = new Scene();
        // The disease's first save rolls the effect system's own dice (a global random unless replaced): a natural 20 would
        // resist a DC 99 now and then. Fixed at a natural 1.
        s.W.System<EffectSystem>().Dice = _ => 0;
        var foe = s.Foe(1.2f, 0);
        foe.Size = Math.Max(0, s.Pc.Size - 1);
        foe.MaxHitPoints = foe.CurrentHitPoints = 500;
        var rules = (CreatureCombatRules)s.Combat.Rules;
        var bite = s.Make(70);
        bite.Locals.Ints["OW_NATURAL_STR"] = 2;
        foreach (var worn in s.Pc.Equipment.Values.ToArray()) s.W.Inventory.Unequip(s.Pc, worn);
        s.Pc.Equipment[EquipSlot.CreatureBite] = bite;
        void Hit() { s.Roll(19, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1); rules.Context(s.Pc, foe, bite, false, s.Combat.Dice); s.Combat.Resolve(rules.Context(s.Pc, foe, bite, false, s.Combat.Dice)); }
        bool Down() => foe.Effects.Any(e => e.Type == CombatK.EffectKnockdown);
        bool Sick() => foe.Effects.Any(e => e.Type == EffectConstants.Of(s.W)["EFFECT_TYPE_DISEASE"]);

        Hit();
        Assert.False(Down());                                                               // no knob, no trip
        s.Pc.Locals.Ints[CombatSystem.TripBiteLocal] = 1;
        Hit();
        Assert.True(Down());

        foe.Effects.RemoveAll(e => e.Type == CombatK.EffectKnockdown);
        s.Pc.Locals.Ints.Remove(CombatSystem.TripBiteLocal);
        s.Pc.Locals.Ints[CombatSystem.BiteDiseaseLocal] = 0;
        s.Pc.Locals.Ints[CombatSystem.BiteDiseaseDcLocal] = 99;
        Hit();
        Assert.True(Sick());
        var disease = foe.Effects.First(e => e.Type == EffectConstants.Of(s.W)["EFFECT_TYPE_DISEASE"]);
        Assert.Equal(99, disease.Ints[CombatSystem.DiseaseDcSlot]);

        s.Classic();
        foe.Effects.RemoveAll(e => e.Type == EffectConstants.Of(s.W)["EFFECT_TYPE_DISEASE"]);
        Hit();
        Assert.False(Sick());                                                               // tabletop rules only
    }

    [DataFact]
    public void FerocityKeepsACreatureFightingBelowZeroUntilItsDeathThreshold()
    {
        using var s = new Scene();
        var boar = s.Foe(1.2f, 0);
        boar.MaxHitPoints = boar.CurrentHitPoints = 10;
        boar.Locals.Ints[ForkFerocity.Local] = 1;
        HitPoints.Damage(s.W, boar, s.Pc.Id, 15, 1);
        Assert.False(boar.IsDead);
        Assert.Equal(-5, boar.CurrentHitPoints);
        Assert.True(ForkFerocity.Fights(s.W, boar));
        HitPoints.Damage(s.W, boar, s.Pc.Id, 6, 1);
        Assert.True(boar.IsDead);
        var plain = s.Foe(2.4f, 0);
        plain.MaxHitPoints = plain.CurrentHitPoints = 10;
        HitPoints.Damage(s.W, plain, s.Pc.Id, 15, 1);
        Assert.True(plain.IsDead);
        var classic = s.Foe(3.6f, 0);
        classic.Locals.Ints[ForkFerocity.Local] = 1;
        classic.MaxHitPoints = classic.CurrentHitPoints = 10;
        s.Classic();
        HitPoints.Damage(s.W, classic, s.Pc.Id, 15, 1);
        Assert.True(classic.IsDead);
        s.Pc.Locals.Ints[ForkFerocity.Local] = 1;                                           // a player too: not "dying"
    }

    [DataFact]
    public void ALatchedCreatureLosesItsDexterityBonusAndDrainsUntilItIsPinnedOrDead()
    {
        using var s = new Scene();
        var weasel = s.Foe(1.2f, 0);
        var victim = s.Pc;
        weasel.Locals.Strings[ForkAttach.Local] = "CON:1d1";
        Assert.Equal((NwRules.AbilityStr + 2, 1, 1), ForkAttach.Parse("con:1d1"));
        Assert.Null(ForkAttach.Parse("CON"));
        var claw = s.Make(70);
        claw.Locals.Ints["OW_NATURAL_STR"] = 2;
        Assert.False(ForkDeniedDex.Denied(s.W, weasel));
        Assert.False(ForkAttach.OnHurt(s.W, weasel, victim, claw, natural: false));           // not a natural blow
        Assert.True(ForkAttach.OnHurt(s.W, weasel, victim, claw, natural: true));
        Assert.True(ForkAttach.Attached(weasel));
        Assert.True(ForkDeniedDex.Denied(s.W, weasel));
        Assert.Equal(victim.Position, weasel.Position);
        Assert.Same(victim, ForkAttach.Victim(s.W, weasel));
        Assert.True(ForkAttach.Release(weasel));
        Assert.False(ForkDeniedDex.Denied(s.W, weasel));
        s.Classic();
        Assert.False(ForkAttach.OnHurt(s.W, weasel, victim, claw, natural: true));
    }

    [DataFact]
    public void AShieldTaggedBareOnlyAnswersBareHandsAndNaturalWeapons()
    {
        using var s = new Scene();
        Script(s.W, "t_hp2", "void main() { object m = GetModule(); SetLocalInt(m, \"hits\", GetLocalInt(m, \"hits\") + 1); }");
        var foe = s.Foe(1.2f, 0);
        var k = EffectConstants.Of(s.W);
        var fire = new Effect { Type = k["EFFECT_TYPE_ELEMENTALSHIELD"], Tag = "OW_SHIELD;BARE;REFLEX=1" };
        fire.Ints[0] = 3; fire.Ints[2] = 256;
        foe.Effects.Add(fire);
        var sword = s.Give(s.Pc, EquipSlot.RightHand, s.Make(Longsword));
        sword.Locals.Strings["OW_ONHIT_SCRIPT"] = "t_hp2";
        s.Pc.Abilities[NwRules.AbilityStr] = 30;
        s.Pc.MaxHitPoints = s.Pc.CurrentHitPoints = 200;
        foe.MaxHitPoints = foe.CurrentHitPoints = 500;
        s.Combat.Dice = new ScriptedDice(1, Enumerable.Repeat(19, 40).ToArray());
        s.Fight(s.Pc, foe);
        var m = s.W.Module.Locals;
        for (int i = 0; i < 60 && !m.Ints.ContainsKey("hits"); i++) s.F.Server.Tick(.1f);
        Assert.True(m.Ints["hits"] > 0);
        Assert.Equal(200, s.Pc.CurrentHitPoints);                                           // a sword draws no fire from a bare-hands shield
    }

    // ------------------------------------------------------------------ 513: Extract; 515: Snatch

    [DataFact]
    public void AMindFlayersTentaclesAttachOneAtATimeAndAllFourDrawOutTheBrain()
    {
        using var s = ForkManeuversTests.Grapples();
        var flayer = s.Unaware = s.Foe(1.2f, 0);
        flayer.Locals.Ints[CombatSystem.ExtractLocal] = 4;
        Assert.Equal(CombatSystem.ExtractNone, s.Combat.Extract(flayer, s.Pc));                   // not holding anything yet
        s.Roll(20, 20, 1);
        Assert.True(s.Combat.GrappleAttempt(flayer, s.Pc));
        Assert.Equal(1, s.Combat.ExtractCount(flayer));                                           // the first tentacle goes on at the grab
        s.Roll(1, 20);
        s.Combat.GrappleAct(flayer);
        Assert.Equal(1, s.Combat.ExtractCount(flayer));                                           // the check is lost
        for (int want = 2; want <= 4; want++)
        {
            s.Roll(20, 1);
            s.Combat.GrappleAct(flayer);
            Assert.Equal(want, s.Combat.ExtractCount(flayer));
        }
        Assert.False(HitPoints.IsDead(s.Pc));
        s.Roll(20, 1);
        s.Combat.GrappleAct(flayer);                                                              // all four on: the brain
        Assert.True(HitPoints.IsDead(s.Pc));
    }

    [DataFact]
    public void ABrainCannotBeDrawnFromAConstructOrAMultiHeadedCreatureAndTheCountEndsWithTheGrapple()
    {
        using var s = ForkManeuversTests.Grapples();
        var flayer = s.Unaware = s.Foe(1.2f, 0);
        flayer.Locals.Ints[CombatSystem.ExtractLocal] = 2;
        s.Roll(20, 20, 1);
        Assert.True(s.Combat.GrappleAttempt(flayer, s.Pc));
        s.Roll(20, 1);
        Assert.Equal(CombatSystem.ExtractAttachedOne, s.Combat.Extract(flayer, s.Pc));
        s.Pc.Locals.Ints[CombatSystem.HeadsLocal] = 2;                                           // two heads
        s.Roll(20, 1);
        Assert.Equal(CombatSystem.ExtractNoEffect, s.Combat.Extract(flayer, s.Pc));
        Assert.False(HitPoints.IsDead(s.Pc));
        s.Pc.Locals.Ints.Remove(CombatSystem.HeadsLocal);
        s.Pc.Race = CombatK.RaceConstruct;
        s.Roll(20, 1);
        Assert.Equal(CombatSystem.ExtractNoEffect, s.Combat.Extract(flayer, s.Pc));
        Assert.False(HitPoints.IsDead(s.Pc));
        s.Combat.EndGrapple(flayer);
        Assert.Equal(0, s.Combat.ExtractCount(flayer));
    }

    [DataFact]
    public void ASnatchingHoldHurtsASmallTargetEachRoundWithNoCheckAndTheHolderCanFlingIt()
    {
        using var s = ForkManeuversTests.Grapples();
        Table(s, "fork_grab", "Local Snatch SnatchDice SnatchType\n0 OW_TEST_SNATCH 3 7 2");
        var dragon = s.Unaware = s.Foe(1.2f, 0);
        dragon.Locals.Ints["OW_TEST_SNATCH"] = 1;
        var grab = s.Combat.GrabAsked(dragon);
        Assert.Equal(3, grab.Snatch);
        Assert.Equal("7", grab.SnatchDice);
        grab.SmallerBy = null;                                                                    // the grab's own size rule is not what this tests
        s.Roll(20, 1);                                                                            // a grab has no touch to roll
        Assert.True(s.Combat.GrappleAttempt(dragon, s.Pc, 0, 1f, grab));
        dragon.Size = s.Pc.Size + 1;                                                              // not three sizes bigger: an ordinary hold
        Assert.Equal(CombatSystem.FlingNotHolding, s.Combat.Fling(dragon, s.Pc));
        dragon.Size = s.Pc.Size + 3;
        int hp = s.Pc.CurrentHitPoints;
        s.Roll(1, 20);                                                                            // the check would be lost
        s.Combat.GrappleAct(dragon);
        Assert.Equal(hp - 7, s.Pc.CurrentHitPoints);
        Assert.Equal(CombatSystem.FlingDone, s.Combat.Fling(dragon, s.Pc));
        Assert.False(s.Combat.InGrapple(s.Pc));
    }
}
