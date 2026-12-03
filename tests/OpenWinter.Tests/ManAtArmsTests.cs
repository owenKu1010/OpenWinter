using System.Numerics;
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

/// <summary>The Man-at-Arms: General Specialization, Master Critical, Focused Strike, Strike at the Core and Legendary Prowess.</summary>
public class ManAtArmsTests
{
    const int Longsword = 1, ManAtArms = 534, WeaponFocusLongsword = 106;

    static (ModuleTransitionTests.Fixture F, Creature Pc, World W, CreatureCombatRules Rules) Setup(int level, bool classic = false)
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("ManAtArms");
        var w = f.Server.World;
        var pc = session.Creature!;
        var source = new MemorySource("fork man-at-arms");
        string table = $"2DA V2.0\n\n   Feat Class\n0 {ManAtArmsRules.FeatStrikeCore} {ManAtArms}\n";
        source.Set(ResKey.Of("fork_classfeat", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(table.Replace("\n", "\r\n")));
        w.Resources.AddFirst(source);
        if (classic) w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = ManAtArms, Level = level });
        pc.Equipment.Clear();
        var rules = (CreatureCombatRules)typeof(CombatSystem).GetProperty("Creature", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(w.System<CombatSystem>())!;
        return (f, pc, w, rules);
    }

    static Item Wield(World w, Creature c, int baseItem)
    {
        var item = w.Items.FromTemplate(new GffStruct().SetInt("BaseItem", baseItem).SetInt("StackSize", 1));
        w.Register(item);
        c.Equipment[EquipSlot.RightHand] = item;
        item.Possessor = c.Id;
        return item;
    }

    static Creature Foe(World w, Creature pc)
    {
        var foe = w.Creatures.FromBlueprint("nw_goblina")!;
        w.AddToArea(foe, pc.Area!, pc.Position + new Vector3(1f, 0, 0), 0);
        return foe;
    }

    static AttackContext Attack(CreatureCombatRules rules, Creature c, GameObject target, Item? weapon) =>
        rules.Context(c, target, weapon, false, new ScriptedDice(1, Enumerable.Repeat(1, 40).ToArray()));      // every die a 1

    static int Damage(CreatureCombatRules rules, Creature c, GameObject target, Item? weapon) =>
        rules.Damage(Attack(rules, c, target, weapon), false).ByType.Values.Sum();

    [DataFact]
    public void GeneralSpecializationAndLegendaryProwessAddToAttackAndDamageWithAWeapon()
    {
        var (f, pc, w, rules) = Setup(9); using var _f = f;
        var foe = Foe(w, pc);
        var sword = Wield(w, pc, Longsword);
        int attack = rules.AttackBonus(Attack(rules, pc, foe, sword)), damage = Damage(rules, pc, foe, sword);
        pc.Feats.Add(ManAtArmsRules.FeatGeneralSpec);
        Assert.Equal(attack + 1, rules.AttackBonus(Attack(rules, pc, foe, sword)));
        Assert.Equal(damage + 1, Damage(rules, pc, foe, sword));
        pc.Feats.Add(ManAtArmsRules.FeatLegendaryProwess);
        Assert.Equal(attack + 3, rules.AttackBonus(Attack(rules, pc, foe, sword)));
        Assert.Equal(damage + 3, Damage(rules, pc, foe, sword));
        // Bare hands: nothing.
        pc.Equipment.Clear();
        Assert.Equal(0, ManAtArmsRules.Prowess(Attack(rules, pc, foe, null)));
    }

    [DataFact]
    public void LegendaryProwessIsADodgeBonusToArmorClass()
    {
        var (f, pc, w, _) = Setup(9); using var _f = f;
        int dodge = CreatureRules.ArmorClass(w, pc).Dodge;
        pc.Feats.Add(ManAtArmsRules.FeatLegendaryProwess);
        Assert.Equal(dodge + 2, CreatureRules.ArmorClass(w, pc).Dodge);
    }

    [DataFact]
    public void MasterCriticalWidensTheThreatOfAWeaponWithWeaponFocus()
    {
        var (f, pc, w, rules) = Setup(3); using var _f = f;
        var foe = Foe(w, pc);
        var sword = Wield(w, pc, Longsword);
        int threat = rules.Critical(Attack(rules, pc, foe, sword)).Threat;
        pc.Feats.Add(ManAtArmsRules.FeatMasterCritical);
        Assert.Equal(threat, rules.Critical(Attack(rules, pc, foe, sword)).Threat);      // no Weapon Focus yet
        pc.Feats.Add(WeaponFocusLongsword);
        Assert.Equal(21 - 2 * (21 - threat), rules.Critical(Attack(rules, pc, foe, sword)).Threat);   // 19–20 becomes 17–20
    }

    [DataTheory]
    [InlineData(18, 5, 4)]
    [InlineData(18, 2, 2)]
    [InlineData(18, 0, 0)]
    [InlineData(8, 5, 0)]
    public void FocusedStrikeAddsTheDexterityModifierUpToThePowerAttackPenalty(int dex, int powerAttack, int extra)
    {
        var (f, pc, w, rules) = Setup(4); using var _f = f;
        pc.Abilities[NwRules.AbilityDex] = dex;
        var foe = Foe(w, pc);
        var sword = Wield(w, pc, Longsword);
        pc.Feats.Add(ManAtArmsRules.FeatFocusedStrike);
        Assert.Equal(extra, ManAtArmsRules.FocusedStrike(Attack(rules, pc, foe, sword), powerAttack));
    }

    [DataFact]
    public void FocusedStrikeAddsDamageWhilePowerAttackIsOn()
    {
        var (f, pc, w, rules) = Setup(4); using var _f = f;
        pc.Abilities[NwRules.AbilityDex] = 18;
        var foe = Foe(w, pc);
        var sword = Wield(w, pc, Longsword);
        pc.Feats.Add(CombatK.FeatPowerAttack);
        pc.ActionModes.Add(CombatK.ModePowerAttack);
        int damage = Damage(rules, pc, foe, sword);
        pc.Feats.Add(ManAtArmsRules.FeatFocusedStrike);
        Assert.Equal(damage + 4, Damage(rules, pc, foe, sword));
        pc.ActionModes.Remove(CombatK.ModePowerAttack);
        int off = Damage(rules, pc, foe, sword);
        pc.Feats.Remove(ManAtArmsRules.FeatFocusedStrike);
        Assert.Equal(off, Damage(rules, pc, foe, sword));
    }

    [DataTheory]
    [InlineData(false, 6, 16)]
    [InlineData(false, 10, 20)]
    [InlineData(false, 15, 21)]
    [InlineData(false, 20, 22)]
    [InlineData(true, 15, 25)]
    [InlineData(true, 20, 30)]
    public void StrikeAtTheCoreDcFollowsTheRules(bool classic, int level, int dc)
    {
        var (f, pc, w, rules) = Setup(level, classic); using var _f = f;
        Assert.Equal(0, ManAtArmsRules.CoreDc(w, pc));
        pc.Feats.Add(ManAtArmsRules.FeatStrikeCore);
        Assert.Equal(dc, ManAtArmsRules.CoreDc(w, pc));
        var foe = Foe(w, pc);
        Assert.Equal(dc, ManAtArmsRules.StrikesCore(Attack(rules, pc, foe, Wield(w, pc, Longsword))));
        pc.Equipment.Clear();
        Assert.Equal(0, ManAtArmsRules.StrikesCore(Attack(rules, pc, foe, null)));
    }

    [DataFact]
    public void StrikeAtTheCoreDrainsConstitutionOnAFailedSave()
    {
        var (f, pc, w, rules) = Setup(60, classic: true); using var _f = f;      // DC 70: only a natural 20 saves
        pc.Feats.Add(ManAtArmsRules.FeatStrikeCore);
        var foe = Foe(w, pc);
        var sword = Wield(w, pc, Longsword);
        int con = CreatureRules.AbilityScore(w, foe, NwRules.AbilityCon);
        var hit = typeof(CombatSystem).GetMethod("ManAtArmsHit", BindingFlags.NonPublic | BindingFlags.Instance)!;
        for (int i = 0; i < 5; i++) hit.Invoke(w.System<CombatSystem>(), [new AttackOutcome { Context = Attack(rules, pc, foe, sword), Hit = true }]);
        int after = CreatureRules.AbilityScore(w, foe, NwRules.AbilityCon);
        Assert.InRange(after, con - 5, con - 1);
    }
}
