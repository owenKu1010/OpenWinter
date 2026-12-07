using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using Xunit;
using Error = OpenWinter.Game.Rules.ForkMartial.Error;

namespace OpenWinter.Tests;

/// <summary>A15: the native martial choices (system MARTIAL) by Tome of Battle.</summary>
[Collection("Static rule toggles")]
public class ForkMartialTests
{
    [Fact]
    public void The_native_version_is_the_default() => Assert.True(ForkSystems.BuiltIn.Single(s => s.Code == ForkMartial.System).DefaultNew);

    [Theory]
    [InlineData(0, 0)] [InlineData(1, 1)] [InlineData(2, 1)] [InlineData(3, 2)] [InlineData(5, 3)] [InlineData(7, 4)] [InlineData(9, 5)] [InlineData(10, 5)]
    public void Eternal_training_uses_grow_at_3_5_7_9(int level, int uses) => Assert.Equal(uses, ForkMartial.EternalUsesPerDay(level));

    [Fact]
    public void A_lent_maneuver_is_readied_on_top_and_taken_out_of_both_lists()
    {
        var c = new Creature();
        c.Locals.Ints["ManeuverReadied236"] = 1; c.Locals.Ints["ManeuverReadied2361"] = 100;
        c.Locals.Ints["ManeuverExpended236"] = 1; c.Locals.Ints["ManeuverExpended2361"] = 200;
        PrcManeuvers.AddReadied(c, 236, 200);
        PrcManeuvers.AddReadied(c, 236, 200);   // once
        Assert.Equal(2, c.Locals.Ints["ManeuverReadied236"]);
        Assert.Equal(200, c.Locals.Ints["ManeuverReadied2362"]);
        PrcManeuvers.RemoveReadied(c, 236, 200);
        Assert.Equal(1, c.Locals.Ints["ManeuverReadied236"]);
        Assert.Equal(100, c.Locals.Ints["ManeuverReadied2361"]);
        Assert.Equal(0, c.Locals.Ints["ManeuverExpended236"]);
    }

    static (ModuleTransitionTests.Fixture F, World W, Creature Pc) Join(bool on = true)
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Blade");
        var w = f.Server.World;
        var pc = session.Creature!;
        pc.Classes.Clear();
        CreatureRules.EnsureInit(w, pc);
        w.Module.Locals.Ints.Remove(Game.Skills.SkillSystem.ClassicRulesVariable);   // the tabletop rules
        w.Module.Locals.Ints[ForkSystems.Variable(ForkMartial.System)] = on ? ForkSystems.New : ForkSystems.Prc;
        return (f, w, pc);
    }

    [DataFact]
    public void Nothing_is_done_while_prcs_version_is_played()
    {
        var (f, w, pc) = Join(on: false);
        using var _ = f;
        pc.Feats.AddRange([ForkMartial.FeatSuddenRecovery, ForkMartial.FeatPsychicRenewal, ForkMartial.FeatWeaponAptitude]);
        Assert.False(ForkMartial.On(w));
        Assert.Equal(Error.Off, ForkMartial.SuddenRecovery(w, pc, 236, 1));
        Assert.Equal(Error.Off, ForkMartial.PsychicRenewal(w, pc, 236, 1));
        Assert.Equal(Error.Off, ForkMartial.WeaponAptitude(w, pc, 1, 2));
        Assert.Equal(Error.Off, ForkMartial.EternalRace(w, pc, 1));
        Assert.Equal(Error.Off, ForkMartial.JadePhoenix(w, pc, ForkMartial.JpmAbility.Wrath, 10, 1));
        Assert.False(Game.Players.ForkMartialPanel.Entered(w, pc, ForkMartial.FeatSuddenRecovery));
    }

    [DataFact]
    public void A_warblades_level_less_two_counts_as_fighter_levels_while_the_native_version_is_played()
    {
        var (f, w, pc) = Join();
        using var _ = f;
        pc.Classes.Add(new CreatureClass { Class = ForkMartial.ClassFighter, Level = 2 });
        pc.Classes.Add(new CreatureClass { Class = ForkMartial.ClassWarblade, Level = 4 });
        Assert.Equal(2, ForkMartial.FighterLevelsFor(w, pc, ForkMartial.ClassFighter));   // fighter 2 + warblade 4 qualifies for Weapon Specialization
        Assert.Equal(0, ForkMartial.FighterLevelsFor(w, pc, ForkMartial.ClassWarblade));
        w.Module.Locals.Ints[ForkSystems.Variable(ForkMartial.System)] = ForkSystems.Prc;
        Assert.Equal(0, ForkMartial.FighterLevelsFor(w, pc, ForkMartial.ClassFighter));
    }

    [DataFact]
    public void Weapon_aptitude_moves_one_weapons_feats_and_the_level_history_once_between_rests()
    {
        var (f, w, pc) = Join();
        using var _ = f;
        var items = w.Resources.TwoDA("baseitems");
        int Col(int row, string column) => items.GetInt(row, column, -1);
        const int longsword = 1, greatsword = 13;
        int focus = Col(longsword, "WeaponFocusFeat"), spec = Col(longsword, "WeaponSpecializationFeat");
        int newFocus = Col(greatsword, "WeaponFocusFeat"), newSpec = Col(greatsword, "WeaponSpecializationFeat");
        pc.Classes.Add(new CreatureClass { Class = ForkMartial.ClassWarblade, Level = 6 });
        pc.Feats.AddRange([ForkMartial.FeatWeaponAptitude, focus, spec, 45, 46]);   // martial and simple weapon proficiency
        var level = new Aurora.Formats.GffStruct();
        level.SetList("FeatList", [new Aurora.Formats.GffStruct().SetWord("Feat", (ushort)focus)]);
        pc.Template.SetList("LvlStatList", [level]);

        Assert.Equal(Error.NotCarried, ForkMartial.WeaponAptitude(w, pc, longsword, greatsword));
        var sword = new Item { BaseItem = greatsword, StackSize = 1, ResRef = "apt_sword", Tag = "apt_sword" };
        w.Register(sword);
        pc.Equipment[EquipSlot.RightHand] = sword;
        sword.Possessor = pc.Id;

        Assert.Equal(Error.None, ForkMartial.WeaponAptitude(w, pc, longsword, greatsword));
        Assert.Contains(newFocus, pc.Feats);
        Assert.Contains(newSpec, pc.Feats);
        Assert.DoesNotContain(focus, pc.Feats);
        Assert.DoesNotContain(spec, pc.Feats);
        Assert.Equal(newFocus, (int)pc.Template.GetList("LvlStatList")[0].GetList("FeatList")[0].GetInt("Feat"));
        Assert.Equal(Error.Used, ForkMartial.WeaponAptitude(w, pc, greatsword, longsword));
        pc.Locals.Ints.Remove(ForkMartial.AptitudeUsed);   // a rest
        Assert.Equal(Error.Weapon, ForkMartial.WeaponAptitude(w, pc, longsword, greatsword));   // nothing left on the longsword
    }

    [DataFact]
    public void Eternal_training_gives_the_intelligence_insight_against_one_race_once_an_encounter()
    {
        var (f, w, pc) = Join();
        using var _ = f;
        pc.Classes.Add(new CreatureClass { Class = ForkMartial.ClassWarblade, Level = 5 });
        pc.Classes.Add(new CreatureClass { Class = ForkMartial.ClassEternalBlade, Level = 3 });
        pc.Feats.Add(ForkMartial.FeatEternalTraining);
        pc.Abilities[NwRules.AbilityInt] = 16;
        CreatureRules.EnsureInit(w, pc);
        Assert.Equal(2, ForkMartial.EternalUsesLeft(w, pc));
        Assert.Equal(Error.None, ForkMartial.EternalRace(w, pc, 12));   // orcs
        var hit = Assert.Single(pc.Effects, e => e.Tag == ForkMartial.EternalRaceTag && e.Type == CombatK.EffectAttackIncrease);
        Assert.Equal((CreatureRules.AbilityModifier(w, pc, NwRules.AbilityInt), 12), (hit.Ints[0], hit.VersusRace));
        Assert.Equal(Error.Encounter, ForkMartial.EternalRace(w, pc, 12));
        ManeuverRecovery.RecoverPrestigeAbilities(w, pc);   // the next encounter
        Assert.DoesNotContain(pc.Effects, e => e.Tag == ForkMartial.EternalRaceTag);
        Assert.Equal(1, ForkMartial.EternalUsesLeft(w, pc));
        Assert.Equal(Error.Race, ForkMartial.EternalRace(w, pc, 9999));
    }

    [DataFact]
    public void Arcane_wrath_spends_a_sorcerer_slot_for_plus_four_on_the_next_attack()
    {
        var (f, w, pc) = Join();
        using var _ = f;
        const int sorcerer = 9;
        pc.Classes.Add(new CreatureClass { Class = sorcerer, Level = 6 });
        pc.Classes.Add(new CreatureClass { Class = ForkMartial.ClassJadePhoenixMage, Level = 1 });
        pc.Abilities[NwRules.AbilityCha] = 16;
        CreatureRules.EnsureInit(w, pc);
        int ci = pc.Classes.FindIndex(x => x.Class == sorcerer);
        int before = CreatureRules.SlotsLeft(w, pc, ci, 2);
        Assert.True(before > 0);
        Assert.Equal(Error.Slot, ForkMartial.JadePhoenix(w, pc, ForkMartial.JpmAbility.Wrath, sorcerer, 9));
        Assert.Equal(Error.NoFeat, ForkMartial.JadePhoenix(w, pc, ForkMartial.JpmAbility.Mystic, sorcerer, 2));   // 2nd level
        Assert.Equal(Error.None, ForkMartial.JadePhoenix(w, pc, ForkMartial.JpmAbility.Wrath, sorcerer, 2));
        Assert.Equal(before - 1, CreatureRules.SlotsLeft(w, pc, ci, 2));
        var e = Assert.Single(pc.Effects, x => x.Tag == ForkMartial.WrathTag);
        Assert.Equal(4, e.Ints[0]);
        Assert.Equal(2, pc.Locals.Ints[ForkMartial.WrathLocal]);
        Assert.Equal(Error.NoFeat, ForkMartial.JadePhoenix(w, pc, ForkMartial.JpmAbility.Firebird, sorcerer, 1));   // 6th level
    }
}
