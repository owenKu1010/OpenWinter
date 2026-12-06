using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Scripting;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using Xunit;
using Scene = OpenWinter.Tests.ForkManeuversTests.Scene;

namespace OpenWinter.Tests;

/// <summary>Request 396 (psionic domain auras): maneuver, threat range, hardness, penetration and blow-condition grants, weapons that count as something, power point drain.</summary>
public class ForkDomainAuraTests
{
    static void Give(Scene s, string source, string item, int value, string type = "untyped") =>
        Assert.Equal(ForkBonuses.Result.Done, ForkBonuses.Grant(s.W, s.Pc, source, item, type, value, "Session"));

    [DataFact]
    public void GrantedManeuverBonusesCountOnBothSidesOfTheCheck()
    {
        using var s = new Scene();
        int trip = s.Combat.BodyCheck(s.Pc, false), tripDefending = s.Combat.BodyCheck(s.Pc, true);
        int shove = s.Combat.BodyCheck(s.Pc, false, strengthOnly: true, move: ForkBodyMods.BullRush);
        int grapple = s.Combat.GrappleBonus(s.Pc), escape = s.Combat.GrappleBonus(s.Pc, escaping: true);
        int disarm = ForkBodyMods.Bonus(s.W, s.Pc, ForkBodyMods.Disarm, false);
        Give(s, "liberty", "Trip", 3);
        Give(s, "liberty/b", "Bullrush", 2);
        Give(s, "liberty/g", "Grapple", 4);
        Give(s, "liberty/d", "Disarm", 5);
        Assert.Equal(trip + 3, s.Combat.BodyCheck(s.Pc, false));
        Assert.Equal(tripDefending + 3, s.Combat.BodyCheck(s.Pc, true));
        Assert.Equal(shove + 2, s.Combat.BodyCheck(s.Pc, false, strengthOnly: true, move: ForkBodyMods.BullRush));
        Assert.Equal(grapple + 4, s.Combat.GrappleBonus(s.Pc));
        Assert.Equal(escape + 4, s.Combat.GrappleBonus(s.Pc, escaping: true));
        Assert.Equal(disarm + 5, ForkBodyMods.Bonus(s.W, s.Pc, ForkBodyMods.Disarm, false));
        Assert.True(ForkBonuses.Revoke(s.W, s.Pc, "liberty/"));
        Assert.Equal(trip + 3, s.Combat.BodyCheck(s.Pc, false));   // "liberty" itself is another source
        Assert.True(ForkBonuses.Revoke(s.W, s.Pc, "liberty"));
        Assert.Equal(trip, s.Combat.BodyCheck(s.Pc, false));
    }

    [DataFact]
    public void ThreatRangeGrowsOnceAndHardnessCountsHalf()
    {
        using var s = new Scene();
        var foe = s.Foe(1.2f, 0);
        var rules = (CreatureCombatRules)s.Combat.Rules;
        int Threat() => rules.Critical(rules.Context(s.Pc, foe, null, false, s.Combat.Dice)).Threat;
        int plain = Threat();
        Give(s, "conflict", "CritThreat", 2);
        Assert.Equal(Math.Max(2, plain - 2), Threat());
        Assert.False(ForkBonuses.HalvesHardness(s.W, s.Pc));
        Give(s, "ruin", "HardnessHalf", 1);
        Assert.True(ForkBonuses.HalvesHardness(s.W, s.Pc));

        // a creature with hardness (OW_HARDNESS): half of it comes off the blow of one with the grant
        foe.Locals.Ints[HitPoints.HardnessLocal] = 10;
        int Through(uint by) => HitPoints.Defend(s.W, foe, by, new Dictionary<int, int> { [CombatK.DamageSlashing] = 20 }, 0, false, false, null, null, false, null)
            .GetValueOrDefault(CombatK.DamageSlashing);
        Assert.Equal(15, Through(s.Pc.Id));
        Assert.Equal(10, Through(foe.Id));
        Assert.True(ForkBonuses.Revoke(s.W, s.Pc, "ruin"));
        Assert.Equal(10, Through(s.Pc.Id));
    }

    [DataFact]
    public void PenetrationCountsAgainstTheTypesNamedAndOnlyThose()
    {
        using var s = new Scene();
        var human = s.Foe(1.2f, 0);
        human.Race = 6;
        var undead = s.Foe(-1.2f, 0);
        undead.Race = 24;
        string humanType = CreatureRules.CreatureType(s.W, human), undeadType = CreatureRules.CreatureType(s.W, undead);
        Assert.NotEqual(humanType, undeadType);
        Give(s, "planes", "Penetration|Type:" + undeadType, 4);
        Give(s, "planes/all", "Penetration", 1);
        Assert.Equal(5, ForkBonuses.ToPenetration(s.W, s.Pc, undead));
        Assert.Equal(1, ForkBonuses.ToPenetration(s.W, s.Pc, human));
        // conditions about a blow make no sense on a penetration check
        Assert.Equal(ForkBonuses.Result.BadItem, ForkBonuses.Grant(s.W, s.Pc, "x", "Penetration|Melee", "untyped", 1, "Session"));
        Assert.Equal(ForkBonuses.Result.BadItem, ForkBonuses.Grant(s.W, s.Pc, "x", "Penetration|VsHurt,Sideways", "untyped", 1, "Session"));
    }

    [DataFact]
    public void BlowsOnTheHurtAndOnThoseWhoAttackAFriendCountForMore()
    {
        using var s = new Scene();
        var foe = s.Foe(1.2f, 0);
        var friend = s.Spawn(-1.2f, 0);
        s.W.Factions.SetPersonal(s.Pc, friend, 100);
        s.W.Factions.SetPersonal(friend, s.Pc, 100);
        var rules = (CreatureCombatRules)s.Combat.Rules;
        AttackContext Fist() => rules.Context(s.Pc, foe, null, false, s.Combat.Dice);
        Give(s, "judgment", "Attack|VsAttackerOfAlly", 1, "morale");
        Give(s, "suffer", "Damage|VsHurt,Melee", 2, "morale");
        Assert.Equal(0, ForkBonuses.ToAttack(s.W, s.Pc, Fist()));
        Assert.Equal(0, ForkBonuses.ToDamage(s.W, s.Pc, Fist()));
        foe.CurrentHitPoints = foe.MaxHitPoints - 1;
        Assert.Equal(2, ForkBonuses.ToDamage(s.W, s.Pc, Fist()));
        s.Combat.State(foe).Target = s.Pc.Id;                                                // it is after the one with the grant
        Assert.Equal(0, ForkBonuses.ToAttack(s.W, s.Pc, Fist()));
        s.Combat.State(foe).Target = friend.Id;                                              // it is after a friend
        Assert.Equal(1, ForkBonuses.ToAttack(s.W, s.Pc, Fist()));
        Assert.Equal(ForkBonuses.Result.Done, ForkBonuses.Grant(s.W, s.Pc, "x", "Damage|Type:Undead,VsHurt", "untyped", 1, "Session"));
    }

    [DataFact]
    public void ThoseWhoAttackedAFriendWithinTheLastRoundCountEvenAfterTheyTurnToSomeoneElse()
    {
        using var s = new Scene();
        var foe = s.Foe(1.2f, 0);
        var friend = s.Spawn(-1.2f, 0);
        s.W.Factions.SetPersonal(s.Pc, friend, 100);
        s.W.Factions.SetPersonal(friend, s.Pc, 100);
        var rules = (CreatureCombatRules)s.Combat.Rules;
        AttackContext Fist() => rules.Context(s.Pc, foe, null, false, s.Combat.Dice);
        Give(s, "judgment", "Attack|VsAttackerOfAlly", 1, "morale");
        s.Combat.State(foe).Target = s.Pc.Id;                                                  // it is after the one with the grant now
        Assert.Equal(0, ForkBonuses.ToAttack(s.W, s.Pc, Fist()));
        s.Combat.State(foe).Recent.Add((friend.Id, s.W.Time));                                 // but it swung at a friend a moment ago
        Assert.Equal(1, ForkBonuses.ToAttack(s.W, s.Pc, Fist()));
        s.Combat.State(foe).Recent.Clear();
        s.Combat.State(foe).Recent.Add((friend.Id, s.W.Time - CombatSystem.RecentSeconds - 1));   // a round has gone by
        Assert.Equal(0, ForkBonuses.ToAttack(s.W, s.Pc, Fist()));
    }

    [DataFact]
    public void AWeaponCountsAsWhatTheCreatureOrItsEffectsSay()
    {
        using var s = new Scene();
        var foe = s.Foe(1.2f, 0);
        var rules = (CreatureCombatRules)s.Combat.Rules;
        BlowTraits Traits() => ForkReduction.Traits(s.W, rules, rules.Context(s.Pc, foe, null, false, s.Combat.Dice), rules.Stats(null)) ?? BlowTraits.None;
        var none = Traits() & (BlowTraits.Evil | BlowTraits.Good | BlowTraits.Magic | BlowTraits.Epic | BlowTraits.Lawful);
        Assert.Equal(BlowTraits.None, none);
        s.Pc.Locals.Strings[ForkReduction.CountsAsLocal] = "Evil; magic;Nonsense";
        Assert.Equal(BlowTraits.Evil | BlowTraits.Magic, Traits() & (BlowTraits.Evil | BlowTraits.Good | BlowTraits.Magic | BlowTraits.Epic));
        s.Pc.Locals.Strings.Remove(ForkReduction.CountsAsLocal);
        var k = EffectConstants.Of(s.W);
        var e = new Effect { Type = k.Icon, SubType = k.Supernatural, Tag = ForkReduction.CountsAsTag + "Good,Epic" };
        s.W.System<EffectSystem>().Apply(e, k.Permanent, s.Pc, 0);
        Assert.Equal(BlowTraits.Good | BlowTraits.Epic | BlowTraits.Magic, Traits() & (BlowTraits.Evil | BlowTraits.Good | BlowTraits.Magic | BlowTraits.Epic));
        // under the classic rules damage reduction looks at power, not traits
        s.Classic();
        Assert.Null(ForkReduction.Traits(s.W, rules, rules.Context(s.Pc, foe, null, false, s.Combat.Dice), rules.Stats(null)));
    }

    // ------------------------------------------------------------------ power point drain

    const int Psion = 4;

    static (World W, Creature A, Creature B) Psionics()
    {
        var rm = ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm"));
        var source = new MemorySource("psi drain");
        void Table(string name, string text) => source.Set(ResKey.Of(name, ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\n\n" + text));
        Table("fork_psionics", $" Class Book Powers Ability\n0 {Psion} t_book t_powers INT\n");
        Table("t_book", " PowersKnown MaxPowerLevel PowerPoints\n0 3 1 2\n1 5 1 6\n");
        Table("t_powers", " Label Level FeatID RealSpellID\n0 feedback 1 100 102\n");
        rm.AddFirst(source);
        var w = new World(rm);
        w.Register(w.Module);
        var area = new OpenWinter.Game.Areas.AreaLoader(w).Load("m0q1b");
        w.Areas.Add(area);
        Creature Make(float x)
        {
            var c = new Creature { RulesInitialised = true, CurrentHitPoints = 30, MaxHitPoints = 30, BaseHitPoints = 30, Race = 6 };
            for (int i = 0; i < 6; i++) c.Abilities[i] = 10;
            c.Classes.Add(new CreatureClass { Class = Psion, Level = 2 });
            w.AddToArea(c, area, new(x, 15, 0), 0, exact: true, enterEvent: false);
            return c;
        }
        return (w, Make(30), Make(32));
    }

    [DataFact]
    public void DrainedPointsGoToTheTakerSpentOnesFirstThenAsTemporaryPoints()
    {
        var (w, victim, taker) = Psionics();
        int pool = ForkPsionics.PointsLeft(w, victim), most = ForkPsionics.PointsLeft(w, taker);
        Assert.True(pool > 1);
        Assert.True(ForkPsionics.Spend(w, taker, 1));
        Assert.Equal(pool, ForkPsionics.Drain(w, victim, taker, 1000));                  // all it has
        Assert.Equal(0, ForkPsionics.PointsLeft(w, victim));
        Assert.Equal(most + pool - 1, ForkPsionics.PointsLeft(w, taker));                // the 1 spent came back, the rest are temporary
        Assert.Equal(0, ForkPsionics.Drain(w, victim, taker, 3));                        // nothing left to take
        Assert.Equal(0, ForkPsionics.Drain(w, taker, null, -4));
        int before = ForkPsionics.PointsLeft(w, taker);
        Assert.Equal(2, ForkPsionics.Drain(w, taker, null, 2));                          // no taker: only lost
        Assert.Equal(before - 2, ForkPsionics.PointsLeft(w, taker));
    }
}
