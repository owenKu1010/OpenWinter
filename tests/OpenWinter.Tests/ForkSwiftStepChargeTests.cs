using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>G11 E72 and E15: fork_twoweapon SwiftStep (a 5-foot step as a swift action after hitting one foe with both weapons) and fork_charge LevelClass/EachLevelFlat/Need 5 (a charge with a smite).</summary>
public class ForkSwiftStepChargeTests
{
    const int StepFeat = 30011, SmiteCharge = 30012, Paladin = 6, Longsword = 1, Shortsword = 0;

    static ForkManeuversTests.Scene Setup()
    {
        var s = new ForkManeuversTests.Scene();
        var source = new MemorySource("g11 e72 e15");
        source.Set(ResKey.Of(ForkTwoWeapon.Table, ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(
            "2DA V2.0\r\n\r\n   Feat OffAttacks Shield ShieldDefend RendDice RendWeapon RendStr SwiftStep\r\n" +
            $"0  {StepFeat} **** **** **** **** **** **** 1\r\n"));
        source.Set(ResKey.Of("fork_charge", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(
            "2DA V2.0\r\n\r\n   Feat Race Class Level Appearance Spell Local Attack AC Dice Flat Powerful Pounce Need Npc Group EachAttack EachFlat EachLocal LevelClass EachLevelFlat\r\n" +
            $"0  {SmiteCharge} **** **** **** **** **** **** **** **** **** **** **** **** 5 **** **** **** **** **** {Paladin} 2\r\n"));
        s.W.Resources.AddFirst(source); s.W.Resources.ClearCaches();
        return s;
    }

    [DataFact]
    public void HittingOneFoeWithBothWeaponsOwesASwiftStepThatIsNotTheRoundsStep()
    {
        using var s = Setup();
        s.Pc.Feats.Clear(); s.Pc.Feats.Add(StepFeat);
        var main = s.Give(s.Pc, EquipSlot.RightHand, s.Make(Longsword));
        var off = s.Give(s.Pc, EquipSlot.LeftHand, s.Make(Shortsword));
        var foe = s.Foe(1.2f, 0);
        var hands = new HandHits();
        void Hit(bool offHand)
        {
            var a = s.Combat.Rules.Context(s.Pc, foe, offHand ? off : main, offHand, s.Combat.Dice);
            a.Hands = hands;
            ForkTwoWeapon.Landed(s.W, new AttackOutcome { Context = a, Hit = true });
        }
        Hit(false);
        Assert.Equal(0, s.Pc.Locals.Ints.GetValueOrDefault(FiveFootStep.SwiftLocal));
        Hit(true);
        Assert.True(s.Pc.Locals.Ints.GetValueOrDefault(FiveFootStep.SwiftLocal) > s.W.Time);
        int before = s.Pc.StepsThisRound;
        s.Pc.LastWalkAt = s.W.Time;                                        // it has moved this round: the ordinary step would be refused
        Assert.Null(FiveFootStep.Refusal(s.W, s.Pc));                      // the swift one is not
        Assert.True(FiveFootStep.Take(s.W, s.Pc, s.Pc.Position + new System.Numerics.Vector3(1.5f, 0, 0)));
        Assert.Equal(before, s.Pc.StepsThisRound);
        Assert.False(s.Pc.Locals.Ints.ContainsKey(FiveFootStep.SwiftLocal));
    }

    [DataFact]
    public void ACallSmiteChargeAddsTheClassLevelsDamage()
    {
        using var s = Setup();
        var foe = s.Foe(6f, 0);
        s.Pc.Classes.Clear(); s.Pc.Classes.Add(new CreatureClass { Class = Paladin, Level = 7 });
        s.Pc.Feats.Add(SmiteCharge);
        ForkBodyMods.Charge Rush() => ForkBodyMods.ChargeOf(s.W, s.Pc, foe, false, false, false, false);
        Assert.Equal(0, Rush().Flat);                                      // no smite called
        s.Combat.State(s.Pc).PendingFeat = NwRules.FeatSmiteEvil;
        Assert.Equal(14, Rush().Flat);                                     // +2 for each of 7 paladin levels
    }

    [DataFact]
    public void AChargeWithStrHalvesAddsThatManyHalvesOfTheStrengthModifier()
    {
        using var s = Setup();
        var source = new MemorySource("572");
        source.Set(ResKey.Of("fork_charge", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(
            "2DA V2.0"+"\r\n\r\n"+"   Feat Race Class Level Appearance Spell Local Attack AC Dice Flat Powerful Pounce Need Npc Group StrHalves"+"\r\n" +
            $"0  {SmiteCharge} **** **** **** **** **** **** **** **** **** 1 **** **** **** **** **** 3"+"\r\n"));
        s.W.Resources.AddFirst(source); s.W.Resources.ClearCaches();
        var foe = s.Foe(6f, 0);
        s.Pc.Feats.Add(SmiteCharge);
        s.Pc.Abilities[NwRules.AbilityStr] = 18;                          // +4
        Assert.Equal(1 + 6, ForkBodyMods.ChargeOf(s.W, s.Pc, foe, false, false, false, false).Flat);   // Flat 1, and one and a half times +4
    }
}
