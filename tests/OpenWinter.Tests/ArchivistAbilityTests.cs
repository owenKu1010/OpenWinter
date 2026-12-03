using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>卷宗学者：要 10 + 环级的智力才能施放，感知只给奖励法术位。需要带 507 职业包的测试模组。</summary>
public class ArchivistAbilityTests
{
    [DataFact]
    public void IntelligenceDecidesTheHighestLevelAndWisdomOnlyAddsSlots()
    {
        var module = Path.Combine(TestData.Paths.UserRoot, "modules", "PRC8_Tester_507Classes.mod");
        if (!File.Exists(module)) return;
        const int archivist = 190;
        var resources = ResMan.ForModule(TestData.Paths, module);
        try
        {
            var w = new World(resources);
            var built = CharacterFactory.Build(w, ProgressionTests.Spec(w, 6, archivist));
            Assert.True(built.Ok, string.Join("; ", built.Errors));
            var c = w.Creatures.FromTemplate(Aurora.Formats.Gff.Read(Aurora.Formats.Gff.Write(built.Bic!, "BIC ")));
            w.Register(c);
            for (int level = 2; level <= 5; level++)
            {
                CreatureRules.SetXP(w, c, level * (level - 1) * 500);
                var errors = LevelUpRequests.LevelUp(w, c, PackageBuilder.Complete(w, c, new LevelChoice { Class = archivist, Package = -1 }));
                Assert.Empty(errors);
            }
            c.Abilities[NwRules.AbilityInt] = 16;
            c.Abilities[NwRules.AbilityWis] = 12;
            Assert.True(CreatureRules.SpellSlots(w, c, archivist, 3) > 0);
            c.Abilities[NwRules.AbilityInt] = 12;
            c.Abilities[NwRules.AbilityWis] = 18;
            Assert.Equal(0, CreatureRules.SpellSlots(w, c, archivist, 3));
            Assert.True(CreatureRules.SpellSlots(w, c, archivist, 2) > 0);
        }
        finally { foreach (var s in resources.Sources.OfType<IDisposable>().Distinct()) s.Dispose(); }
    }
}
