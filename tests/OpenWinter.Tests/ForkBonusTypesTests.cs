using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Scripting.Compiler;
using OpenWinter.Game.Skills;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 76: bonuses of one type to one number don't stack (largest counts), from spells (fork_bonus_type), marked effects, item properties and Grant.</summary>
public class ForkBonusTypesTests
{
    // fork_bonus_type: spells 100, 101 enhancement; 102 morale; 104, 105 circumstance; 106, 107 morale to saves only.
    const string Table = "0 100 enhancement ****\r\n1 101 enhancement ****\r\n2 102 morale ****\r\n3 104 circumstance ****\r\n4 105 circumstance ****\r\n5 106 morale Save\r\n6 107 morale Save\r\n";

    static (World, Creature) Make()
    {
        var w = new World(ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm")));
        var src = new MemorySource("bonus types");
        src.Set(ResKey.Of(ForkBonusTypes.Table, ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\r\n\r\n   Spell Type Stat\r\n" + Table));
        w.Resources.AddFirst(src);
        w.Resources.ClearCaches();
        w.Register(w.Module);
        var c = w.Creatures.FromTemplate(new OpenWinter.Aurora.Formats.GffStruct());
        w.Register(c);
        c.Race = 6;
        c.Classes.Clear();
        c.Classes.Add(new CreatureClass { Class = 4, Level = 4 });
        CreatureRules.EnsureInit(w, c);
        for (int i = 0; i < 6; i++) c.Abilities[i] = 10;
        c.MaxHitPoints = c.CurrentHitPoints = 1;
        CreatureRules.SyncHitPoints(w, c);
        return (w, c);
    }

    static Effect Fx(int type, int spell, params int[] ints)
    {
        var e = new Effect { Type = type, DurationType = 1, SpellId = spell };
        for (int i = 0; i < ints.Length; i++) e.Ints[i] = ints[i];
        return e;
    }

    static Effect StrUp(int spell, int value) => Fx(NwRules.EffectAbilityIncrease, spell, NwRules.AbilityStr, value);
    static int Str(World w, Creature c) => CreatureRules.AbilityScore(w, c, NwRules.AbilityStr);

    [DataFact]
    public void OfOneTypeOnlyTheLargestCountsAndOtherTypesAdd()
    {
        var (w, c) = Make(); using var _ = w.Resources;
        c.Effects.Add(StrUp(100, 4)); c.Effects.Add(StrUp(101, 6));
        Assert.Equal(16, Str(w, c));                                    // two enhancements: the 6
        c.Effects.Add(StrUp(102, 2));
        Assert.Equal(18, Str(w, c));                                    // a morale one is another type
    }

    [DataFact]
    public void ASpellTheTableDoesNotKnowKeepsTheOldRules()
    {
        var (w, c) = Make(); using var _ = w.Resources;
        c.Effects.Add(StrUp(200, 4)); c.Effects.Add(StrUp(201, 4));
        Assert.Equal(18, Str(w, c));                                    // different spells add, as before
        c.Effects.Add(StrUp(200, 3));
        Assert.Equal(18, Str(w, c));                                    // one spell's the largest
    }

    [DataFact]
    public void CircumstanceBonusesAddOverSourcesButOneSourceCountsOnce()
    {
        var (w, c) = Make(); using var _ = w.Resources;
        c.Effects.Add(StrUp(104, 1)); c.Effects.Add(StrUp(105, 2));
        Assert.Equal(13, Str(w, c));
        c.Effects.Add(StrUp(104, 1));
        Assert.Equal(13, Str(w, c));                                    // the same spell a second time
    }

    [DataFact]
    public void AMarkedEffectHasItsTypeWithoutTheTable()
    {
        var (w, c) = Make(); using var _ = w.Resources;
        var a = ForkBonusTypes.MarkEffect(StrUp(-1, 2), "insight")!;
        var b = ForkBonusTypes.MarkEffect(StrUp(-1, 3), "Insight")!;
        Assert.Null(ForkBonusTypes.MarkEffect(StrUp(-1, 3), "nonsense"));
        c.Effects.Add(a); c.Effects.Add(b);
        Assert.Equal(13, Str(w, c));
        c.Effects.Add(ForkBonusTypes.MarkEffect(StrUp(-1, 1), "luck")!);
        Assert.Equal(14, Str(w, c));
        c.Effects.Add(StrUp(-1, 5));                                    // nothing says: still added
        Assert.Equal(19, Str(w, c));
    }

    [DataFact]
    public void ARowForASavingThrowOnlyTypesTheSaves()
    {
        var (w, c) = Make(); using var _ = w.Resources;
        c.Effects.Add(StrUp(106, 2)); c.Effects.Add(StrUp(107, 1));
        Assert.Equal(13, Str(w, c));                                    // untyped for an ability: added
        int before = CreatureRules.SavingThrow(w, c, NwRules.SaveFort);
        c.Effects.Add(Fx(NwRules.EffectSavingThrowIncrease, 106, NwRules.SaveAll, 2, NwRules.SaveTypeAll));
        c.Effects.Add(Fx(NwRules.EffectSavingThrowIncrease, 107, NwRules.SaveAll, 3, NwRules.SaveTypeAll));
        Assert.Equal(3, CreatureRules.SavingThrow(w, c, NwRules.SaveFort) - before);
        c.Effects.Add(Fx(NwRules.EffectSavingThrowIncrease, 100, NwRules.SaveAll, 1, NwRules.SaveTypeAll));
        Assert.Equal(4, CreatureRules.SavingThrow(w, c, NwRules.SaveFort) - before);   // enhancement is another type
    }

    [DataFact]
    public void SkillBonusesOfOneTypeTakeTheLargest()
    {
        var (w, c) = Make(); using var _ = w.Resources;
        int skill = Enumerable.Range(0, 30).First(i => CreatureRules.HasSkill(w, c, i));
        int before = CreatureRules.SkillRank(w, c, skill);
        c.Effects.Add(Fx(NwRules.EffectSkillIncrease, 102, skill, 2)); c.Effects.Add(Fx(NwRules.EffectSkillIncrease, 100, skill, 4));
        Assert.Equal(6, CreatureRules.SkillRank(w, c, skill) - before);
        c.Effects.Add(ForkBonusTypes.MarkEffect(Fx(NwRules.EffectSkillIncrease, -1, skill, 5), "morale")!);
        Assert.Equal(9, CreatureRules.SkillRank(w, c, skill) - before);                    // the morale 5 replaces the morale 2
    }

    [DataFact]
    public void AttackBonusesOfOneTypeTakeTheLargest()
    {
        var (w, c) = Make(); using var _ = w.Resources;
        var foe = w.Creatures.FromTemplate(new OpenWinter.Aurora.Formats.GffStruct());
        w.Register(foe);
        int Mod() => new CreatureCombatRules(w).EffectAttackModifier(new AttackContext { World = w, Attacker = c, Target = foe, Dice = new ScriptedDice() });
        c.Effects.Add(Fx(CombatK.EffectAttackIncrease, 100, 2, CombatK.AttackBonusMisc));
        c.Effects.Add(Fx(CombatK.EffectAttackIncrease, 101, 3, CombatK.AttackBonusMisc));
        Assert.Equal(3, Mod());
        c.Effects.Add(Fx(CombatK.EffectAttackIncrease, 200, 1, CombatK.AttackBonusMisc));
        c.Effects.Add(Fx(CombatK.EffectAttackIncrease, 201, 1, CombatK.AttackBonusMisc));
        Assert.Equal(5, Mod());                                         // the untyped ones add as always
    }

    [DataFact]
    public void ItemsAndSpellsOfTheSameTypeShareOneBonusAndPenaltiesStillAdd()
    {
        var (w, c) = Make(); using var _ = w.Resources;
        var item = new Item();
        item.Properties.Add(new ItemProperty { Type = NwRules.IpAbilityBonus, SubType = NwRules.AbilityStr, CostTable = 1, CostTableValue = 3 });
        c.Equipment[EquipSlot.Neck] = item;
        try
        {
            RulesToggles.PnpItemNoStack = true;
            c.Effects.Add(StrUp(100, 2));
            Assert.Equal(13, Str(w, c));                                // the item's enhancement 3 is the larger
            c.Effects.Add(StrUp(101, 5));
            Assert.Equal(15, Str(w, c));
            c.Effects.Add(Fx(NwRules.EffectAbilityDecrease, 300, NwRules.AbilityStr, 1)); c.Effects.Add(Fx(NwRules.EffectAbilityDecrease, 301, NwRules.AbilityStr, 2));
            Assert.Equal(12, Str(w, c));
            RulesToggles.PnpItemNoStack = false;
            Assert.Equal(10 + 3 + 5 - 3, Str(w, c));                    // the item rule off: the item has no type, adds as before
        }
        finally { RulesToggles.PnpItemNoStack = false; }
    }

    [DataFact]
    public void AScriptsGrantCountsAgainstWhatSpellsAlreadyGive()
    {
        var (w, c) = Make(); using var _ = w.Resources;
        c.Effects.Add(StrUp(100, 4));
        Assert.Equal(ForkBonuses.Result.Done, ForkBonuses.Grant(w, c, "feat", "Str", "enhancement", 2, "Session"));
        Assert.Equal(14, Str(w, c));                                    // the 4 stays, the 2 adds nothing
        Assert.Equal(ForkBonuses.Result.Done, ForkBonuses.Grant(w, c, "feat", "Str", "enhancement", 6, "Session"));
        Assert.Equal(16, Str(w, c));                                    // the 6 adds the 2 over
        Assert.Equal(ForkBonuses.Result.Done, ForkBonuses.Grant(w, c, "other", "Str", "morale", 1, "Session"));
        Assert.Equal(17, Str(w, c));                                    // another type
    }

    [DataFact]
    public void UnderTheClassicRulesNothingChanges()
    {
        var (w, c) = Make(); using var _ = w.Resources;
        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        c.Effects.Add(StrUp(100, 4)); c.Effects.Add(StrUp(101, 6));
        Assert.Equal(20, Str(w, c));
    }

    [DataFact]
    public void ACreaturesSkinKeepsAddingToTheWornItems()
    {
        var (w, c) = Make(); using var _ = w.Resources;
        Item Wear(int slot)
        {
            var item = new Item();
            item.Properties.Add(new ItemProperty { Type = NwRules.IpAbilityBonus, SubType = NwRules.AbilityStr, CostTable = 1, CostTableValue = 3 });
            c.Equipment[slot] = item;
            return item;
        }
        try
        {
            RulesToggles.PnpItemNoStack = true;
            Wear(EquipSlot.Neck); Wear(EquipSlot.CreatureArmour);
            c.Effects.Add(StrUp(100, 2));
            Assert.Equal(16, Str(w, c));                                // neck 3 (enhancement, the largest) + skin 3; the spell's 2 is under
        }
        finally { RulesToggles.PnpItemNoStack = false; }
    }

    // The second batch: armour class, damage, speed and temporary hit points.

    static int Ac(World w, Creature c) => CreatureRules.ArmorClass(w, c).Total;

    [DataFact]
    public void ArmourClassBonusesOfAnOtherTypeThanTheFiveTheGameKnowsAreTypedToo()
    {
        var (w, c) = Make(); using var _ = w.Resources;
        int before = Ac(w, c);
        c.Effects.Add(Fx(NwRules.EffectAcIncrease, 100, 2, NwRules.AcDeflection, 0)); c.Effects.Add(Fx(NwRules.EffectAcIncrease, 101, 3, NwRules.AcDeflection, 0));
        Assert.Equal(3, Ac(w, c) - before);                             // two enhancements: the 3 (a deflection effect the table says is enhancement)
        c.Effects.Add(Fx(NwRules.EffectAcIncrease, 102, 1, NwRules.AcDeflection, 0));
        Assert.Equal(4, Ac(w, c) - before);                             // morale is another type
        c.Effects.Add(Fx(NwRules.EffectAcIncrease, 200, 2, NwRules.AcDeflection, 0));
        Assert.Equal(6, Ac(w, c) - before);                             // an untyped effect on a native deflection slot is a deflection bonus: another type
        Assert.Equal(ForkBonuses.Result.Done, ForkBonuses.Grant(w, c, "feat", "AC", "enhancement", 2, "Session"));
        Assert.Equal(6, Ac(w, c) - before);                             // the 3 stays, the 2 adds nothing
        Assert.Equal(ForkBonuses.Result.Done, ForkBonuses.Grant(w, c, "feat", "AC", "enhancement", 5, "Session"));
        Assert.Equal(8, Ac(w, c) - before);
    }

    [DataFact]
    public void AGrantToArmourClassOfANativeTypeCountsAgainstTheEffectsOfIt()
    {
        var (w, c) = Make(); using var _ = w.Resources;
        int before = Ac(w, c);
        c.Effects.Add(Fx(NwRules.EffectAcIncrease, 200, 3, NwRules.AcDeflection, 0));
        Assert.Equal(3, Ac(w, c) - before);
        Assert.Equal(ForkBonuses.Result.Done, ForkBonuses.Grant(w, c, "feat", "AC", "deflection", 2, "Session"));
        Assert.Equal(3, Ac(w, c) - before);                             // one deflection bonus: the 3
        Assert.Equal(ForkBonuses.Result.Done, ForkBonuses.Grant(w, c, "feat", "AC", "dodge", 1, "Session"));
        Assert.Equal(4, Ac(w, c) - before);
    }

    [DataFact]
    public void DamageBonusesOfOneTypeTakeTheLargestPerKindOfDamage()
    {
        var (w, c) = Make(); using var _ = w.Resources;
        var foe = w.Creatures.FromTemplate(new OpenWinter.Aurora.Formats.GffStruct());
        w.Register(foe);
        int Total()
        {
            var a = new AttackContext { World = w, Attacker = c, Target = foe, Dice = new ScriptedDice() };
            return new CreatureCombatRules(w).Damage(a, false).ByType.Values.Sum();
        }
        int none = Total();
        c.Effects.Add(Fx(CombatK.EffectDamageIncrease, 100, 2, CombatK.DamageBaseWeapon)); c.Effects.Add(Fx(CombatK.EffectDamageIncrease, 101, 3, CombatK.DamageBaseWeapon));
        Assert.Equal(3, Total() - none);                                // two enhancements: the 3
        c.Effects.Add(Fx(CombatK.EffectDamageIncrease, 102, 1, CombatK.DamageBaseWeapon));
        Assert.Equal(4, Total() - none);                                // a morale one adds
        c.Effects.Add(Fx(CombatK.EffectDamageIncrease, 200, 1, CombatK.DamageBaseWeapon)); c.Effects.Add(Fx(CombatK.EffectDamageIncrease, 201, 1, CombatK.DamageBaseWeapon));
        Assert.Equal(6, Total() - none);                                // the untyped ones add as ever
    }

    [DataFact]
    public void SpeedBonusesOfOneTypeTakeTheLargestAndAGrantCountsAgainstThem()
    {
        var (w, c) = Make(); using var _ = w.Resources;
        float Rate() => CreatureRules.MovementRateFactor(w, c);
        float before = Rate();
        c.Effects.Add(Fx(NwRules.EffectMovementSpeedIncrease, 100, 20)); c.Effects.Add(Fx(NwRules.EffectMovementSpeedIncrease, 101, 30));
        Assert.Equal(before + .3f, Rate(), 3);                          // two enhancements: the 30 percent
        c.Effects.Add(Fx(NwRules.EffectMovementSpeedIncrease, 102, 10));
        Assert.Equal(before + .4f, Rate(), 3);
        Assert.Equal(ForkBonuses.Result.Done, ForkBonuses.Grant(w, c, "feat", "Speed", "enhancement", 3, "Session"));
        Assert.Equal(before + .4f, Rate(), 3);                          // 3 feet is under the 30 percent (9 feet)
    }

    [DataFact]
    public void TemporaryHitPointsOfOneSpellDoNotAddUpButOtherSpellsDo()
    {
        var (w, c) = Make(); using var _ = w.Resources;
        var k = EffectConstants.Of(w);
        var fx = w.System<EffectSystem>();
        void Give(int spell, int amount) => fx.Apply(Fx(k["EFFECT_TYPE_TEMPORARY_HITPOINTS"], spell, amount), k.Permanent, c, 0);
        Give(300, 10); Give(300, 6);
        Assert.Equal(10, CreatureRules.TemporaryHitPoints(c));          // the highest in place of the rest
        Give(300, 14);
        Assert.Equal(14, CreatureRules.TemporaryHitPoints(c));
        Give(301, 5);
        Assert.Equal(19, CreatureRules.TemporaryHitPoints(c));          // another spell: they stack (3.5 FAQ)
        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        Give(300, 3);
        Assert.Equal(22, CreatureRules.TemporaryHitPoints(c));          // classic rules: as before
    }

    [DataFact]
    public void TheIncludeMarksAnEffectWithItsBonusType()
    {
        var (w, c) = Make(); using var _ = w.Resources;
        w.EnableScripts();
        w.Module.Locals.Objects["c"] = c.Id;
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(dir!.FullName, "OpenWinter.slnx"))) dir = dir.Parent;
        string include = File.ReadAllText(Path.Combine(dir.FullName, "tools", "nwscript", "ow_inc.nss"));
        var code = NssCompiler.Compile("""
            #include "ow_inc"
            void main()
            {
                object o = GetModule(); object c = GetLocalObject(o, "c");
                effect a = OW_EffectBonusType(EffectAbilityIncrease(ABILITY_STRENGTH, 2), "Insight");
                effect b = OW_EffectBonusType(EffectAbilityIncrease(ABILITY_STRENGTH, 3), "insight");
                effect n = OW_EffectBonusType(EffectAbilityIncrease(ABILITY_STRENGTH, 4), "nonsense");
                ApplyEffectToObject(DURATION_TYPE_PERMANENT, a, c);
                ApplyEffectToObject(DURATION_TYPE_PERMANENT, b, c);
                SetLocalInt(o, "two", GetAbilityScore(c, ABILITY_STRENGTH));
                ApplyEffectToObject(DURATION_TYPE_PERMANENT, n, c);
                SetLocalInt(o, "three", GetAbilityScore(c, ABILITY_STRENGTH));
            }
            """, "ow_test", w.Scripts!.Definitions, n => n == "ow_inc" ? include : null, out var error);
        Assert.True(code != null, error);
        w.Scripts.Register("ow_test", new NcsProgram("ow_test", code!));
        w.Scripts.Run("ow_test", w.Module.Id);
        var i = w.Module.Locals.Ints;
        Assert.Equal((13, 17), (i["two"], i["three"]));        // the two insights: the 3; the unknown type: added as ever
    }
}
