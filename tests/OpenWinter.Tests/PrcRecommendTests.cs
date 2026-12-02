using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Progression;
using Xunit;

namespace OpenWinter.Tests;

public class PrcRecommendTests
{
    static int Weigh(int cls, int level, int feat, params int[] owned) =>
        PrcRecommend.Weigh(cls, level, feat, owned, false, (2, 1));

    [Fact]
    public void MarshalAurasKeepToTheTable()
    {
        Assert.Equal(1, Weigh(PrcRecommend.Marshal, 3, 1919));
        Assert.Equal(1, Weigh(PrcRecommend.Marshal, 3, 1919, 1920));
        Assert.Equal(-1, Weigh(PrcRecommend.Marshal, 3, 1919, 1920, 1921));
        Assert.Equal(1, Weigh(PrcRecommend.Marshal, 3, 1872));
        Assert.Equal(-1, Weigh(PrcRecommend.Marshal, 3, 1872, 1936));
        Assert.Equal(-1, Weigh(PrcRecommend.Marshal, 3, 1839));
    }

    [Fact]
    public void DragonShamanAurasAndOneTotem()
    {
        int[] three = { 3953, 3954, 1895 };
        Assert.Equal(-1, Weigh(PrcRecommend.DragonShaman, 2, 3956, three));
        Assert.Equal(1, Weigh(PrcRecommend.DragonShaman, 3, 3956, three));
        Assert.Equal(-1, Weigh(PrcRecommend.DragonShaman, 3, 3956, 3953, 3954, 1895, 3963));
        Assert.Equal(1, Weigh(PrcRecommend.DragonShaman, 1, 3968));
        Assert.Equal(-1, Weigh(PrcRecommend.DragonShaman, 1, 3969, 3968));
    }

    [Fact]
    public void OnePickPerLevelClasses()
    {
        Assert.Equal(1, Weigh(PrcRecommend.Psion, 1, 3554));
        Assert.Equal(-1, Weigh(PrcRecommend.Psion, 1, 3555, 3554));
        Assert.Equal(1, Weigh(PrcRecommend.Wilder, 9, 26050, 3570));
        Assert.Equal(1, Weigh(PrcRecommend.Wilder, 9, 4868, 3570));
        Assert.Equal(-1, Weigh(PrcRecommend.Wilder, 9, 4868, 3570, 26050));
        Assert.Equal(0, Weigh(PrcRecommend.Wilder, 5, 26050, 3570));
        Assert.Equal(-1, Weigh(PrcRecommend.FavouredSoul, 3, 2237));
        Assert.Equal(1, Weigh(PrcRecommend.FavouredSoul, 10, 2238, 2237));
        Assert.Equal(-1, Weigh(PrcRecommend.Swordsage, 4, 2196, 2195));
        Assert.Equal(1, Weigh(PrcRecommend.Swordsage, 4, 2201, 2195));
        Assert.Equal(1, Weigh(PrcRecommend.Truenamer, 8, 2167));
        Assert.Equal(-1, Weigh(PrcRecommend.Truenamer, 7, 2167));
    }

    [Fact]
    public void FeatsThatNeedMoreThanTheTablesSay()
    {
        Assert.Equal(-1, Weigh(77, 3, 8869));
        Assert.Equal(0, Weigh(77, 3, 8869, 261));
        Assert.Equal(-1, Weigh(PrcRecommend.Truenamer, 3, 944));
        Assert.Equal(0, PrcRecommend.Weigh(10, 3, 944, Array.Empty<int>(), true, default));
        Assert.Equal(0, Weigh(4, 1, 40));
        Assert.Equal(-1, PrcRecommend.Weigh(4, 1, 41, Array.Empty<int>(), false, default, 14));
        Assert.Equal(0, PrcRecommend.Weigh(4, 1, 41, Array.Empty<int>(), false, default, 15));
        Assert.Equal(-1, PrcRecommend.Weigh(4, 1, 20, Array.Empty<int>(), false, default, 16));
    }

    /// <summary>An installed PRC8 module, or null where there is none.</summary>
    static string? Module => Path.Combine(TestData.Paths.UserRoot, "modules", "PRC8_Tester.mod") is var path && File.Exists(path) ? path : null;

    [DataFact]
    public void AnIncarnateIsNeutralOnOneAxisOnly()
    {
        if (Module is not { } module) return;
        var resources = ResMan.ForModule(TestData.Paths, module);
        try
        {
            var w = new World(resources);
            Assert.True(PrcRecommend.Applies(w));
            bool Ok(int lc, int ge) => ProgressionRules.AlignmentAllowed(w, PrcRecommend.Incarnate, lc, ge);
            Assert.False(Ok(50, 50));
            Assert.False(Ok(85, 85));
            Assert.True(Ok(85, 50));
            Assert.True(Ok(15, 50));
            Assert.True(Ok(50, 85));
            Assert.True(Ok(50, 15));
        }
        finally { foreach (var s in resources.Sources.OfType<IDisposable>().Distinct()) s.Dispose(); }
    }

    /// <summary>The recommended first level of a class with exact feat counts, or with maneuvers, is complete.</summary>
    [DataTheory]
    [InlineData(PrcRecommend.Marshal, 85, 85)]
    [InlineData(PrcRecommend.DragonShaman, 85, 85)]
    [InlineData(PrcRecommend.Psion, 85, 85)]
    [InlineData(PrcRecommend.Swordsage, 85, 85)]
    public void TheRecommendedFirstLevelFitsPrc(int cls, int lc, int ge)
    {
        if (Module is not { } module) return;
        var resources = ResMan.ForModule(TestData.Paths, module);
        try
        {
            var w = new World(resources);
            w.EnableScripts();
            var blank = ChargenRequests.Blank(w, new NewCharacter { Race = 6, LawChaos = lc, GoodEvil = ge, Abilities = new[] { 14, 14, 14, 14, 14, 14 }, Level = new LevelChoice { Class = cls } });
            var choice = PackageBuilder.Complete(w, blank, new LevelChoice { Class = cls });
            var plan = ProgressionRules.Plan(w, blank, choice);
            Assert.DoesNotContain(plan.Errors, e => e.Code is "feats-unspent" or "spells");
            foreach (int f in choice.Feats)
                Assert.True(PrcRecommend.Weigh(cls, 1, f, choice.Feats.Where(x => x != f).ToList(), false, PrcRecommend.MarshalAuras(w, 1)) >= 0, $"feat {f}");
        }
        finally { foreach (var s in resources.Sources.OfType<IDisposable>().Distinct()) s.Dispose(); }
    }

    /// <summary>
    /// Under the tabletop rules the fork's psionics teach PRC8's manifesters; the recommended level picks their
    /// powers from every level they can manifest (it used the spellbook table, found none past level 1, and the
    /// level-up was refused: "Choose 2 more power(s)").
    /// </summary>
    [DataTheory]
    [InlineData(PrcRecommend.Psion)]
    [InlineData(146)] // Psychic Warrior
    [InlineData(PrcRecommend.Wilder)]
    public void ARecommendedManifesterLevelPicksItsPowers(int cls)
    {
        // The 507 build's haks carry fork_psionics.2da; PRC8_Tester alone doesn't.
        var module = Path.Combine(TestData.Paths.UserRoot, "modules", "PRC8_Tester_507Classes.mod");
        if (!File.Exists(module)) return;
        var resources = ResMan.ForModule(TestData.Paths, module);
        try
        {
            var w = new World(resources);
            w.EnableScripts();
            var built = CharacterFactory.Build(w, ProgressionTests.Spec(w, 6, cls));
            Assert.True(built.Ok, string.Join("; ", built.Errors));
            var c = w.Creatures.FromTemplate(Aurora.Formats.Gff.Read(Aurora.Formats.Gff.Write(built.Bic!, "BIC ")));
            w.Register(c);
            Assert.True(Game.Rules.ForkPsionics.IsManifester(w, cls));
            for (int level = 2; level <= 4; level++)
            {
                Game.Rules.CreatureRules.SetXP(w, c, level * (level - 1) * 500);
                var choice = PackageBuilder.Complete(w, c, new LevelChoice { Class = cls, Package = -1 });
                var errors = LevelUpRequests.LevelUp(w, c, choice).Select(e => e.Message).ToList();
                Assert.True(errors.Count == 0, $"level {level}: {string.Join("; ", errors)}");
            }
        }
        finally { foreach (var s in resources.Sources.OfType<IDisposable>().Distinct()) s.Dispose(); }
    }
}
