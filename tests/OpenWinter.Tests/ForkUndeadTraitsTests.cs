using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>接口 222: undead traits as an effect (Stygian Veil).</summary>
public class ForkUndeadTraitsTests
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
        pc.Abilities[NwRules.AbilityCon] = 18;
        pc.Classes.Add(new CreatureClass { Class = 4, Level = 2 });
        w.AddToArea(pc, area, new(30, 15, 0), 0, exact: true, enterEvent: false);
        return (w, pc);
    }

    [DataFact]
    public void TheTraitsComeAndGoWithTheEffect()
    {
        var (w, pc) = Make();
        var k = EffectConstants.Of(w);
        var fx = w.System<EffectSystem>();
        int maxBefore = CreatureRules.MaxHitPoints(w, pc);
        Assert.False(ForkFatigue.Immune(pc));
        Assert.True(SwimmingSystem.Breathes(pc));
        var veil = ForkUndeadTraits.Make(w, 0);
        fx.Apply(veil, k.Temporary, pc, 60);
        Assert.Equal(CreatureRules.SaveImmune, CreatureRules.RollSave(w, pc, NwRules.SaveFort, 30, random: _ => 0));
        Assert.Equal(CreatureRules.SaveFailed, CreatureRules.RollSave(w, pc, NwRules.SaveWill, 30, random: _ => 0));
        Assert.True(ForkFatigue.Immune(pc));
        Assert.False(SwimmingSystem.Breathes(pc));
        Nonlethal.Add(w, pc, 5);
        Assert.Equal(0, Nonlethal.Of(pc));
        Assert.Equal(maxBefore - 2 * 4, CreatureRules.MaxHitPoints(w, pc));        // Con 18 gave +4 a level
        fx.Remove(pc, pc.Effects.Single());
        Assert.Equal(maxBefore, CreatureRules.MaxHitPoints(w, pc));
        Assert.True(ForkFatigue.Immune(pc) == false && SwimmingSystem.Breathes(pc));
    }

    [DataFact]
    public void OnlyThePartsAskedFor()
    {
        var (w, pc) = Make();
        var k = EffectConstants.Of(w);
        w.System<EffectSystem>().Apply(ForkUndeadTraits.Make(w, ForkUndeadTraits.NoBreath | ForkUndeadTraits.Fatigue), k.Temporary, pc, 60);
        Assert.True(ForkFatigue.Immune(pc));
        Assert.False(SwimmingSystem.Breathes(pc));
        Assert.Equal(CreatureRules.SaveFailed, CreatureRules.RollSave(w, pc, NwRules.SaveFort, 30, random: _ => 0));
        Nonlethal.Add(w, pc, 5);
        Assert.Equal(5, Nonlethal.Of(pc));
    }

    [DataFact]
    public void HealingHurtsAndNegativeEnergyHeals()
    {
        var (w, pc) = Make();
        var k = EffectConstants.Of(w);
        var fx = w.System<EffectSystem>();
        fx.Apply(ForkUndeadTraits.Make(w, ForkUndeadTraits.Inversion), k.Temporary, pc, 60);
        pc.CurrentHitPoints = 20;
        var heal = new Effect { Type = k.Heal, SpellId = 31 };
        heal.Ints[0] = 5;
        fx.Apply(heal, k.Instant, pc, 0);
        Assert.Equal(15, pc.CurrentHitPoints);
        var inflict = new Effect { Type = k.Damage, SpellId = 431 };
        inflict.Ints[0] = 4;
        inflict.Ints[1] = 512;
        fx.Apply(inflict, k.Instant, pc, 0);
        Assert.Equal(19, pc.CurrentHitPoints);
        var fire = new Effect { Type = k.Damage, SpellId = 10 };
        fire.Ints[0] = 4;
        fire.Ints[1] = 256;
        fx.Apply(fire, k.Instant, pc, 0);
        Assert.Equal(15, pc.CurrentHitPoints);
    }

    [DataFact]
    public void PhysicalAbilityKeepsStrengthDexterityAndConstitutionDamageOffButNotWisdom()
    {
        var (w, pc) = Make();
        var k = EffectConstants.Of(w);
        var fx = w.System<EffectSystem>();
        fx.Apply(ForkUndeadTraits.Make(w, ForkUndeadTraits.PhysicalAbility), k.Temporary, pc, 60);
        Assert.False(ForkUndeadTraits.Has(null, ForkUndeadTraits.All));
        foreach (int ability in new[] { NwRules.AbilityStr, NwRules.AbilityCon })
        {
            var hurt = new Effect { Type = NwRules.EffectAbilityDecrease };
            hurt.Ints[0] = ability; hurt.Ints[1] = 4;
            fx.Apply(hurt, k.Permanent, pc, 0);
        }
        Assert.Equal(10, CreatureRules.AbilityScore(w, pc, NwRules.AbilityStr));
        Assert.Equal(18, CreatureRules.AbilityScore(w, pc, NwRules.AbilityCon));
        var mind = new Effect { Type = NwRules.EffectAbilityDecrease };
        mind.Ints[0] = NwRules.AbilityWis; mind.Ints[1] = 4;
        fx.Apply(mind, k.Permanent, pc, 0);
        Assert.Equal(6, CreatureRules.AbilityScore(w, pc, NwRules.AbilityWis));
    }

    [DataFact]
    public void CanTeleportReadsTheAnchorAndTheAreasBars()
    {
        var (w, pc) = Make();
        var here = pc.Area!;
        var elsewhere = new OpenWinter.Game.Areas.Area { Width = 1, Height = 1 };
        w.Register(elsewhere); w.Areas.Add(elsewhere);
        var there = new Location(elsewhere.Id, default, 0);
        Assert.True(ForkPlanes.CanTeleport(w, pc, there));
        pc.Locals.Ints[ForkPlanes.AnchorSpellLocal] = 1;
        Assert.False(ForkPlanes.CanTeleport(w, pc, there));
        pc.Locals.Ints.Remove(ForkPlanes.AnchorSpellLocal);
        elsewhere.Locals.Ints[ForkPlanes.AreaBarLocal] = 2;                       // bit 2: nobody in
        Assert.False(ForkPlanes.CanTeleport(w, pc, there));
        elsewhere.Locals.Ints[ForkPlanes.AreaBarLocal] = 1;                       // bit 1 bars leaving it, not entering
        Assert.True(ForkPlanes.CanTeleport(w, pc, there));
        here.Locals.Ints[ForkPlanes.AreaBarLocal] = 1;
        Assert.False(ForkPlanes.CanTeleport(w, pc, there));
    }
}
