using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 734 items 6 and 8: a save penalty against one caster only, and a simulacrum that nothing heals.</summary>
public class ForkSimulacrum734RaceTests
{
    [Fact]
    public void SaveEffectCountsOnlyAgainstItsMaker()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var pc = f.Join("Veiled").Item1.Creature!;
        var caster = f.Join("Caster").Item1.Creature!;
        var other = f.Join("Other").Item1.Creature!;
        var k = EffectConstants.Of(w);
        int before = CreatureRules.SavingThrow(w, pc, NwRules.SaveWill, versus: caster);
        var e = new Effect { Type = NwRules.EffectSavingThrowDecrease, SubType = k.Supernatural, Creator = caster.Id, SpellId = -1, Tag = CreatureRules.SaveVersusCreatorTag };
        e.Ints[0] = NwRules.SaveAll; e.Ints[1] = 4; e.Ints[2] = NwRules.SaveTypeAll;
        w.System<EffectSystem>().Apply(e, k.Permanent, pc, 0);
        Assert.Equal(before - 4, CreatureRules.SavingThrow(w, pc, NwRules.SaveWill, versus: caster));
        Assert.Equal(before, CreatureRules.SavingThrow(w, pc, NwRules.SaveWill, versus: other));
        Assert.Equal(before, CreatureRules.SavingThrow(w, pc, NwRules.SaveWill));
    }

    [Fact]
    public void NothingHealsASimulacrum()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var pc = f.Join("Snow").Item1.Creature!;
        CreatureRules.EnsureInit(w, pc);
        pc.CurrentHitPoints = 1;
        pc.Locals.Ints[ForkConstruct.NoHealLocal] = 1;
        Assert.Equal(0, HitPoints.Heal(w, pc, 100));
        Assert.True(ForkConstruct.NoNaturalHealing(w, pc));
        pc.Locals.Ints.Remove(ForkConstruct.NoHealLocal);
        Assert.True(HitPoints.Heal(w, pc, 100) > 0);
    }
}
