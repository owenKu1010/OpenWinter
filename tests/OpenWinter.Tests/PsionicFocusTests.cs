using System.Reflection;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>The abilities that hold only while a character keeps its psionic focus (Illithid Slayer).</summary>
public class PsionicFocusTests
{
    sealed class Mid : IDice { public int Roll(int sides) => (sides + 1) / 2; }

    [DataFact]
    public void CerebralImmunityHoldsOnlyWhileFocused()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Slayer");
        var w = f.Server.World; var pc = session.Creature!;
        pc.Feats.Add(ForkClassRules.FeatCerebralImmunity);
        bool Immune() => CreatureRules.IsImmune(w, pc, NwRules.ImmunityMind) && EffectImmunity.IsImmune(w, pc, NwRules.ImmunityMind);
        Assert.False(Immune());
        pc.Locals.Ints[ForkClassRules.PsionicFocusLocal] = 1;
        Assert.True(ForkClassRules.PsionicallyFocused(pc));
        Assert.True(Immune());
        Assert.False(CreatureRules.IsImmune(w, pc, NwRules.ImmunityPoison));          // the mind only
        var sleep = new OpenWinter.Game.Scripting.Effect { Type = CombatK.EffectSleep };
        pc.Effects.Add(sleep);
        Assert.False(ForkClassRules.PsionicallyFocused(pc));                          // asleep, no focus to hold
        pc.Effects.Remove(sleep);
        pc.Locals.Ints[ForkClassRules.PsionicFocusLocal] = 0;                         // the focus spent
        Assert.False(Immune());
    }

    [DataFact]
    public void BreachPowerResistanceWearsResistanceDownHitByHit()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Slayer");
        var w = f.Server.World; var pc = session.Creature!;
        var target = w.Creatures.FromBlueprint("nw_goblina")!;
        Assert.False(ForkClassRules.BreachesResistance(w, pc, false, 1));
        pc.Feats.Add(ForkClassRules.FeatBreachPowerResistance);
        Assert.False(ForkClassRules.BreachesResistance(w, pc, false, 1));             // not focused
        pc.Locals.Ints[ForkClassRules.PsionicFocusLocal] = 1;
        Assert.True(ForkClassRules.BreachesResistance(w, pc, false, 1));
        Assert.True(ForkClassRules.BreachesResistance(w, pc, true, 9f));
        Assert.False(ForkClassRules.BreachesResistance(w, pc, true, 10f));            // ranged only within 30 ft

        var combat = w.System<CombatSystem>();
        var hit = new AttackOutcome { Context = new AttackContext { World = w, Attacker = pc, Target = target, Dice = new Mid() } };
        var breach = typeof(CombatSystem).GetMethod("BreachPowerResistance", BindingFlags.NonPublic | BindingFlags.Instance)!;
        breach.Invoke(combat, [hit]);
        breach.Invoke(combat, [hit]);
        var worn = target.Effects.Where(e => e.Tag == "ZH_BreachPR").ToList();
        Assert.Equal(2, worn.Count);                                                  // the hits add up
        Assert.All(worn, e => Assert.Equal(1, e.Ints[0]));
    }
}
