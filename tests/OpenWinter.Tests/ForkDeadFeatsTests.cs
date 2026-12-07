using System.Numerics;
using System.Reflection;
using OpenWinter.Aurora.Formats;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Base game feats the engine has to carry out itself.</summary>
public class ForkDeadFeatsTests
{
    const int Longsword = 1, Fighter = 4, WeaponMaster = 33, Druid = 3, Paladin = 6, Assassin = 30, Defender = 36, PaleMaster = 34, Rogue = 8;

    static (ModuleTransitionTests.Fixture F, World W, Creature Pc) Setup(int cls = Fighter, int level = 10)
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Deadfeats");
        var w = f.Server.World;
        var pc = session.Creature!;
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = cls, Level = level });
        pc.Feats.Clear();
        pc.Equipment.Clear();
        CreatureRules.EnsureInit(w, pc);
        return (f, w, pc);
    }

    static void Classic(World w, bool on = true) => w.Module.Locals.Ints["OW_RULES_CLASSIC"] = on ? 1 : 0;

    static int FirstSpell(World w, char school)
    {
        var t = w.Resources.TwoDA("spells");
        return Enumerable.Range(0, t.RowCount).First(r => t.Get(r, "School") == school.ToString());
    }

    [DataFact]
    public void ArcaneDefenseAddsTwoAgainstItsSchoolOnly()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        int evocation = FirstSpell(w, 'V'), necromancy = FirstSpell(w, 'N');
        int before = CreatureRules.SpellSaveBonus(w, pc, evocation), other = CreatureRules.SpellSaveBonus(w, pc, necromancy);
        pc.Feats.Add(419);
        Assert.Equal(before + 2, CreatureRules.SpellSaveBonus(w, pc, evocation));
        Assert.Equal(other, CreatureRules.SpellSaveBonus(w, pc, necromancy));
    }

    [DataFact]
    public void EnergyResistanceFeatsCountTheBestOne()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        int cold = ForkSneak.Type("Cold"), fire = ForkSneak.Type("Fire"), sonic = ForkSneak.Type("Sonic");
        int before = ItemPropertyRules.ItemDamageResistance(w, pc, cold);
        pc.Feats.Add(427);
        Assert.Equal(Math.Max(before, 5), ItemPropertyRules.ItemDamageResistance(w, pc, cold));
        Assert.Equal(0, ForkDeadFeats.Resistance(w, pc, fire));
        pc.Feats.Add(533);
        pc.Feats.Add(534);
        pc.Feats.Add(535);
        Assert.Equal(30, ForkDeadFeats.Resistance(w, pc, cold));
        pc.Feats.Add(582);   // the tenth rank of sonic
        Assert.Equal(100, ForkDeadFeats.Resistance(w, pc, sonic));
        Assert.Equal(0, ForkDeadFeats.Resistance(w, pc, fire));
    }

    [DataFact]
    public void ImmunityFeats()
    {
        var (f, w, pc) = Setup(PaleMaster); using var _ = f;
        const int stun = 12;
        bool Immune(int what) => CreatureRules.IsImmune(w, pc, what);
        pc.Feats.Add(747);
        Assert.True(Immune(NwRules.ImmunityDisease) && Immune(NwRules.ImmunityPoison));
        pc.Feats.Clear();
        pc.Feats.Add(963);
        Assert.True(Immune(NwRules.ImmunityParalysis));
        pc.Feats.Clear();
        pc.Feats.Add(894);
        Assert.True(Immune(stun) && Immune(NwRules.ImmunityDisease));
        Assert.False(Immune(NwRules.ImmunityParalysis));
        Classic(w);
        Assert.True(Immune(stun) && Immune(NwRules.ImmunityParalysis));
        Assert.False(Immune(NwRules.ImmunityDisease));
        pc.Feats.Clear();
        pc.Feats.Add(896);
        Assert.True(Immune(NwRules.ImmunityCriticalHit));
        Assert.False(Immune(NwRules.ImmunityDeath));
        Classic(w, false);
        Assert.True(Immune(NwRules.ImmunityCriticalHit) && Immune(NwRules.ImmunityDeath) && Immune(NwRules.ImmunityPoison));
    }

    [DataFact]
    public void DeathlessVigorIsHitPointsClassicAndFortitudeByTheBook()
    {
        var (f, w, pc) = Setup(PaleMaster); using var _ = f;
        int hp = CreatureRules.HitPointBonus(w, pc), fort = CreatureRules.SavingThrow(w, pc, NwRules.SaveFort);
        pc.Feats.Add(891);
        Assert.Equal(hp, CreatureRules.HitPointBonus(w, pc));
        Assert.Equal(fort + 4, CreatureRules.SavingThrow(w, pc, NwRules.SaveFort));
        Classic(w);
        Assert.Equal(hp + 30, CreatureRules.HitPointBonus(w, pc));
        Assert.Equal(fort, CreatureRules.SavingThrow(w, pc, NwRules.SaveFort));
    }

    [DataFact]
    public void PoisonMindAndFearSaveFeats()
    {
        var (f, w, pc) = Setup(Assassin, 14); using var _ = f;
        int Save(int type) => CreatureRules.SavingThrow(w, pc, NwRules.SaveFort, type);
        int poison = Save(NwRules.SaveTypePoison), mind = Save(NwRules.SaveTypeMind), fear = Save(NwRules.SaveTypeFear);
        pc.Feats.Add(465);
        Assert.Equal(poison + 3, Save(NwRules.SaveTypePoison));
        pc.Feats.Add(467);
        pc.Feats.Add(1070);
        Assert.Equal(poison + 7, Save(NwRules.SaveTypePoison));
        pc.Feats.Add(439);
        Assert.Equal(mind + 2, Save(NwRules.SaveTypeMind));
        Assert.Equal(fear + 2, Save(NwRules.SaveTypeFear));
        pc.Feats.Add(202);
        Assert.Equal(fear + 2, Save(NwRules.SaveTypeFear));   // by the book it is against fey, not fear
        Classic(w);
        Assert.Equal(fear + 4, Save(NwRules.SaveTypeFear));
    }

    [DataFact]
    public void ResistNaturesLureByTheBookIsAgainstFey()
    {
        var (f, w, pc) = Setup(Druid); using var _ = f;
        var fey = w.Creatures.FromBlueprint("nw_goblina")!;
        w.AddToArea(fey, pc.Area!, pc.Position + new Vector3(2, 0, 0), 0, exact: true);
        int spell = FirstSpell(w, 'E');
        pc.Feats.Add(202);
        int before = CreatureRules.SpellSaveBonus(w, pc, spell, fey);
        fey.Race = 17;
        Assert.Equal(before + 4, CreatureRules.SpellSaveBonus(w, pc, spell, fey));
    }

    [DataFact]
    public void ExtraSmitingAndInfiniteShapes()
    {
        var (f, w, pc) = Setup(Paladin, 4); using var _ = f;
        pc.Feats.Add(NwRules.FeatSmiteEvil);
        int uses = CreatureRules.MaxFeatUses(w, pc, NwRules.FeatSmiteEvil);
        pc.Feats.Add(910);
        Assert.Equal(uses + 2, CreatureRules.MaxFeatUses(w, pc, NwRules.FeatSmiteEvil));

        pc.Feats.Add(305);
        pc.Feats.Add(335);
        pc.Feats.Add(304);
        Assert.True(CreatureRules.MaxFeatUses(w, pc, 305) > 0);
        pc.Feats.Add(1068);
        Assert.Equal(-1, CreatureRules.MaxFeatUses(w, pc, 305));
        Assert.True(CreatureRules.MaxFeatUses(w, pc, 304) > 0);
        pc.Feats.Add(1069);
        Assert.Equal(-1, CreatureRules.MaxFeatUses(w, pc, 304));
    }

    [DataFact]
    public void DefensiveAwareness()
    {
        var (f, w, pc) = Setup(Defender, 8); using var _ = f;
        Assert.False(CombatVision.UncannyDodge(w, pc));
        pc.Feats.Add(949);
        Assert.True(CombatVision.UncannyDodge(w, pc));
        Assert.False(CombatVision.ImprovedUncannyDodge(w, pc));
        pc.Feats.Add(950);
        Assert.True(CombatVision.ImprovedUncannyDodge(w, pc));
        Assert.Equal(2, ForkDeadFeats.TrapSense(w, pc));   // by the book: the 8th level
        Classic(w);
        Assert.Equal(0, ForkDeadFeats.TrapSense(w, pc));
        int trap = CreatureRules.SavingThrow(w, pc, NwRules.SaveReflex, NwRules.SaveTypeTrap);
        pc.Feats.Add(951);
        Assert.Equal(trap + 1, CreatureRules.SavingThrow(w, pc, NwRules.SaveReflex, NwRules.SaveTypeTrap));
    }

    [DataFact]
    public void BlindsightFeats()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        Assert.Equal(0, CreatureRules.BlindsightFeet(w, pc));
        pc.Feats.Add(485);
        Assert.Equal(5, CreatureRules.BlindsightFeet(w, pc));
        pc.Feats.Add(486);
        Assert.Equal(10, CreatureRules.BlindsightFeet(w, pc));
        pc.Feats.Add(488);
        Assert.Equal(10, CreatureRules.BlindsightFeet(w, pc));   // by the book the 60 foot one is blindsense
        Assert.Equal(60, ForkSenses.PinpointFeet(w, pc));
        Classic(w);
        Assert.Equal(60, CreatureRules.BlindsightFeet(w, pc));
    }

    [DataFact]
    public void KiDamageDealsTheMostTheWeaponCanOnceADayPerLevel()
    {
        var (f, w, pc) = Setup(WeaponMaster, 5); using var _ = f;
        pc.Feats.Add(882);
        Assert.Equal(5, CreatureRules.MaxFeatUses(w, pc, 882));
        Assert.True(CombatSystem.IsAttackFeat(882));

        var sword = w.Items.FromTemplate(new GffStruct().SetInt("BaseItem", Longsword).SetInt("StackSize", 1));
        w.Register(sword);
        pc.Equipment[EquipSlot.RightHand] = sword;
        sword.Possessor = pc.Id;
        var foe = w.Creatures.FromBlueprint("nw_goblina")!;
        w.AddToArea(foe, pc.Area!, pc.Position + new Vector3(1.5f, 0, 0), 0, exact: true);
        var rules = (CreatureCombatRules)typeof(CombatSystem).GetProperty("Creature", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(w.System<CombatSystem>())!;
        int Damage(bool ki)
        {
            var a = rules.Context(pc, foe, sword, false, new FixedDice(false));
            if (ki) a.SpecialFeat = 882;
            return rules.Damage(a, false).Total;
        }
        // not yet the weapon of choice
        Assert.Equal(Damage(false), Damage(true));
        pc.Feats.Add(w.Resources.TwoDA("baseitems").GetInt(Longsword, "WeaponOfChoiceFeat", -1));
        var probe = rules.Context(pc, foe, sword, false, new FixedDice(false));
        var (count, die) = rules.WeaponDiceOf(probe, rules.Stats(sword));
        int plain = rules.Damage(probe, false).WeaponRoll;
        var ki = rules.Context(pc, foe, sword, false, new FixedDice(false));
        ki.SpecialFeat = 882;
        Assert.True(plain < count * die);
        Assert.Equal(count * die, rules.Damage(ki, false).WeaponRoll);
    }
}
