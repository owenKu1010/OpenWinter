using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 612: fork_form cells Variant, Req, Type and Action, and the list of forms a creature may take.</summary>
public class ForkFormVariantTests
{
    const string Table =
        "  Label Mode Poly Appearance Size Str Dex Con NatAC DR DRBypass Resist Feats Natural Specials Cast Gear Control Rest Variant Req Type Action\n" +
        "0 Insect keep **** 5 1 **** **** **** **** **** **** **** **** **** **** **** **** **** **** CityShape Druid:8 **** swift\n" +
        "1 Swarm keep **** 6 0 **** **** **** **** **** **** **** **** **** **** **** **** **** **** CityShape Druid+Ranger:12;HD:10 swarm ****\n" +
        "2 Plain keep **** 7 2 **** **** **** **** **** **** **** **** **** **** **** **** **** **** **** **** **** ****\n" +
        "3 Open keep **** 8 2 **** **** **** **** **** **** **** **** **** **** **** **** **** **** !SubHalflingDruidL5 **** **** ****\n";

    static (ModuleTransitionTests.Fixture F, World W, Creature Pc) Setup(int druid, int ranger = 0, params string[] taken)
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Shaper");
        var w = f.Server.World; w.EnableScripts();
        var src = new MemorySource("forms612");
        src.Set(ResKey.Of(ForkForms.Table, ResType.TwoDA), System.Text.Encoding.UTF8.GetBytes("2DA V2.0\n\n" + Table));
        w.Resources.AddFirst(src); w.Resources.ClearCaches();
        var pc = session.Creature!;
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = 3, Level = druid });
        if (ranger > 0) pc.Classes.Add(new CreatureClass { Class = 7, Level = ranger });
        pc.Locals.Strings[ForkVariants.Local + 3] = string.Join(';', taken);
        return (f, w, pc);
    }

    [DataFact]
    public void AFormNeedsItsVariantAndItsLevel()
    {
        var (f, w, pc) = Setup(7, 0, "CityShape"); using var fx = f;
        Assert.Equal(ForkForms.NotQualified, ForkForms.Shift(w, pc, "Insect"));          // 7th is too young
        Assert.Equal("Plain;Open", ForkForms.Available(w, pc));
        var (g, w2, eighth) = Setup(8, 0, "CityShape"); using var gx = g;
        Assert.Equal(ForkForms.Done, ForkForms.Shift(w2, eighth, "Insect"));
        Assert.Equal("swift", eighth.Locals.Strings[ForkForms.ActionLocal]);
        Assert.Equal("Insect;Plain;Open", ForkForms.Available(w2, eighth));
        Assert.Equal(ForkForms.Done, ForkForms.Shift(w2, eighth, ""));
        Assert.False(eighth.Locals.Strings.ContainsKey(ForkForms.ActionLocal));
        var (h, w3, plain) = Setup(20); using var hx = h;                               // no variant: only the open forms
        Assert.Equal(ForkForms.NotQualified, ForkForms.Shift(w3, plain, "Insect"));
        Assert.Equal("Plain;Open", ForkForms.Available(w3, plain));
    }

    [DataFact]
    public void ANotVariantBarsAndClassLevelsAddAndASwarmCannotBeCritted()
    {
        var (f, w, pc) = Setup(5, 0, "SubHalflingDruidL5"); using var fx = f;
        Assert.Equal(ForkForms.NotQualified, ForkForms.Shift(w, pc, "Open"));
        var (g, w2, mixed) = Setup(8, 4, "CityShape"); using var gx = g;               // 8 + 4 = 12 but only 12 Hit Dice, not 10: fine
        mixed.Classes[0].Level = 8;
        Assert.Equal(ForkForms.Done, ForkForms.Shift(w2, mixed, "Swarm"));
        Assert.Equal(1, mixed.Locals.Ints[ForkForms.SwarmLocal]);
        Assert.Equal(2, mixed.Effects.Count(e => e.Tag == ForkForms.TagPrefix + "SWARM"));
        Assert.Equal(ForkForms.Done, ForkForms.Shift(w2, mixed, ""));
        Assert.False(mixed.Locals.Ints.ContainsKey(ForkForms.SwarmLocal));
        Assert.Equal(0, mixed.Effects.Count(e => e.Tag == ForkForms.TagPrefix + "SWARM"));
    }
}
