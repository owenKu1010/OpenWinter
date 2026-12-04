using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

public sealed class FeatFamiliesTests
{
    [DataFact]
    public void WeaponFeatsFallIntoTheirProficiencyKind()
    {
        var resources = new ResMan(TestData.Paths);
        resources.AddBaseGame(includeUserOverride: false);
        var w = new World(resources);
        var feats = w.Resources.TwoDA("feat");
        var seen = new HashSet<string>();
        int weaponFocusInTier = 0;
        for (int f = 0; f < feats.RowCount; f++)
        {
            string tier = FeatFamilies.Tier(w, f);
            if (tier.Length == 0) continue;
            seen.Add(tier);
            int master = feats.GetInt(f, "MASTERFEAT", -1);
            if (master >= 0 && FeatFamilies.MasterName(w, master).Length > 0) weaponFocusInTier++;
        }
        Assert.Contains("Simple", seen);
        Assert.Contains("Martial", seen);
        Assert.True(weaponFocusInTier >= 10, $"only {weaponFocusInTier} weapon feats are in a named kind");
    }
}
