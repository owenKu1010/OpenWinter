using System.Numerics;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>What a plane's time and morphic traits do (DMG 3.5 p.148).</summary>
public class ForkPlaneTraitsTests
{
    const int Human = 6;

    static World Make()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        return new World(rm);
    }

    static Area Add(World w, string plane, string column = "", string value = "")
    {
        var a = new Area { ResRef = "a" + w.Areas.Count };
        a.Locals.Strings["OW_PLANE"] = plane;
        if (column.Length > 0) a.Locals.Strings["OW_PLANE_" + column] = value;
        w.Register(a);
        w.Areas.Add(a);
        return a;
    }

    static Creature Put(World w, Area a, int hp = 100)
    {
        var c = new Creature { Race = Human };
        c.Abilities[NwRules.AbilityCon] = 10;
        c.Abilities[NwRules.AbilityStr] = 10;
        c.BaseHitPoints = hp;
        c.MaxHitPoints = c.CurrentHitPoints = hp;
        w.Register(c);
        w.AddToArea(c, a, new Vector3(1, 1, 0), 0);
        CreatureRules.SyncHitPoints(w, c);
        return c;
    }

    [DataFact]
    public void WhereTimeDoesNotPassRestHealsNothingButSpellsComeBack()
    {
        var w = Make();
        var astral = Put(w, Add(w, "astral"));                                    // timeless
        var home = Put(w, Add(w, "material"));
        Assert.True(ForkPlaneTraits.Timeless(w, astral));
        Assert.False(ForkPlaneTraits.Timeless(w, home));
        foreach (var c in new[] { astral, home })
        {
            c.CurrentHitPoints = 40;
            Nonlethal.Add(w, c, 5);
            CreatureRules.Rest(w, c);
        }
        Assert.Equal((40, 5), (astral.CurrentHitPoints, Nonlethal.Of(astral)));
        Assert.Equal((100, 0), (home.CurrentHitPoints, Nonlethal.Of(home)));
    }

    [DataFact]
    public void WhereTimeDoesNotPassThirstWaitsAndComesAllAtOnceOnLeaving()
    {
        var w = Make();
        var weather = w.System<ForkWeatherSystem>();
        weather.Dice = _ => 1;
        var astral = Add(w, "astral");
        var desert = Add(w, "material");
        astral.Locals.Ints["OW_DRY"] = desert.Locals.Ints["OW_DRY"] = 1;
        var c = Put(w, astral);
        c.Player = new PlayerSession { Connection = OpenWinter.Net.LoopbackConnection.CreatePair().Item2 };   // only players' needs are kept
        double day = 24 * w.Clock.HourMs / 1000.0;
        weather.Pass(c, day);
        Assert.False(c.Locals.Floats.ContainsKey(ForkWeatherSystem.DryLocal));
        Assert.Equal((float)day, c.Locals.Floats[ForkPlaneTraits.OwedLocal], 1);

        w.AddToArea(c, desert, new Vector3(1, 1, 0), 0);
        weather.Pass(c, 1);
        Assert.False(c.Locals.Floats.ContainsKey(ForkPlaneTraits.OwedLocal));
        Assert.Equal(24f, c.Locals.Floats[ForkWeatherSystem.DryLocal], 1);
    }

    [DataFact]
    public void OnAStaticPlaneVisitorsCannotTouchNativesNorEasilyMoveThings()
    {
        var w = Make();
        var plane = Add(w, "material", "MORPHIC", "static");
        plane.Locals.Strings["OW_PLANE"] = "mechanus";
        var visitor = Put(w, plane);
        var native = Put(w, plane);
        native.Locals.Strings[ForkPlanes.HomeLocal] = "mechanus";
        var other = Put(w, plane);

        Assert.True(ForkPlaneTraits.StaticVisitor(w, visitor));
        Assert.False(ForkPlaneTraits.StaticVisitor(w, native));
        Assert.True(ForkPlaneTraits.Shielded(w, visitor, native));
        Assert.False(ForkPlaneTraits.Shielded(w, visitor, other));               // another visitor
        Assert.False(ForkPlaneTraits.Shielded(w, native, visitor));              // natives do as they will

        var dice = ForkPlaneTraits.Dice;
        try
        {
            ForkPlaneTraits.Dice = _ => 15;                                      // 15 + 0 < 16
            Assert.False(ForkPlaneTraits.CanMove(w, visitor));
            Assert.True(ForkPlaneTraits.CanMove(w, native));
            ForkPlaneTraits.Dice = _ => 16;
            Assert.True(ForkPlaneTraits.CanMove(w, visitor));
        }
        finally { ForkPlaneTraits.Dice = dice; }
    }

    [DataFact]
    public void WithTheRuleOffTimeAndStaticPlanesAreAsAnywhere()
    {
        var w = Make();
        var astral = Put(w, Add(w, "astral"));
        var visitor = Put(w, Add(w, "mechanus", "MORPHIC", "static"));
        w.PnpOffChoice = 1 << (int)PnpRule.PlaneTraits;
        Assert.False(ForkPlaneTraits.Timeless(w, astral));
        Assert.False(ForkPlaneTraits.StaticVisitor(w, visitor));
    }
}
