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

    /// <summary>F8-81: a character made before F8-79 with Draconic Armor and no heritage gets the feat taken away and one to choose again.</summary>
    [DataFact]
    public void AStrayDraconicFeatIsTakenAwayAndOwedToTheNextLevel()
    {
        var module = Path.Combine(TestData.Paths.UserRoot, "modules", "PRC8_Tester_507Classes.mod");
        if (!File.Exists(module)) return;
        var w = new World(ResMan.ForModule(TestData.Paths, module));
        var built = CharacterFactory.Build(w, ProgressionTests.Spec(w, GoldDragon, DragonClass));
        Assert.True(built.Ok, string.Join("; ", built.Errors));
        var c = w.Creatures.FromTemplate(Aurora.Formats.Gff.Read(Aurora.Formats.Gff.Write(built.Bic!, "BIC ")));
        w.Register(c);
        var ch = new LevelChoice { Class = DragonClass };
        int slots = ProgressionRules.Plan(w, c, ch).GeneralFeatSlots;
        c.Feats.Add(DraconicArmor);
        c.Template.GetList("LvlStatList")[0].GetList("FeatList").Add(new Aurora.Formats.GffStruct(1).SetWord("Feat", DraconicArmor));

        Assert.Equal([DraconicArmor], ForkDraconicRepair.Stray(w, c));
        Assert.Equal(1, ForkDraconicRepair.Repair(w, c));
        Assert.DoesNotContain(DraconicArmor, c.Feats);
        Assert.DoesNotContain(c.Template.GetList("LvlStatList")[0].GetList("FeatList"), x => x.GetInt("Feat") == DraconicArmor);
        Assert.Equal(slots + 1, ProgressionRules.Plan(w, c, ch).GeneralFeatSlots);
        Assert.Equal(0, ForkDraconicRepair.Repair(w, c));                       // once
        ForkDraconicRepair.Paid(c);
        Assert.Equal(slots, ProgressionRules.Plan(w, c, ch).GeneralFeatSlots);

        c.Feats.Add(DraconicArmor);
        c.Feats.Add(HeritageGold);
        Assert.Empty(ForkDraconicRepair.Stray(w, c));                            // with a heritage it stands
    }
}
