using OpenWinter.Game.Combat;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using Xunit;
using Scene = OpenWinter.Tests.ForkManeuversTests.Scene;

namespace OpenWinter.Tests;

/// <summary>Request 744: the breakdown adds up to what the rules resolve with, and the odds are the die's.</summary>
public class ForkInterface744Tests
{
    [Fact]
    public void TheLinesAddUpAndTheWeakerBonusOfATypeIsBeaten()
    {
        using var s = new Scene();
        var before = CreatureRules.ArmorClass(s.W, s.Pc).Total;
        var big = new Effect { Type = NwRules.EffectAcIncrease, UniqueId = 7001, Tag = "big", Ints = { [0] = 4, [1] = NwRules.AcDeflection } };
        var small = new Effect { Type = NwRules.EffectAcIncrease, UniqueId = 7002, Tag = "small", Ints = { [0] = 2, [1] = NwRules.AcDeflection } };
        s.Pc.Effects.Add(small);
        s.Pc.Effects.Add(big);

        var ac = ForkStatBreakdown.Breakdown(s.W, s.Pc, "ac")!;
        Assert.Equal(CreatureRules.ArmorClass(s.W, s.Pc).Total, ac.Total);
        Assert.Equal(before + 4, ac.Total);
        Assert.Equal(ac.Total, ac.Parts.Sum(p => p.Counted));
        Assert.Equal(4, ac.Parts.Single(p => p.Source == "big").Counted);
        Assert.True(ac.Parts.Single(p => p.Source == "small").Overridden);
        Assert.Equal(new[] { small, big }, s.Pc.Effects.ToArray());   // put back as they were

        foreach (var stat in new[] { "touch", "flatfooted", "attack", "fort", "reflex", "will", "sr", "initiative", "skill:0" })
        {
            var b = ForkStatBreakdown.Breakdown(s.W, s.Pc, stat)!;
            Assert.Equal(ForkStatBreakdown.Total(s.W, s.Pc, stat), b.Total);
            Assert.Equal(b.Total, b.Parts.Sum(p => p.Counted));
        }
        Assert.Null(ForkStatBreakdown.Breakdown(s.W, s.Pc, "luck"));
    }

    [Fact]
    public void OddsAreTheDies()
    {
        var o = ForkStatBreakdown.Odds("attack", 5, 15, natural: true);
        Assert.Equal(10, o.Need);
        Assert.Equal(11 / 20.0, o.Chance, 6);
        Assert.Equal(1 / 20.0, ForkStatBreakdown.Odds("attack", 0, 40, natural: true).Chance, 6);
        Assert.Equal(19 / 20.0, ForkStatBreakdown.Odds("save", 40, 10, natural: true).Chance, 6);
        Assert.Equal(0, ForkStatBreakdown.Odds("skill", 0, 40, natural: false).Chance, 6);
        Assert.Equal(11 / 20.0 / 2, ForkStatBreakdown.Odds("attack", 5, 15, natural: true, concealment: 50).Chance, 6);
        Assert.Equal(0.5, ForkStatBreakdown.OpposedOdds(3, 3).Chance, 6);
        Assert.True(ForkStatBreakdown.OpposedOdds(8, 3).Chance > 0.7);
    }

    [Fact]
    public void AnAttackPreviewUsesTheRulesNumbers()
    {
        using var s = new Scene();
        var foe = s.Foe(1, 0);
        var rules = (CreatureCombatRules)s.W.System<CombatSystem>().Rules;
        var odds = ForkStatBreakdown.AttackOdds(s.W, s.Pc, foe)!;
        var a = rules.Context(s.Pc, foe, s.Pc.Equipment.GetValueOrDefault(OpenWinter.Game.Objects.EquipSlot.RightHand), false, new FixedDice(false));
        Assert.Equal(rules.ArmorClass(a), odds.Against);
        Assert.InRange(odds.Chance, 0.0, 0.95);
    }

    [Fact]
    public void LoadsFollowTheBooksTable()
    {
        Assert.Equal((33, 66, 100), ForkStatBreakdown.Loads(10, 3));
        Assert.Equal((100, 200, 300), ForkStatBreakdown.Loads(18, 3));
        Assert.Equal((133, 266, 400), ForkStatBreakdown.Loads(20, 3));
        Assert.Equal((266, 532, 800), ForkStatBreakdown.Loads(20, 4));
        Assert.Equal((532, 1064, 1600), ForkStatBreakdown.Loads(30, 3));
    }

    [Fact]
    public void TheSheetsWeaponsCarryDiceAndParts()   // request 749
    {
        using var s = new Scene();
        var weapons = typeof(OpenWinter.Game.Requests.CharacterRequests).GetMethod("Weapons", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        var json = System.Text.Json.JsonSerializer.SerializeToElement(weapons.Invoke(null, [s.W, s.Pc]));
        var main = json.GetProperty("main");
        Assert.Matches(@"^\d+d\d+$", main.GetProperty("dice").GetString()!);
        int added = main.GetProperty("parts").EnumerateArray().Sum(p => p.GetProperty("amount").GetInt32());
        Assert.Equal(main.GetProperty("min").GetInt32(), Math.Max(1, main.GetProperty("diceMin").GetInt32() + added));
    }

    [Fact]
    public void GrappleAbilitiesAndConditions()   // request 772
    {
        using var s = new Scene();
        var combat = s.W.System<CombatSystem>();
        var grapple = ForkStatBreakdown.Breakdown(s.W, s.Pc, "grapple")!;
        Assert.Equal(combat.GrappleBonus(s.Pc), grapple.Total);
        Assert.Equal(grapple.Total, grapple.Parts.Sum(p => p.Counted));

        s.Pc.Effects.Add(new Effect { Type = NwRules.EffectAbilityDecrease, UniqueId = 8001, DurationType = OpenWinter.Game.Inventory.ItemRules.DurationPermanent, Ints = { [0] = 0, [1] = 2 } });
        var str = ForkStatBreakdown.Breakdown(s.W, s.Pc, "ability:0")!;
        Assert.Equal(CreatureRules.AbilityScore(s.W, s.Pc, 0), str.Total);
        Assert.Equal(str.Total, str.Parts.Sum(p => p.Counted));
        Assert.Contains(str.Parts, p => p.Source == "Damage" && p.Counted == -2);
        Assert.Contains(ForkConditionList.Of(s.W, s.Pc), x => x.Key == "damage:str" && x.Value == 2);
    }

    [Fact]
    public void LessHardnessAgainstHeldThings()   // request 774 item 3
    {
        using var s = new Scene();
        Assert.Equal(10, ForkBonuses.CutHardness(s.W, s.Pc, 10));
        Assert.Equal(ForkBonuses.Result.Done, ForkBonuses.Grant(s.W, s.Pc, "t774", "HardnessCut", "untyped", 4, "Session"));
        Assert.Equal(6, ForkBonuses.CutHardness(s.W, s.Pc, 10));
        Assert.Equal(0, ForkBonuses.CutHardness(s.W, s.Pc, 3));
    }

    [Fact]
    public void OnlyRuiningScriptsAreTurnedAside()   // request 775 item 1
    {
        using var s = new Scene();
        var plain = new OpenWinter.Game.Objects.Item();
        s.W.Register(plain);
        plain.Locals.Ints[OpenWinter.Game.Rules.LegacyDiscovery.RemainsFlag] = 1;
        Assert.False(ForkSunder.RuinedByScript(s.W, plain, "quest_handin"));
        Assert.False(plain.IsDestroyed);
        Assert.True(ForkSunder.RuinedByScript(s.W, plain, "prc_disp_rust"));
    }

    [Fact]
    public void ThrowingAndDrawingWithoutQuickDraw()   // request 776 item 1
    {
        using var s = new Scene();
        var dart = s.Make(31);
        s.Pc.Locals.Ints[CreatureCombatRules.ExtraAttackLocal] = 2;
        s.Pc.Equipment[OpenWinter.Game.Objects.EquipSlot.RightHand] = dart;
        Assert.Single(s.W.System<CombatSystem>().Rules.PlanRound(s.Pc), p => p.Weapon == dart);
        s.Pc.Equipment.Remove(OpenWinter.Game.Objects.EquipSlot.RightHand);
        s.Pc.InCombat = true;
        var sword = s.Make(1);
        Assert.True(ForkQuickDraw.Pay(s.W, s.Pc, sword, 4));
        Assert.True(TurnEconomy.Used(s.Pc, TurnEconomy.Move));
        Assert.False(ForkQuickDraw.Pay(s.W, s.Pc, s.Make(1), 5));
    }

    [DataFact]
    public void TheRageIsTheSpellsTableRage()   // request 781
    {
        using var s = new Scene();
        Assert.Contains("rage", s.W.Resources.TwoDA("spells").Get(CreatureRules.BarbarianRageSpell, "Label"), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void BreakdownFieldsAreSentLowerCaseAndARelicWielderRemembers()   // requests 686 and 598
    {
        Assert.Contains("\"source\":\"x\"", System.Text.Json.JsonSerializer.Serialize(new StatPart("x", "", 1, 1)));
        using var s = new Scene();
        var foe = s.Foe(1, 0);
        var blade = s.Make(1);
        blade.Locals.Strings[ForkRelic.RelicLocal] = "t598";
        s.Pc.Equipment[OpenWinter.Game.Objects.EquipSlot.RightHand] = blade;
        ForkRelicEffects.Hurt(s.W, s.Pc, foe.Id, critical: true);
        Assert.Equal(2, s.Pc.Locals.Ints[ForkRelicEffects.HurtPrefix + foe.Id]);
        Assert.Equal(-1, ForkRelicEffects.Arm(s.W, s.Pc));
    }

    [Fact]
    public void StrikeAsHardnessAndATimedNaturalWeapon()   // request 777
    {
        using var s = new Scene();
        Assert.Equal(ForkBonuses.Result.Done, ForkBonuses.Grant(s.W, s.Pc, "t777", "strikeas|good", "untyped", 1, "Session"));
        Assert.Equal(ForkBonuses.Result.Done, ForkBonuses.Grant(s.W, s.Pc, "t777", "StrikeAs|Adamantine,Melee", "untyped", 1, "Session"));
        Assert.Equal(ForkBonuses.Result.Done, ForkBonuses.Grant(s.W, s.Pc, "t777", "HardnessIgnore|Melee", "untyped", 1, "Session"));
        Assert.Equal(BlowTraits.Good | BlowTraits.Adamantine | BlowTraits.IgnoresHardness, ForkBonuses.StruckAs(s.W, s.Pc, ranged: false));
        Assert.Equal(BlowTraits.Good, ForkBonuses.StruckAs(s.W, s.Pc, ranged: true));
        Assert.Equal(ForkBonuses.Result.Done, ForkBonuses.Grant(s.W, s.Pc, "t777", "WeaponShatter", "untyped", 18, "Session"));
        Assert.Equal(18, ForkBonuses.WeaponShatterDc(s.W, s.Pc));
        s.Pc.Effects.Add(new Effect { Tag = ForkCombatGrants.NaturalEffectTag + "3_2" });
        var natural = Assert.Single(ForkCombatGrants.NaturalsOf(s.Pc));
        Assert.Equal((3, 2), (natural.Row, natural.ExtraDice));
    }

    [Fact]
    public void AStuckWeaponIsPulledFreeAndATouchTakesNoStrength()   // request 780
    {
        using var s = new Scene();
        var mummy = s.Foe(1, 0);
        mummy.Locals.Ints[ForkAdhesive.Local] = 2;
        var sword = s.Make(1);
        sword.Locals.Objects[ForkAdhesive.StuckLocal] = s.Pc.Id;
        Assert.NotNull(s.W.Inventory.MoveTo(sword, mummy, merge: false, force: true));
        Assert.Equal(1, ForkAdhesive.Pull(s.W, s.Pc));   // DC 2: any roll
        Assert.Same(sword, s.Pc.Equipment[OpenWinter.Game.Objects.EquipSlot.RightHand]);
        Assert.Equal(-1, ForkAdhesive.Pull(s.W, s.Pc));
        var touch = s.Make(1);
        touch.Locals.Ints[NaturalWeapons.NoStrengthLocal] = 1;
        Assert.Equal(0, NaturalWeapons.Strength(touch, 5));
    }

    [Fact]
    public void AnIceBeastHoldsOnePinnedAtATime()   // request 780 item g
    {
        using var s = new Scene();
        var beast = s.Foe(1, 0);
        beast.Locals.Ints[CombatSystem.SwallowLocal] = 1;
        beast.Locals.Ints[CombatSystem.SwallowEngulfLocal] = CombatSystem.EngulfPinning;
        beast.Size = s.Pc.Size + 1;
        var combat = s.W.System<CombatSystem>();
        var other = s.Foe(2, 0);
        Assert.True(combat.Swallow(beast, s.Pc));
        Assert.Equal(1, s.Pc.Locals.Ints[CombatSystem.EngulfPinLocal]);
        Assert.NotNull(combat.SwallowRefusal(beast, other));
        combat.Expel(s.Pc);
        Assert.False(s.Pc.Locals.Ints.ContainsKey(CombatSystem.EngulfPinLocal));
    }
}
