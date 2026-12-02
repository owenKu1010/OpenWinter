using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Progression;
using Xunit;

namespace OpenWinter.Tests;

public class PrcRecommendTests
{
    static int Weigh(int cls, int level, int feat, params int[] owned) =>
        PrcRecommend.Weigh(cls, level, feat, owned, 0, (2, 1));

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
        Assert.Equal(0, PrcRecommend.Weigh(10, 3, 944, Array.Empty<int>(), 3, default));
        Assert.Equal(0, Weigh(4, 1, 40));
        Assert.Equal(-1, PrcRecommend.Weigh(4, 1, 41, Array.Empty<int>(), 0, default, 14));
        Assert.Equal(0, PrcRecommend.Weigh(4, 1, 41, Array.Empty<int>(), 0, default, 15));
        Assert.Equal(-1, PrcRecommend.Weigh(4, 1, 20, Array.Empty<int>(), 0, default, 16));
        // Item creation feats by caster level (Brew Potion 3, Craft Wand 5), reserve feats by spell level (Touch of Distraction 3).
        Assert.Equal(-1, PrcRecommend.Weigh(10, 1, 944, Array.Empty<int>(), 1, default));
        Assert.Equal(0, PrcRecommend.Weigh(10, 1, 945, Array.Empty<int>(), 1, default));
        Assert.Equal(-1, PrcRecommend.Weigh(10, 4, 946, Array.Empty<int>(), 4, default));
        Assert.Equal(-1, PrcRecommend.Weigh(79, 1, 24751, Array.Empty<int>(), 1, default, spellLevel: 1));
        Assert.Equal(0, PrcRecommend.Weigh(79, 5, 24751, Array.Empty<int>(), 5, default, spellLevel: 3));
        Assert.Equal(0, PrcRecommend.Weigh(4, 1, 40, Array.Empty<int>(), 0, default, spellLevel: -1));
        // One marker feat, the one naming the character's casting class.
        var markers = new PrcRecommend.Markers(new HashSet<int> { 18870, 19047 }, 19047);
        Assert.Equal(1, PrcRecommend.Weigh(70, 1, 19047, Array.Empty<int>(), 6, default, markers: markers));
        Assert.Equal(-1, PrcRecommend.Weigh(70, 1, 18870, Array.Empty<int>(), 6, default, markers: markers));
        Assert.Equal(-1, PrcRecommend.Weigh(70, 1, 19047, new[] { 18870 }, 6, default, markers: markers));
    }

    /// <summary>
    /// PRC8 takes back the level of a prestige class that advances another class's casting when no marker feat names
    /// that class (prc_enforce_mark); the recommended first level picks it.
    /// </summary>
    [DataFact]
    public void ARecommendedEldritchKnightLevelNamesTheClassItAdvances()
    {
        if (Module is not { } module) return;
        var resources = ResMan.ForModule(TestData.Paths, module);
        try
        {
            var w = new World(resources);
            w.EnableScripts();
            const int Wizard = 10, EldritchKnight = 70;
            var built = CharacterFactory.Build(w, ProgressionTests.Spec(w, 6, Wizard));
            Assert.True(built.Ok, string.Join("; ", built.Errors));
            var c = w.Creatures.FromTemplate(Aurora.Formats.Gff.Read(Aurora.Formats.Gff.Write(built.Bic!, "BIC ")));
            w.Register(c);
            for (int level = 2; level <= 5; level++)
            {
                Game.Rules.CreatureRules.SetXP(w, c, level * (level - 1) * 500);
                Assert.Empty(LevelUpRequests.LevelUp(w, c, PackageBuilder.Complete(w, c, new LevelChoice { Class = Wizard, Package = -1 })));
            }
            var markers = PrcRecommend.MarkersOf(w, c, EldritchKnight);
            Assert.NotNull(markers);
            Assert.Equal(19047, markers!.Best); // FEAT_EKNIGHT_SPELLCASTING_WIZARD
            Game.Rules.CreatureRules.SetXP(w, c, 6 * 5 * 500);
            var choice = PackageBuilder.Complete(w, c, new LevelChoice { Class = EldritchKnight, Package = -1 });
            Assert.Single(choice.Feats, markers.All.Contains);
            Assert.Contains(19047, choice.Feats);
        }
        finally { foreach (var s in resources.Sources.OfType<IDisposable>().Distinct()) s.Dispose(); }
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
                Assert.True(PrcRecommend.Weigh(cls, 1, f, choice.Feats.Where(x => x != f).ToList(), 0, PrcRecommend.MarshalAuras(w, 1)) >= 0, $"feat {f}");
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

    /// <summary>
    /// PRC8's assassin learns two spells a level but knows few of the 1st level; the recommended 3rd level ran out of
    /// them below the new level and was refused ("Choose 1 more spell(s) for your spellbook").
    /// </summary>
    [DataFact]
    public void ARecommendedAssassinLevelLearnsItsSpells()
    {
        if (Module is not { } module) return;
        var resources = ResMan.ForModule(TestData.Paths, module);
        try
        {
            var w = new World(resources);
            w.EnableScripts();
            const int Assassin = 30;
            var built = CharacterFactory.Build(w, ProgressionTests.Spec(w, 6, 4));
            Assert.True(built.Ok, string.Join("; ", built.Errors));
            var c = w.Creatures.FromTemplate(Aurora.Formats.Gff.Read(Aurora.Formats.Gff.Write(built.Bic!, "BIC ")));
            w.Register(c);
            for (int level = 2; level <= 5; level++)
            {
                Game.Rules.CreatureRules.SetXP(w, c, level * (level - 1) * 500);
                Assert.Empty(LevelUpRequests.LevelUp(w, c, PackageBuilder.Complete(w, c, new LevelChoice { Class = 4, Package = -1 })));
            }
            c.GoodEvil = 0;
            var table = w.Resources.TwoDA(w.Resources.TwoDA("classes").Get(Assassin, "PreReqTable"));
            for (int r = 0; r < table.RowCount; r++)
                if (table.Get(r, "ReqType").Equals("SKILL", StringComparison.OrdinalIgnoreCase))
                    c.Skills[table.GetInt(r, "ReqParam1")] = Math.Max(c.Skills[table.GetInt(r, "ReqParam1")], table.GetInt(r, "ReqParam2"));
                else if (table.Get(r, "ReqType").Equals("FEAT", StringComparison.OrdinalIgnoreCase) && !c.Feats.Contains(table.GetInt(r, "ReqParam1")))
                    c.Feats.Add(table.GetInt(r, "ReqParam1"));
            for (int level = 6; level <= 8; level++)
            {
                Game.Rules.CreatureRules.SetXP(w, c, level * (level - 1) * 500);
                var errors = LevelUpRequests.LevelUp(w, c, PackageBuilder.Complete(w, c, new LevelChoice { Class = Assassin, Package = -1 })).Select(e => e.Message).ToList();
                Assert.True(errors.Count == 0, $"assassin {level - 5}: {string.Join("; ", errors)}");
            }
        }
        finally { foreach (var s in resources.Sources.OfType<IDisposable>().Distinct()) s.Dispose(); }
    }
}
