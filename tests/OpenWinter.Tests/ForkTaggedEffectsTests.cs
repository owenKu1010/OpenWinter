using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Effects found by their tag: removing them, a healing spell clearing OW_HEALABLE, and the SpellLanded event.</summary>
public class ForkTaggedEffectsTests
{
    [DataFact]
    public void AHealingSpellLandingClearsTheHealableEffectsAndSystemsHearIt()
    {
        var f = new ModuleTransitionTests.Fixture(); using var _ = f;
        var pc = f.Join("Caster").Session.Creature!;
        var w = f.Server.World;
        var k = EffectConstants.Of(w);
        var spells = w.Resources.TwoDA("spells");
        int cure = Enumerable.Range(0, spells.RowCount).First(r => spells.Get(r, "Label") == "Cure_Light_Wounds");
        int armor = Enumerable.Range(0, spells.RowCount).First(r => spells.Get(r, "Label") == "Mage_Armor");
        void Mark(string tag) => w.System<EffectSystem>().Apply(new Effect { Type = k["EFFECT_TYPE_MOVEMENT_SPEED_DECREASE"], Ints = { [0] = 50 }, Tag = tag }, k.Permanent, pc, 0);
        Mark(ForkTaggedEffects.Healable);
        Mark("other");

        var heard = new List<(uint, int, bool)>();
        w.System<SpellSystem>().SpellLanded += (t, caster, spell, harmful) => heard.Add((t.Id, spell, harmful));
        w.System<SpellSystem>().Landed(pc, pc.Id, armor, false);
        Assert.Contains(pc.Effects, e => e.Tag == ForkTaggedEffects.Healable);
        w.System<SpellSystem>().Landed(pc, pc.Id, cure, false);
        Assert.DoesNotContain(pc.Effects, e => e.Tag == ForkTaggedEffects.Healable);
        Assert.Contains(pc.Effects, e => e.Tag == "other");
        Assert.Equal(new[] { (pc.Id, armor, false), (pc.Id, cure, false) }, heard);

        Assert.Equal(1, ForkTaggedEffects.Remove(w, pc, "other"));
        Assert.Equal(0, ForkTaggedEffects.Remove(w, pc, "other"));
    }
}
