using OpenWinter.Game;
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
        var mine = pc.Effects.Where(e => e.Tag == ForkInvocationsClass.EffectTag).ToList();
        var k = EffectConstants.Of(w);
        var dr = Assert.Single(mine, e => e.Type == k.DamageReduction);
        Assert.Equal(3, dr.Ints[0]);
        Assert.Equal("coldiron", dr.Strings[ForkReduction.BypassString]);
        var res = Assert.Single(mine, e => e.Type == k.DamageResistance);
        Assert.Equal((256, 5), (res.Ints[0], res.Ints[1]));
        Assert.Equal("UseMagicDevice", pc.Locals.Strings[ForkSkillIf.TakeTenLocal]);

        ForkInvocationsClass.Sync(w, pc);   // nothing changed: nothing redone
        Assert.Equal(2, pc.Effects.Count(e => e.Tag == ForkInvocationsClass.EffectTag));

        w.Module.Locals.Ints[ForkSystems.Variable(ForkInvocations.System)] = ForkSystems.Prc;
        ForkInvocationsClass.Sync(w, pc);
        Assert.DoesNotContain(pc.Effects, e => e.Tag == ForkInvocationsClass.EffectTag);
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
}
