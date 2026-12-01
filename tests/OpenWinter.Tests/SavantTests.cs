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
}
