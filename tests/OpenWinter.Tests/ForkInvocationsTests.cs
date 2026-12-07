using System.Numerics;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Spells;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using Xunit;
using Grade = OpenWinter.Game.Rules.ForkInvocations.Grade;
using Kind = OpenWinter.Game.Rules.ForkInvocations.Kind;

namespace OpenWinter.Tests;

/// <summary>The numbers of the engine's warlock invocations, checked against Complete Arcane table 1-1 and p.5–9 (with errata).</summary>
[Collection("Static rule toggles")]
public class ForkInvocationsTests
{
    [Theory]
    [InlineData(0, 0)] [InlineData(1, 1)] [InlineData(2, 1)] [InlineData(3, 2)] [InlineData(5, 3)] [InlineData(7, 4)]
    [InlineData(9, 5)] [InlineData(11, 6)] [InlineData(13, 6)] [InlineData(14, 7)] [InlineData(16, 7)] [InlineData(17, 8)]
    [InlineData(19, 8)] [InlineData(20, 9)] [InlineData(24, 9)]
    public void Blast_dice_follow_table_1_1(int level, int dice) => Assert.Equal(dice, ForkInvocations.BlastDice(level));

    [Fact]
    public void Blast_spell_level_is_first_or_the_highest_invocation_on_it()
    {
        Assert.Equal(1, ForkInvocations.BlastSpellLevel());
        Assert.Equal(2, ForkInvocations.BlastSpellLevel(essenceLevel: 2));
        Assert.Equal(4, ForkInvocations.BlastSpellLevel(4, 2));   // CAr's example: hellrime (4) eldritch spear (2)
        Assert.Equal(6, ForkInvocations.BlastSpellLevel(2, 6));
    }

    [Fact]
    public void Save_dc_is_ten_plus_level_plus_charisma()
    {
        Assert.Equal(15, ForkInvocations.SaveDc(2, 3));
        Assert.Equal(17, ForkInvocations.SaveDc(2, 3, abilityFocus: true));
    }

    [Theory]
    [InlineData(1, Grade.Least)] [InlineData(5, Grade.Least)] [InlineData(6, Grade.Lesser)] [InlineData(10, Grade.Lesser)]
    [InlineData(11, Grade.Greater)] [InlineData(15, Grade.Greater)] [InlineData(16, Grade.Dark)] [InlineData(20, Grade.Dark)]
    public void Grades_open_at_6_11_16(int level, Grade grade) => Assert.Equal(grade, ForkInvocations.MaxGrade(level));

    [Fact]
    public void Known_invocations_follow_table_1_1()
    {
        int[] expected = [1, 2, 2, 3, 3, 4, 4, 5, 5, 6, 7, 7, 8, 8, 9, 10, 10, 11, 11, 12];
        for (int level = 1; level <= 20; level++) Assert.Equal(expected[level - 1], ForkInvocations.KnownAt(level));
        Assert.Equal(0, ForkInvocations.KnownAt(0));
    }

    [Fact]
    public void Swaps_at_6_11_16_only()
    {
        Assert.Equal(Grade.Least, ForkInvocations.SwapAt(6));
        Assert.Equal(Grade.Lesser, ForkInvocations.SwapAt(11));
        Assert.Equal(Grade.Greater, ForkInvocations.SwapAt(16));
        Assert.Null(ForkInvocations.SwapAt(7));
    }

    [Fact]
    public void Class_features_grow_by_table_1_1()
    {
        Assert.Equal([0, 0, 1, 1, 1, 1, 2, 2, 2, 2, 3, 3, 3, 3, 4, 4, 4, 4, 5, 5],
            Enumerable.Range(1, 20).Select(ForkInvocations.ColdIronReduction).ToArray());
        Assert.Equal(0, ForkInvocations.FiendishResilience(7));
        Assert.Equal(1, ForkInvocations.FiendishResilience(8));
        Assert.Equal(2, ForkInvocations.FiendishResilience(13));
        Assert.Equal(5, ForkInvocations.FiendishResilience(18));
        Assert.Equal(0, ForkInvocations.EnergyResistance(9));
        Assert.Equal(5, ForkInvocations.EnergyResistance(10));
        Assert.Equal(10, ForkInvocations.EnergyResistance(20));
    }

    [Fact]
    public void A_blast_takes_one_essence_and_one_shape()
    {
        Assert.True(ForkInvocations.BlastAllows([]));
        Assert.True(ForkInvocations.BlastAllows([Kind.Essence, Kind.Shape]));
        Assert.False(ForkInvocations.BlastAllows([Kind.Essence, Kind.Essence]));
        Assert.False(ForkInvocations.BlastAllows([Kind.Shape, Kind.Shape]));
        Assert.False(ForkInvocations.BlastAllows([Kind.Other]));
    }

    [Fact]
    public void Light_armor_invokes_without_failure()
    {
        Assert.True(ForkInvocations.IgnoresSpellFailure(1, false));
        Assert.False(ForkInvocations.IgnoresSpellFailure(2, false));
        Assert.False(ForkInvocations.IgnoresSpellFailure(1, true));
    }
    [Fact]
    public void Class_features_follow_level_and_picks()
    {
        var none = ForkInvocationsClass.Of(2, _ => true);
        Assert.Equal(0, none.Reduction);
        Assert.Empty(none.Resist);
        Assert.False(none.DeceiveItem);

        var ninth = ForkInvocationsClass.Of(9, f => f is ForkInvocationsClass.ResistFire or ForkInvocationsClass.ResistCold);
        Assert.Equal(2, ninth.Reduction);
        Assert.Empty(ninth.Resist);   // energy resistance comes at 10th
        Assert.True(ninth.DeceiveItem);

        var tenth = ForkInvocationsClass.Of(10, f => f is ForkInvocationsClass.ResistFire or ForkInvocationsClass.ResistCold);
        Assert.Equal([(32, 5), (256, 5)], tenth.Resist);
        var twentieth = ForkInvocationsClass.Of(20, f => f == ForkInvocationsClass.ResistSonic);
        Assert.Equal(5, twentieth.Reduction);
        Assert.Equal([(2048, 10)], twentieth.Resist);
    }
    [Fact]
    public void Native_version_gives_cold_iron_reduction_resistances_and_take_ten_and_takes_them_back()
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Pact");
        var w = f.Server.World;
        var pc = session.Creature!;
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = ForkInvocationsClass.Warlock, Level = 11 });
        pc.Feats.Add(ForkInvocationsClass.ResistFire);
        CreatureRules.EnsureInit(w, pc);
        w.Module.Locals.Ints.Remove(Game.Skills.SkillSystem.ClassicRulesVariable);   // the tabletop rules
        w.Module.Locals.Ints[ForkSystems.Variable(ForkInvocations.System)] = ForkSystems.New;

        ForkInvocationsClass.Sync(w, pc);
        var mine = pc.Effects.Where(ForkInvocationsClass.Mine).ToList();
        var k = EffectConstants.Of(w);
        var dr = Assert.Single(mine, e => e.Type == k.DamageReduction);
        Assert.Equal(3, dr.Ints[0]);
        Assert.Equal("coldiron", dr.Strings[ForkReduction.BypassString]);
        Assert.Contains(ForkFeatStack.ClassSourceTag, dr.Tag);    // request 637: a heritage feat's reduction adds to it
        var res = Assert.Single(mine, e => e.Type == k.DamageResistance);
        Assert.Equal((256, 5), (res.Ints[0], res.Ints[1]));
        Assert.Equal("UseMagicDevice", pc.Locals.Strings[ForkSkillIf.TakeTenLocal]);

        ForkInvocationsClass.Sync(w, pc);   // nothing changed: nothing redone
        Assert.Equal(2, pc.Effects.Count(ForkInvocationsClass.Mine));

        w.Module.Locals.Ints[ForkSystems.Variable(ForkInvocations.System)] = ForkSystems.Prc;
        ForkInvocationsClass.Sync(w, pc);
        Assert.DoesNotContain(pc.Effects, ForkInvocationsClass.Mine);
        Assert.False(pc.Locals.Strings.ContainsKey(ForkSkillIf.TakeTenLocal));
    }
    [Fact]
    public void What_inv_warlock_also_gave_is_kept()
    {
        var hf = ForkInvocationsClass.Of(12, f => f == ForkInvocationsClass.ResistFire, hellfireLevel: 2);
        Assert.Contains((256, 15), hf.Resist);   // fire 5 + the hellfire warlock's 10
        var hfNoPick = ForkInvocationsClass.Of(12, _ => false, hellfireLevel: 2);
        Assert.Equal([(256, 10)], hfNoPick.Resist);
        Assert.Equal(6, ForkInvocationsClass.Of(21, f => f == ForkInvocationsClass.ParagonVisionary, wisdomModifier: 1).VisionarySkill);
        Assert.Equal(8, ForkInvocationsClass.Of(21, f => f == ForkInvocationsClass.ParagonVisionary, wisdomModifier: 4).VisionarySkill);

        var feats = ForkInvocationsClass.FeatsOf(1, [18058, 18125, 1], f => f == ForkInvocationsClass.Shadowmaster);
        Assert.Equal([23533, 23537, ForkInvocationsClass.ShadowmasterShades], feats);
        Assert.Empty(ForkInvocationsClass.FeatsOf(0, [18058], _ => false));
    }
    static readonly ForkInvocationsBlast.Part Hellrime = new("Hellrime_Blast", Kind.Essence, "Cold", "Fort", "DexPenalty", "4", 100, false, false, false, "", 0);
    static readonly ForkInvocationsBlast.Part Vitriolic = new("Vitriolic_Blast", Kind.Essence, "Acid", "", "AcidAfter", "2d6", -5, false, false, true, "", 0);
    static readonly ForkInvocationsBlast.Part Spear = new("Eldritch_Spear", Kind.Shape, "", "", "", "", 0, false, false, false, "Ray", 250);
    static readonly ForkInvocationsBlast.Part Chain = new("Eldritch_Chain", Kind.Shape, "", "", "", "", 0, false, false, false, "Chain", 30);
    static readonly ForkInvocationsBlast.Part Cone = new("Eldritch_Cone", Kind.Shape, "", "Reflex", "Half", "", 0, false, false, false, "Cone", 30);

    [Fact]
    public void A_blast_is_put_together_from_its_essence_and_shape()
    {
        // CAr's example: a 6th-level warlock's hellrime eldritch spear is a 4th-level effect
        var p = ForkInvocationsBlast.Build(6, 3, Hellrime, 4, Spear, 2)!;
        Assert.Equal((3, 4, 17, "Cold", "Fort", 250, "Ray"), (p.Dice, p.SpellLevel, p.Dc, p.Damage, p.EffectSave, p.Feet, p.Area));
        Assert.Equal("", p.DamageSave);

        var plain = ForkInvocationsBlast.Build(1, 0, null, 0, null, 0)!;
        Assert.Equal((1, 1, 11, "Ray", 60), (plain.Dice, plain.SpellLevel, plain.Dc, plain.Area, plain.Feet));

        var acidCone = ForkInvocationsBlast.Build(15, 4, Vitriolic, 6, Cone, 5)!;
        Assert.Equal(3, acidCone.EffectRounds);   // one round per five levels
        Assert.True(acidCone.IgnoreSR);
        Assert.Equal("Reflex", acidCone.DamageSave);

        Assert.Equal(4, ForkInvocationsBlast.Build(20, 0, null, 0, Chain, 4)!.ChainTargets);
        Assert.Null(ForkInvocationsBlast.Build(5, 0, Spear, 2, null, 0));   // a shape in the essence's place
    }
    static (World W, Creature Pc) NativeWarlock(int level)
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Pact");
        var w = f.Server.World;
        var pc = session.Creature!;
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = ForkInvocationsClass.Warlock, Level = level });
        pc.Equipment.Remove(EquipSlot.Chest);
        pc.Equipment.Remove(EquipSlot.LeftHand);
        CreatureRules.EnsureInit(w, pc);
        var source = new MemorySource("a13 invocations");
        source.Set(ResKey.Of(ForkInvocations.InvocationTable, ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(
            "2DA V2.0\r\n\r\n   Label Name Class Grade SpellLevel Kind Spell PrcSpell Book\r\n" +
            "0 Hellrime_Blast 16834400 112 2 4 1 18220 18103 CAr\r\n1 Eldritch_Cone 16834433 112 3 5 2 18245 18125 CAr\r\n2 Penetrating_Blast 16834449 112 3 6 1 18253 18134 DrM\r\n"));
        source.Set(ResKey.Of(ForkInvocationsBlast.Table, ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(
            "2DA V2.0\r\n\r\n   Label Kind Damage Save Effect Amount Rounds Living Mind IgnoreSR Area Feet Book\r\n" +
            "0 Hellrime_Blast 1 Cold Fort DexPenalty 4 100 0 0 0 **** **** CAr\r\n1 Eldritch_Cone 2 **** Reflex Half **** **** 0 0 0 Cone 30 CAr\r\n2 Penetrating_Blast 1 **** Will LowerSR 5 10 0 0 0 **** **** DrM\r\n"));
        w.Resources.AddFirst(source);
        w.Module.Locals.Ints.Remove(Game.Skills.SkillSystem.ClassicRulesVariable);
        w.Module.Locals.Ints[ForkSystems.Variable(ForkInvocations.System)] = ForkSystems.New;
        return (w, pc);
    }

    [DataFact]
    public void Native_blast_plan_takes_the_essence_and_shape_levels_and_the_epic_dice()
    {
        var (w, pc) = NativeWarlock(11);
        var plan = ForkInvocationsCast.PlanFor(w, pc, ForkInvocationsCast.Hellrime, ForkInvocationsCast.Cone)!;
        Assert.Equal(5, plan.SpellLevel);                     // the cone's level beats the essence's
        Assert.Equal(10 + 5 + CreatureRules.AbilityModifier(w, pc, NwRules.AbilityCha), plan.Dc);
        Assert.Equal(6, plan.Dice);
        Assert.Equal(("Cold", "Reflex", "Cone"), (plan.Damage, plan.DamageSave, plan.Area));
        Assert.Null(ForkInvocationsCast.PlanFor(w, pc, 18132, ForkInvocationsCast.BlastSpell));   // an essence the table hasn't
    }

    [DataFact]
    public void Native_cone_hurts_the_creature_in_it_and_odd_blasts_go_back_to_the_script()
    {
        var (w, pc) = NativeWarlock(11);
        var foe = w.Creatures.FromTemplate(new GffStruct());
        w.Register(foe);
        foe.MaxHitPoints = foe.CurrentHitPoints = 500;
        foe.Size = pc.Size;
        w.AddToArea(foe, pc.Area!, pc.Position + new Vector3(2, 0, 0), 0, exact: true);
        w.System<CombatSystem>().Dice = new ScriptedDice(1, 6, 6, 6, 6, 6, 6);
        var info = new SpellCastInfo { SpellId = ForkInvocationsCast.Cone, CasterLevel = 11, TargetLocation = new Location(pc.Area!.Id, foe.Position, 0) };

        Assert.True(ForkNativeSpells.Handle(w, pc, info, 0));
        Assert.Contains(foe.CurrentHitPoints, new[] { 500 - 36, 500 - 18 });   // 6d6 of sixes, halved on a Reflex save

        pc.Locals.Ints[PrcKnownControls.Essence2] = ForkInvocationsCast.Hellrime;   // a second essence: only PRC8's script does it
        Assert.False(ForkNativeSpells.Handle(w, pc, info, 0));
        pc.Locals.Ints.Remove(PrcKnownControls.Essence2);
        pc.Locals.Ints[PrcKnownControls.Essence1] = 18151;                         // repelling blast: not done natively yet
        Assert.False(ForkNativeSpells.Handle(w, pc, info, 0));
    }
    [DataFact]
    public void Penetrating_blast_puts_back_the_penetration_bonus_when_there_is_no_resistance_to_roll()
    {
        var (w, pc) = NativeWarlock(11);
        var foe = w.Creatures.FromTemplate(new GffStruct());
        w.Register(foe);
        foe.MaxHitPoints = foe.CurrentHitPoints = 500;
        w.AddToArea(foe, pc.Area!, pc.Position + new Vector3(2, 0, 0), 0, exact: true);
        const string local = ForkOnceBonus.NextPrefix + "SPELLRESISTANCE";
        pc.Locals.Ints[PrcKnownControls.Essence1] = ForkInvocationsCast.Penetrating;
        pc.Locals.Ints[local] = 3;                                  // someone else's bonus, armed before
        var info = new SpellCastInfo { SpellId = ForkInvocationsCast.BlastSpell, CasterLevel = 11, Target = foe.Id, TargetLocation = new Location(pc.Area!.Id, foe.Position, 0) };
        Assert.True(ForkNativeSpells.Handle(w, pc, info, 0));
        Assert.Equal(3, pc.Locals.Ints[local]);                    // the foe has no spell resistance: nothing spent, the +4 taken back
    }
    [DataFact]
    public void Maximized_blast_deals_every_die_at_six()
    {
        var (w, pc) = NativeWarlock(11);
        var foe = w.Creatures.FromTemplate(new GffStruct());
        w.Register(foe);
        foe.MaxHitPoints = foe.CurrentHitPoints = 500;
        foe.Size = pc.Size;
        w.AddToArea(foe, pc.Area!, pc.Position + new Vector3(2, 0, 0), 0, exact: true);
        w.System<CombatSystem>().Dice = new ScriptedDice(1, 1, 1, 1, 1, 1, 1);
        var info = new SpellCastInfo { SpellId = ForkInvocationsCast.Cone, CasterLevel = 11, TargetLocation = new Location(pc.Area!.Id, foe.Position, 0) };
        Assert.True(ForkNativeSpells.Handle(w, pc, info, NwRules.MetaMaximize));
        Assert.Contains(foe.CurrentHitPoints, new[] { 500 - 36, 500 - 18 });   // ones rolled, sixes dealt (halved on a save)
    }

    [DataFact]
    public void Blast_card_lists_the_metamagic_feats_with_their_uses_and_level_cut()
    {
        var (w, pc) = NativeWarlock(11);
        var source = new MemorySource("a13 slameta");
        source.Set(ResKey.Of(ForkSlaMeta.Table, ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(
            "2DA V2.0\r\n\r\n   Feat Meta PerDay LevelCut\r\n0 29341 Empower 3 2\r\n1 29343 Quicken 3 4\r\n"));
        w.Resources.AddFirst(source);
        pc.Feats.Add(PrcKnownControls.BlastFeat);
        pc.Feats.Add(29341);
        string Meta() => System.Text.Json.JsonSerializer.Serialize(
            System.Text.Json.JsonSerializer.SerializeToElement(PrcKnownControls.State(w, pc, ForkInvocationsClass.Warlock)).GetProperty("blast").GetProperty("meta"));

        Assert.Contains("\"feat\":29341", Meta());              // only the feat the warlock has
        Assert.DoesNotContain("29343", Meta());
        Assert.Contains("\"left\":3", Meta());
        Assert.Contains("\"ok\":true", Meta());                // the plain blast (1st) is under 11/2-2
        pc.Locals.Ints[PrcKnownControls.Essence1] = ForkInvocationsCast.Hellrime;
        Assert.Contains("\"ok\":false", Meta());               // hellrime blast is a 4th-level one
        Assert.True(ForkSlaMeta.Choose(w, pc, 29341, 3));         // chosen for another ability: not on the blast card
        Assert.Equal("[]", Meta());
    }

    [DataFact]
    public void A_feat_taken_twice_has_two_slots_with_their_own_ability_and_uses()
    {
        var (w, pc) = NativeWarlock(11);
        var source = new MemorySource("slameta slots");
        source.Set(ResKey.Of(ForkSlaMeta.Table, ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(
            "2DA V2.0\r\n\r\n   Feat Meta PerDay LevelCut\r\n0 29341 Empower 3 2\r\n"));
        w.Resources.AddFirst(source);
        pc.Feats.Add(29341);
        pc.Locals.Ints[ForkSlaMeta.ChoiceLocal + 29341] = 4;          // as saved before there were slots
        Assert.Equal(1, ForkSlaMeta.Slots(w, pc, 29341));
        Assert.Equal(3, ForkSlaMeta.Chosen(pc, 29341));
        var history = pc.Template.GetList("LvlStatList");
        if (!pc.Template.Has("LvlStatList")) pc.Template.SetList("LvlStatList", history);
        for (int i = 0; i < 2; i++)
        {
            var level = new GffStruct();
            level.SetList("FeatList", [new GffStruct().SetWord("Feat", 29341)]);
            history.Add(level);
        }
        Assert.Equal(2, ForkSlaMeta.Slots(w, pc, 29341));
        Assert.False(ForkSlaMeta.Choose(w, pc, 29341, 3, slot: 2));     // each time another ability
        Assert.True(ForkSlaMeta.Choose(w, pc, 29341, 7));
        Assert.Equal(3, ForkSlaMeta.Chosen(pc, 29341, 1));
        Assert.Equal(7, ForkSlaMeta.Chosen(pc, 29341, 2));
        Assert.False(ForkSlaMeta.Choose(w, pc, 29341, 9, slot: 3));
        Assert.True(ForkSlaMeta.Cast(w, pc, 29341, null, pc.Location, 11, 1, slot: 2));
        Assert.Equal(2, ForkSlaMeta.Left(w, pc, 29341, 2));
        Assert.Equal(3, ForkSlaMeta.Left(w, pc, 29341));
    }

    [DataFact]
    public void A_warlock_has_a_spell_like_ability_at_its_invoker_level()
    {
        var (w, pc) = NativeWarlock(11);
        Assert.Equal(11, ForkSpellLikeAbility.HighestLevel(w, pc));
        pc.Classes.Clear();
        pc.SpellAbilities.Clear();
        pc.Classes.Add(new CreatureClass { Class = NwRules.ClassSorcerer, Level = 6 });
        Assert.Equal(0, ForkSpellLikeAbility.HighestLevel(w, pc));      // spells are no spell-like abilities
        pc.SpellAbilities.Add(new SpellAbility { Spell = 1, CasterLevel = 8 });
        Assert.Equal(8, ForkSpellLikeAbility.HighestLevel(w, pc));
    }

    [DataFact]
    public void Fey_power_raises_the_blast_dc_by_one()
    {
        var (w, pc) = NativeWarlock(11);
        int dc = ForkInvocationsCast.PlanFor(w, pc, 0, ForkInvocationsCast.BlastSpell)!.Dc;
        Assert.Equal(0, ForkInvocationsCast.PowerBonus(w, pc));
        pc.Feats.Add(ForkInvocationsCast.FeyPower);
        Assert.Equal(1, ForkInvocationsCast.PowerBonus(w, pc));
        Assert.Equal(dc + 1, ForkInvocationsCast.PlanFor(w, pc, 0, ForkInvocationsCast.BlastSpell)!.Dc);
    }

    static Creature Listener(World w, Creature pc, float metres, int level = 1)
    {
        var foe = w.Creatures.FromTemplate(new GffStruct());
        w.Register(foe);
        foe.MaxHitPoints = foe.CurrentHitPoints = 50;
        foe.Classes.Add(new CreatureClass { Class = 0, Level = level });
        w.AddToArea(foe, pc.Area!, pc.Position + new Vector3(metres, 0, 0), 0, exact: true);
        return foe;
    }

    [DataFact]
    public void Drain_incarnum_takes_wisdom_from_a_creature_without_essentia()
    {
        var (w, pc) = NativeWarlock(11);
        var foe = Listener(w, pc, 3);
        w.System<CombatSystem>().Dice = new ScriptedDice(1, 1, 1, 1);   // the Fortitude save fails
        var info = new SpellCastInfo { SpellId = ForkInvocationsSpells.DrainIncarnum, CasterLevel = 11, Target = foe.Id, TargetLocation = foe.Location };
        Assert.True(ForkNativeSpells.Handle(w, pc, info, 0));
        Assert.Contains(foe.Effects, e => e.SpellId == ForkInvocationsSpells.DrainIncarnum && e.Ints[0] == NwRules.AbilityWis && e.Ints[1] == 1);
        Assert.Equal(10 + 2 + CreatureRules.AbilityModifier(w, pc, NwRules.AbilityCha), ForkInvocationsSpells.Dc(w, pc, ForkInvocationsSpells.DrainIncarnum, 2));
    }

    [DataFact]
    public void Enthralling_voice_fascinates_low_hd_listeners_under_concentration_and_warms_them()
    {
        var (w, pc) = NativeWarlock(11);
        var near = Listener(w, pc, 3);
        var strong = Listener(w, pc, 4, level: 12);                    // more HD than the invoker level
        var far = Listener(w, pc, 15);                                 // beyond 40 ft.
        w.System<CombatSystem>().Dice = new ScriptedDice(1, 1, 1, 1, 1, 1);
        var info = new SpellCastInfo { SpellId = ForkInvocationsSpells.EnthrallingVoice, CasterLevel = 11, TargetLocation = pc.Location };
        Assert.True(ForkNativeSpells.Handle(w, pc, info, 0));
        Assert.True(ForkConditions.Has(near, ForkConditions.Fascinated));
        Assert.False(ForkConditions.Has(strong, ForkConditions.Fascinated));
        Assert.False(ForkConditions.Has(far, ForkConditions.Fascinated));
        Assert.Equal(ForkInvocationsSpells.VoiceTag, ForkConcentration.Current(pc)?.Tag);
        Assert.True(w.Factions.Reputation(near, pc) >= 50);
        Assert.Equal((int)pc.Id, near.Locals.Ints[ForkInvocationsSpells.VoiceWarmLocal]);

        w.Module.Locals.Ints[Game.Skills.SkillSystem.ClassicRulesVariable] = 1;   // classic rules: nothing happens
        var other = Listener(w, pc, 2);
        ForkNativeSpells.Handle(w, pc, info, 0);
        Assert.False(ForkConditions.Has(other, ForkConditions.Fascinated));
    }

    [DataFact]
    public void Native_invocations_take_over_prc8_learning_and_imbue_conversations()
    {
        var (w, pc) = NativeWarlock(11);
        pc.Locals.Strings[PrcRites.ScriptLocal] = ForkInvocationsConvs.Imbue;
        Assert.True(ForkPrcConvs.Take(w, pc, PrcRites.Base));                        // the new version: no conversation
        Assert.False(pc.Locals.Strings.ContainsKey(PrcRites.ScriptLocal));
        w.Module.Locals.Ints[ForkSystems.Variable(ForkInvocations.System)] = ForkSystems.Prc;
        pc.Locals.Strings[PrcRites.ScriptLocal] = ForkInvocationsConvs.Learn;
        Assert.False(ForkPrcConvs.Take(w, pc, PrcRites.Base));                       // PRC8's: its conversation opens
    }

    [DataFact]
    public void Native_invocations_leave_imbue_item_to_the_crafting_window()
    {
        var (w, pc) = NativeWarlock(12);
        pc.Feats.Add(PrcKnownControls.BlastFeat);
        pc.Feats.Add(PrcKnownControls.ImbueFeat);
        string Switches() => System.Text.Json.JsonSerializer.Serialize(
            System.Text.Json.JsonSerializer.SerializeToElement(PrcKnownControls.State(w, pc, ForkInvocationsClass.Warlock)).GetProperty("switches"));
        Assert.DoesNotContain($"\"feat\":{PrcKnownControls.ImbueFeat}", Switches());
        w.Module.Locals.Ints[ForkSystems.Variable(ForkInvocations.System)] = ForkSystems.Prc;         // PRC8's invocations: its switch is back
        Assert.Contains($"\"feat\":{PrcKnownControls.ImbueFeat}", Switches());
    }
}
