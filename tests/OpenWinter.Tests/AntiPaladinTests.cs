using System.Numerics;
using System.Reflection;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>The Anti-Paladin: Smite Good, Slaughter the Weak, the Aura of Fear, Turn Outsider's uses, Death Knell's caster level.</summary>
public class AntiPaladinTests
{
    const int Longsword = 1, Longbow = 8, AntiPaladin = 4;

    static (ModuleTransitionTests.Fixture F, Creature Pc, World W, CreatureCombatRules Rules) Setup(int level, bool classic = false)
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Blackheart");
        var w = f.Server.World;
        var pc = session.Creature!;
        var source = new MemorySource("fork antipaladin");
        string table = $"2DA V2.0\n\n   Feat Class\n0 {AntiPaladinRules.FeatSmite} {AntiPaladin}\n";
        source.Set(ResKey.Of("fork_classfeat", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(table.Replace("\n", "\r\n")));
        w.Resources.AddFirst(source);
        if (classic) w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = AntiPaladin, Level = level });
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

    static Creature Foe(World w, Creature pc, float away = 1f)
    {
        var foe = w.Creatures.FromBlueprint("nw_goblina")!;
        w.AddToArea(foe, pc.Area!, pc.Position + new Vector3(away, 0, 0), 0);
        return foe;
    }

    static AttackContext Attack(CreatureCombatRules rules, Creature c, GameObject target, Item? weapon, int feat = -1)
    {
        var a = rules.Context(c, target, weapon, false, new ScriptedDice());
        a.SpecialFeat = feat;
        return a;
    }

    [DataFact]
    public void SmiteGoodStrikesGoodCreaturesInMeleeForTheClassLevel()
    {
        var (f, pc, w, rules) = Setup(7); using var _ = f;
        pc.Feats.Add(AntiPaladinRules.FeatSmite);
        var foe = Foe(w, pc);
        var sword = Wield(w, pc, Longsword);
        foe.GoodEvil = 85;
        var a = Attack(rules, pc, foe, sword, AntiPaladinRules.FeatSmite);
        Assert.True(AntiPaladinRules.SmiteApplies(a));
        Assert.Equal(7, AntiPaladinRules.SmiteLevel(a));
        int plain = rules.Damage(Attack(rules, pc, foe, sword), false).ByType.Values.Sum();
        Assert.Equal(plain + 7, rules.Damage(a, false).ByType.Values.Sum());
        Assert.False(AntiPaladinRules.SmiteApplies(Attack(rules, pc, foe, sword)));        // an ordinary attack
        foe.GoodEvil = 50;
        Assert.False(AntiPaladinRules.SmiteApplies(Attack(rules, pc, foe, sword, AntiPaladinRules.FeatSmite)));
        foe.GoodEvil = 85;
        Assert.False(AntiPaladinRules.SmiteApplies(Attack(rules, pc, foe, Wield(w, pc, Longbow), AntiPaladinRules.FeatSmite)));
    }

    [DataFact]
    public void SlaughterTheWeakNeedsFewerHitDiceAndThePnPRules()
    {
        var (f, pc, w, rules) = Setup(5); using var _ = f;
        var foe = Foe(w, pc);
        var sword = Wield(w, pc, Longsword);
        Assert.True(foe.TotalLevel < 5);
        int before = rules.SituationAttackModifier(Attack(rules, pc, foe, sword));
        pc.Feats.Add(AntiPaladinRules.FeatSlaughter);
        Assert.Equal(before + 2, rules.SituationAttackModifier(Attack(rules, pc, foe, sword)));
        Assert.Equal(2, AntiPaladinRules.Slaughter(Attack(rules, pc, foe, sword)));
        Assert.Equal(0, AntiPaladinRules.Slaughter(Attack(rules, pc, foe, Wield(w, pc, Longbow))));
        pc.Classes[0].Level = foe.TotalLevel;                                              // the same Hit Dice
        Assert.Equal(0, AntiPaladinRules.Slaughter(Attack(rules, pc, foe, Wield(w, pc, Longsword))));
        pc.Classes[0].Level = 5;
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.Equal(0, AntiPaladinRules.Slaughter(Attack(rules, pc, foe, Wield(w, pc, Longsword))));
    }

    [DataFact]
    public void TheAuraOfFearFrightensEnemiesNearbyAndTheAntiPaladinFearsNothing()
    {
        var (f, pc, w, _) = Setup(3); using var __ = f;
        var near = Foe(w, pc, 2.5f);                                                       // within 10 feet
        var far = Foe(w, pc, 6f);
        Assert.False(AntiPaladinRules.Immune(w, pc, NwRules.ImmunityFear));
        Assert.Equal(0, AntiPaladinRules.FearSavePenalty(w, near, NwRules.SaveTypeFear));
        pc.Feats.Add(AntiPaladinRules.FeatAura);
        Assert.True(CreatureRules.IsImmune(w, pc, NwRules.ImmunityFear));
        Assert.Equal(-4, AntiPaladinRules.FearSavePenalty(w, near, NwRules.SaveTypeFear));
        Assert.Equal(0, AntiPaladinRules.FearSavePenalty(w, far, NwRules.SaveTypeFear));
        Assert.Equal(0, AntiPaladinRules.FearSavePenalty(w, near, NwRules.SaveTypeAll));
        Assert.Equal(0, AntiPaladinRules.FearSavePenalty(w, pc, NwRules.SaveTypeFear));    // not the anti-paladin itself
        pc.Locals.Ints[AntiPaladinRules.AuraOffLocal] = 1;                                 // switched off
        Assert.Equal(0, AntiPaladinRules.FearSavePenalty(w, near, NwRules.SaveTypeFear));
        Assert.True(AntiPaladinRules.Immune(w, pc, NwRules.ImmunityFear));
    }

    [DataFact]
    public void TurnOutsiderIsUsedThreeTimesADayPlusCharisma()
    {
        var (f, pc, w, _) = Setup(6); using var __ = f;
        int cha = CreatureRules.AbilityModifier(w, pc, NwRules.AbilityCha);
        Assert.Equal(Math.Max(0, 3 + cha), AntiPaladinRules.TurnUses(w, pc, AntiPaladinRules.FeatTurn, 3));
        Assert.Equal(5, AntiPaladinRules.TurnUses(w, pc, AntiPaladinRules.FeatSmite, 5));  // other feats untouched
        pc.Feats.Add(NwRules.FeatExtraTurning);
        Assert.Equal(Math.Max(0, 7 + cha), AntiPaladinRules.TurnUses(w, pc, AntiPaladinRules.FeatTurn, 3));
    }

    [DataFact]
    public void ADeathKnellLendsACasterLevel()
    {
        var (f, pc, w, _) = Setup(8); using var __ = f;
        int before = SpellSlots.ClassCasterLevel(w, pc, AntiPaladin);
        Assert.Equal(0, AntiPaladinRules.KnellCasterLevel(pc));
        pc.Effects.Add(new Effect { Tag = AntiPaladinRules.KnellTag });
        Assert.Equal(1, AntiPaladinRules.KnellCasterLevel(pc));
        Assert.Equal(before + 1, SpellSlots.ClassCasterLevel(w, pc, AntiPaladin));
    }

    [DataFact]
    public void ProfaneWeaponConfirmsAgainstTheGoodAndCountsAsEvil()
    {
        var (f, pc, w, rules) = Setup(5); using var _ = f;
        var foe = Foe(w, pc);
        var sword = Wield(w, pc, Longsword);
        foe.GoodEvil = 85;
        Assert.False(AntiPaladinRules.Confirms(Attack(rules, pc, foe, sword)));
        sword.Properties.Add(new ItemProperty { Type = 83, Tag = AntiPaladinRules.ProfaneTag });
        Assert.True(AntiPaladinRules.Confirms(Attack(rules, pc, foe, sword)));
        Assert.Equal(1, AntiPaladinRules.ProfanePower(Attack(rules, pc, foe, sword)));
        foe.Race = 20;
        Assert.Equal(20, AntiPaladinRules.ProfanePower(Attack(rules, pc, foe, sword)));    // a good outsider's reduction yields
        foe.GoodEvil = 50;
        Assert.False(AntiPaladinRules.Confirms(Attack(rules, pc, foe, sword)));
        Assert.Equal(1, AntiPaladinRules.ProfanePower(Attack(rules, pc, foe, sword)));
        foe.GoodEvil = 85;
        sword.Properties.Add(new ItemProperty { Type = CombatK.IpKeen });
        Assert.False(AntiPaladinRules.Confirms(Attack(rules, pc, foe, sword)));
        var bow = Wield(w, pc, Longbow);
        bow.Properties.Add(new ItemProperty { Type = 83, Tag = AntiPaladinRules.ProfaneTag });
        Assert.False(AntiPaladinRules.Profane(Attack(rules, pc, foe, bow)));               // a launcher lends nothing to its arrows
    }
}
