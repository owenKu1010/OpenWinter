using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Skills;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>The Elemental Savant: its energy, resistance and immunity, the immunities by level, Energy Focus and Energy Penetration.</summary>
public class SavantTests
{
    const int Arcane = 4, Divine = 5, FireSpell = 0, PlainSpell = 1;

    static (ModuleTransitionTests.Fixture F, Creature Pc, World W) Setup(int feat, int arcane, int divine = 0)
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Savant");
        var w = f.Server.World;
        var pc = session.Creature!;
        var source = new MemorySource("fork savant");
        void Table(string name, string text) => source.Set(ResKey.Of(name, ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(text.Replace("\n", "\r\n")));
        Table("fork_classfeat", $"2DA V2.0\n\n   Feat Class\n0 {feat} {Arcane}\n1 {feat} {Divine}\n");
        Table("prc_spells", "2DA V2.0\n\n   Label Descriptor\n0 Fire 0x400\n1 Plain 0x0\n");
        w.Resources.AddFirst(source);
        pc.Classes.Clear();
        if (arcane > 0) pc.Classes.Add(new CreatureClass { Class = Arcane, Level = arcane });
        if (divine > 0) pc.Classes.Add(new CreatureClass { Class = Divine, Level = divine });
        pc.Feats.Add(feat);
        return (f, pc, w);
    }

    static void Classic(World w, bool on) => w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = on ? 1 : 0;

    [DataFact]
    public void TheSpecialtyFeatNamesTheEnergyAndBothClassesCount()
    {
        var (f, pc, w) = Setup(SavantRules.FeatCold, 3, 2); using var _ = f;
        Assert.Equal((CombatK.DamageCold, CombatK.DamageFire, 5), SavantRules.Of(w, pc));
        Assert.Equal(CombatK.DamageCold, SavantRules.SpellEnergy(w, pc));
        pc.Feats.Remove(SavantRules.FeatCold);
        Assert.Equal(0, SavantRules.SpellEnergy(w, pc));
    }

    [DataFact]
    public void ResistanceGrowsAndLevelTenIsImmune()
    {
        var (f, pc, w) = Setup(SavantRules.FeatFire, 1); using var _ = f;
        Classic(w, false);
        Assert.Equal(5, SavantRules.Resistance(w, pc, CombatK.DamageFire));
        Assert.Equal(0, SavantRules.Resistance(w, pc, CombatK.DamageCold));
        Assert.Equal(5, ItemPropertyRules.ItemDamageResistance(w, pc, CombatK.DamageFire));
        pc.Classes[0].Level = 4;
        Assert.Equal(10, SavantRules.Resistance(w, pc, CombatK.DamageFire));
        pc.Classes[0].Level = 7;
        Assert.Equal(20, SavantRules.Resistance(w, pc, CombatK.DamageFire));
        Classic(w, true);
        Assert.Equal(15, SavantRules.Resistance(w, pc, CombatK.DamageFire));
        Assert.Equal(0, SavantRules.ImmunityPercent(w, pc, CombatK.DamageFire));

        pc.Classes[0].Level = 10;
        Assert.Equal(100, SavantRules.ImmunityPercent(w, pc, CombatK.DamageFire));
        Assert.Equal(-100, SavantRules.ImmunityPercent(w, pc, CombatK.DamageCold));       // classic: double from the opposite energy
        Classic(w, false);
        Assert.Equal(-50, SavantRules.ImmunityPercent(w, pc, CombatK.DamageCold));        // a fire elemental's vulnerability to cold
        Assert.Equal(0, SavantRules.ImmunityPercent(w, pc, CombatK.DamageAcid));
        Assert.Equal(100, ItemPropertyRules.ItemDamageImmunity(w, pc, CombatK.DamageFire));
    }

    [DataFact]
    public void OnlyAFireSavantIsVulnerableUnderTabletopRules()
    {
        var (f, pc, w) = Setup(SavantRules.FeatAcid, 10); using var _ = f;
        Classic(w, false);
        Assert.Equal(100, SavantRules.ImmunityPercent(w, pc, CombatK.DamageAcid));
        Assert.Equal(0, SavantRules.ImmunityPercent(w, pc, CombatK.DamageElectrical));
        Classic(w, true);
        Assert.Equal(-100, SavantRules.ImmunityPercent(w, pc, CombatK.DamageElectrical));
    }

    [DataFact]
    public void ImmunitiesComeByLevel()
    {
        var (f, pc, w) = Setup(SavantRules.FeatElectricity, 1); using var _ = f;
        const int stun = 12;
        Classic(w, false);
        Assert.False(SavantRules.Immune(w, pc, NwRules.ImmunitySleep));
        pc.Classes[0].Level = 2;
        Assert.True(CreatureRules.IsImmune(w, pc, NwRules.ImmunitySleep));
        Assert.False(SavantRules.Immune(w, pc, NwRules.ImmunityParalysis));
        pc.Classes[0].Level = 9;
        Assert.True(SavantRules.Immune(w, pc, NwRules.ImmunityParalysis));
        Assert.True(SavantRules.Immune(w, pc, NwRules.ImmunityPoison));
        Assert.False(SavantRules.Immune(w, pc, stun));
        Assert.False(SavantRules.Immune(w, pc, NwRules.ImmunityCriticalHit));
        pc.Classes[0].Level = 10;
        Assert.True(SavantRules.Immune(w, pc, stun));
        Assert.True(SavantRules.Immune(w, pc, NwRules.ImmunityCriticalHit));
        Assert.True(SavantRules.Immune(w, pc, NwRules.ImmunitySneakAttack));
        Assert.False(SavantRules.Immune(w, pc, NwRules.ImmunityFear));

        Classic(w, true);
        pc.Classes[0].Level = 1;
        Assert.True(SavantRules.Immune(w, pc, NwRules.ImmunitySleep));
        pc.Classes[0].Level = 4;
        Assert.True(SavantRules.Immune(w, pc, NwRules.ImmunityParalysis));
        Assert.False(SavantRules.Immune(w, pc, stun));
        pc.Classes[0].Level = 7;
        Assert.True(SavantRules.Immune(w, pc, stun));
        Assert.False(SavantRules.Immune(w, pc, NwRules.ImmunityPoison));
    }

    [DataFact]
    public void FocusAndPenetrationCountForEnergySpellsOnly()
    {
        var (f, pc, w) = Setup(SavantRules.FeatAcid, 3); using var _ = f;
        Classic(w, false);
        Assert.Equal(0, SavantRules.SaveDcBonus(w, pc, FireSpell));
        Assert.Equal(2, SavantRules.Penetration(w, pc, FireSpell));                       // a fire spell is an acid spell in this savant's hands
        Assert.Equal(0, SavantRules.Penetration(w, pc, PlainSpell));
        pc.Classes[0].Level = 5;
        Assert.Equal(1, SavantRules.SaveDcBonus(w, pc, FireSpell));
        Assert.Equal(0, SavantRules.SaveDcBonus(w, pc, PlainSpell));
        pc.Classes[0].Level = 8;
        Assert.Equal(4, SavantRules.Penetration(w, pc, FireSpell));
        pc.Classes[0].Level = 10;
        Assert.Equal(2, SavantRules.SaveDcBonus(w, pc, FireSpell));

        Classic(w, true);
        Assert.Equal(3, SavantRules.SaveDcBonus(w, pc, FireSpell));
        Assert.Equal(3, SavantRules.Penetration(w, pc, FireSpell));
        pc.Classes[0].Level = 2;
        Assert.Equal(1, SavantRules.SaveDcBonus(w, pc, FireSpell));
        Assert.Equal(0, SavantRules.Penetration(w, pc, FireSpell));
    }

    [DataFact]
    public void LevelTenMovesAsItsElementalUnderTabletopRules()
    {
        (int Feat, string Local, int Value)[] forms =
        [
            (SavantRules.FeatElectricity, ForkFlight.SpeedLocal, 100), (SavantRules.FeatCold, "OW_SWIM", 90),
            (SavantRules.FeatFire, "OW_SPEED", 50), (SavantRules.FeatAcid, CreatureRules.BurrowSpeedLocal, 20),
        ];
        foreach (var (feat, local, value) in forms)
        {
            var (f, pc, w) = Setup(feat, 9); using var _ = f;
            Classic(w, false);
            SavantForm.Refresh(w, pc);
            Assert.Equal(0, pc.Locals.Ints.GetValueOrDefault(local));
            pc.Classes[0].Level = 10;
            SavantForm.Refresh(w, pc);
            Assert.True(SavantForm.Shaped(pc));
            Assert.Equal(value, pc.Locals.Ints.GetValueOrDefault(local));
            Assert.Equal(1, pc.Locals.Ints.GetValueOrDefault("OW_WATERBREATH"));
            Assert.Equal(feat == SavantRules.FeatAcid, SavantForm.Glides(pc));
            Assert.Equal(feat == SavantRules.FeatAcid, SavantForm.Pushes(w, pc));
            Classic(w, true);                                                              // and it goes with the rules
            SavantForm.Refresh(w, pc);
            Assert.False(SavantForm.Shaped(pc));
            Assert.Equal(0, pc.Locals.Ints.GetValueOrDefault(local));
            Assert.Equal(0, pc.Locals.Ints.GetValueOrDefault("OW_WATERBREATH"));
        }
    }

    [DataFact]
    public void AFasterMoverKeepsWhatItHad()
    {
        var (f, pc, w) = Setup(SavantRules.FeatCold, 10); using var _ = f;
        Classic(w, false);
        pc.Locals.Ints["OW_SWIM"] = 30;
        SavantForm.Refresh(w, pc);
        Assert.Equal(90, pc.Locals.Ints["OW_SWIM"]);
        Classic(w, true);
        SavantForm.Refresh(w, pc);
        Assert.Equal(30, pc.Locals.Ints["OW_SWIM"]);
        Classic(w, false);
        pc.Locals.Ints["OW_SWIM"] = 120;
        SavantForm.Refresh(w, pc);
        Assert.Equal(120, pc.Locals.Ints["OW_SWIM"]);
    }

    static int Mastery(World w, Creature who, Creature at) =>
        SavantForm.Mastery(new AttackContext { World = w, Attacker = who, Target = at, Dice = new ScriptedDice() });

    static Creature Foe(World w, Creature pc)
    {
        var foe = w.Creatures.FromBlueprint("nw_goblina")!;
        w.AddToArea(foe, pc.Area!, pc.Position + new System.Numerics.Vector3(1, 0, 0), 0);
        return foe;
    }

    [DataFact]
    public void EarthMasteryDependsOnWhereBothStand()
    {
        var (f, pc, w) = Setup(SavantRules.FeatAcid, 10); using var _ = f;
        Classic(w, false);
        var foe = Foe(w, pc);
        Assert.Equal(1, Mastery(w, pc, foe));                                              // both on the ground
        Assert.Equal(0, Mastery(w, foe, pc));
        Assert.Equal(1, SavantForm.Shove(w, pc, foe));
        foe.Locals.Ints[CreatureRules.FlyLocal] = 20;
        Assert.Equal(-4, Mastery(w, pc, foe));
        Classic(w, true);
        Assert.Equal(0, Mastery(w, pc, foe));
    }

    [DataFact]
    public void AirMasteryHindersAirborneFoes()
    {
        var (f, pc, w) = Setup(SavantRules.FeatElectricity, 10); using var _ = f;
        Classic(w, false);
        var foe = Foe(w, pc);
        Assert.Equal(0, Mastery(w, foe, pc));
        foe.Locals.Ints[CreatureRules.FlyLocal] = 20;
        Assert.Equal(-1, Mastery(w, foe, pc));
        Assert.Equal(0, Mastery(w, pc, foe));
        Classic(w, true);
        Assert.Equal(0, Mastery(w, foe, pc));
    }

    [DataFact]
    public void WaterMasteryIsAPenaltyOnDryLand()
    {
        var (f, pc, w) = Setup(SavantRules.FeatCold, 10); using var _ = f;
        Classic(w, false);
        var foe = Foe(w, pc);
        Assert.Equal(-4, Mastery(w, pc, foe));
        Classic(w, true);
        Assert.Equal(0, Mastery(w, pc, foe));
    }
}
