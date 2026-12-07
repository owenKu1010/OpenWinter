using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Aurora.Formats;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 372: fork_monster's Templates and Form columns.</summary>
public class ForkMonsterTemplateTests
{
    static (ModuleTransitionTests.Fixture F, World W) Setup()
    {
        var f = new ModuleTransitionTests.Fixture();
        f.Join("Host");
        var w = f.Server.World; w.EnableScripts();
        var src = new OpenWinter.Game.Persistence.MemorySource("monster372");
        void Put(string name, string body) => src.Set(OpenWinter.Aurora.Resources.ResKey.Of(name, OpenWinter.Aurora.Resources.ResType.TwoDA),
            System.Text.Encoding.UTF8.GetBytes("2DA V2.0\n\n" + body));
        Put(ForkMonster.Table, "  Label ResRef Appearance Templates Form\n" +
            "0 Were were_a **** LycanA;LycanB;Nope;LycanA Hybrid\n" +
            "1 Plain plain_a **** **** ****\n" +
            "2 Clash clash_a **** LycanA;LycanC ****\n");
        Put(ForkTemplates.Table, "  Label LA Kind Excludes Races Types\n" +
            "0 LycanA 0 1 **** **** ****\n" +
            "1 LycanB 0 1 **** **** ****\n" +
            "2 LycanC 0 1 LycanA **** ****\n");
        Put(ForkForms.Table, "  Label Mode Poly Appearance Size\n0 Hybrid keep **** 5 4\n");
        w.Resources.AddFirst(src); w.Resources.ClearCaches();
        return (f, w);
    }

    static Creature Make(World w, string resRef)
    {
        var c = w.Creatures.FromTemplate(new GffStruct());
        c.ResRef = resRef;
        return c;
    }

    [DataFact]
    public void ATemplateWithIncorporealMakesTheCreatureIncorporealWhileItIsCarried()
    {
        var (f, w) = Setup(); using var fx = f;
        var src = new OpenWinter.Game.Persistence.MemorySource("incorporeal533");
        src.Set(OpenWinter.Aurora.Resources.ResKey.Of(ForkTemplates.Table, OpenWinter.Aurora.Resources.ResType.TwoDA),
            System.Text.Encoding.UTF8.GetBytes("2DA V2.0\n\n  Label LA Kind Excludes Races Types Incorporeal\n0 Ghostly 0 2 **** **** **** 1\n"));
        w.Resources.AddFirst(src); w.Resources.ClearCaches();
        var c = Make(w, "PLAIN_A");
        Assert.False(OpenWinter.Game.Combat.ForkIncorporeal.Is(w, c));
        Assert.Equal(ForkTemplates.Done, ForkTemplates.Apply(w, c, "Ghostly"));
        Assert.True(OpenWinter.Game.Combat.ForkIncorporeal.Is(w, c));
        Assert.Equal(1, ForkTemplates.Remove(w, c, "Ghostly"));
        Assert.False(OpenWinter.Game.Combat.ForkIncorporeal.Is(w, c));
    }

    [DataFact]
    public void ARowsTemplatesAndFormAreLaidOnTheMonster()
    {
        var (f, w) = Setup(); using var fx = f;
        var c = Make(w, "WERE_A");
        ForkMonster.FromTable(w, c);
        Assert.True(ForkTemplates.Has(c, "LycanA"));
        Assert.True(ForkTemplates.Has(c, "LycanB"));
        Assert.Equal(2, ForkTemplates.Of(c).Count);                   // the unknown label and the repeat are passed over
        Assert.Equal("Hybrid", ForkForms.Current(c));
        Assert.Equal(5, c.AppearanceType);
        ForkMonster.FromTable(w, c);                                  // once only
        Assert.Equal(2, ForkTemplates.Of(c).Count);

        var plain = Make(w, "PLAIN_A");
        ForkMonster.FromTable(w, plain);
        Assert.Empty(ForkTemplates.Of(plain));
        Assert.Equal("", ForkForms.Current(plain));
    }

    [DataFact]
    public void ATemplateItAlreadyHasOrCantStandBesideIsPassedOver()
    {
        var (f, w) = Setup(); using var fx = f;
        var c = Make(w, "CLASH_A");
        ForkMonster.FromTable(w, c);
        Assert.True(ForkTemplates.Has(c, "LycanA"));
        Assert.False(ForkTemplates.Has(c, "LycanC"));                 // LycanC excludes LycanA

        var given = Make(w, "WERE_A");
        ForkTemplates.Apply(w, given, "LycanA");                      // a script gave it first
        ForkForms.Shift(w, given, "Hybrid");
        ForkMonster.FromTable(w, given);
        Assert.Equal(2, ForkTemplates.Of(given).Count);
        Assert.Equal("Hybrid", ForkForms.Current(given));
    }
}
