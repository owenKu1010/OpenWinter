using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>接口 288 (resistance against some descriptors), 292 and 324 (dispel DC and order), 298 and 321 (null fields holding things still), 305 and 329.</summary>
public class ForkDispelResistTests
{
    static (World W, Creature Pc) Make()
    {
        var rm = ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm"));
        var w = new World(rm);
        w.Register(w.Module);
        var area = new OpenWinter.Game.Areas.AreaLoader(w).Load("m0q1b");
        w.Areas.Add(area);
        var pc = new Creature { RulesInitialised = true, CurrentHitPoints = 30, MaxHitPoints = 30, BaseHitPoints = 30, Race = 6 };
        for (int i = 0; i < 6; i++) pc.Abilities[i] = 10;
        pc.Classes.Add(new CreatureClass { Class = 4, Level = 2 });
        w.AddToArea(pc, area, new(30, 15, 0), 0, exact: true, enterEvent: false);
        return (w, pc);
    }

    static void Wait(World w, int seconds) { for (int i = 0; i < seconds; i++) w.Step(1f); }

    [DataFact]
    public void ResistanceAgainstADescriptorCountsOnlyAgainstIt()
    {
        var (w, pc) = Make();
        var k = EffectConstants.Of(w);
        w.System<EffectSystem>().Apply(ForkDescriptorResistance.Make(w, 40, 0x10000), k.Temporary, pc, 60);
        Assert.Equal(0, CreatureRules.SpellResistance(w, pc));
        Assert.Equal(0, CreatureRules.SpellResistance(w, pc, 0x400));
        Assert.Equal(40, CreatureRules.SpellResistance(w, pc, 0x10000));
        // the descriptors come from the caster's own PRC_Descriptor when it has one, so the test needs none of the game's prc_spells rows
        var caster = new Creature();
        caster.Locals.Ints["PRC_Descriptor"] = 0x10000;                                  // mind-affecting
        Assert.True(SpellDefense.ResistanceRoll(w, pc, caster, 1, -1, false, _ => 0, spell: 1));
        caster.Locals.Ints["PRC_Descriptor"] = 0x400;                                    // another descriptor
        Assert.False(SpellDefense.ResistanceRoll(w, pc, caster, 1, -1, false, _ => 0, spell: 1));
        caster.Locals.Ints.Remove("PRC_Descriptor");
        Assert.False(SpellDefense.ResistanceRoll(w, pc, caster, 1, -1, false, _ => 0));
    }

    [DataFact]
    public void TheDispelDcRisesAndTheNamedSpellIsCheckedLast()
    {
        var (w, pc) = Make();
        var k = EffectConstants.Of(w);
        var fx = w.System<EffectSystem>();
        void Buff(int spell) => fx.Apply(new Effect { Type = NwRules.EffectSpellResistanceIncrease, SubType = k.Magical, SpellId = spell, Ints = { [0] = 10 } }, k.Temporary, pc, 600);
        void Dispel(bool best) { var d = new Effect { Type = best ? k.DispelBest : k.DispelAll }; d.Ints[0] = 40; fx.Apply(d, k.Instant, pc, 0); Wait(w, 1); }
        int[] Left() => pc.Effects.Where(e => e.Type == NwRules.EffectSpellResistanceIncrease).Select(e => e.SpellId).ToArray();
        Buff(100);
        Buff(101);
        pc.Locals.Ints[EffectSystem.DispelDcLocal] = 100;
        Dispel(best: false);
        Assert.Equal(new[] { 100, 101 }, Left());
        pc.Locals.Ints.Remove(EffectSystem.DispelDcLocal);
        pc.Locals.Ints[EffectSystem.DispelLastLocal] = 100;
        Dispel(best: true);
        Assert.Equal(new[] { 100 }, Left());
        Dispel(best: true);
        Assert.Empty(Left());
    }

    [DataFact]
    public void ACreatureWithoutItsSupernaturalAbilitiesAndNaturalArmour()                    // 接口 305
    {
        var (w, pc) = Make();
        var k = EffectConstants.Of(w);
        var fx = w.System<EffectSystem>();
        void Own(int spell, uint creator, string tag = "") => fx.Apply(new Effect { Type = NwRules.EffectSpellResistanceIncrease, SubType = k["SUBTYPE_SUPERNATURAL"], SpellId = spell, Creator = creator, Tag = tag, Ints = { [0] = 10 } }, k.Temporary, pc, 600);
        pc.NaturalAC = 6;
        Own(101, pc.Id);
        Own(102, 12345);                                                                       // someone else's doing
        Assert.Equal(6, CreatureRules.ArmorClass(w, pc).Natural);
        Own(200, pc.Id, NullField.NoSupernaturalTag);
        Own(200, pc.Id, CreatureRules.NoNaturalArmorTag);
        Wait(w, 1);
        Assert.Equal(EffectSystem.Suppressed, Assert.Single(pc.Effects, e => e.SpellId == 101).Type);
        Assert.Equal(NwRules.EffectSpellResistanceIncrease, Assert.Single(pc.Effects, e => e.SpellId == 102).Type);
        Assert.All(pc.Effects.Where(e => e.SpellId == 200), e => Assert.Equal(NwRules.EffectSpellResistanceIncrease, e.Type));
        Assert.Equal(0, CreatureRules.ArmorClass(w, pc).Natural);
        fx.RemoveWhere(pc, e => e.SpellId == 200);
        Wait(w, 1);
        Assert.Equal(NwRules.EffectSpellResistanceIncrease, Assert.Single(pc.Effects, e => e.SpellId == 101).Type);
        Assert.Equal(6, CreatureRules.ArmorClass(w, pc).Natural);
    }

    [DataFact]
    public void AShellIntoTheEtherealAndShutToSight()                                        // 接口 307
    {
        var (w, pc) = Make();
        var k = EffectConstants.Of(w);
        var fx = w.System<EffectSystem>();
        var other = new Creature { RulesInitialised = true, CurrentHitPoints = 30, MaxHitPoints = 30, BaseHitPoints = 30, Race = 6 };
        w.AddToArea(other, pc.Area!, new(32, 15, 0), 0, exact: true, enterEvent: false);
        void Fade() => fx.Apply(new Effect { Type = OpenWinter.Game.Combat.CombatK.EffectEthereal, SubType = k.Magical, SpellId = 104 }, k.Temporary, pc, 60);
        Assert.True(OpenWinter.Game.Combat.CombatVision.CanSee(w, pc, other));
        Assert.True(OpenWinter.Game.Combat.ForkEncase.Encase(w, pc, 5, 20, 60));
        Assert.True(OpenWinter.Game.Combat.ForkEncase.SetFlags(pc, 3));
        Assert.False(OpenWinter.Game.Combat.CombatVision.CanSee(w, pc, other));
        Assert.True(OpenWinter.Game.Combat.CombatVision.CanSee(w, other, pc));
        Fade();
        Assert.DoesNotContain(pc.Effects, e => e.SpellId == 104);
        OpenWinter.Game.Combat.ForkEncase.Free(w, pc);
        Assert.True(OpenWinter.Game.Combat.CombatVision.CanSee(w, pc, other));
        Fade();
        Assert.Contains(pc.Effects, e => e.SpellId == 104);
    }

    [DataFact]
    public void AFieldHoldsStillWhatIsThereAndLetsItBe()
    {
        var (w, pc) = Make();
        var k = EffectConstants.Of(w);
        var fx = w.System<EffectSystem>();
        var area = pc.Area!;
        void Ward(int spell, int subType) => fx.Apply(new Effect { Type = NwRules.EffectSpellResistanceIncrease, SubType = subType, SpellId = spell, Ints = { [0] = 10 + spell % 10 } }, k.Temporary, pc, 600);
        Ward(101, k.Magical);
        Ward(102, k["SUBTYPE_EXTRAORDINARY"]);
        var summon = new Effect { Type = k.SummonCreature, SubType = k.Magical, SpellId = 103, Strings = { [0] = "nw_s_badgerdire" }, Ints = { [0] = -1, [2] = -1 } };
        summon.Creator = pc.Id;
        fx.ApplyAtLocation(summon, k.Temporary, new Location(area.Id, new(32, 15, 0), 0), 600);
        Wait(w, 1);
        var pet = Assert.Single(w.AllObjects.OfType<Creature>(), c => c.Master == pc.Id);
        Assert.NotNull(pet.Area);
        Assert.Equal(12, CreatureRules.SpellResistance(w, pc));

        area.Locals.Ints[NullField.Local] = 3;
        area.Locals.Ints[NullField.SuppressLocal] = 1;
        Wait(w, 1);
        var held = Assert.Single(pc.Effects, e => e.SpellId == 101);
        Assert.Equal(EffectSystem.Suppressed, held.Type);
        Assert.Equal(12, CreatureRules.SpellResistance(w, pc));
        Assert.Null(pet.Area);
        // A save keeps what is held still.
        var saved = OpenWinter.Game.Persistence.NativeEffects.Write(w, held);
        var read = OpenWinter.Game.Persistence.NativeEffects.Read(w, saved, out float left)!;
        Assert.Equal((EffectSystem.Suppressed, NwRules.EffectSpellResistanceIncrease), (read.Type, read.SuppressedType));
        Assert.InRange(left, 590, 600);
        // 101 was the weaker of the two: take the other away to see it is off.
        fx.RemoveWhere(pc, e => e.SpellId == 102);
        Assert.Equal(0, CreatureRules.SpellResistance(w, pc));

        area.Locals.Ints.Remove(NullField.Local);
        Wait(w, 1);
        Assert.Equal(11, CreatureRules.SpellResistance(w, pc));
        Assert.Same(area, pet.Area);
    }

    [Fact]
    public void TheSupernaturalTableHasANameAHakCanHold()                                       // 接口 329
    {
        Assert.InRange(NullField.SupernaturalTable.Length, 1, 16);
    }

    static void Table(World w, string name, string text)
    {
        var source = new OpenWinter.Game.Persistence.MemorySource(name);
        source.Set(ResKey.Of(name, ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes("2DA V2.0\n\n" + text));
        w.Resources.AddFirst(source);
    }

    static Creature Field(World w, Creature near, float x)
    {
        var source = new Creature { RulesInitialised = true, CurrentHitPoints = 10, MaxHitPoints = 10, BaseHitPoints = 10, Race = 6 };
        w.AddToArea(source, near.Area!, new(x, 15, 0), 0, exact: true, enterEvent: false);
        source.Locals.Ints[NullField.SuppressLocal] = 1;
        NullField.Set(w, source, 3, 10);
        return source;
    }

    [DataFact]
    public void InAFieldThatHoldsThingsStillTheListedAbilitiesCannotBeUsed()                  // 接口 321
    {
        var (w, pc) = Make();
        Table(w, NullField.SupernaturalTable, "   Spell\n0 777\n");
        Assert.False(NullField.Barred(w, pc, 777));
        var field = Field(w, pc, 32);
        Assert.True(NullField.Barred(w, pc, 777));
        Assert.False(NullField.Barred(w, pc, 778));
        NullField.Set(w, field, 0, 0);
        Assert.False(NullField.Barred(w, pc, 777));
    }

    [DataFact]
    public void ADispelNoHigherThanTheEffectLeavesAHigherOnlyEffect()                          // request 577 item 5
    {
        var (w, pc) = Make();
        var k = EffectConstants.Of(w);
        var fx = w.System<EffectSystem>();
        var e = new Effect { Type = k["EFFECT_TYPE_ABILITY_INCREASE"], SubType = k.Magical, SpellId = 9, CasterLevel = 10, Tag = EffectSystem.DispelHigherTag };
        e.Ints[1] = 2;
        fx.Apply(e, k.Temporary, pc, 600);
        for (int i = 0; i < 40; i++) Assert.Equal(0, fx.DispelSpells(pc, 10, _ => true));
        int ended = 0;
        for (int i = 0; i < 200 && ended == 0; i++) ended = fx.DispelSpells(pc, 11, _ => true);
        Assert.Equal(1, ended);
    }

    [DataFact]
    public void AFieldHoldsAShapeStillAndItComesBackAsItWas()                                 // 接口 321
    {
        var (w, pc) = Make();
        var k = EffectConstants.Of(w);
        var fx = w.System<EffectSystem>();
        int own = pc.AppearanceType;
        var e = new Effect { Type = k["EFFECT_TYPE_POLYMORPH"], SubType = k.Magical, SpellId = 106, ScriptId = fx.NextId() };
        e.Ints[0] = 21;                                                                        // brown bear
        fx.Apply(e, k.Temporary, pc, 600);
        var form = Assert.IsType<PolymorphState>(pc.PolymorphForm);
        int shape = pc.AppearanceType;
        Assert.NotEqual(own, shape);
        int bonus = fx.PolymorphBonusLeft(pc);
        if (form.Bonus != null) form.Bonus.Ints[0] = Math.Max(1, bonus - 3);
        int left = fx.PolymorphBonusLeft(pc);

        var field = Field(w, pc, 32);
        Wait(w, 1);
        Assert.Null(pc.PolymorphForm);
        Assert.Equal(own, pc.AppearanceType);
        Assert.Equal(EffectSystem.Suppressed, Assert.Single(pc.Effects, x => x.SpellId == 106 && !x.Hidden).Type);

        w.EnableScripts();
        ForkCombatApiTests.Script(w, "t_resumed", "void main() { SetLocalInt(OBJECT_SELF, \"resumed\", 1); }");
        var reg = w.System<OpenWinter.Game.Nwnx.NwnxRegistry>();
        reg.Stack.Push(OpenWinter.Game.Nwnx.NwnxValue.String("t_resumed"));
        reg.Stack.Push(OpenWinter.Game.Nwnx.NwnxValue.String(EffectSystem.ShapeResumedEvent));
        Assert.True(reg.Call("Events", "SubscribeEvent"));
        NullField.Set(w, field, 0, 0);
        Wait(w, 1);
        Assert.NotNull(pc.PolymorphForm);
        Assert.Equal(shape, pc.AppearanceType);
        Assert.Equal(left, fx.PolymorphBonusLeft(pc));                                         // not a fresh set of bonus hit points
        Wait(w, 2);
        Assert.Equal(1, pc.Locals.Ints.GetValueOrDefault("resumed"));                           // request 564 item 15
        Assert.False(pc.Locals.Ints.ContainsKey(EffectSystem.HeldShapeHitPoints));
    }

    [DataFact]
    public void AnAreaOnTheGroundLeavesAloneWhoStandsInTheField()                             // 接口 321
    {
        var (w, pc) = Make();
        var k = EffectConstants.Of(w);
        var fx = w.System<EffectSystem>();
        var other = new Creature { RulesInitialised = true, CurrentHitPoints = 30, MaxHitPoints = 30, BaseHitPoints = 30, Race = 6 };
        w.AddToArea(other, pc.Area!, new(27, 15, 0), 0, exact: true, enterEvent: false);
        var fog = new Effect { Type = k.AreaOfEffect, SubType = k.Magical, SpellId = 107, Strings = { [0] = "", [1] = "", [2] = "" } };
        fog.Ints[0] = 0;                                                                       // AOE_PER_FOGACID, 5 m
        fx.ApplyAtLocation(fog, k.Temporary, new Location(pc.Area!.Id, new(29, 15, 0), 0), 600);
        Wait(w, 1);
        var aoe = Assert.Single(fx.AreasOfEffect, a => a.SpellId == 107);
        Assert.Contains(pc.Id, aoe.Inside);
        Assert.Contains(other.Id, aoe.Inside);

        var field = Field(w, pc, 32);                                                          // reaches pc (2 m), not the other (5 m)
        Wait(w, 1);
        Assert.DoesNotContain(pc.Id, aoe.Inside);
        Assert.Contains(other.Id, aoe.Inside);
        Assert.False(aoe.IsDestroyed);

        NullField.Set(w, field, 0, 0);
        Wait(w, 1);
        Assert.Contains(pc.Id, aoe.Inside);
    }

    [DataFact]
    public void AnItemsDispelDcRisesAndTheNamedSpellComesLast()                               // 接口 324
    {
        var (w, _) = Make();
        var sword = new Item { BaseItem = 1, StackSize = 1, ResRef = "is_sword", Tag = "is_sword" };
        w.Register(sword);
        sword.Properties.Add(new ItemProperty { Type = 6, CostTableValue = 1, SpellId = 100, CasterLevel = 5, CastId = 1 });
        sword.Properties.Add(new ItemProperty { Type = 6, CostTableValue = 1, SpellId = 200, CasterLevel = 3, CastId = 2 });
        Assert.Equal(new[] { 100, 200 }, ForkItemSpells.List(w, sword).Select(e => e.Spell));
        Assert.Equal(16, ForkItemSpells.DispelDC(sword, ForkItemSpells.List(w, sword)[0]));
        sword.Locals.Ints[EffectSystem.DispelDcLocal] = 5;
        sword.Locals.Ints[EffectSystem.DispelLastLocal] = 100;
        var list = ForkItemSpells.List(w, sword);
        Assert.Equal(new[] { 200, 100 }, list.Select(e => e.Spell));
        Assert.Equal(new[] { 19, 21 }, list.Select(e => ForkItemSpells.DispelDC(sword, e)));
        Assert.True(ForkItemSpells.Remove(w, sword, 0));                                     // the index follows the same order
        Assert.Equal(100, Assert.Single(ForkItemSpells.List(w, sword)).Spell);
    }
}
