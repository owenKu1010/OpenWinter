using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Skills;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// fork_classextend.2da (request 226): class features going on past the class's table by their interval (DMG ch.6
/// epic classes), the bonus feats that take over from the class's own, and the catch-up of characters already past it.
/// </summary>
public class ForkClassExtendTests
{
    const int Fighter = 4, Rogue = 8, Ranger = 7;
    const int Sneak11 = 600, Sneak12 = 601, Sneak13 = 602, Toughness = 40, Dodge = 41;

    static World Make(bool classic = false, bool table = true)
    {
        var rm = new ResMan(new GamePaths("", ""));
        var src = new MemorySource("class extend");
        void Set(string name, string text) => src.Set(ResKey.Of(name, ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n" + text));
        Set("classes", """
    Label FeatsTable BonusFeatsTable
0   **** **** ****
4   Fighter cls_feat_fight cls_bfeat_fight
7   Ranger **** ****
8   Rogue **** ****
""");
        // The fighter's own table goes on giving a bonus feat at every even level, as NWN's does to 40.
        Set("cls_bfeat_fight", "    Bonus\n" + string.Concat(Enumerable.Range(1, 40).Select(l => $"{l - 1}  {(l % 2 == 0 ? 1 : 0)}\n")));
        Set("cls_feat_fight", $"    FeatLabel FeatIndex List GrantedOnLevel\n0   Tough {Toughness} 1 -1\n1   Dodge {Dodge} 1 -1\n");
        Set("feat", $"    LABEL FEAT GAINMULTIPLE\n{Toughness} Toughness 1 0\n{Dodge} Dodge 1 0\n{Sneak11} Sneak11 1 0\n{Sneak12} Sneak12 1 0\n{Sneak13} Sneak13 1 0\n");
        if (table)
            Set(ForkClassExtend.Table, $"""
    Class Effect Feat Start Every Amount Cap Pick
0   {Fighter} BONUS_FEAT **** 22 2 1 **** 0
1   {Rogue} sneak_dice {Sneak11} 21 2 1 25 0
2   {Rogue} trap_sense **** 21 3 1 **** 0
3   {Ranger} favored_enemy_pick **** 25 5 1 **** 1
4   {Rogue} BONUS_FEAT **** 24 4 1 **** 0
""");
        SparseRows.Densify(src);
        rm.Add(src);
        var w = new World(rm);
        if (classic) w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        return w;
    }

    static Creature Pc(World w, params (int Class, int Level)[] classes)
    {
        var c = new Creature { Template = new GffStruct() };
        foreach (var (cls, level) in classes) c.Classes.Add(new CreatureClass { Class = cls, Level = level });
        w.Register(c);
        return c;
    }

    [Fact]
    public void NumbersGrowByTheirInterval()
    {
        var w = Make();
        Assert.Equal(0, ForkClassExtend.Value(w, Pc(w, (Rogue, 20)), Rogue, "trap_sense"));
        Assert.Equal(1, ForkClassExtend.Value(w, Pc(w, (Rogue, 21)), Rogue, "trap_sense"));
        Assert.Equal(1, ForkClassExtend.Value(w, Pc(w, (Rogue, 23)), Rogue, "trap_sense"));
        Assert.Equal(4, ForkClassExtend.Value(w, Pc(w, (Rogue, 30)), Rogue, "TRAP_SENSE"));
        Assert.Equal(3, ForkClassExtend.Value(w, Pc(w, (Rogue, 40)), Rogue, "sneak_dice"));          // Cap 25: 21, 23, 25
        Assert.Null(ForkClassExtend.Value(w, Pc(w, (Rogue, 30)), Rogue, "rage_per_day"));
    }

    /// <summary>Request 249 (CAr): a prestige class's levels past 10 count half for its save DCs, under the tabletop rules only.</summary>
    [Fact]
    public void PrestigeLevelsPastTenCountHalfForSaveDCs()
    {
        const int Prestige = 300;
        World Build(bool classic)
        {
            var rm = new ResMan(new GamePaths("", ""));
            var src = new MemorySource("dc level");
            src.Set(ResKey.Of("classes", ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n    Label EpicLevel\n4   Fighter -1\n300 Kensai 10\n"));
            SparseRows.Densify(src);
            rm.Add(src);
            var w = new World(rm);
            if (classic) w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
            return w;
        }
        var pnp = Build(false);
        Assert.Equal(10, ForkClassExtend.DCLevel(pnp, Pc(pnp, (Prestige, 10)), Prestige));
        Assert.Equal(10, ForkClassExtend.DCLevel(pnp, Pc(pnp, (Prestige, 11)), Prestige));
        Assert.Equal(12, ForkClassExtend.DCLevel(pnp, Pc(pnp, (Prestige, 14)), Prestige));
        Assert.Equal(15, ForkClassExtend.DCLevel(pnp, Pc(pnp, (Prestige, 20)), Prestige));
        Assert.Equal(20, ForkClassExtend.DCLevel(pnp, Pc(pnp, (Fighter, 20)), Fighter));    // base classes count every level
        Assert.Equal(0, ForkClassExtend.DCLevel(pnp, Pc(pnp, (Fighter, 20)), Prestige));
        var classic = Build(true);
        Assert.Equal(14, ForkClassExtend.DCLevel(classic, Pc(classic, (Prestige, 14)), Prestige));
    }

    /// <summary>Request 252 (DMG ch.6, CAr): a ten-level prestige class goes on past 10 for an epic character, under the tabletop rules only.</summary>
    [Fact]
    public void TenLevelPrestigeClassesGoOnForEpicCharacters()
    {
        const int Prestige = 300, Short = 301;
        World Build(bool classic)
        {
            var rm = new ResMan(new GamePaths("", ""));
            var src = new MemorySource("epic prestige");
            src.Set(ResKey.Of("classes", ResType.TwoDA), Encoding.UTF8.GetBytes(
                "2DA V2.0\n\n    Label Name EpicLevel MaxLevel PlayerClass\n4   Fighter 1 -1 0 1\n300 Kensai 2 10 10 1\n301 Short 3 5 5 1\n"));
            SparseRows.Densify(src);
            rm.Add(src);
            var w = new World(rm);
            if (classic) w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
            return w;
        }
        ClassPrerequisite Max(World w, int cls, params (int Class, int Level)[] classes) =>
            ProgressionRules.Prerequisites(w, Pc(w, classes), cls).Single(p => p.Type == "CLASSMAX");

        var pnp = Build(false);
        Assert.True(Max(pnp, Prestige, (Fighter, 5), (Prestige, 9)).Met);                   // below 10: as before
        var notEpic = Max(pnp, Prestige, (Fighter, 9), (Prestige, 10));                       // level 20 after the level-up
        Assert.Equal((21, 20, false), (notEpic.Need, notEpic.Have, notEpic.Met));
        Assert.True(notEpic.Blocks);
        var epic = Max(pnp, Prestige, (Fighter, 10), (Prestige, 10));
        Assert.Equal((21, 21, true), (epic.Need, epic.Have, epic.Met));
        Assert.True(Max(pnp, Prestige, (Fighter, 10), (Prestige, 25)).Met);
        Assert.False(Max(pnp, Short, (Fighter, 20), (Short, 5)).Met);                          // a five-level class stays capped
        var classic = Build(true);
        var capped = Max(classic, Prestige, (Fighter, 20), (Prestige, 10));
        Assert.Equal((10, 10, false), (capped.Need, capped.Have, capped.Met));
    }

    [Fact]
    public void ClassicRulesAndNoTableKeepTheTables()
    {
        foreach (var w in new[] { Make(classic: true), Make(table: false) })
        {
            var c = Pc(w, (Rogue, 30));
            Assert.Null(ForkClassExtend.Value(w, c, Rogue, "trap_sense"));
            Assert.Empty(ForkClassExtend.DueFeats(w, c, Rogue, 30));
            Assert.Null(ForkClassExtend.BonusFeatSlots(w, c, Fighter, 22));
            Assert.False(ForkClassExtend.Settle(w, c));
        }
    }

    [Fact]
    public void FeatRowsGiveConsecutiveFeats()
    {
        var w = Make();
        var c = Pc(w, (Rogue, 23));
        Assert.Equal([Sneak11, Sneak12], ForkClassExtend.DueFeats(w, c, Rogue, 23));
        c.Feats.Add(Sneak11);
        Assert.Equal([Sneak12, Sneak13], ForkClassExtend.DueFeats(w, c, Rogue, 30));
    }

    /// <summary>DMG p.207: the fighter's own bonus feats stop; epic bonus feats come every 2 levels from 22.</summary>
    [Fact]
    public void ABonusFeatRowTakesOverFromTheClassTable()
    {
        var w = Make();
        var c = Pc(w, (Fighter, 20));
        Assert.Null(ForkClassExtend.BonusFeatSlots(w, c, Fighter, 20));                    // from 22 − 2 + 1 = 21 on
        Assert.Equal([0, 1, 0, 1], new[] { 21, 22, 23, 24 }.Select(l => ForkClassExtend.BonusFeatSlots(w, c, Fighter, l)!.Value));
        // The rogue's own table gives nothing past 20; its row gives one at 24, 28, ...
        Assert.Equal([0, 0, 1, 0, 1], new[] { 21, 23, 24, 25, 28 }.Select(l => ForkClassExtend.BonusFeatSlots(w, c, Rogue, l)!.Value));
    }

    /// <summary>Option 2 the user chose: a character already past the table catches up at login, only gaining.</summary>
    [Fact]
    public void ACharacterAlreadyPastTheTableCatchesUpOnce()
    {
        var w = Make();
        var c = Pc(w, (Rogue, 28), (Ranger, 30));
        Assert.True(ForkClassExtend.Settle(w, c));
        Assert.Contains(Sneak11, c.Feats);
        Assert.Contains(Sneak13, c.Feats);
        Assert.Equal(2, ForkClassExtend.OwedPicks(c, Rogue, ForkClassExtend.BonusFeat));     // 24, 28: the rogue's table gave none
        Assert.Equal(2, ForkClassExtend.OwedPicks(c, Ranger, "favored_enemy_pick"));         // 25, 30
        Assert.Equal(new HashSet<int> { Sneak11, Sneak12, Sneak13 }, ForkClassExtend.GivenOutsideLevels(c));
        Assert.False(ForkClassExtend.Settle(w, c));                                         // settled: nothing more
        Assert.Equal(2, ForkClassExtend.OwedPicks(c, Rogue, ForkClassExtend.BonusFeat));
    }

    /// <summary>The fighter's old table already gave a bonus feat at every even level: nothing is owed for those.</summary>
    [Fact]
    public void BonusFeatsTheOldTableGaveAreNotOwedAgain()
    {
        var w = Make();
        var c = Pc(w, (Fighter, 30));
        ForkClassExtend.Settle(w, c);
        Assert.Equal(0, ForkClassExtend.OwedPicks(c, Fighter, ForkClassExtend.BonusFeat));
    }

    [Fact]
    public void OwedPicksAreSettledByScripts()
    {
        var w = Make();
        var c = Pc(w, (Fighter, 30), (Ranger, 25));
        c.Locals.Ints[ForkClassExtend.OwedLocal + Fighter + "_" + ForkClassExtend.BonusFeat] = 1;
        ForkClassExtend.Settle(w, c);
        Assert.Equal(2, ForkClassExtend.PickBonusFeat(w, c, Fighter, Sneak11));             // not a fighter bonus feat
        Assert.Equal(1, ForkClassExtend.PickBonusFeat(w, c, Fighter, Toughness));
        Assert.Contains(Toughness, c.Feats);
        Assert.Contains(Toughness, ForkClassExtend.GivenOutsideLevels(c));
        Assert.Equal(-1, ForkClassExtend.PickBonusFeat(w, c, Fighter, Dodge));              // nothing owed now
        Assert.Equal(1, ForkClassExtend.Paid(w, c, Ranger, "favored_enemy_pick"));
        Assert.Equal(-1, ForkClassExtend.Paid(w, c, Ranger, "favored_enemy_pick"));
    }

    [Fact]
    public void ALevelOwesItsPicksAndPaysTheBonusFeatsItUsed()
    {
        var w = Make();
        var c = Pc(w, (Ranger, 35), (Fighter, 22));
        var entry = new GffStruct();
        ForkClassExtend.Levelled(w, c, Ranger, 35, 0, entry);
        Assert.Equal(1, ForkClassExtend.OwedPicks(c, Ranger, "favored_enemy_pick"));
        Assert.Equal(1, entry.GetInt(ForkClassExtend.MarkField));
        c.Locals.Ints[ForkClassExtend.OwedLocal + Fighter + "_" + ForkClassExtend.BonusFeat] = 2;
        Assert.Equal(2, ForkClassExtend.OwedBonusFeats(w, c, Fighter));
        var fighterEntry = new GffStruct();
        ForkClassExtend.Levelled(w, c, Fighter, 22, 2, fighterEntry);
        Assert.Equal(0, ForkClassExtend.OwedBonusFeats(w, c, Fighter));
        Assert.Equal(2, fighterEntry.GetInt(ForkClassExtend.OwedField));
        Assert.False(ForkClassExtend.Settle(w, c));                                         // the levels count as settled
    }
}
