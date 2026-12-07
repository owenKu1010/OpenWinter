using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Models;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Class and armour speed, a gloura's grace, adamantine fists, quest items in corpses, and animations inherited through a scaled model.</summary>
public class BookRulesFromPrTests
{
    const int Barbarian = 0, Monk = 5, FeatBarbarianSpeed = 194, FeatMonkSpeed = 207, FeatGrace = 4593, GraceSpell = 19015;

    static World Make(bool classic = false, string grace = "Unearthly_Grace")
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var source = new MemorySource("book rules");
        source.Set(ResKey.Of("racialtypes", ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\n\n Label ForkSpeed\n0 Dwarf 20\n1 Human ****\n2 Gnome 20\n"));
        source.Set(ResKey.Of("feat", ResType.TwoDA), Encoding.ASCII.GetBytes($"2DA V2.0\n\n LABEL\n{string.Concat(Enumerable.Range(0, FeatGrace).Select(i => $"{i} f{i}\n"))}{FeatGrace} {grace}\n"));
        rm.AddFirst(source);
        var w = new World(rm);
        if (classic) w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        return w;
    }

    static Creature Who(int cls, int level, int race = 1, params int[] feats)
    {
        var c = new Creature { Race = (ushort)race };
        c.Classes.Add(new CreatureClass { Class = cls, Level = level });
        foreach (int f in feats) c.Feats.Add(f);
        return c;
    }

    static Creature Wear(World w, Creature c, int ac)
    {
        var parts = w.Resources.TwoDA("parts_chest");
        int torso = Enumerable.Range(0, 255).First(r => parts.Get(r, "ACBONUS") is { Length: > 0 } v && v.Split('.')[0] == ac.ToString());
        c.Equipment[EquipSlot.Chest] = new Item { BaseItem = 16, Template = new GffStruct(0).SetByte("ArmorPart_Torso", (byte)torso) };
        return c;
    }

    [DataFact]
    public void MithralMediumArmourDoesNotSlow()
    {
        var w = Make();
        var plain = Wear(w, Who(4, 1), 4);
        Assert.Equal(20, CreatureRules.LandSpeedFeet(w, plain));
        plain.Equipment[EquipSlot.Chest].Locals.Ints[ForkMithral.Local] = 1;          // request 419: one category lighter
        Assert.Equal(30, CreatureRules.LandSpeedFeet(w, plain));
        Assert.Equal(20, CreatureRules.LandSpeedFeet(w, Wear(w, Who(4, 1), 8)));
    }

    [DataFact]
    public void ByTheBookClassesAddFeetAndArmourTakesAThird()
    {
        var w = Make();
        Assert.Equal(30, CreatureRules.LandSpeedFeet(w, Who(Monk, 2, 1)));
        Assert.Equal(40, CreatureRules.LandSpeedFeet(w, Who(Monk, 3, 1, FeatMonkSpeed)));
        Assert.Equal(90, CreatureRules.LandSpeedFeet(w, Who(Monk, 30, 1, FeatMonkSpeed)));
        Assert.Equal(30, CreatureRules.LandSpeedFeet(w, Wear(w, Who(Monk, 30, 1, FeatMonkSpeed), 1)));
        Assert.Equal(40, CreatureRules.LandSpeedFeet(w, Who(Barbarian, 1, 1, FeatBarbarianSpeed)));
        Assert.Equal(30, CreatureRules.LandSpeedFeet(w, Wear(w, Who(Barbarian, 1, 1, FeatBarbarianSpeed), 5)));   // 40 in medium armour
        Assert.Equal(20, CreatureRules.LandSpeedFeet(w, Wear(w, Who(Barbarian, 1, 1, FeatBarbarianSpeed), 8)));
        Assert.Equal(20, CreatureRules.LandSpeedFeet(w, Wear(w, Who(4, 1), 4)));
        Assert.Equal(30, CreatureRules.LandSpeedFeet(w, Wear(w, Who(4, 1), 3)));
        Assert.Equal(15, CreatureRules.LandSpeedFeet(w, Wear(w, Who(4, 1, 2), 8)));
        Assert.Equal(20, CreatureRules.LandSpeedFeet(w, Wear(w, Who(4, 1, 0), 8)));                              // a dwarf
        Assert.Equal(1f, CreatureRules.MovementRateFactor(w, Who(Monk, 30, 1, FeatMonkSpeed)));
    }

    [DataFact]
    public void ClassicClassSpeedsArePercentages()
    {
        var w = Make(classic: true);
        Assert.Equal(1.1f, CreatureRules.MovementRateFactor(w, Who(Barbarian, 1, 1, FeatBarbarianSpeed)), 3);
        Assert.Equal(1.2f, CreatureRules.MovementRateFactor(w, Who(Monk, 6, 1, FeatMonkSpeed)), 3);
        Assert.Equal(1f, CreatureRules.MovementRateFactor(w, Wear(w, Who(Monk, 6, 1, FeatMonkSpeed), 5)), 3);
        Assert.Equal(1f, CreatureRules.RaceSpeedFactor(w, Wear(w, Who(4, 1), 8)));
    }

    [DataFact]
    public void AGlourasGraceFollowsCharismaAndDoesntAddToOtherDeflection()
    {
        var w = Make();
        var c = Who(4, 1, 1, FeatGrace);
        c.Abilities[NwRules.AbilityCha] = 18;
        Assert.Equal(4, CreatureRules.ArmorClass(w, c).Deflection);
        int will = CreatureRules.SavingThrow(w, c, NwRules.SaveWill);
        // PRC's own effects of it change nothing; a ring of another kind counts only when it is better.
        c.Effects.Add(new Effect { Type = NwRules.EffectAcIncrease, SpellId = GraceSpell, Ints = { [0] = 9, [1] = NwRules.AcDeflection } });
        c.Effects.Add(new Effect { Type = NwRules.EffectSavingThrowIncrease, SpellId = GraceSpell, Ints = { [0] = NwRules.SaveAll, [1] = 9 } });
        Assert.Equal(4, CreatureRules.ArmorClass(w, c).Deflection);
        Assert.Equal(will, CreatureRules.SavingThrow(w, c, NwRules.SaveWill));
        c.Effects.Add(new Effect { Type = NwRules.EffectAcIncrease, SpellId = 1, Ints = { [0] = 3, [1] = NwRules.AcDeflection } });
        Assert.Equal(4, CreatureRules.ArmorClass(w, c).Deflection);
        c.Abilities[NwRules.AbilityCha] = 12;
        Assert.Equal(3, CreatureRules.ArmorClass(w, c).Deflection);
        Assert.Equal(will - 3, CreatureRules.SavingThrow(w, c, NwRules.SaveWill));
        Assert.Equal(0, CreatureRules.ArmorClass(Make(grace: "Other"), Who(4, 1, 1, FeatGrace)).Deflection);   // another module's feat 4593
    }

    [DataFact]
    public void AdamantineFistsBeatConstructsByTheBookOnly()
    {
        int Power(bool classic, int race, bool unarmed)
        {
            var w = Make(classic);
            var monk = Who(Monk, 16, 1, CombatK.FeatKiStrike3);
            return new CreatureCombatRules(w).DamagePower(new AttackContext
            { World = w, Attacker = monk, Target = new Creature { Race = (ushort)race }, Weapon = unarmed ? null : new Item { BaseItem = 1 }, Dice = new RandomDice() }, new WeaponStats { Unarmed = unarmed });
        }
        Assert.Equal(8, Power(false, CombatK.RaceConstruct, true));   // DAMAGE_POWER_PLUS_SEVEN
        Assert.Equal(3, Power(false, 6, true));
        Assert.Equal(3, Power(true, CombatK.RaceConstruct, true));
        Assert.Equal(0, Power(false, CombatK.RaceConstruct, false));
    }

    [DataFact]
    public void PrcsOwnRaceAndArmourSpeedReadAsOffByTheBook()
    {
        var w = Make();
        w.Register(w.Module);
        w.EnableScripts();
        var program = new NcsProgram("t", Encoding.ASCII.GetBytes("NCS V1.0B\0\0\0\0").Concat(new byte[] { 0x20, 0 }).ToArray());
        object? Read(string name) => ((IScriptEngine)w.Scripts!).Call(new ScriptThread(w.Scripts!.VM, program, w.Module.Id), w.Scripts!.Definitions.ByName["GetLocalInt"], [w.Module.Id, name]);
        foreach (var name in new[] { "PRC_PNP_RACIAL_SPEED", "PRC_PNP_ARMOR_SPEED", "PRC_REMOVE_PLAYER_SPEED" }) w.Module.Locals.Ints[name] = 1;
        Assert.Equal(0, Read("PRC_PNP_RACIAL_SPEED"));
        Assert.Equal(0, Read("PRC_PNP_ARMOR_SPEED"));
        Assert.Equal(1, Read("PRC_REMOVE_PLAYER_SPEED"));
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.Equal(1, Read("PRC_PNP_RACIAL_SPEED"));
    }

    [DataFact]
    public void OnlyTheEmptyHalfOfPrcsAttackBonusIsHidden()
    {
        var rm = new ResMan(new GamePaths("", ""));
        var source = new MemorySource("composite");
        source.Set(ResKey.Of("spells", ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\n\n Label\n0 Other\n1 SetCompositeAttackBonus\n"));
        rm.Add(source);
        var effects = new World(rm).System<EffectSystem>();
        Effect Attack(int type, int value, int spell) => new() { Type = type, SpellId = spell, Ints = { [0] = value } };
        Assert.True(effects.ShowsNothing(Attack(NwRules.EffectAttackDecrease, 0, 1)));
        Assert.False(effects.ShowsNothing(Attack(NwRules.EffectAttackDecrease, 2, 1)));
        Assert.False(effects.ShowsNothing(Attack(NwRules.EffectAttackIncrease, 4, 1)));
        Assert.False(effects.ShowsNothing(Attack(NwRules.EffectAttackDecrease, 0, 0)));
    }

    [DataFact]
    public void AKoboldsAnimationsAreScaledLikeTheGoblinItInheritsThemThrough()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var models = new ModelCache(rm);
        Assert.Equal(0.58f, models.AnimationScale(models.Get("c_kobb")!, "pause1"), 2);
        Assert.Equal(0.58f, models.AnimationScale(models.Get("c_goblina")!, "pause1"), 2);
        Assert.Equal(1f, models.AnimationScale(models.Get("a_ba")!, "pause1"), 2);
    }
}
