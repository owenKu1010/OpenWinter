using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Skills;
using Xunit;

namespace OpenWinter.Tests;

public class EpicAutomaticMetaTests
{
    [Theory]
    [InlineData(857, 3, NwRules.MetaQuicken)]
    [InlineData(857, 4, 0)]
    [InlineData(858, 6, NwRules.MetaQuicken)]
    [InlineData(859, 9, NwRules.MetaQuicken)]
    [InlineData(860, 3, NwRules.MetaSilent)]
    [InlineData(862, 9, NwRules.MetaSilent)]
    [InlineData(863, 3, NwRules.MetaStill)]
    [InlineData(864, 7, 0)]
    public void TheOriginalsAutomaticFeatsCoverTheirSpellLevels(int feat, int spellLevel, int meta)
    {
        // feat.2da as far as the nine rows asked about: without it no feat is anyone's.
        var dir = Directory.CreateTempSubdirectory("openwinter-autometa-").FullName;
        File.WriteAllText(Path.Combine(dir, "feat.2da"),
            string.Join(Environment.NewLine, new[] { "2DA V2.0", "", "    SUCCESSOR" }.Concat(Enumerable.Range(0, 866).Select(i => $"{i} ****"))));
        var resources = new ResMan(new GamePaths("", ""));
        resources.Add(new DirectorySource(dir));
        var world = new World(resources);
        var c = new Creature();
        c.Feats.Add(feat);
        Assert.Equal(meta, ForkMetaMagic.AutoMeta(world, c, spellLevel));
        world.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;   // the original's own: classic rules have them too
        Assert.Equal(meta, ForkMetaMagic.AutoMeta(world, c, spellLevel));
    }
}
