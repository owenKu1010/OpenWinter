using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// PnP familiars use PRC's prc_familiar table; classic NWN familiars use hen_familiar. PRC's table has
/// two rows without a blueprint (lizard/toad), so those must not be offered or summoned.
/// </summary>
public class FamiliarTablesTests
{
    static World Make(bool pnp = true)
    {
        var rm = new ResMan(new GamePaths("", ""));
        var src = new MemorySource("familiar tables");
        src.Set(ResKey.Of("hen_familiar", ResType.TwoDA), Encoding.UTF8.GetBytes("""
2DA V2.0

    NAME BASERESREF STRREF DESCRIPTION
0   Bat NW_FM_BAT 1 2
1   Pixie NW_FM_PIXI 3 4
"""));
        if (pnp)
            src.Set(ResKey.Of("prc_familiar", ResType.TwoDA), Encoding.UTF8.GetBytes("""
2DA V2.0

    NAME STRREF BASERESREF BONUS PARAM1 PARAM2
0   **** **** **** **** **** ****
1   Bat 100 prc_pnpfam_bat sk 6 3
2   Hawk 101 prc_pnpfam_hawk sk 17 3
9   Lizard **** **** sk 28 3
"""));
        rm.Add(src);
        return new World(rm);
    }

    [Fact]
    public void PnpTableIsUsedOnlyWhenAskedForAndAvailable()
    {
        var w = Make();
        Assert.True(FamiliarTables.PnpAvailable(w));
        Assert.Equal("prc_familiar", FamiliarTables.Resolve(w, true));
        Assert.Equal("hen_familiar", FamiliarTables.Resolve(w, false));

        var classicOnly = Make(pnp: false);
        Assert.False(FamiliarTables.PnpAvailable(classicOnly));
        Assert.Equal("hen_familiar", FamiliarTables.Resolve(classicOnly, true));
    }

    [Fact]
    public void ANewFamiliarFollowsTheTableThePlayerWasShown()
    {
        var w = Make();
        // The player picked row 0 (the bat) from the classic list; row 0 of PRC's table is blank.
        var shownClassic = new LevelChoice { PnpFamiliars = false, PnpFamiliarsSet = true, Familiar = 0 };
        Assert.False(FamiliarTables.NewRule(w, shownClassic));
        var shownPnp = new LevelChoice { PnpFamiliars = true, PnpFamiliarsSet = true, Familiar = 1 };
        Assert.True(FamiliarTables.NewRule(w, shownPnp));
        // A caller that does not say (old clients, scripts) follows the host.
        Assert.Equal(FamiliarTables.ForNew(w), FamiliarTables.NewRule(w, new LevelChoice()));
    }

    [Fact]
    public void MissingBlueprintRowsAreRejected()
    {
        var w = Make();
        Assert.Equal(1, FamiliarTables.Default(w, true));
        Assert.True(FamiliarTables.Valid(w, true, 1));
        Assert.False(FamiliarTables.Valid(w, true, 0));
        Assert.False(FamiliarTables.Valid(w, true, 9));
        Assert.True(FamiliarTables.Valid(w, false, 0));
    }

    [Fact]
    public void TheCreatureRemembersWhichTableItCameFrom()
    {
        var w = Make();
        var c = new Creature();
        Assert.False(FamiliarTables.IsPnp(w, c));
        c.Locals.Ints[FamiliarTables.PnpLocal] = 1;
        Assert.True(FamiliarTables.IsPnp(w, c));
        Assert.Equal("prc_familiar", FamiliarTables.For(w, c));

        var classicOnly = Make(pnp: false);
        var d = new Creature();
        d.Locals.Ints[FamiliarTables.PnpLocal] = 1;
        Assert.False(FamiliarTables.IsPnp(classicOnly, d));
        Assert.Equal("hen_familiar", FamiliarTables.For(classicOnly, d));
    }

    [Fact]
    public void LevelChoiceCarriesThePnpFlag()
    {
        var c = LevelChoice.FromJson(System.Text.Json.JsonDocument.Parse("{\"pnpFamiliars\":true,\"familiar\":3}").RootElement);
        Assert.True(c.PnpFamiliars);
        Assert.Equal(3, c.Familiar);
        var round = LevelChoice.FromJson(System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(c.ToJson())).RootElement);
        Assert.True(round.PnpFamiliars);
        Assert.Equal(3, round.Familiar);
    }
}
