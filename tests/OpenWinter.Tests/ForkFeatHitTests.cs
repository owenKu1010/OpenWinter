using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 377: feats that raise an ability score (fork_feat_ability) and that hit better with a set of weapons (fork_feat_hit).</summary>
public class ForkFeatHitTests
{
    const int AbilityFeat = 39001, HitFeat = 39002;

    static (ModuleTransitionTests.Fixture F, World W, Creature Pc) Setup(int item)
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Kobold");
        var w = f.Server.World; w.EnableScripts();
        var src = new OpenWinter.Game.Persistence.MemorySource("feat377");
        void Table(string name, string text) => src.Set(OpenWinter.Aurora.Resources.ResKey.Of(name, OpenWinter.Aurora.Resources.ResType.TwoDA),
            System.Text.Encoding.UTF8.GetBytes("2DA V2.0\n\n" + text));
        Table("fork_feat_ability", $"  Feat Ability Amount\n0 {AbilityFeat} Con 2\n1 {AbilityFeat} 0 1\n");
        Table("fork_feat_hit", $"  Feat BaseItems Bonus Focus\n0 {HitFeat} 1;{item} 1 1\n");
        w.Resources.AddFirst(src); w.Resources.ClearCaches();
        return (f, w, session.Creature!);
    }

    [DataFact]
    public void AFeatRaisesAnAbilityForGoodUnderTheTabletopRulesOnly()
    {
        var (f, w, pc) = Setup(1); using var fx = f;
        int con = CreatureRules.AbilityScore(w, pc, NwRules.AbilityCon), str = CreatureRules.AbilityScore(w, pc, NwRules.AbilityStr);
        pc.Feats.Add(AbilityFeat);
        Assert.Equal(con + 2, CreatureRules.AbilityScore(w, pc, NwRules.AbilityCon));
        Assert.Equal(str + 1, CreatureRules.AbilityScore(w, pc, NwRules.AbilityStr));
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.Equal(con, CreatureRules.AbilityScore(w, pc, NwRules.AbilityCon));
    }

    [DataFact]
    public void AHitFeatHitsBetterWithItsWeaponsAndStandsForWeaponFocusWhereItIsAsked()
    {
        int item = 1;
        var (f, w, pc) = Setup(item); using var fx = f;
        var bi = w.Resources.TwoDA("baseitems");
        int focus = bi.GetInt(item, "WeaponFocusFeat", -1);
        Assert.True(focus > 0);
        Assert.Equal(0, ForkFeatTables.WeaponHit(w, pc, item));
        pc.Feats.Add(HitFeat);
        Assert.Equal(1, ForkFeatTables.WeaponHit(w, pc, item));
        Assert.Equal(0, ForkFeatTables.WeaponHit(w, pc, item + 1));
        Assert.True(ForkFeatTables.StandsFor(w, pc.Feats, focus));
        Assert.False(ForkFeatTables.StandsFor(w, pc.Feats, focus + 1000));
        // a feat that asks for that Weapon Focus is met
        var feats = w.Resources.TwoDA("feat");
        int need = Enumerable.Range(0, feats.RowCount).FirstOrDefault(r => feats.GetInt(r, "PREREQFEAT1", -1) == focus, -1);
        if (need >= 0)
        {
            var errors = ProgressionRules.FeatPrerequisiteErrors(w, pc, need, pc.Feats.ToList());
            Assert.DoesNotContain(errors, e => e.Message.Contains("requires") && e.Message.Contains("Focus"));
        }
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.Equal(0, ForkFeatTables.WeaponHit(w, pc, item));
        Assert.False(ForkFeatTables.StandsFor(w, pc.Feats, focus));
    }
}
