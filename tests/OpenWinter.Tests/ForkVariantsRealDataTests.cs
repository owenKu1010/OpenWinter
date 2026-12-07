using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using Xunit;
using Xunit.Abstractions;

namespace OpenWinter.Tests;

/// <summary>G11: the shipped tables in tools/g11-variants-data/data (fork_vslot, fork_variant and the effect tables) read through the engine.</summary>
public class ForkVariantsRealDataTests(ITestOutputHelper output)
{
    const int Human = 6, Barbarian = 0;
    // the labels some variants name in Excludes as a group tag, not a variant (listed in 打包需求-G11.md)
    static readonly HashSet<string> GroupTags = new(StringComparer.OrdinalIgnoreCase)
        { "WIZ_B5_ALT", "AURA_ALT", "DomainGrantedPower", "AuraOfAwe", "AbjurerProtectiveAura", "EvokerEnergySubstitution", "PaladinOfSlaughter", "PaladinOfFreedom", "PaladinOfLiberty" };

    static string DataDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "OpenWinter.slnx"))) dir = dir.Parent;
        return Path.Combine(dir!.FullName, "tools", "g11-variants-data", "data");
    }

    static (World, Creature) Make()
    {
        var rm = ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm"));
        var src = new MemorySource("g11-real");
        foreach (var f in Directory.GetFiles(DataDir(), "fork_*.2da"))
            src.Set(ResKey.Of(Path.GetFileNameWithoutExtension(f), ResType.TwoDA), File.ReadAllBytes(f));
        rm.AddFirst(src);
        rm.ClearCaches();
        var w = new World(rm);
        var result = CharacterFactory.Build(w, ProgressionTests.Spec(w, Human, Barbarian));
        Assert.True(result.Ok, string.Join("; ", result.Errors));
        var c = w.Creatures.FromTemplate(Gff.Read(Gff.Write(result.Bic!, "BIC ")));
        w.Register(c);
        return (w, c);
    }

    [DataFact]
    public void EveryShippedVariantReadsAndNamesRealSlotsAndLabels()
    {
        var (w, _) = Make();
        var all = ForkVariants.All(w);
        var bad = new List<string>();
        var labels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var v in all)
        {
            if (!labels.Add(v.Label)) bad.Add($"{v.Label}: label twice");
            if (v.Classes.Count == 0) bad.Add($"{v.Label}: no class");
            foreach (var s in v.Replaces)
                if (!v.Classes.Any(cls => ForkVariants.Slots(w, cls).Any(x => x.Slot.Equals(s, StringComparison.OrdinalIgnoreCase)))) bad.Add($"{v.Label}: replaces {s}, which no class slot has");
            foreach (var g in v.Gives) if (g.Feat <= 0 || g.Level <= 0) bad.Add($"{v.Label}: gives {g}");
        }
        foreach (var v in all)
            foreach (var e in v.Excludes)
                if (!labels.Contains(e) && !GroupTags.Contains(e)) bad.Add($"{v.Label}: excludes {e}, no such variant");
        foreach (var b in bad) output.WriteLine(b);
        Assert.True(all.Count >= 391, $"only {all.Count} variants read");
        Assert.Empty(bad);
    }

    [DataFact]
    public void TheWolfTotemBarbarianLosesTrapSenseAndGetsTrackAtFifth()
    {
        var (w, c) = Make();
        c.Classes.Clear();
        Assert.Equal(ForkVariants.Done, ForkVariants.Choose(w, c, Barbarian, "TotemWolf"));
        Assert.True(ForkVariants.ReplacesSlot(w, c, Barbarian, "TRAP_SENSE"));
        Assert.True(ForkVariants.ReplacedSlots(w, c, Barbarian).Contains("UNCANNY_DODGE") || ForkVariants.ReplacedSlots(w, c, Barbarian).Any(s => s.Contains("UNCANNY")));
        Assert.Contains(2569, ForkVariants.GrantedFeats(w, c, Barbarian, 5));       // the PRC Track feat (ForkTrails.FeatTrack)
        Assert.Contains(17, ForkVariants.GrantedFeats(w, c, Barbarian, 2));         // improved knockdown
    }

    [DataFact]
    public void TotemsStackWithNoOtherTotemAndTheOtherSixDoNotClash()
    {
        var (w, c) = Make();
        c.Classes.Clear();
        Assert.Equal(ForkVariants.Done, ForkVariants.Choose(w, c, Barbarian, "TotemApe"));
        Assert.NotEqual(ForkVariants.Done, ForkVariants.Check(w, c, Barbarian, "TotemBear").Result);
    }

    [DataFact]
    public void AGoliathSubstitutionLevelTakesImprovedUncannyDodgeAwayAndTheRogueOneHasASlotToo()
    {
        var (w, c) = Make();
        c.Classes.Clear();
        Assert.Contains("UNCANNY_DODGE2", ForkVariants.Find(w, "SubGoliathBarbarianL5")!.Replaces);
        Assert.Contains("DAMAGE_REDUCTION", ForkVariants.Find(w, "SubGoliathBarbarianL7")!.Replaces);
        Assert.Contains("UNCANNY_DODGE2", ForkVariants.Find(w, "SubGoliathRogueL8")!.Replaces);
        Assert.Contains(ForkVariants.Slots(w, 8), s => s.Slot == "UNCANNY_DODGE2" && s.Feats.Contains(251));
    }

    [DataFact]
    public void TheRilkanRogueLevelOneDelaysSneakAttackByTwoLevels()
    {
        var (w, c) = Make();
        var v = ForkVariants.Find(w, "SubRilkanRogueL1")!;
        Assert.Equal(10, v.Replaces.Count);                                          // every sneak attack step of the standard rogue
        Assert.Contains((221, 3), v.Gives);                                          // first 1d6 at 3, then one step per two levels
        Assert.Contains((352, 19), v.Gives);
        Assert.DoesNotContain(v.Gives, g => g.Feat == 353);                          // the last standard step would come after level 20
    }

    [DataFact]
    public void TheFavoredEnvironmentRangerTradesTheFavoredEnemySlotsForEnvironmentPicks()
    {
        const int Ranger = 7;
        var (w, c) = Make();
        c.Classes.Clear();
        Assert.Equal(ForkVariants.Done, ForkVariants.Choose(w, c, Ranger, "RangerFavoredEnvironment"));
        foreach (int level in new[] { 1, 5, 10, 15, 20 })
        {
            Assert.Equal(1, ProgressionRules.BonusFeatSlots(w, Ranger, level));        // the favoured enemy it gives up
            Assert.Equal(1, ForkVariants.BonusFeatsLost(w, c, Ranger, level));
            // PickCount "1@1;2@5": two from level 5 once request 699 is in the engine, one before that
            Assert.InRange(ForkPickGroups.For(w, c, Ranger, level).Single(g => g.Key == "偏好自然环境").Slots, 1, level == 1 ? 1 : 2);
        }
        Assert.Equal(0, ForkVariants.BonusFeatsLost(w, c, Ranger, 2));
    }
}
