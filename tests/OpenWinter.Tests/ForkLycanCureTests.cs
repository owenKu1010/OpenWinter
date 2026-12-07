using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 767 items 4 to 6: curing lycanthropy, what passes it on, and a disease that goes by its source.</summary>
public class ForkLycanCureTests
{
    [DataFact]
    public void ABiteGivesItClawsAndTheFarSizedDoNotAndEachCureHasItsTime()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var src = new MemorySource("lyc767");
        src.Set(ResKey.Of(ForkTemplates.Table, ResType.TwoDA), Encoding.ASCII.GetBytes(
            "2DA V2.0\n\n  Label LA Kind Spread SpreadHit SpreadDC SpreadDelay\n0 LycanNatWolf 0 1 LycanAcqWolf bite 15 0\n1 LycanAcqWolf 0 1 **** **** **** ****\n"));
        w.Resources.AddFirst(src);
        w.Resources.ClearCaches();
        var wolf = f.Join("Wolf").Item1.Creature!;
        var victim = f.Join("Victim").Item1.Creature!;
        Assert.Equal(ForkTemplates.Done, ForkTemplates.Apply(w, wolf, "LycanNatWolf"));

        var claw = new Item { BaseItem = 72 };
        var jaws = new Item { BaseItem = 70 };
        wolf.Equipment[EquipSlot.CreatureRight] = claw;
        wolf.Equipment[EquipSlot.CreatureBite] = jaws;
        Assert.Empty(ForkTemplates.SpreadFrom(w, wolf, victim, claw, true, 4, _ => false));
        int size = victim.Size;
        victim.Size = CreatureRules.CreatureSize(w, wolf) + 2;
        Assert.Empty(ForkTemplates.SpreadFrom(w, wolf, victim, jaws, true, 4, _ => false));
        victim.Size = size;
        Assert.Equal(["LycanAcqWolf"], ForkTemplates.SpreadFrom(w, wolf, victim, jaws, true, 4, _ => false));

        Assert.Equal(ForkLycanCure.NotAfflicted, ForkLycanCure.Try(w, wolf, ForkLycanCure.Force));   // a natural one is never cured
        Assert.InRange(ForkLycanCure.HoursSince(w, victim), 0, 0.5);
        w.Clock.AddHours(73);
        Assert.Equal(ForkLycanCure.WrongTime, ForkLycanCure.Try(w, victim, ForkLycanCure.Treatment));
        Assert.True(ForkTemplates.Has(victim, "LycanAcqWolf"));

        ForkTemplates.Remove(w, victim, "LycanAcqWolf");
        ForkTemplates.SpreadFrom(w, wolf, victim, jaws, true, 4, _ => false);
        Assert.Equal(ForkLycanCure.Cured, ForkLycanCure.Try(w, victim, ForkLycanCure.Treatment));
        Assert.False(ForkTemplates.Has(victim, "LycanAcqWolf"));

        ForkTemplates.SpreadFrom(w, wolf, victim, jaws, true, 4, _ => false);
        Assert.Equal(ForkLycanCure.Cured, ForkLycanCure.Try(w, victim, ForkLycanCure.Belladonna, dice: n => n - 1));   // every die shows its best
        Assert.Equal(ForkLycanCure.NotAfflicted, ForkLycanCure.Try(w, victim, ForkLycanCure.Belladonna));
    }

    [DataFact]
    public void ADiseaseCellMayGoByWhoGivesItAndRollItsIncubation()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var src = new MemorySource("disease767");
        src.Set(ResKey.Of(ForkDisease.Table, ResType.TwoDA), Encoding.ASCII.GetBytes(
            "2DA V2.0\n\n  Id Name Dc Incu\n0 1900 Rot 10+HD/2+Cha 1d3d\n1 1901 Plain 16 48\n"));
        w.Resources.AddFirst(src);
        w.Resources.ClearCaches();
        var source = f.Join("Mummy").Item1.Creature!;

        var rot = ForkDisease.Get(w, 1900)!;
        int expected = 10 + source.TotalLevel / 2 + CreatureRules.AbilityModifier(w, source, NwRules.AbilityCha);
        Assert.Equal(expected, ForkDisease.SourceDc(w, rot, source));
        Assert.Equal(3 * 24 * w.Clock.HourMs, ForkDisease.IncuMs(w, rot, n => n - 1));
        var plain = ForkDisease.Get(w, 1901)!;
        Assert.Equal("", plain.DcFormula);
        Assert.Equal(16, plain.Dc);
        Assert.Equal(48 * w.Clock.HourMs, ForkDisease.IncuMs(w, plain, n => 0));
    }
}
