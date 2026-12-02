using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Skills;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>接口 175: negative levels on a manifester, an energized natural weapon, steadfast sight (ForkPsionics, ForkPsiSenses).</summary>
public class ForkPsiSensesTests
{
    const int Psion = 4, MageArmor = 102, Shield = 107, Haste = 78, Blur = 0, Bless = 1;

    sealed class Max : IDice { public int Roll(int sides) => sides; }

    static (World W, OpenWinter.Game.Areas.Area Area, Creature C) Make(bool classic = false)
    {
        var rm = ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm"));
        var source = new MemorySource("psi senses");
        void Table(string name, string text) => source.Set(ResKey.Of(name, ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\n\n" + text));
        Table("fork_psionics", $" Class Book Powers Ability\n0 {Psion} t_book t_powers INT\n");
        Table("t_book", " PowersKnown MaxPowerLevel PowerPoints\n0 3 1 2\n1 5 1 6\n2 7 2 11\n3 9 2 17\n4 11 3 25\n5 13 3 35\n");
        Table("t_powers", $" Label Level FeatID RealSpellID\n0 armor 1 100 {MageArmor}\n1 shield 1 101 {Shield}\n2 haste 3 102 {Haste}\n");
        Table("fork_powers", $" Spell Script Augment\n0 {MageArmor} a 0\n1 {Shield} b 0\n2 {Haste} c 0\n");
        rm.AddFirst(source);
        var w = new World(rm);
        w.Register(w.Module);
        var area = new OpenWinter.Game.Areas.AreaLoader(w).Load("m0q1b");
        w.Areas.Add(area);
        if (classic) w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        var c = Person(w, area, "Psion", 45);
        c.Abilities[NwRules.AbilityInt] = 18;
        var cls = new CreatureClass { Class = Psion, Level = 5 };
        cls.KnownSpells[1].AddRange(new[] { MageArmor, Shield });
        cls.KnownSpells[3].Add(Haste);
        c.Classes.Add(cls);
        return (w, area, c);
    }

    static Creature Person(World w, OpenWinter.Game.Areas.Area area, string name, float x)
    {
        var c = new Creature { RulesInitialised = true, CurrentHitPoints = 30, MaxHitPoints = 30, BaseHitPoints = 30, Race = 6, Name = new LocString(name) };
        for (int i = 0; i < 6; i++) c.Abilities[i] = 14;
        w.AddToArea(c, area, new(x, 15, 0), 0, exact: true, enterEvent: false);
        return c;
    }

    static Effect Negative(World w, Creature c, int levels)
    {
        var k = EffectConstants.Of(w);
        var e = new Effect { Type = NwRules.EffectNegativeLevel, SubType = k.Magical };
        e.Ints[0] = levels;
        w.System<EffectSystem>().Apply(e, k.Temporary, c, 3600);
        return c.Effects.Last(x => x.Type == NwRules.EffectNegativeLevel);
    }

    [DataFact]
    public void EachNegativeLevelTakesAPowerFromTheHighestLevelAndItsCost()
    {
        var (w, _, c) = Make();
        int full = ForkPsionics.MaxPoints(w, c);
        Assert.Equal(25 + 4 * 5 / 2, full);
        Assert.NotNull(ForkPsionics.FindPowerOf(w, c, Psion, Haste));

        var drain = Negative(w, c, 2);
        Assert.Equal(2, ForkPsionics.NegativeLevels(c));
        var lost = ForkPsionics.LostPowers(w, c);
        Assert.Equal(new[] { (Psion, Haste, 3), (Psion, Shield, 1) }, lost);
        Assert.Equal(full - 5 - 1, ForkPsionics.MaxPoints(w, c));
        Assert.Null(ForkPsionics.FindPowerOf(w, c, Psion, Haste));
        Assert.Null(ForkPsionics.FindPowerOf(w, c, Psion, Shield));
        Assert.NotNull(ForkPsionics.FindPowerOf(w, c, Psion, MageArmor));

        w.System<EffectSystem>().RemoveWhere(c, e => e == drain);              // the levels go, the powers come back
        Assert.Empty(ForkPsionics.LostPowers(w, c));
        Assert.Equal(full, ForkPsionics.MaxPoints(w, c));
        Assert.NotNull(ForkPsionics.FindPowerOf(w, c, Psion, Haste));

        Negative(w, c, 9);                                                       // more levels than powers
        Assert.Equal(3, ForkPsionics.LostPowers(w, c).Count);
        Assert.Equal(full - 5 - 1 - 1, ForkPsionics.MaxPoints(w, c));
    }

    [DataFact]
    public void TheClassicRulesTakeNoPowers()
    {
        var (w, _, c) = Make(classic: true);
        Negative(w, c, 2);
        Assert.Empty(ForkPsionics.LostPowers(w, c));
    }

    static AttackContext Hit(World w, Creature a, Creature t, Item? weapon, bool natural) =>
        new() { World = w, Attacker = a, Target = t, Dice = new Max(), Weapon = weapon, CreatureWeapon = natural };

    [DataFact]
    public void AnEnergizedClawAddsMoreOnACriticalHit()
    {
        var (w, area, c) = Make();
        var foe = Person(w, area, "Foe", 46);
        var k = EffectConstants.Of(w);
        var claw = w.Items.FromTemplate(new GffStruct().SetInt("BaseItem", 1).SetInt("StackSize", 1));
        w.Register(claw);

        var d = new DamageRoll();
        ForkPsiSenses.AddStrike(Hit(w, c, foe, claw, true), d, false, 1);
        Assert.Equal(0, d.Total);                                                // nothing yet

        var older = new Effect { Type = k["EFFECT_TYPE_VISUALEFFECT"], SubType = k.Magical, Tag = ForkPsiSenses.StrikeTag + CombatK.DamageFire };
        w.System<EffectSystem>().Apply(older, k.Temporary, c, 60);
        var newer = new Effect { Type = k["EFFECT_TYPE_VISUALEFFECT"], SubType = k.Magical, Tag = ForkPsiSenses.StrikeTag + 32 };
        w.System<EffectSystem>().Apply(newer, k.Temporary, c, 60);
        Assert.Equal(32, ForkPsiSenses.StrikeType(c, claw, natural: true));      // the newer supersedes
        Assert.Equal(0, ForkPsiSenses.StrikeType(c, claw, natural: false));      // a manufactured weapon isn't a claw

        d = new DamageRoll();
        ForkPsiSenses.AddStrike(Hit(w, c, foe, claw, true), d, false, 1);
        Assert.Equal(6, d.ByType[32]);
        foreach (var (mult, extra) in new[] { (2, 10), (3, 20), (4, 30) })
        {
            d = new DamageRoll();
            ForkPsiSenses.AddStrike(Hit(w, c, foe, claw, true), d, true, mult);
            Assert.Equal(6 + extra, d.ByType[32]);
        }

        var sword = w.Items.FromTemplate(new GffStruct().SetInt("BaseItem", 1).SetInt("StackSize", 1));
        w.Register(sword);
        sword.Locals.Ints["OW_ENERGY_STRIKE"] = CombatK.DamageFire;              // an item energized by its local
        d = new DamageRoll();
        ForkPsiSenses.AddStrike(Hit(w, foe, c, sword, false), d, false, 1);
        Assert.Equal(6, d.ByType[CombatK.DamageFire]);
    }

    [DataFact]
    public void SteadfastSightIgnoresInvisibilityAndIllusionConcealment()
    {
        var rm = ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm"));
        var source = new MemorySource("steadfast");
        source.Set(ResKey.Of("spells", ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\n\n Label School\n0 Blur I\n1 Bless C\n"));
        rm.AddFirst(source);
        var w = new World(rm);
        w.Register(w.Module);
        var area = new OpenWinter.Game.Areas.AreaLoader(w).Load("m0q1b");
        w.Areas.Add(area);
        var k = EffectConstants.Of(w);
        var seer = Person(w, area, "Seer", 45);
        var sneak = Person(w, area, "Sneak", 47);
        w.System<EffectSystem>().Apply(new Effect { Type = CombatK.EffectInvisibility, SubType = k.Magical }, k.Permanent, sneak, 0);
        Assert.False(CombatVision.CanSee(w, seer, sneak));

        seer.Locals.Ints[ForkPsiSenses.SteadfastName] = 1;
        Assert.True(ForkPsiSenses.SteadfastSight(seer));
        Assert.True(CombatVision.CanSee(w, seer, sneak));
        seer.Locals.Ints.Remove(ForkPsiSenses.SteadfastName);
        var power = new Effect { Type = k["EFFECT_TYPE_VISUALEFFECT"], SubType = k.Magical, Tag = ForkPsiSenses.SteadfastName };
        w.System<EffectSystem>().Apply(power, k.Temporary, seer, 600);
        Assert.True(CombatVision.CanSee(w, seer, sneak));

        var blurred = Person(w, area, "Blurred", 46);
        var rules = new CreatureCombatRules(w);
        var other = Person(w, area, "Other", 44);
        void Conceal(int spell, int pct)
        {
            var e = new Effect { Type = CombatK.EffectConcealment, SubType = k.Magical, SpellId = spell };
            e.Ints[0] = pct; e.Ints[1] = CombatK.MissNormal;
            w.System<EffectSystem>().Apply(e, k.Temporary, blurred, 60);
        }
        Conceal(Blur, 20);
        AttackContext At(Creature a) => new() { World = w, Attacker = a, Target = blurred, Dice = new Max() };
        Assert.Equal(20, rules.Concealment(At(other)));
        Assert.Equal(0, rules.Concealment(At(seer)));                            // an illusion doesn't fool it
        Conceal(Bless, 10);                                                      // not an illusion
        Assert.Equal(10, rules.Concealment(At(seer)));
    }

    [DataFact]
    public void AStaticFieldCostsFourMorePointsOnAFailedWillSave()
    {
        var (w, area, c) = Make();
        var field = Person(w, area, "Field", 46);
        Func<int, int> pass = n => n - 1, fail = _ => 0;                       // a natural 20, a natural 1
        var slot = ForkPsionics.FindPowerOf(w, c, Psion, MageArmor)!;
        Assert.True(ForkPsiSenses.PayStatic(w, c, slot, fail));                 // no field
        Assert.Equal(1, slot.Points);

        c.Locals.Ints[ForkPsiSenses.StaticDcName] = 18;
        c.Locals.Objects[ForkPsiSenses.StaticByName] = field.Id;
        Assert.True(ForkPsiSenses.PayStatic(w, c, slot, pass));
        Assert.Equal(1, slot.Points);
        Assert.True(ForkPsiSenses.PayStatic(w, c, slot, fail));
        Assert.Equal(1 + ForkPsiSenses.StaticExtra, slot.Points);

        var haste = ForkPsionics.FindPowerOf(w, c, Psion, Haste)!;              // 5 + 4 passes manifester level 5
        Assert.False(ForkPsiSenses.PayStatic(w, c, haste, fail));
        Assert.Equal(5, haste.Points);

        Assert.True(ForkPsionics.Spend(w, c, ForkPsionics.PointsLeft(w, c) - 3));
        var armor = ForkPsionics.FindPowerOf(w, c, Psion, MageArmor)!;          // 3 left: 1 + 4 can't be paid
        Assert.False(ForkPsiSenses.PayStatic(w, c, armor, fail));
        Assert.Equal(3, ForkPsionics.PointsLeft(w, c));                         // nothing spent

        c.Locals.Objects[ForkPsiSenses.StaticByName] = c.Id;                    // its own field
        Assert.True(ForkPsiSenses.PayStatic(w, c, armor, fail));
        Assert.Equal(1, armor.Points);
    }

    [DataFact]
    public void TheClassicRulesChargeNoStaticSurcharge()
    {
        var (w, area, c) = Make(classic: true);
        var field = Person(w, area, "Field", 46);
        c.Locals.Ints[ForkPsiSenses.StaticDcName] = 18;
        c.Locals.Objects[ForkPsiSenses.StaticByName] = field.Id;
        var slot = new OpenWinter.Game.Spells.SpellSlot { Kind = OpenWinter.Game.Spells.SlotKind.Power, Points = 1, CasterLevel = 5 };
        Assert.True(ForkPsiSenses.PayStatic(w, c, slot, _ => 0));
        Assert.Equal(1, slot.Points);
    }
}
