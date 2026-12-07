using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 624 items 3 and 4: dimensional anchor, the divine gifts, arming a spell onto the blast.</summary>
public class ForkRequest624Tests
{
    [DataFact]
    public void ADimensionalAnchorBarsTeleportingAndLeavingTheMaterialLayer()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Held").Item1.Creature!;
        var w = f.Server.World;
        w.Module.Locals.Ints.Remove("OW_RULES_CLASSIC");
        Assert.False(ForkPlanes.Anchored(pc));
        var anchor = ForkDimensionalAnchor.Make(w);
        w.System<EffectSystem>().Apply(anchor, EffectConstants.Of(w).Permanent, pc, 0);
        Assert.True(ForkPlanes.Anchored(pc));
        Assert.False(ForkPlanes.CanTeleport(w, pc, pc.Location));
        Assert.False(ForkPlaneLayer.Set(w, pc, ForkPlaneLayer.Ethereal));
        foreach (var e in pc.Effects.ToList()) w.System<EffectSystem>().Remove(pc, e);
        Assert.False(ForkPlanes.Anchored(pc));
        Assert.True(ForkPlaneLayer.Set(w, pc, ForkPlaneLayer.Ethereal));
    }

    [DataFact]
    public void ADivineGiftNeedsTheClassTheGiftAndATurningUseAndSomeNeedAnAlignment()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Disciple").Item1.Creature!;
        var w = f.Server.World;
        pc.Locals.Ints[ForkDivineGift.KnownLocal] = 0xFF;
        Assert.False(ForkDivineGift.Use(w, pc, ForkDivineGift.Reduction));           // no disciple level
        pc.Classes.Add(new CreatureClass { Class = ForkDivineGift.Class, Level = 6 });
        Assert.False(ForkDivineGift.Use(w, pc, ForkDivineGift.Reduction));           // no turn undead to spend
        pc.Feats.Add(NwRules.FeatTurnUndead);
        pc.GoodEvil = 90;
        pc.LawfulChaotic = 50;
        Assert.False(ForkDivineGift.Use(w, pc, ForkDivineGift.FiendishResistance));  // evil only
        Assert.False(ForkDivineGift.Use(w, pc, ForkDivineGift.WildFrenzy));          // chaotic only
        int before = CreatureRules.RemainingFeatUses(w, pc, NwRules.FeatTurnUndead);
        Assert.True(ForkDivineGift.Use(w, pc, ForkDivineGift.Reduction));
        Assert.Equal(before - 1, CreatureRules.RemainingFeatUses(w, pc, NwRules.FeatTurnUndead));
        Assert.Contains(pc.Effects, e => e.Tag == ForkDivineGift.Tag + ForkDivineGift.Reduction && e.Ints[0] == 3);
    }

    [DataFact]
    public void CorruptingBlastAndStrengthOfWillCountOnOneSaveOnly()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Marked").Item1.Creature!;
        var w = f.Server.World;
        var effects = w.System<EffectSystem>();
        var temporary = EffectConstants.Of(w).Temporary;
        effects.Apply(ForkOnceEffect.NextSave(w, -3, NwRules.SaveWill), temporary, pc, 12);
        Assert.Equal(0, ForkOnceEffect.TakeNextSave(w, pc, NwRules.SaveFort, 0));     // not a Will save
        Assert.Equal(-3, ForkOnceEffect.TakeNextSave(w, pc, NwRules.SaveWill, 0));
        Assert.Equal(0, ForkOnceEffect.TakeNextSave(w, pc, NwRules.SaveWill, 0));     // spent
        effects.Apply(ForkOnceEffect.NextSave(w, 4, mindOnly: true), temporary, pc, 12);
        Assert.Equal(0, ForkOnceEffect.TakeNextSave(w, pc, NwRules.SaveWill, 0));
        Assert.Equal(4, ForkOnceEffect.TakeNextSave(w, pc, NwRules.SaveWill, NwRules.SaveTypeMind));
        Assert.Equal(0, ForkOnceEffect.TakeNextSave(w, pc, NwRules.SaveWill, NwRules.SaveTypeMind));
    }

    [DataFact]
    public void ProtectiveAuraGoesByTheDeityAndRaisesACircleAgainstEvil()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Warded").Item1.Creature!;
        var w = f.Server.World;
        pc.Locals.Ints[ForkDivineGift.KnownLocal] = 0xFF;
        pc.Classes.Add(new CreatureClass { Class = ForkDivineGift.Class, Level = 4 });
        pc.Feats.Add(NwRules.FeatTurnUndead);
        pc.GoodEvil = 90;
        Assert.True(ForkDivineGift.Use(w, pc, ForkDivineGift.ProtectiveAura));
        for (int i = 0; i < 90; i++) f.Server.Tick(1f / 30);
        var areas = pc.Area!.Objects.OfType<AreaOfEffect>().Where(a => a.AttachedTo == pc.Id).ToList();
        Assert.Single(areas);
        Assert.Contains(pc.Effects, e => e.Type == EffectConstants.Of(w)["EFFECT_TYPE_AC_INCREASE"]);
    }

    [DataFact]
    public void ASureTouchNeedsNoRollForThatTargetOnly()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Reacher").Item1.Creature!;
        var other = f.Join("Touched").Item1.Creature!;
        var combat = f.Server.World.System<OpenWinter.Game.Combat.CombatSystem>();
        combat.SureTouch = (pc.Id, other.Id);
        Assert.All(Enumerable.Range(0, 40), _ => Assert.Equal(1, combat.TouchAttack(pc, other, ranged: false, feedback: false)));
        combat.SureTouch = null;
    }

    [DataFact]
    public void ABlastGiftWaitsForTheNextBlastOnly()
    {
        var c = new Creature();
        c.Locals.Ints[ForkDivineGift.BlastLocal] = ForkDivineGift.HealingBlast;
        Assert.Equal(ForkDivineGift.HealingBlast, ForkDivineGift.TakeBlast(c));
        Assert.Equal(0, ForkDivineGift.TakeBlast(c));
    }

    [DataFact]
    public void ArmingASpellOntoTheBlastNeedsTheClassLevel()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Theurge").Item1.Creature!;
        var w = f.Server.World;
        w.Module.Locals.Ints.Remove("OW_RULES_CLASSIC");
        w.Module.Locals.Ints[ForkSystems.Variable(ForkInvocations.System)] = ForkSystems.New;
        Assert.False(ForkEldritchSpell.Arm(w, pc, ForkEldritchSpell.Spellblast));
        pc.Classes.Add(new CreatureClass { Class = ForkEldritchSpell.Theurge, Level = 3 });
        Assert.True(ForkEldritchSpell.Arm(w, pc, ForkEldritchSpell.Spellblast));
        Assert.False(ForkEldritchSpell.Arm(w, pc, ForkEldritchSpell.Greatreach));    // 10th level
        Assert.False(ForkEldritchSpell.Arm(w, pc, ForkEldritchSpell.Weave));         // 5th level
        Assert.False(ForkEldritchSpell.Cast(w, pc, new SpellCastInfo { SpellId = 0, Target = pc.Id }));   // not at oneself, nor without a class
        Assert.Equal(ForkEldritchSpell.Spellblast, pc.Locals.Ints[ForkEldritchSpell.ArmLocal]);
        Assert.True(ForkEldritchSpell.Arm(w, pc, 0));
        Assert.False(pc.Locals.Ints.ContainsKey(ForkEldritchSpell.ArmLocal));
    }

    [DataFact]
    public void ATouchSpellArmedForGreatreachIsThrownWithTheBlastAndSpendsTheArming()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Reach").Item1.Creature!;
        var other = f.Join("Mark").Item1.Creature!;
        var w = f.Server.World;
        w.Module.Locals.Ints.Remove("OW_RULES_CLASSIC");
        w.Module.Locals.Ints[ForkSystems.Variable(ForkInvocations.System)] = ForkSystems.New;
        pc.Classes.Add(new CreatureClass { Class = ForkEldritchSpell.Theurge, Level = 10 });
        pc.Classes.Add(new CreatureClass { Class = 10, Level = 5 });     // wizard: the touch spell is arcane
        var spells = w.Resources.TwoDA("spells");
        int touch = Enumerable.Range(0, spells.RowCount).First(r => spells.Get(r, "Range").Trim() == "T");
        Assert.True(ForkEldritchSpell.Arm(w, pc, ForkEldritchSpell.Greatreach));
        Assert.True(ForkEldritchSpell.Cast(w, pc, new SpellCastInfo { SpellId = touch, ClassType = 10, CasterLevel = 5, Target = other.Id, TargetLocation = other.Location }));
        Assert.False(pc.Locals.Ints.ContainsKey(ForkEldritchSpell.ArmLocal));
    }

    [DataFact]
    public void AnEnergyBlastCanPassThroughAnIncorporealCreatureButSpiritBlastAndThePlainBlastDoNot()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Burner").Item1.Creature!;
        var ghost = f.Join("Wisp").Item1.Creature!;
        var w = f.Server.World;
        w.Module.Locals.Ints.Remove("OW_RULES_CLASSIC");
        ghost.Locals.Ints[OpenWinter.Game.Combat.ForkIncorporeal.Local] = 1;
        ghost.MaxHitPoints = ghost.CurrentHitPoints = 5000;
        const int Fire = OpenWinter.Game.Combat.CombatK.DamageFire, Magic = OpenWinter.Game.Combat.CombatK.DamageMagical;
        var fire = Enumerable.Range(0, 80).Select(_ => ForkInvocationsCast.Hurt(w, pc, ghost, 4, Fire, 0)).ToList();
        Assert.Contains(0, fire);
        Assert.Contains(4, fire);
        Assert.DoesNotContain(0, Enumerable.Range(0, 40).Select(_ => ForkInvocationsCast.Hurt(w, pc, ghost, 4, Fire, 0, ghost: true)).ToList());
        Assert.DoesNotContain(0, Enumerable.Range(0, 40).Select(_ => ForkInvocationsCast.Hurt(w, pc, ghost, 4, Magic, 0)).ToList());
    }
}
