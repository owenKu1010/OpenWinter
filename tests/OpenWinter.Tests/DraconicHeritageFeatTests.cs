using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// F8-79: a gold dragon that took Draconic Armor at creation was refused its second level by PRC8's prc_enforce_feat ("You must
/// take a Dragon Heritage first."). feat.2da doesn't say what PRC asks of its draconic feats, so the engine now does: creation and
/// level-up don't offer them without a heritage, nor a heritage without a sorcerer level or Dragontouched. Needs the 507 module.
/// </summary>
public class DraconicHeritageFeatTests
{
    const int GoldDragon = 290, DragonClass = 18, DraconicArmor = 3891, HeritageGold = 3885, HeritageRed = 3875;

    [DataFact]
    public void DraconicFeatsAskForAHeritageAndAHeritageForASorcererLevel()
    {
        var module = Path.Combine(TestData.Paths.UserRoot, "modules", "PRC8_Tester_507Classes.mod");
        if (!File.Exists(module)) return;
        var w = new World(ResMan.ForModule(TestData.Paths, module));
        var built = CharacterFactory.Build(w, ProgressionTests.Spec(w, GoldDragon, DragonClass));
        Assert.True(built.Ok, string.Join("; ", built.Errors));
        var c = w.Creatures.FromTemplate(Aurora.Formats.Gff.Read(Aurora.Formats.Gff.Write(built.Bic!, "BIC ")));
        w.Register(c);
        List<string> Why(int feat, params int[] more) =>
            ProgressionRules.FeatPrerequisiteErrors(w, c, feat, c.Feats.Concat(more).ToHashSet()).Select(e => e.Message).ToList();

        Assert.Contains(Why(DraconicArmor), m => m.EndsWith("requires a Draconic Heritage feat."));
        Assert.DoesNotContain(Why(DraconicArmor, HeritageGold), m => m.Contains("Draconic Heritage"));
        Assert.Contains(Why(HeritageGold), m => m.Contains("requires a level of "));              // a dragon is no sorcerer
        Assert.DoesNotContain(Why(HeritageGold, ProgressionRules.FeatDragontouched), m => m.Contains("requires a level of "));
        Assert.Contains(Why(HeritageGold, HeritageRed, ProgressionRules.FeatDragontouched), m => m.EndsWith("allows only one Draconic Heritage."));
    }
}
