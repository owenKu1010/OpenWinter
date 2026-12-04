using OpenWinter.Game;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>G12: the lycanthrope's form table (the real rows, polymorph ids swapped for a stock one) through ForkForms.</summary>
public class ForkFormLycanTests
{
    [DataFact]
    public void TheLycanthropeFormTableGivesTheBookStatsAndPutsEveryChangeBack()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Lycan");
        var w = f.Server.World; w.EnableScripts(); var pc = session.Creature!;
        var src = new OpenWinter.Game.Persistence.MemorySource("lycan");
        src.Set(OpenWinter.Aurora.Resources.ResKey.Of(ForkForms.Table, OpenWinter.Aurora.Resources.ResType.TwoDA),
            System.Text.Encoding.UTF8.GetBytes("2DA V2.0\n\n" + Table));
        w.Resources.AddFirst(src); w.Resources.ClearCaches();
        int str = CreatureRules.AbilityScore(w, pc, 0), dex = CreatureRules.AbilityScore(w, pc, 1), con = CreatureRules.AbilityScore(w, pc, 2);

        Assert.Equal(ForkForms.Done, ForkForms.Shift(w, pc, "AcqWolfHybrid"));                  // keep mode: gear and casting stay
        Assert.Equal("AcqWolfHybrid", ForkForms.Current(pc));
        Assert.Equal(str + 2, CreatureRules.AbilityScore(w, pc, 0));
        Assert.Equal(dex + 4, CreatureRules.AbilityScore(w, pc, 1));
        Assert.Equal(con + 4, CreatureRules.AbilityScore(w, pc, 2));
        Assert.Equal("OW_NO_VERBAL", pc.Locals.Strings[ForkForms.CastLocal]);                   // a hybrid casts without speaking
        Assert.Equal(1, pc.Locals.Ints["OW_TRIP_BITE"]);                                        // the wolf's bite trips (request 365)

        Assert.Equal(ForkForms.Done, ForkForms.Shift(w, pc, ""));                               // back to human: all of it goes
        Assert.Equal(str, CreatureRules.AbilityScore(w, pc, 0));
        Assert.Equal(dex, CreatureRules.AbilityScore(w, pc, 1));
        Assert.Equal(con, CreatureRules.AbilityScore(w, pc, 2));
        Assert.False(pc.Locals.Ints.ContainsKey("OW_TRIP_BITE"));

        Assert.Equal(ForkForms.Done, ForkForms.Shift(w, pc, "AcqRatHybrid"));                   // the rat's bite carries filth fever (disease row 4)
        Assert.Equal(4, pc.Locals.Ints["OW_BITE_DISEASE"]);
        Assert.Equal(ForkForms.Done, ForkForms.Shift(w, pc, ""));
        Assert.False(pc.Locals.Ints.ContainsKey("OW_BITE_DISEASE"));

        Assert.Equal(ForkForms.Done, ForkForms.Shift(w, pc, "NatBearHybrid"));                  // a bear is large: Str +16 Con +8 in the book
        Assert.True(CreatureRules.AbilityScore(w, pc, 0) >= str + 12);
        Assert.True(CreatureRules.AbilityScore(w, pc, 2) >= con + 8);
        Assert.Equal(4, pc.Size);
        Assert.Equal(ForkForms.Done, ForkForms.Shift(w, pc, ""));
        Assert.Equal(ForkForms.NoSuchForm, ForkForms.Shift(w, pc, "NatDragonHybrid"));
    }

    const string Table =
        "Label Mode Poly Appearance Size Str Dex Con NatAC DR DRBypass Resist Feats Natural Specials Cast Gear Control Rest\n" +
        "0 NatWolfHybrid keep **** **** **** 2 4 4 **** 10 silver **** 28300;28301 **** OW_TRIP_BITE=1 OW_NO_VERBAL keep free stay\n" +
        "1 NatWolfAnimal poly 2 **** **** 2 4 4 **** 10 silver **** **** **** OW_TRIP_BITE=1 OW_NO_VERBAL;OW_NO_SOMATIC;OW_NO_MATERIAL away free stay\n" +
        "2 AcqWolfHybrid keep **** **** **** 2 4 4 **** 5 silver **** 28300;28301 **** OW_TRIP_BITE=1 OW_NO_VERBAL keep hybrid:15;animal:15@full,20;human:25@full,20 stay\n" +
        "3 AcqWolfAnimal poly 2 **** **** 2 4 4 **** 5 silver **** **** **** OW_TRIP_BITE=1 OW_NO_VERBAL;OW_NO_SOMATIC;OW_NO_MATERIAL away hybrid:15;animal:15@full,20;human:25@full,20 stay\n" +
        "4 NatBearHybrid keep **** **** 4 16 2 8 **** 10 silver **** 28300;28301 **** **** OW_NO_VERBAL ruin_if_bigger free stay\n" +
        "5 NatBearAnimal poly 2 **** 4 16 2 8 **** 10 silver **** **** **** OW_GRAB=1 OW_NO_VERBAL;OW_NO_SOMATIC;OW_NO_MATERIAL ruin_if_bigger free stay\n" +
        "6 AcqBearHybrid keep **** **** 4 16 2 8 **** 5 silver **** 28300;28301 **** **** OW_NO_VERBAL ruin_if_bigger hybrid:15;animal:15@full,20;human:25@full,20 stay\n" +
        "7 AcqBearAnimal poly 2 **** 4 16 2 8 **** 5 silver **** **** **** OW_GRAB=1 OW_NO_VERBAL;OW_NO_SOMATIC;OW_NO_MATERIAL ruin_if_bigger hybrid:15;animal:15@full,20;human:25@full,20 stay\n" +
        "8 NatBoarHybrid keep **** **** **** 4 **** 6 **** 10 silver **** 28300;28301 **** OW_FEROCITY=1 OW_NO_VERBAL keep free stay\n" +
        "9 NatBoarAnimal poly 2 **** **** 4 **** 6 **** 10 silver **** **** **** OW_FEROCITY=1 OW_NO_VERBAL;OW_NO_SOMATIC;OW_NO_MATERIAL away free stay\n" +
        "10 AcqBoarHybrid keep **** **** **** 4 **** 6 **** 5 silver **** 28300;28301 **** OW_FEROCITY=1 OW_NO_VERBAL keep hybrid:15;animal:15@full,20;human:25@full,20 stay\n" +
        "11 AcqBoarAnimal poly 2 **** **** 4 **** 6 **** 5 silver **** **** **** OW_FEROCITY=1 OW_NO_VERBAL;OW_NO_SOMATIC;OW_NO_MATERIAL away hybrid:15;animal:15@full,20;human:25@full,20 stay\n" +
        "12 NatRatHybrid keep **** **** **** **** 6 2 **** 10 silver **** 28300;28301 **** OW_BITE_DISEASE=4 OW_NO_VERBAL keep free stay\n" +
        "13 NatRatAnimal poly 2 **** **** **** 6 2 **** 10 silver **** **** **** OW_BITE_DISEASE=4 OW_NO_VERBAL;OW_NO_SOMATIC;OW_NO_MATERIAL away free stay\n" +
        "14 AcqRatHybrid keep **** **** **** **** 6 2 **** 5 silver **** 28300;28301 **** OW_BITE_DISEASE=4 OW_NO_VERBAL keep hybrid:15;animal:15@full,20;human:25@full,20 stay\n" +
        "15 AcqRatAnimal poly 2 **** **** **** 6 2 **** 5 silver **** **** **** OW_BITE_DISEASE=4 OW_NO_VERBAL;OW_NO_SOMATIC;OW_NO_MATERIAL away hybrid:15;animal:15@full,20;human:25@full,20 stay\n" +
        "16 NatTigerHybrid keep **** **** 4 12 4 6 **** 10 silver **** 28300;28301 **** **** OW_NO_VERBAL ruin_if_bigger free stay\n" +
        "17 NatTigerAnimal poly 2 **** 4 12 4 6 **** 10 silver **** **** **** OW_GRAB=1;OW_POUNCE=1;OW_RAKE=1d8 OW_NO_VERBAL;OW_NO_SOMATIC;OW_NO_MATERIAL ruin_if_bigger free stay\n" +
        "18 AcqTigerHybrid keep **** **** 4 12 4 6 **** 5 silver **** 28300;28301 **** **** OW_NO_VERBAL ruin_if_bigger hybrid:15;animal:15@full,20;human:25@full,20 stay\n" +
        "19 AcqTigerAnimal poly 2 **** 4 12 4 6 **** 5 silver **** **** **** OW_GRAB=1;OW_POUNCE=1;OW_RAKE=1d8 OW_NO_VERBAL;OW_NO_SOMATIC;OW_NO_MATERIAL ruin_if_bigger hybrid:15;animal:15@full,20;human:25@full,20 stay\n";
}
