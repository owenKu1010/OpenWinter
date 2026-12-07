using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Skills;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>The natural weapons of a race (fork_natural.2da) and the longing for the sea (racialtypes ForkSeaDays).</summary>
public class NaturalWeaponsTests
{
    const int Biter = 101, Clawer = 102, Fighter = 4, Longsword = 1, Longbow = 8, Bite = 70, Claw = 72, ImprovedUnarmed = 21;

    static World Make(bool classic = false)
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var source = new MemorySource("natural weapons");
        source.Set(ResKey.Of("fork_natural", ResType.TwoDA), Encoding.ASCII.GetBytes(
            "2DA V2.0\r\n\r\n Race Name BaseItem Count NumDice Die Secondary Armed\r\n"
            + $"0 {Biter} **** {Bite} 1 1 6 0 1\r\n1 {Clawer} **** {Claw} 2 1 4 0 0\r\n2 {Clawer} **** {Bite} 1 1 4 1 1\r\n"));
        rm.AddFirst(source);
        var w = new World(rm);
        w.Register(w.Module);
        if (classic) w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        return w;
    }

    static CreatureCombatRules Rules(World w) => (CreatureCombatRules)w.System<CombatSystem>().Rules;

    /// <summary>A fighter of the race: base attack 11, three attacks a round; Strength 16.</summary>
    static Creature Someone(World w, int race, int held = -1, int str = 16)
    {
        var c = w.Creatures.FromTemplate(new GffStruct());
        c.Classes.Add(new CreatureClass { Class = Fighter, Level = 11 });
        c.Race = (ushort)race;
        c.Abilities[0] = str;
        c.MaxHitPoints = c.CurrentHitPoints = 100;
        c.Size = 3;
        w.Register(c);
        CreatureRules.EnsureInit(w, c);
        c.Size = 3;
        if (held >= 0)
        {
            var item = new Item { BaseItem = held };
            w.Register(item);
            c.Equipment[EquipSlot.RightHand] = item;
        }
        return c;
    }

    static string Plan(World w, Creature c) =>
        string.Join(" ", Rules(w).PlanRound(c).Select(p => $"{p.Weapon?.BaseItem ?? -1}/{p.Penalty}{(p.Extra ? "x" : "")}"));

    [DataTheory]
    [InlineData(Biter, -1, "70/0")]                       // the only natural weapon: one attack, whatever the base attack
    [InlineData(Clawer, -1, "72/0 72/0 70/5")]
    [InlineData(Biter, Longsword, "1/0 1/5 1/10 70/5")]
    [InlineData(Clawer, Longsword, "1/0 1/5 1/10 70/5")]  // the hands hold the sword
    [InlineData(Biter, Longbow, "8/0 8/5 8/10")]
    [InlineData(6, -1, "-1/0 -1/5 -1/10")]
    public void TheRoundHasTheNaturalAttacks(int race, int held, string plan)
    {
        var w = Make();
        Assert.Equal(plan, Plan(w, Someone(w, race, held)));
    }

    [DataFact]
    public void ClassicRulesHaveNone()
    {
        var w = Make(classic: true);
        Assert.Equal("-1/0 -1/5 -1/10", Plan(w, Someone(w, Biter)));
        Assert.Equal("1/0 1/5 1/10", Plan(w, Someone(w, Biter, Longsword)));
    }

    [DataFact]
    public void TrainedFistsStrikeFirstAndTheBiteAfter()
    {
        var w = Make();
        var c = Someone(w, Biter);
        c.Feats.Add(ImprovedUnarmed);
        Assert.Equal("-1/0 -1/5 -1/10 70/5", Plan(w, c));
    }

    [DataFact]
    public void ExtraAttacksAreMoreOfTheFirstAndASlowedCreatureHasOne()
    {
        var w = Make();
        var c = Someone(w, Clawer);
        var e = new Effect { Type = CombatK.EffectModifyAttacks, DurationType = 2 };
        e.Ints[0] = 1;
        c.Effects.Add(e);
        Assert.Equal("72/0 72/0 70/5 72/0x", Plan(w, c));
        c.Effects.Clear();
        c.Effects.Add(new Effect { Type = CombatK.EffectSlow, DurationType = 2 });
        Assert.Equal("72/0", Plan(w, c));
    }

    [DataFact]
    public void CreatureWeaponsInTheSlotsComeFirst()
    {
        var w = Make();
        var c = Someone(w, Biter);
        var claw = new Item { BaseItem = 69 };
        w.Register(claw);
        c.Equipment[EquipSlot.CreatureRight] = claw;
        Assert.Equal("69/0 69/5 69/10 70/5", Plan(w, c));   // claws in the slot and the race's bite: other limbs, both
        var bite = new Item { BaseItem = Bite };
        w.Register(bite);
        c.Equipment[EquipSlot.CreatureBite] = bite;
        Assert.DoesNotContain(Rules(w).PlanRound(c), p => p.Weapon != null && NaturalWeapons.Is(p.Weapon));   // the same limb: the slot's
        var classic = Make(classic: true);
        var old = Someone(classic, Biter);
        old.Equipment[EquipSlot.CreatureRight] = claw;
        Assert.Equal("69/0 69/5 69/10", Plan(classic, old));
    }

    [DataTheory]
    [InlineData(Biter, -1, 16, 0, 1, 6, 4)]        // the only one: Strength and a half
    [InlineData(Clawer, -1, 16, 0, 1, 4, 3)]
    [InlineData(Clawer, -1, 16, 2, 1, 4, 1)]       // secondary: half
    [InlineData(Biter, Longsword, 16, 3, 1, 6, 1)]
    [InlineData(Biter, -1, 8, 0, 1, 6, -1)]        // a penalty counts in full
    public void EachHasItsDiceAndItsPartOfStrength(int race, int held, int str, int attack, int count, int die, int strength)
    {
        var w = Make();
        var c = Someone(w, race, held, str);
        var r = Rules(w);
        var planned = r.PlanRound(c)[attack];
        var a = new AttackContext { World = w, Attacker = c, Target = c, Dice = new RandomDice(), Weapon = planned.Weapon, CreatureWeapon = true };
        var s = r.Stats(planned.Weapon);
        Assert.Equal((count, die), r.WeaponDiceOf(a, s));
        Assert.Equal(strength, r.StrengthDamage(a, s));
    }

    [DataFact]
    public void ASingleAttackIsTheNaturalOneOnlyWithBareHands()
    {
        var w = Make();
        Assert.Equal(Bite, NaturalWeapons.Single(w, Rules(w), Someone(w, Biter))!.BaseItem);
        Assert.Equal(Longsword, NaturalWeapons.Single(w, Rules(w), Someone(w, Biter, Longsword))!.BaseItem);
        Assert.Null(NaturalWeapons.Single(w, Rules(w), Someone(w, 6)));
    }

    [DataTheory]
    [InlineData(false, -1)]
    [InlineData(true, 0)]
    public void AWeekFromTheSeaCostsWisdomSkills(bool classic, int expected)
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var source = new MemorySource("sea days");
        source.Set(ResKey.Of("racialtypes", ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\n\n Label ForkSeaDays\n0 HalfElf 7\n1 Human ****\n"));
        rm.AddFirst(source);
        var w = new World(rm);
        w.Register(w.Module);
        if (classic) w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        const int Listen = 6, Hide = 5;
        var c = new Creature { Race = 0 };
        w.Register(c);
        WaterDependency.Longing(w, c, 1000, swimming: false);      // the first time seen: the week starts
        WaterDependency.Longing(w, c, 1000 + 7 * 24, swimming: false);
        Assert.Equal(0, ForkBonuses.ToSkill(w, c, Listen));
        for (int i = 1; i < 4; i++) WaterDependency.Longing(w, c, 1000 + 7 * 24 + i, swimming: false);
        Assert.Equal(expected, ForkBonuses.ToSkill(w, c, Listen));
        Assert.Equal(0, ForkBonuses.ToSkill(w, c, Hide));
        WaterDependency.Longing(w, c, 1200, swimming: true);
        Assert.Equal(0, ForkBonuses.ToSkill(w, c, Listen));
        WaterDependency.Longing(w, c, 1200 + 7 * 24, swimming: false);
        Assert.Equal(0, ForkBonuses.ToSkill(w, c, Listen));
    }
    [DataTheory]
    [InlineData(false, false, -1, "72/0 72/5 72/10")]        // the slam in the place of the fist, with the iterative attacks
    [InlineData(false, false, Longsword, "1/0 1/5 1/10")]
    [InlineData(false, true, -1, "72/0 70/0")]               // a bite of its own: the routine, and the slam one more of it
    [InlineData(true, false, -1, "-1/0 -1/5 -1/10")]
    [InlineData(true, true, -1, "70/0")]                     // the row marked Classic
    public void AFeatOrAClassGivesANaturalWeapon(bool classic, bool feat, int held, string plan)
    {
        const int Feat = 5400, Fire = 10, D6 = 7;
        var w = Make(classic);
        var source = new MemorySource("slams");
        source.Set(ResKey.Of("fork_natural", ResType.TwoDA), Encoding.ASCII.GetBytes(
            "2DA V2.0\r\n\r\n Race Name BaseItem Count NumDice Die Secondary Armed Feat Class MinLevel DamageType DamageDice Iterative Classic\r\n"
            + $"0 **** **** {Claw} 1 1 6 0 0 **** {Fighter} 10 {Fire} {D6} 1 ****\r\n1 **** **** {Bite} 1 1 8 0 0 {Feat} **** **** **** **** **** 1\r\n"
            + $"2 **** **** {Bite} 1 1 8 0 0 **** **** **** **** **** **** 1\r\n3 **** **** {Bite} 1 1 8 0 0 **** {Fighter} 12 **** **** **** 1\r\n"));
        w.Resources.AddFirst(source);
        var c = Someone(w, 6, held);
        if (feat) c.Feats.Add(Feat);
        Assert.Equal(plan, Plan(w, c));
        if (classic || feat || held >= 0) return;
        var slam = NaturalWeapons.Single(w, Rules(w), c)!;
        Assert.Equal(Claw, slam.BaseItem);
        Assert.Contains(slam.Properties, p => p.Type == 16 && p.SubType == Fire && p.CostTableValue == D6);
    }

    [DataFact]
    public void AClassRowWithAMaxLevelIsOnlyOnInsideItsRange()
    {
        var w = Make();
        var source = new MemorySource("ranges");
        source.Set(ResKey.Of("fork_natural", ResType.TwoDA), Encoding.ASCII.GetBytes(
            "2DA V2.0\r\n\r\n Race Name BaseItem Count NumDice Die Secondary Armed Feat Class MinLevel MaxLevel Classic\r\n"
            + $"0 **** **** {Claw} 1 1 6 0 0 **** {Fighter} 3 8 1\r\n1 **** **** {Claw} 1 2 6 0 0 **** {Fighter} 9 **** 1\r\n"));
        w.Resources.AddFirst(source);
        var c = Someone(w, 6);
        c.Classes.Single().Level = 5;
        Assert.Equal(0, NaturalWeapons.Of(w, c).Single().Row);
        c.Classes.Single().Level = 9;
        Assert.Equal(1, NaturalWeapons.Of(w, c).Single().Row);
    }

    sealed class OneDice : IDice { public int Roll(int sides) => 1; }

    static Item Blade(World w, Creature c, string blueprint = "nw_wswls001") => w.Inventory.CreateOn(blueprint, c, 1, "")!;

    [DataFact]
    public void ACreatureWithFourArmsHasTwoMoreWeaponSlotsAndEachWeaponInThemStrikesOnce()
    {
        var w = Make();
        var c = Someone(w, 6);
        var swords = Enumerable.Range(0, 4).Select(_ => Blade(w, c)).ToList();
        Assert.False(w.Inventory.Equip(c, swords[2], 20, force: true));                                // two arms: no second pair
        Assert.Equal(0, w.Inventory.SlotMask(c, swords[2]) & EquipSlot.ExtraHands);
        c.Locals.Ints[ForkArms.Local] = 4;
        Assert.Equal(EquipSlot.ExtraHands, w.Inventory.SlotMask(c, swords[2]) & EquipSlot.ExtraHands);
        Assert.True(w.Inventory.Equip(c, swords[0], 4, force: true));
        Assert.True(w.Inventory.Equip(c, swords[1], 5, force: true));
        Assert.True(w.Inventory.Equip(c, swords[2], 20, force: true));
        Assert.True(w.Inventory.Equip(c, swords[3], 21, force: true));
        Assert.Equal(swords[3], c.Equipment[EquipSlot.LeftHand2]);
        Assert.Equal(2, Rules(w).Extras(c).Count);
        Assert.Equal(2, Rules(w).PlanRound(c).Count(p => p.OffHand && p.Weapon != null && Rules(w).Extras(c).Contains(p.Weapon)));
        c.Locals.Ints[ForkArms.MultiweaponLocal] = 1;                                     // Multiweapon Fighting: every attack at -2
        var first = Rules(w).Context(c, c, swords[0], false, new OneDice());
        Assert.Equal(-2, Rules(w).TwoWeaponModifier(first));
    }

    [DataFact]
    public void ATwoHandedWeaponTakesBothHandsOfThePairAndAnOnlyExtraWeaponIsFoughtWith()
    {
        var w = Make();
        var c = Someone(w, 6);
        c.Locals.Ints[ForkArms.Local] = 4;
        var small = Blade(w, c); var big = Blade(w, c, "nw_wswgs001");   // a greatsword
        Assert.True(w.Inventory.Equip(c, small, 21, force: true));
        Assert.True(w.Inventory.Equip(c, big, 21, force: true));            // takes both hands: goes to the right hand 2 and the left hand 2 empties
        Assert.Equal(big, c.Equipment[EquipSlot.RightHand2]);
        Assert.False(c.Equipment.ContainsKey(EquipSlot.LeftHand2));
        Assert.Equal(big, Rules(w).Weapons(c).Main);           // nothing in the first pair: it fights with this one
        c.Locals.Ints[ForkArms.Local] = 2;                     // the arms are gone
        Assert.False(ForkArms.Four(w, c));
        Assert.Empty(ForkArms.Held(w, c));                    // and what is in the second pair no longer counts
    }

    const string CRLF = "\r\n";
    [DataFact]
    public void AnImprovedNaturalAttackMovesTheDiceUpTheLadderForOneKindOrAll()
    {
        var w = Make();
        var source = new MemorySource("improved");
        source.Set(ResKey.Of("fork_natural", ResType.TwoDA), Encoding.ASCII.GetBytes(
            "2DA V2.0"+CRLF+CRLF+" Race Name BaseItem Count NumDice Die Secondary Armed Kind"+CRLF
            + $"0 {Biter} **** {Bite} 1 1 6 0 1 bite"+CRLF));
        source.Set(ResKey.Of("fork_naturalup", ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0"+CRLF+CRLF+" Feat Kind Steps"+CRLF+"0 5400 bite ****"+CRLF));
        w.Resources.AddFirst(source);
        var c = Someone(w, Biter);
        var table = w.Resources.TwoDA("fork_natural");
        Assert.Equal(0, NaturalWeapons.StepUp(w, c, table, 0));
        c.Feats.Add(5400);
        Assert.Equal(1, NaturalWeapons.StepUp(w, c, table, 0));
        c.Locals.Ints[NaturalWeapons.StepLocal] = 1;
        Assert.Equal(2, NaturalWeapons.StepUp(w, c, table, 0));
    }

}
