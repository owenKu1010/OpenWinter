using System.Reflection;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Exotic Weapon Master stunts that change the combat rules (feats a module adds; fork_exotic.2da names the exotic weapons).</summary>
public class ExoticWeaponTests
{
    const int Kukri = 42, Katana = 41, TwoBladed = 12, Longsword = 1, Shuriken = 59, Whip = 111;
    const int Twin = 27022, Uncanny = 27024, DoubleDefense = 27014, Strikes = 27017, CloseQuarters = 27013;

    static (ModuleTransitionTests.Fixture F, Creature Pc, World W, CreatureCombatRules Rules) Setup()
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Master");
        var w = f.Server.World;
        var source = new MemorySource("fork exotic");
        source.Set(ResKey.Of("fork_exotic", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(
            "2DA V2.0\r\n\r\n   BaseItem Light Double Reach Trip\r\n0  42 1 0 0 0\r\n1  41 0 0 0 0\r\n2  12 0 1 0 0\r\n3  59 0 0 0 0\r\n4  111 0 0 0 1\r\n"));
        w.Resources.AddFirst(source);
        var rules = (CreatureCombatRules)typeof(CombatSystem).GetProperty("Creature", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(w.System<CombatSystem>())!;
        return (f, session.Creature!, w, rules);
    }

    sealed class Mid : IDice { public int Roll(int sides) => (sides + 1) / 2; }

    static AttackContext Ctx(World w, Creature pc, Item? weapon, bool off) =>
        new() { World = w, Attacker = pc, Target = pc, Dice = new Mid(), Weapon = weapon, OffHand = off };

    static Item Weapon(World w, int baseItem)
    {
        var item = w.Items.FromTemplate(new GffStruct().SetInt("BaseItem", baseItem));
        w.Register(item);
        return item;
    }

    [DataFact]
    public void TwinExoticFightingCountsAsTwoWeaponFightingAndSetsBothHandsToMinusOne()
    {
        var (f, pc, w, rules) = Setup(); using var _ = f;
        pc.Equipment[EquipSlot.RightHand] = Weapon(w, Kukri);
        pc.Equipment[EquipSlot.LeftHand] = Weapon(w, Kukri);
        int Mod(bool off) => rules.TwoWeaponModifier(Ctx(w, pc, null, off));
        int plainMain = Mod(false), plainOff = Mod(true);
        pc.Feats.Add(Twin);
        Assert.Equal(plainMain + 2, Mod(false));                         // it counts as Two-Weapon Fighting
        Assert.Equal(plainOff + 2, Mod(true));
        pc.Feats.Add(CombatK.FeatTwoWeaponFighting);                     // already has it: both hands at -1
        Assert.Equal(-1, Mod(false));
        Assert.Equal(-1, Mod(true));
        pc.Equipment[EquipSlot.LeftHand] = Weapon(w, Katana);            // different weapons: no longer twin
        Assert.NotEqual(-1, Mod(true));
    }

    [DataFact]
    public void UncannyBlowDoublesTheStrengthBonusOfAOneHandedExoticWeaponHeldInBothHands()
    {
        var (f, pc, w, rules) = Setup(); using var _ = f;
        pc.Abilities[NwRules.AbilityStr] = 18;                           // +4
        var katana = Weapon(w, Katana);
        pc.Equipment[EquipSlot.RightHand] = katana;
        int Str() => rules.StrengthDamage(Ctx(w, pc, katana, false), rules.Stats(katana));
        Assert.Equal(6, Str());                                          // 680: held in both hands, x1.5
        pc.Feats.Add(Uncanny);
        Assert.Equal(8, Str());
        pc.Equipment[EquipSlot.LeftHand] = Weapon(w, Kukri);             // the other hand is busy
        Assert.Equal(4, Str());
        pc.Equipment.Remove(EquipSlot.LeftHand);
        var longsword = Weapon(w, Longsword);                            // not an exotic weapon
        pc.Equipment[EquipSlot.RightHand] = longsword;
        Assert.Equal(6, rules.StrengthDamage(Ctx(w, pc, longsword, false), rules.Stats(longsword)));   // x1.5, not doubled
    }

    [DataFact]
    public void DoubleWeaponDefenseGivesAShieldBonusOnlyWithADoubleExoticWeapon()
    {
        var (f, pc, w, _) = Setup(); using var _ = f;
        pc.Equipment[EquipSlot.RightHand] = Weapon(w, TwoBladed);
        Assert.Equal(0, CreatureRules.ArmorClass(w, pc).Shield);
        pc.Feats.Add(DoubleDefense);
        Assert.Equal(1, CreatureRules.ArmorClass(w, pc).Shield);
        pc.Equipment[EquipSlot.RightHand] = Weapon(w, Katana);
        Assert.Equal(0, CreatureRules.ArmorClass(w, pc).Shield);
    }

    [DataFact]
    public void FlurryOfStrikesOpensTheFlurryModeForADoubleExoticWeapon()
    {
        var (f, pc, w, rules) = Setup(); using var _ = f;
        var staff = Weapon(w, TwoBladed);
        pc.ActionModes.Add(CombatK.ModeFlurry);
        Assert.False(rules.FlurryActive(pc, staff));
        pc.Feats.Add(Strikes);
        Assert.True(rules.FlurryActive(pc, staff));
        Assert.False(rules.FlurryActive(pc, Weapon(w, Katana)));         // not a double weapon
    }

    [DataFact]
    public void CloseQuartersCombatLetsAnExoticRangedWeaponShootWithoutProvoking()
    {
        var (f, pc, w, _) = Setup(); using var _ = f;
        var shuriken = Weapon(w, Shuriken);
        Assert.False(ForkClassRules.NoShotProvocation(w, pc, shuriken));
        pc.Feats.Add(CloseQuarters);
        Assert.True(ForkClassRules.NoShotProvocation(w, pc, shuriken));
        Assert.False(ForkClassRules.NoShotProvocation(w, pc, Weapon(w, Longsword)));
    }

    [DataFact]
    public void TripAttackNeedsAMeleeExoticWeaponAndTheWhipAddsTwo()
    {
        var (f, pc, w, rules) = Setup(); using var _ = f;
        Assert.True(ForkClassRules.CanTripWith(w, Weapon(w, Katana)));
        Assert.False(ForkClassRules.CanTripWith(w, Weapon(w, Longsword)));
        var whip = Weapon(w, Whip);
        int Mod(Item weapon, int feat) => rules.SpecialAttackModifier(new AttackContext
            { World = w, Attacker = pc, Target = pc, Dice = new Mid(), Weapon = weapon, SpecialAttack = CombatK.SpecialKnockdown, SpecialFeat = feat });
        int plain = Mod(Weapon(w, Katana), ForkClassRules.FeatExoticTrip);
        Assert.Equal(plain + 2, Mod(whip, ForkClassRules.FeatExoticTrip));
        Assert.Equal(plain, Mod(whip, CombatK.FeatKnockdown));           // the +2 belongs to the stunt, not to Knockdown
    }

    [DataFact]
    public void RangedDisarmNeedsAnExoticWeaponAndCountsItAsLight()
    {
        var (f, pc, w, rules) = Setup(); using var _ = f;
        Assert.True(ForkClassRules.CanDisarmFrom(w, Weapon(w, Shuriken)));
        Assert.False(ForkClassRules.CanDisarmFrom(w, Weapon(w, Longsword)));
        var victim = w.Creatures.FromBlueprint("nw_goblina")!;
        victim.Equipment[EquipSlot.RightHand] = Weapon(w, Longsword);
        int Mod(Item weapon, int feat) => rules.SpecialAttackModifier(new AttackContext
            { World = w, Attacker = pc, Target = victim, Dice = new Mid(), Weapon = weapon, SpecialAttack = CombatK.SpecialDisarm, SpecialFeat = feat });
        var shuriken = Weapon(w, Shuriken);
        Assert.True(Mod(shuriken, ForkClassRules.FeatExoticRangedDisarm) <= Mod(shuriken, CombatK.FeatDisarm));
    }

    [DataFact]
    public void StunningFistIsForBareHandsInTheTabletopRulesAndStunningBlowAddsExoticMeleeWeapons()
    {
        var (f, pc, w, _) = Setup(); using var _ = f;
        var apply = typeof(CombatSystem).GetMethod("ApplyPendingFeat", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var combat = w.System<CombatSystem>();
        int Used(Item? weapon)
        {
            var a = Ctx(w, pc, weapon, false);
            apply.Invoke(combat, new object[] { a, CombatK.FeatStunningFist, 0 });
            return a.SpecialFeat;
        }
        var sword = Weapon(w, Longsword); var katana = Weapon(w, Katana);
        Assert.Equal(CombatK.FeatStunningFist, Used(null));              // bare hands
        Assert.Equal(-1, Used(sword));                                   // not with a sword
        Assert.Equal(-1, Used(katana));                                  // nor with an exotic weapon, without the stunt
        pc.Feats.Add(ForkClassRules.FeatStunningBlow);
        Assert.Equal(CombatK.FeatStunningFist, Used(katana));            // Stunning Blow
        Assert.Equal(-1, Used(sword));                                   // still not an ordinary weapon
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;                    // the original lets any attack carry it
        Assert.Equal(CombatK.FeatStunningFist, Used(sword));
    }

    sealed class Fixed(params int[] values) : IDice
    {
        int _i;
        public int Roll(int sides) => values[_i++ % values.Length];
    }

    [DataFact]
    public void AFailedTripCanBeTurnedOnTheTripperUnderTheTabletopRulesOnly()
    {
        var (f, pc, w, _) = Setup(); using var _ = f;
        var target = w.Creatures.FromBlueprint("nw_goblina")!;
        pc.Size = 3; target.Size = 3;
        Assert.True(ForkClassRules.CounterTrips(w, pc, target, new Fixed(20, 1)));    // the target rolls 20, the tripper 1
        Assert.False(ForkClassRules.CounterTrips(w, pc, target, new Fixed(1, 20)));
        pc.Size = 5; target.Size = 3;
        Assert.False(ForkClassRules.CounterTrips(w, pc, target, new Fixed(20, 1)));   // not against a much larger tripper
        pc.Size = 3;
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.False(ForkClassRules.CounterTrips(w, pc, target, new Fixed(20, 1)));   // classic: no counter-trip
    }

    [DataFact]
    public void CommonFeatsAreAddedToCreaturesWithClassLevelsAndShakenCostsTwoOnOpposedChecks()
    {
        var (f, pc, w, _) = Setup(); using var _ = f;
        var source = new MemorySource("fork commonfeat");
        source.Set(ResKey.Of("fork_commonfeat", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n   Feat\r\n0  27074\r\n"));
        w.Resources.AddFirst(source);
        var made = w.Creatures.FromTemplate(new GffStruct().SetString("Tag", "m").SetList("ClassList", [new GffStruct().SetInt("Class", 4).SetShort("ClassLevel", 1)]));
        Assert.Contains(27074, made.Feats);
        var plain = w.Creatures.FromTemplate(new GffStruct().SetString("Tag", "p"));
        Assert.DoesNotContain(27074, plain.Feats);                          // no class levels, no feat
        Assert.Equal(0, ForkClassRules.AbilityCheckPenalty(pc));
        var shaken = new OpenWinter.Game.Scripting.Effect { Type = 1, Tag = ForkClassRules.ShakenTag };
        pc.Effects.Add(shaken);
        Assert.Equal(-2, ForkClassRules.AbilityCheckPenalty(pc));
        Assert.False(ForkClassRules.DropsWeaponToAvoidFall(pc));            // nothing to drop and no choice made
        pc.Locals.Ints[ForkClassRules.TripDropLocal] = 1;
        Assert.False(ForkClassRules.DropsWeaponToAvoidFall(pc));            // chosen, but empty-handed
        var sword = new Item { BaseItem = 1, StackSize = 1, ResRef = "t", Tag = "t" };
        w.Register(sword); pc.Equipment[EquipSlot.RightHand] = sword; sword.Possessor = pc.Id;
        Assert.True(ForkClassRules.DropsWeaponToAvoidFall(pc));
    }

    /// <summary>fork_weaponends: the two-bladed sword here is a hooked hammer, 1d8 bludgeoning x3 and 1d6 piercing x4 (small 1d6, 1d4).</summary>
    static void Ends(World w)
    {
        var source = new MemorySource("fork weaponends");
        source.Set(ResKey.Of("fork_weaponends", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(string.Join("\r\n",
            "2DA V2.0", "", "   BaseItem Size End NumDice Die CritMult Type",
            "0 12 2 0 1 6 3 2", "1 12 2 1 1 4 4 1", "2 12 3 0 1 8 3 2", "3 12 3 1 1 6 4 1", "")));
        w.Resources.AddFirst(source);
    }

    sealed class High : IDice { public int Roll(int sides) => sides; }

    [DataTheory]
    [InlineData(1, 6, 4)]
    [InlineData(2, 6, 4)]
    [InlineData(3, 8, 6)]
    [InlineData(4, 8, 6)]
    public void EachEndOfADoubleWeaponHasItsOwnDiceMultiplierAndTypeBySize(int size, int hammer, int hook)
    {
        var (f, pc, w, rules) = Setup(); using var _ = f;
        Ends(w);
        pc.Size = size;
        var weapon = Weapon(w, TwoBladed);
        weapon.Properties.Clear();
        pc.Equipment[EquipSlot.RightHand] = weapon;
        var main = Ctx(w, pc, weapon, false);
        var off = Ctx(w, pc, weapon, true);
        Assert.Equal((1, hammer), rules.WeaponDiceOf(main, ForkWeaponEnds.Of(main, rules.Stats(weapon))));
        Assert.Equal((1, hook), rules.WeaponDiceOf(off, ForkWeaponEnds.Of(off, rules.Stats(weapon))));
        Assert.Equal(3, rules.Critical(main).Multiplier);
        Assert.Equal(4, rules.Critical(off).Multiplier);
        Assert.Contains(CombatK.DamageBludgeoning, rules.Damage(main, false).ByType.Keys);
        Assert.DoesNotContain(CombatK.DamageSlashing, rules.Damage(main, false).ByType.Keys);
        Assert.Equal(new[] { CombatK.DamagePiercing }, rules.Damage(off, false).ByType.Keys.Where(k => (k & CombatK.PhysicalDamage) != 0));
        pc.Abilities[NwRules.AbilityStr] = 10;
        AttackContext High(bool offHand) => new() { World = w, Attacker = pc, Target = pc, Dice = new High(), Weapon = weapon, OffHand = offHand };
        Assert.Equal(hammer - hook, rules.Damage(High(false), false).ByType[CombatK.DamageBludgeoning] - rules.Damage(High(true), false).ByType[CombatK.DamagePiercing]);
        // An extra attack strikes with the end chosen (OW_END).
        pc.Locals.Ints[ForkClassRules.EndLocal] = 1;
        Assert.Equal(3, rules.Critical(main).Multiplier);
        main.ExtraAttack = true;
        Assert.Equal(4, rules.Critical(main).Multiplier);
    }

    [DataFact]
    public void ADoubleWeaponsEndsAreAlikeWithoutTheTable()
    {
        var (f, pc, w, rules) = Setup(); using var _ = f;
        var plain = rules.Stats(Weapon(w, TwoBladed));
        Assert.Same(plain, ForkWeaponEnds.Of(w, plain, 3, true));
        Assert.Null(ForkWeaponEnds.Both(w, plain, 3));
    }

    [DataFact]
    public void EndsAreAlikeUnderClassicRulesAndOtherWeaponsNeverChange()
    {
        var (f, pc, w, rules) = Setup(); using var _ = f;
        var weapon = Weapon(w, TwoBladed);
        var sword = Weapon(w, Longsword);
        var plain = rules.Stats(weapon);
        Ends(w);
        Assert.NotSame(plain, ForkWeaponEnds.Of(w, plain, 3, true));
        Assert.Same(plain, rules.Stats(weapon));                                            // the shared record is untouched
        Assert.Equal(plain.CritThreat, ForkWeaponEnds.Of(w, plain, 3, true).CritThreat);
        foreach (var s in new[] { rules.Stats(sword), rules.Stats((Item?)null) })
            Assert.Same(s, ForkWeaponEnds.Of(w, s, 3, true));                               // not double, unarmed
        Assert.Null(ForkWeaponEnds.Both(w, rules.Stats(sword), 3));
        Assert.Equal((8, 6), ForkWeaponEnds.Both(w, plain, 3) is var (a, b) ? (a.Die, b.Die) : default);
        var info = System.Text.Json.JsonSerializer.Serialize(w.Inventory.ItemInfo(weapon, pc));
        Assert.Contains("1d8 / 1d6", info);
        w.Module.Locals.Ints[OpenWinter.Game.Skills.SkillSystem.ClassicRulesVariable] = 1;
        Assert.Same(plain, ForkWeaponEnds.Of(w, plain, 3, true));
        Assert.Equal(plain.CritMult, rules.Critical(Ctx(w, pc, weapon, true)).Multiplier);
        Assert.DoesNotContain("1d8 / 1d6", System.Text.Json.JsonSerializer.Serialize(w.Inventory.ItemInfo(weapon, pc)));
    }

    [DataFact]
    public void ADoubleWeaponsEndsAreEnchantedSeparately()
    {
        var (fx, pc, w, rules) = Setup(); using var _ = fx;
        const int Fire = 10, Acid = 6, OneD6 = 7, Two = 2;                                  // IP_CONST_DAMAGETYPE_* / DAMAGEBONUS_*
        var staff = Weapon(w, TwoBladed);
        staff.Properties.Clear();
        OpenWinter.Game.Scripting.ItemProperty Add(int type, int value, int sub = 0, int table = 0, string tag = "")
        {
            var p = new OpenWinter.Game.Scripting.ItemProperty { Type = type, SubType = sub, CostTable = table, CostTableValue = value, Tag = tag, DurationType = 2 };
            staff.Properties.Add(p);
            return p;
        }
        Add(CombatK.IpEnhancement, 4);
        Add(CombatK.IpDamageBonus, Two, Acid, 4, "mine");
        pc.Equipment[EquipSlot.RightHand] = staff;
        var main = Ctx(w, pc, staff, false);
        var off = Ctx(w, pc, staff, true);
        int threat = rules.Critical(main).Threat;
        Assert.Equal(4, rules.WeaponAttackBonus(off));                                      // nothing on the other end: both ends alike
        Assert.Single(rules.ItemDamageBonuses(staff, off, 1));

        Add(CombatK.IpEnhancement, 1, tag: ForkClassRules.OtherEndTag);
        Add(CombatK.IpDamageBonus, OneD6, Fire, 4, ForkClassRules.OtherEndTag);
        Add(CombatK.IpKeen, 0, tag: ForkClassRules.OtherEndTag);
        Assert.Equal(4, rules.WeaponAttackBonus(main));
        Assert.Equal(1, rules.WeaponAttackBonus(off));
        Assert.Equal(4, rules.Enhancement(main));
        Assert.Equal(1, rules.Enhancement(off));
        Assert.Equal(2, Assert.Single(rules.ItemDamageBonuses(staff, main, 1)).Value);      // acid +2 on the first end
        Assert.Equal(3, Assert.Single(rules.ItemDamageBonuses(staff, off, 1)).Value);       // fire 1d6 on the other (middle die)
        Assert.Equal(threat, rules.Critical(main).Threat);
        Assert.True(rules.Critical(off).Threat < threat);                                   // keen is on that end only

        var extra = Ctx(w, pc, staff, false); extra.ExtraAttack = true;
        Assert.Equal(4, rules.Enhancement(extra));                                          // an extra attack, until the choice is made
        pc.Locals.Ints[ForkClassRules.EndLocal] = 1;
        Assert.Equal(1, rules.Enhancement(extra));
        pc.Locals.Ints.Remove(ForkClassRules.EndLocal);

        var temporary = new OpenWinter.Game.Scripting.ItemProperty { Type = CombatK.IpAttackBonus, CostTableValue = 5, DurationType = 1 };
        staff.Properties.Add(temporary);
        Assert.True(ForkClassRules.TurnDoubleWeapon(w, pc));
        Assert.Equal(1, rules.Enhancement(main));                                           // the ends changed places
        Assert.Equal(4, rules.Enhancement(off));
        Assert.Equal("", temporary.Tag);                                                    // a spell's property stays put
        Assert.Contains(staff.Properties, p => p.Tag == ForkClassRules.OtherEndTag + ":mine");
        staff.Properties.Remove(temporary);
        ForkClassRules.SwapEnds(w, staff);
        Assert.Equal(4, rules.Enhancement(main));
        Assert.Contains(staff.Properties, p => p.Tag == "mine");                            // another tag comes back as it was

        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.Equal(4, rules.Enhancement(off));                                            // classic: one set for the item
        Assert.Equal(2, rules.ItemDamageBonuses(staff, off, 1).Count);
        Assert.False(ForkClassRules.TurnDoubleWeapon(w, pc));
    }

    [DataFact]
    public void OnlyADoubleWeaponHasTwoEndsAndTheirTagsSurviveASave()
    {
        var (fx, pc, w, _) = Setup(); using var _ = fx;
        var sword = Weapon(w, Longsword);
        sword.Properties.Add(new OpenWinter.Game.Scripting.ItemProperty { Type = CombatK.IpEnhancement, CostTableValue = 1, Tag = ForkClassRules.OtherEndTag, DurationType = 2 });
        Assert.False(ForkClassRules.EndsDiffer(w, sword));
        pc.Equipment[EquipSlot.RightHand] = sword;
        Assert.False(ForkClassRules.TurnDoubleWeapon(w, pc));
        var saved = Gff.Read(Gff.Write(OpenWinter.Game.Persistence.ObjectSerializer.ItemGff(w, sword, 0), "UTI "));
        var loaded = w.Items.FromTemplate(saved);
        Assert.Contains(loaded.Properties, p => p.Tag == ForkClassRules.OtherEndTag);
    }

    const int LightCrossbow = 7;

    /// <summary>The light crossbow here is a hand crossbow: 1d4 for a medium wielder, dice by size, a 30 ft range increment.</summary>
    static void HandCrossbow(World w)
    {
        var source = new MemorySource("fork hand crossbow");
        source.Set(ResKey.Of("fork_weaponends", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(string.Join("\n",
            "2DA V2.0", "", "   BaseItem Size End NumDice Die CritMult Type",
            "0 7 1 0 1 2 2 1", "1 7 2 0 1 3 2 1", "2 7 3 0 1 4 2 1", "3 7 4 0 1 6 2 1", "4 7 5 0 1 8 2 1", "")));
        source.Set(ResKey.Of("fork_weaponrange", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes("2DA V2.0\n\n   BaseItem Feet Increments OneHand SizeWeight\n0 7 30 10 1 1\n"));
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();    // a table looked for before it was there is remembered as missing
    }

    static void Classic(World w, bool on) => w.Module.Locals.Ints[OpenWinter.Game.Skills.SkillSystem.ClassicRulesVariable] = on ? 1 : 0;

    [DataTheory]
    [InlineData(1, 2)]
    [InlineData(2, 3)]
    [InlineData(3, 4)]
    [InlineData(4, 6)]
    [InlineData(5, 8)]
    public void AWeaponThatIsNotDoubleHasDiceBySizeFromTheTable(int size, int die)
    {
        var (f, pc, w, rules) = Setup(); using var _ = f;
        HandCrossbow(w);
        pc.Size = size;
        var weapon = Weapon(w, LightCrossbow);
        weapon.Properties.Clear();
        foreach (bool off in new[] { false, true })
        {
            var a = Ctx(w, pc, weapon, off);
            a.Ranged = true;
            Assert.Equal((1, die), rules.WeaponDiceOf(a, ForkWeaponEnds.Of(a, rules.Stats(weapon))));
            Assert.Equal(2, rules.Critical(a).Multiplier);
        }
        Assert.Null(ForkWeaponEnds.Both(w, rules.Stats(weapon), size));
        Assert.Contains($"1d{die}", System.Text.Json.JsonSerializer.Serialize(w.Inventory.ItemInfo(weapon, pc)));
        Classic(w, true);
        var plain = rules.Stats(weapon);
        Assert.Same(plain, ForkWeaponEnds.Of(w, plain, size, false));
        Assert.Contains("1d8", System.Text.Json.JsonSerializer.Serialize(w.Inventory.ItemInfo(weapon, pc)));
    }

    [DataTheory]
    [InlineData(0f, 0)]
    [InlineData(9f, 0)]
    [InlineData(9.15f, -2)]
    [InlineData(18.2f, -2)]
    [InlineData(18.3f, -4)]
    [InlineData(39f, -8)]
    public void EachFullRangeIncrementIsMinusTwoUnderTabletopRulesOnly(float distance, int expected)
    {
        var (f, pc, w, rules) = Setup(); using var _ = f;
        var weapon = Weapon(w, LightCrossbow);
        AttackContext Shot(Item? item, bool ranged = true)
        {
            var a = Ctx(w, pc, item, false);
            (a.Ranged, a.Distance) = (ranged, distance);
            return a;
        }
        int before = rules.AttackBonus(Shot(weapon));
        Assert.Equal(0, ForkWeaponRange.AttackModifier(w, Shot(weapon)));               // no table
        HandCrossbow(w);
        Assert.Equal(expected, rules.AttackBonus(Shot(weapon)) - before);
        Assert.Equal(0, ForkWeaponRange.AttackModifier(w, Shot(Weapon(w, Shuriken))));   // not named
        Assert.Equal(0, ForkWeaponRange.AttackModifier(w, Shot(weapon, ranged: false)));
        Assert.Equal(0, ForkWeaponRange.AttackModifier(w, Shot(null)));
        Classic(w, true);
        Assert.Equal(before, rules.AttackBonus(Shot(weapon)));
    }

    const int Dagger = 22, SmallShield = 14, ImprovedTwoWeapon = CombatK.FeatImprovedTwoWeaponFighting;

    [DataFact]
    public void AHandCrossbowLeavesTheOtherHandFreeUnderBothRules()
    {
        var (f, pc, w, rules) = Setup(); using var _ = f;
        var right = Weapon(w, LightCrossbow);
        Assert.True(w.Inventory.Rules.IsTwoHanded(LightCrossbow, pc));                          // no table
        HandCrossbow(w);
        foreach (bool classic in new[] { false, true })
        {
            Classic(w, classic);
            Assert.False(w.Inventory.Rules.IsTwoHanded(LightCrossbow, pc));
            Assert.True(w.Inventory.Rules.IsTwoHanded(6, pc));                                  // heavy crossbow, not named
            Assert.Equal(ForkSunder.Grip.Light, ForkWeapons.GripOf(w, pc, right));
            pc.Equipment.Clear();
            pc.Equipment[EquipSlot.RightHand] = right;
            Assert.Equal((right, (Item?)null), (rules.Weapons(pc).Main, rules.Weapons(pc).Off));
            var left = Weapon(w, LightCrossbow);
            pc.Equipment[EquipSlot.LeftHand] = left;
            Assert.Equal((right, left), (rules.Weapons(pc).Main, rules.Weapons(pc).Off));
            pc.Equipment[EquipSlot.RightHand] = Weapon(w, Longsword);
            Assert.Same(left, rules.Weapons(pc).Off);
            pc.Equipment.Remove(EquipSlot.RightHand);
            Assert.Same(left, rules.Weapons(pc).Main);
            pc.Equipment[EquipSlot.RightHand] = right;
            pc.Equipment[EquipSlot.LeftHand] = Weapon(w, Dagger);
            Assert.Equal(Dagger, rules.Weapons(pc).Off!.BaseItem);
            pc.Equipment[EquipSlot.LeftHand] = Weapon(w, 6);
            Assert.Null(rules.Weapons(pc).Off);
        }
    }

    [DataFact]
    public void TwoHandCrossbowsAreTwoLightWeaponsShotOnceEachWithoutRapidReload()
    {
        var (f, pc, w, rules) = Setup(); using var _ = f;
        HandCrossbow(w);
        foreach (int feat in new[] { CombatK.FeatTwoWeaponFighting, CombatK.FeatAmbidexterity, ImprovedTwoWeapon, CombatK.FeatRapidReload }) pc.Feats.Remove(feat);
        pc.Equipment.Clear();
        int Mod(bool off, bool ranged = true)
        {
            var a = Ctx(w, pc, pc.Equipment[off ? EquipSlot.LeftHand : EquipSlot.RightHand], off);
            a.Ranged = ranged;
            return rules.TwoWeaponModifier(a);
        }
        pc.Equipment[EquipSlot.RightHand] = Weapon(w, LightCrossbow);
        Assert.Equal(0, Mod(false));                                        // one hand, no penalty
        pc.Equipment[EquipSlot.LeftHand] = Weapon(w, SmallShield);
        Assert.Equal(0, Mod(false));
        pc.Equipment[EquipSlot.LeftHand] = Weapon(w, LightCrossbow);
        foreach (int size in new[] { 3, 2 })
        {
            pc.Size = size;
            Assert.Equal((-4, -8), (Mod(false), Mod(true)));                // light off hand
        }
        pc.Size = 3;
        pc.Feats.Add(ImprovedTwoWeapon);
        Assert.Equal(1, rules.PlanRound(pc).Count(p => p.OffHand));
        pc.Feats.Add(CombatK.FeatRapidReload);
        Assert.Equal(2, rules.PlanRound(pc).Count(p => p.OffHand));
        pc.Equipment[EquipSlot.RightHand] = Weapon(w, Longsword);           // blade and crossbow
        Assert.Equal((-4, -8), (Mod(false, false), Mod(true)));
        var bow = Ctx(w, pc, Weapon(w, 8), false);
        bow.Ranged = true;
        Assert.Equal(0, rules.TwoWeaponModifier(bow));
    }

    [DataFact]
    public void AHandCrossbowReachesTenIncrementsAndWeighsByItsOwnersSizeUnderTabletopRules()
    {
        var (f, pc, w, rules) = Setup(); using var _ = f;
        var weapon = Weapon(w, LightCrossbow);
        var combat = w.System<CombatSystem>();
        pc.Equipment.Clear();
        pc.Equipment[EquipSlot.RightHand] = weapon;
        weapon.Possessor = pc.Id;
        int plain = w.Inventory.Rules.WeightTenths(weapon);
        HandCrossbow(w);
        Assert.Equal(91.44f, combat.MaxAttackRange(pc, pc), 2);
        foreach (var (size, tenths) in new[] { (2, plain / 2), (3, plain), (4, plain * 2) })
        {
            pc.Size = size;
            Assert.Equal(tenths, w.Inventory.Rules.WeightTenths(weapon));
        }
        Classic(w, true);
        Assert.Equal(plain, w.Inventory.Rules.WeightTenths(weapon));
        Assert.Equal(40f, combat.MaxAttackRange(pc, pc), 2);
    }

    [DataFact]
    public void AHandCrossbowBesideSomethingIsHeldOutInOneHand()
    {
        var (f, pc, w, _) = Setup(); using var _f = f;
        HandCrossbow(w);
        var items = w.Resources.TwoDA("baseitems");
        WeaponStances.Stance At(int left) => WeaponStances.For(items, 3, LightCrossbow, left, oneHandShooter: row => ForkWeaponRange.OneHanded(w, row));
        Assert.Equal(("xbowrdy", "xbowshot"), (At(-1).Ready, At(-1).Shot));
        Assert.Equal(("2wreadyr", "2wstab"), (At(LightCrossbow).Ready, At(LightCrossbow).Shot));
        Assert.Equal(("1hreadyr", "1hstab"), (At(SmallShield).Ready, At(SmallShield).Shot));
        Assert.Equal("xbowrdy", WeaponStances.For(items, 3, LightCrossbow, SmallShield).Ready);
    }
}
