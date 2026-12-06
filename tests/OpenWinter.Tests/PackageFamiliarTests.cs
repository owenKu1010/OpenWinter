using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// The recommended familiar (PackageBuilder) is a row of the table the level will be applied with (LevelApplier):
/// packages.2da's Associate is a classic hen_familiar row, and that row of PRC's prc_familiar is another animal.
/// </summary>
public class PackageFamiliarTests
{
    const int Wizard = 10;

    static World Make()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var src = new MemorySource("pnp familiars");
        src.Set(ResKey.Of("prc_familiar", ResType.TwoDA), Encoding.UTF8.GetBytes("""
2DA V2.0

    NAME STRREF BASERESREF BONUS PARAM1 PARAM2
0   **** **** **** **** **** ****
1   Bat 100 prc_pnpfam_bat sk 6 3
2   Hawk 101 prc_pnpfam_hawk sk 17 3
3   Cat 102 prc_pnpfam_cat sk 18 3
"""));
        rm.AddFirst(src);
        return new World(rm);
    }

    static LevelChoice Recommend(World w, LevelChoice partial)
    {
        var n = ProgressionTests.Spec(w, 6, Wizard);
        return PackageBuilder.Complete(w, ChargenRequests.Blank(w, n), partial);
    }

    [DataFact]
    public void AClassicChoiceTakesThePackagesFamiliar()
    {
        var w = Make();
        var ch = Recommend(w, new LevelChoice { Class = Wizard, PnpFamiliars = false, PnpFamiliarsSet = true });
        int assoc = w.Resources.TwoDA("packages").GetInt(ch.Package, "Associate", -1);
        Assert.True(ch.Familiar >= 0);
        Assert.Equal(FamiliarTables.Valid(w, false, assoc) ? assoc : FamiliarTables.Default(w, false), ch.Familiar);
    }

    [DataFact]
    public void AChoiceShownThePnpTableGetsOneOfItsRows()
    {
        var w = Make();
        var ch = Recommend(w, new LevelChoice { Class = Wizard, PnpFamiliars = true, PnpFamiliarsSet = true });
        Assert.Equal(FamiliarTables.Default(w, true), ch.Familiar);
        Assert.True(FamiliarTables.Valid(w, true, ch.Familiar));
    }

    [DataFact]
    public void AFamiliarAlreadyPickedIsKept()
    {
        var w = Make();
        var ch = Recommend(w, new LevelChoice { Class = Wizard, Familiar = 3, PnpFamiliars = true, PnpFamiliarsSet = true });
        Assert.Equal(3, ch.Familiar);
    }
}
