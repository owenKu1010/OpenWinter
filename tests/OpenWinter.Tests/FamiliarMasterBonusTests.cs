using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>What a tabletop familiar (prc_familiar.2da) gives its master, as long as it is with it.</summary>
public class FamiliarMasterBonusTests
{
    const int Bat = 1, Rat = 4, Toad = 10, Listen = 6;

    static World Make()
    {
        var rm = new ResMan(new GamePaths("", ""));
        var src = new MemorySource("familiar bonus");
        src.Set(ResKey.Of("prc_familiar", ResType.TwoDA), Encoding.UTF8.GetBytes("""
2DA V2.0

    NAME STRREF BASERESREF BONUS PARAM1 PARAM2
0   **** **** **** **** **** ****
1   Bat 1 prc_pnpfam_bat sk 6 3
2   Hawk 1 prc_pnpfam_hawk **** **** ****
3   Raven 1 prc_pnpfam_raven sk 20 3
4   Rat 2 prc_pnpfam_rat sv 1 3
5   **** **** **** **** **** ****
6   **** **** **** **** **** ****
7   **** **** **** **** **** ****
8   **** **** **** **** **** ****
9   **** **** **** **** **** ****
10  Toad **** **** hp 3 ****
"""));
        rm.Add(src);
        return new World(rm);
    }

    static (Creature Master, Creature Familiar) With(World w, int familiar, int pnp = 1, System.Numerics.Vector3 away = default)
    {
        var area = new Area();
        w.Register(area);
        var m = new Creature { FamiliarType = familiar };
        m.Locals.Ints[FamiliarTables.PnpLocal] = pnp;
        w.Register(m);
        var f = new Creature { Master = m.Id, AssociateType = NwRules.AssociateFamiliar };
        w.Register(f);
        w.AddToArea(m, area, default, 0, exact: true);
        w.AddToArea(f, area, away, 0, exact: true);
        return (m, f);
    }

    [Fact]
    public void TheTableSaysWhatAndTheBookHowMuch()
    {
        var w = Make();
        Assert.Equal(("sk", Listen, 3), FamiliarTables.MasterBonus(w, Bat));
        Assert.Equal(("sv", 1, 2), FamiliarTables.MasterBonus(w, Rat));   // +2 in the 3.5 rules, 3 in the table
        Assert.Equal(("hp", 0, 3), FamiliarTables.MasterBonus(w, Toad));
        Assert.Null(FamiliarTables.MasterBonus(w, 2));
        Assert.Null(FamiliarTables.MasterBonus(w, 99));
    }

    [Fact]
    public void OnlyWhatTheFamiliarGives()
    {
        var w = Make();
        var (m, _) = With(w, Rat, away: new(10, 0, 0));
        Assert.Equal(2, FamiliarTables.MasterBonus(w, m, "sv", NwRules.SaveFort));
        Assert.Equal(0, FamiliarTables.MasterBonus(w, m, "sv", NwRules.SaveWill));
        Assert.Equal(0, FamiliarTables.MasterBonus(w, m, "sk", Listen));
        Assert.Equal(0, FamiliarTables.MasterBonus(w, m, "hp"));
    }

    [Fact]
    public void OnlyWhileTheFamiliarIsThereAndAlive()
    {
        var w = Make();
        var (m, f) = With(w, Bat, away: new(10, 0, 0));
        Assert.Equal(3, FamiliarTables.MasterBonus(w, m, "sk", Listen));
        f.IsDead = true;
        Assert.Equal(0, FamiliarTables.MasterBonus(w, m, "sk", Listen));
        f.IsDead = false;
        m.Area!.Objects.Remove(f);
        Assert.Equal(0, FamiliarTables.MasterBonus(w, m, "sk", Listen));
    }

    [Fact]
    public void TheGamesOwnFamiliarsGiveNothing()
    {
        var w = Make();
        var (m, _) = With(w, Rat, pnp: 0);
        Assert.Equal(0, FamiliarTables.MasterBonus(w, m, "sv", NwRules.SaveFort));
    }

    [Fact]
    public void TheBonusOfPrcsOwnScriptCountsOnce()
    {
        var w = Make();
        var (m, _) = With(w, Rat);
        m.Effects.Add(new Effect { Type = NwRules.EffectSavingThrowIncrease, SpellId = 318 });
        Assert.Equal(0, FamiliarTables.MasterBonus(w, m, "sv", NwRules.SaveFort));
    }

    [Fact]
    public void AlertnessWithinReach()
    {
        var w = Make();
        var (m, f) = With(w, Rat);
        Assert.Equal(2, FamiliarTables.MasterBonus(w, m, "sk", Listen));
        f.Position = new(10, 0, 0);
        Assert.Equal(0, FamiliarTables.MasterBonus(w, m, "sk", Listen));
    }
}
