using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>What a tabletop familiar has from its master, and which summoning is the engine's.</summary>
public class FamiliarStatsTests
{
    const int Wizard = 10, Beast = 20, Necro = 40;

    static World Make(bool prc = true)
    {
        var rm = new ResMan(new GamePaths("", ""));
        var src = new MemorySource("familiar stats");
        void Table(string name, string text) => src.Set(ResKey.Of(name, ResType.TwoDA), Encoding.UTF8.GetBytes(text));
        var classes = new StringBuilder("2DA V2.0\n\n    Label AttackBonusTable SavingThrowTable FeatsTable HitDie\n");
        for (int i = 0; i <= Necro; i++)
            classes.Append(i).Append(i switch
            {
                Wizard => " Wizard atk sav cls_feat_wiz 4\n",
                Beast => " MagicalBeast atk0 sav0 **** 10\n",
                Necro => " DreadNecromancer atk sav **** 6\n",
                _ => " **** **** **** **** ****\n",
            });
        Table("classes", classes.ToString());
        Table("cls_feat_wiz", "2DA V2.0\n\n    FeatLabel FeatIndex List GrantedOnLevel OnMenu\n0   Familiar " + NwRules.FeatSummonFamiliar + " 3 1 1\n");
        var atk = new StringBuilder("2DA V2.0\n\n    BAB\n");
        var sav = new StringBuilder("2DA V2.0\n\n    Level FortSave RefSave WillSave\n");
        for (int l = 1; l <= 20; l++)
        {
            atk.Append($"{l - 1} {l / 2}\n");
            sav.Append($"{l - 1} {l} {l / 3} {l / 3} {2 + l / 2}\n");
        }
        Table("atk", atk.ToString());
        Table("sav", sav.ToString());
        Table("atk0", "2DA V2.0\n\n    BAB\n0   1\n");
        Table("sav0", "2DA V2.0\n\n    Level FortSave RefSave WillSave\n0   1 2 2 0\n");
        if (prc) Table("prc_familiar", "2DA V2.0\n\n    NAME STRREF BASERESREF BONUS PARAM1 PARAM2\n0   **** **** **** **** **** ****\n1   Rat 1 prc_pnpfam_rat sv 1 3\n");
        rm.Add(src);
        return new World(rm);
    }

    static (Creature Master, Creature Familiar) Pair(World w, int level, int pnp = 1)
    {
        var m = new Creature { FamiliarType = 1, RulesInitialised = true, BaseHitPoints = 41 };
        m.Classes.Add(new CreatureClass { Class = Wizard, Level = level });
        m.Feats.Add(NwRules.FeatSummonFamiliar);
        m.Locals.Ints[FamiliarTables.PnpLocal] = pnp;
        m.Skills = new int[30];
        m.Skills[3] = 12;
        Array.Fill(m.Abilities, 10);
        w.Register(m);
        var f = new Creature { Master = m.Id, AssociateType = NwRules.AssociateFamiliar, RulesInitialised = true, BaseHitPoints = 1 };
        f.Classes.Add(new CreatureClass { Class = Beast, Level = 1 });
        Array.Fill(f.Abilities, 10);
        f.Abilities[NwRules.AbilityInt] = 3;
        w.Register(f);
        return (m, f);
    }

    [Theory]
    [InlineData(1, 0, 6)]
    [InlineData(2, 0, 6)]
    [InlineData(3, 1, 7)]
    [InlineData(11, 5, 11)]
    [InlineData(20, 9, 15)]
    public void NaturalArmourAndIntelligenceGrowWithTheMaster(int level, int armour, int intelligence)
    {
        var w = Make();
        var (_, f) = Pair(w, level);
        Assert.Equal(armour, FamiliarStats.NaturalArmor(w, f));
        Assert.Equal(intelligence, CreatureRules.BaseAbility(w, f, NwRules.AbilityInt));
    }

    [Fact]
    public void AttackSavesSkillsAndHitPointsComeFromTheMaster()
    {
        var w = Make();
        var (m, f) = Pair(w, 12);
        Assert.Equal(6, CreatureRules.BaseAttackBonus(w, f));
        Assert.Equal(4, CreatureRules.BaseSave(w, f, NwRules.SaveFort));
        Assert.Equal(8, CreatureRules.BaseSave(w, f, NwRules.SaveWill));
        Assert.Equal(12, FamiliarStats.Ranks(w, f, 3, 4));
        Assert.Equal(4, FamiliarStats.Ranks(w, f, 2, 4));
        Assert.Equal(CreatureRules.MaxHitPoints(w, m) / 2, CreatureRules.MaxHitPoints(w, f));
    }

    [Fact]
    public void ItsOwnSaveStaysWhenBetter()
    {
        var w = Make();
        var (_, f) = Pair(w, 1);
        Assert.Equal(2, CreatureRules.BaseSave(w, f, NwRules.SaveFort));
    }

    [Fact]
    public void SpellResistanceFromLevelEleven()
    {
        var w = Make();
        Assert.Equal(0, FamiliarStats.SpellResistance(w, Pair(w, 10).Familiar));
        Assert.Equal(16, FamiliarStats.SpellResistance(w, Pair(w, 11).Familiar));
    }

    [Fact]
    public void AClassicFamiliarKeepsItsOwn()
    {
        var w = Make();
        var (_, f) = Pair(w, 12, pnp: 0);
        Assert.Null(FamiliarStats.MasterOf(w, f));
        Assert.Equal(1, CreatureRules.BaseAttackBonus(w, f));
        Assert.Equal(3, CreatureRules.BaseAbility(w, f, NwRules.AbilityInt));
    }

    [Fact]
    public void TheMastersHitPointsAreFollowedWithoutKillingIt()
    {
        var w = Make();
        var (m, f) = Pair(w, 12);
        f.CurrentHitPoints = f.MaxHitPoints = CreatureRules.MaxHitPoints(w, f);
        f.CurrentHitPoints = 2;
        m.BaseHitPoints = 11;
        FamiliarStats.SyncHitPoints(w, f);
        Assert.Equal(5, f.MaxHitPoints);
        Assert.Equal(1, f.CurrentHitPoints);
    }

    [Fact]
    public void ClassesWithAFamiliarOfTheirOwnKeepTheScript()
    {
        var w = Make();
        var (m, _) = Pair(w, 5);
        Assert.False(FamiliarStats.HasOwnKind(w, m));
        var necro = new CreatureClass { Class = Necro, Level = 6 };
        m.Classes.Add(necro);
        Assert.False(FamiliarStats.HasOwnKind(w, m));
        necro.Level = 7;
        Assert.True(FamiliarStats.HasOwnKind(w, m));
    }

    [Fact]
    public void ALivingFamiliarIsNotMadeAnew()
    {
        var w = Make();
        var (m, f) = Pair(w, 5);
        Assert.True(FamiliarStats.SummonByFeat(w, m, NwRules.FeatSummonFamiliar, "NW_S2_Familiar"));
        Assert.False(f.IsDestroyed);
        Assert.Same(f, FamiliarStats.Of(w, m));
    }

    [Fact]
    public void OnlyPrcsScriptOfTheFeatIsReplaced()
    {
        var w = Make();
        var (m, _) = Pair(w, 5);
        Assert.False(FamiliarStats.SummonByFeat(w, m, NwRules.FeatSummonFamiliar, "my_familiar"));
        Assert.False(FamiliarStats.SummonByFeat(w, m, 5, "nw_s2_familiar"));
        var classic = Make(prc: false);
        Assert.False(FamiliarStats.SummonByFeat(classic, Pair(classic, 5).Master, NwRules.FeatSummonFamiliar, "nw_s2_familiar"));
    }
}
