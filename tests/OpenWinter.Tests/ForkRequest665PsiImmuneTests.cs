using OpenWinter.Game.Combat;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 665 item 4: immunity to psionics and the dispel psionics burst.</summary>
public class ForkRequest665PsiImmuneTests
{
    [DataFact]
    public void PsionicImmunityAndTheBurstTouchPowersOnly()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Killer").Item1.Creature!;
        var w = f.Server.World;
        pc.Locals.Ints[ForkPsiImmune.ImmuneLocal] = 1;
        Assert.False(ForkPsiImmune.Immune(w, pc, 0));        // a spell, not a power
        Assert.Equal(0, ForkPsiImmune.Burst(w, pc, ForkPsiImmune.BurstRadius, 10));   // nothing psionic about
        ForkPsiImmune.Poll(w);
        int rows = w.Resources.TwoDA("spells").RowCount;
        var powers = Enumerable.Range(0, rows).Where(s => SoulbowRules.IsPower(w, s)).Take(2).ToList();
        if (powers.Count < 2) return;                        // data without psionic powers
        var other = f.Join("Mind").Item1.Creature!;
        var k = EffectConstants.Of(w);
        Effect Held(int spell, int level) => new() { SpellId = spell, CasterLevel = level, DurationType = k.Temporary, SubType = k.Magical, LinkId = "L" + spell };
        other.Effects.Add(Held(powers[0], 3));
        other.Effects.Add(Held(powers[1], 7));
        other.Effects.Add(Held(0, 1));
        Assert.Equal(1, w.System<EffectSystem>().DispelSpells(other, 100, s => SoulbowRules.IsPower(w, s), onlyOne: true));   // one a creature, the strongest
        Assert.DoesNotContain(other.Effects, e => e.SpellId == powers[1]);
        Assert.Contains(other.Effects, e => e.SpellId == powers[0]);
        Assert.Contains(other.Effects, e => e.SpellId == 0);
    }
}
