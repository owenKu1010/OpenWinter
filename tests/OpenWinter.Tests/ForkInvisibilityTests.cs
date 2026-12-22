using System.Numerics;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Skills;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Invisibility and Improved Invisibility: classic rules play the NWN spells, tabletop rules the book's.</summary>
public class ForkInvisibilityTests
{
    static (World W, Creature C) Make(bool classic = false)
    {
        var w = new World(ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm")));
        w.Register(w.Module);
        var area = new OpenWinter.Game.Areas.AreaLoader(w).Load("m0q1b");
        w.Areas.Add(area);
        if (classic) w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        var c = new Creature();
        w.Register(c);
        c.Classes.Add(new CreatureClass { Class = 10, Level = 9 });   // a wizard
        CreatureRules.EnsureInit(w, c);
        c.MaxHitPoints = c.CurrentHitPoints = 80;
        w.AddToArea(c, area, new Vector3(30, 15, 0), 0);
        Assert.False(HitPoints.IsDead(c));
        return (w, c);
    }

    static bool Cast(World w, Creature c, int spell, int level, int meta = 0) =>
        ForkInvisibility.Handle(w, c, new SpellCastInfo { SpellId = spell, CasterLevel = level, Target = c.Id }, meta);

    static Effect? Find(Creature c, int type) => c.Effects.FirstOrDefault(e => e.Type == type);

    /// <summary>What BreakConcealingEffects does to an attacker: ordinary invisibility goes, improved invisibility stays.</summary>
    static int BreakNormalInvisibility(World w, Creature c) =>
        w.System<EffectSystem>().RemoveWhere(c, e => e.Type == CombatK.EffectInvisibility
            && (e.Ints[0] == CombatK.InvisibilityNormal || e.Ints[0] == CombatK.InvisibilityNormal - 1));

    [DataFact]
    public void ClassicInvisibilityIsOrdinaryAndLastsTurnsPerLevel()
    {
        var (w, c) = Make(classic: true);
        Assert.True(Cast(w, c, ForkInvisibility.Invisibility, 9));
        var invis = Find(c, CombatK.EffectInvisibility);
        Assert.NotNull(invis);
        Assert.Equal(CombatK.InvisibilityNormal, invis!.Ints[0]);
        Assert.Equal(9 * 60f, invis.Duration);
        Assert.Null(Find(c, CombatK.EffectConcealment));
        Assert.Equal(2, BreakNormalInvisibility(w, c));              // the invisibility and its linked icon
        Assert.Null(Find(c, CombatK.EffectInvisibility));
    }

    [DataFact]
    public void ClassicImprovedInvisibilityIsOrdinaryInvisibilityWithASeparateConcealment()
    {
        var (w, c) = Make(classic: true);
        Assert.True(Cast(w, c, ForkInvisibility.ImprovedInvisibility, 9));
        var invis = Find(c, CombatK.EffectInvisibility);
        var cover = Find(c, CombatK.EffectConcealment);
        Assert.NotNull(invis);
        Assert.NotNull(cover);
        Assert.Equal(CombatK.InvisibilityNormal, invis!.Ints[0]);
        Assert.Equal(50, cover!.Ints[0]);
        Assert.Equal(9 * 60f, invis.Duration);
        Assert.NotEqual(invis.LinkId, cover.LinkId);                 // the concealment does not go with the invisibility
        Assert.Equal(1, BreakNormalInvisibility(w, c));              // an attack ends NWN's improved invisibility...
        Assert.Null(Find(c, CombatK.EffectInvisibility));
        Assert.NotNull(Find(c, CombatK.EffectConcealment));          // ...and leaves the 50% concealment
    }

    [DataFact]
    public void PnpImprovedInvisibilityKeepsItsInvisibilityThroughAnAttack()
    {
        var (w, c) = Make();
        Assert.True(Cast(w, c, ForkInvisibility.ImprovedInvisibility, 9));
        var invis = Find(c, CombatK.EffectInvisibility);
        Assert.NotNull(invis);
        Assert.Equal(CombatK.InvisibilityImproved, invis!.Ints[0]);
        Assert.Equal(9 * 6f, invis.Duration);                        // one round a level, as the book says
        Assert.Equal(50, Find(c, CombatK.EffectConcealment)!.Ints[0]);
        Assert.Equal(0, BreakNormalInvisibility(w, c));              // an attack does not end it
        Assert.NotNull(Find(c, CombatK.EffectInvisibility));
    }

    [DataFact]
    public void PnpInvisibilityAddsConcealmentLinkedToTheInvisibility()
    {
        var (w, c) = Make();
        Assert.True(Cast(w, c, ForkInvisibility.Invisibility, 9));
        var invis = Find(c, CombatK.EffectInvisibility);
        var cover = Find(c, CombatK.EffectConcealment);
        Assert.NotNull(invis);
        Assert.NotNull(cover);
        Assert.Equal(CombatK.InvisibilityNormal, invis!.Ints[0]);
        Assert.Equal(50, cover!.Ints[0]);
        Assert.Equal(9 * 60f, invis.Duration);
        Assert.Equal(invis.LinkId, cover.LinkId);                    // linked: both go when the invisibility ends
        Assert.Equal(3, BreakNormalInvisibility(w, c));              // invisibility, concealment and the icon together
        Assert.Null(Find(c, CombatK.EffectConcealment));
    }

    [DataFact]
    public void ExtendSpellDoublesTheDuration()
    {
        foreach (bool classic in new[] { true, false })
        {
            var (w, c) = Make(classic);
            Assert.True(Cast(w, c, ForkInvisibility.ImprovedInvisibility, 9, NwRules.MetaExtend));
            Assert.Equal(9 * (classic ? 60f : 6f) * 2f, Find(c, CombatK.EffectInvisibility)!.Duration);
        }
    }

    [DataFact]
    public void TheSpellsThatSharedTheImpactScriptsShareThis()
    {
        var (w, c) = Make(classic: true);
        Assert.True(Cast(w, c, 608, 9));                              // ASImprovedInvisibility
        Assert.Equal(CombatK.InvisibilityNormal, Find(c, CombatK.EffectInvisibility)!.Ints[0]);
        Assert.NotNull(Find(c, CombatK.EffectConcealment));
        Assert.True(ForkInvisibility.Handles(346) && ForkInvisibility.Handles(483) && ForkInvisibility.Handles(607));
        Assert.False(ForkInvisibility.Handles(91));                   // Invisibility Purge has its own script
        Assert.False(ForkInvisibility.Handle(w, c, new SpellCastInfo { SpellId = 91, CasterLevel = 9, Target = c.Id }, 0));
    }

    [DataFact]
    public void TheSubRuleLeftOutGivesTheOriginalSpellsUnderPnpRules()
    {
        var (w, c) = Make();
        w.PnpOff3Choice = World.PnpWith3(0, 0, 0, PnpRule.Invisibility, leftOut: true).Off3;
        Assert.False(w.Pnp(PnpRule.Invisibility));
        Assert.True(Cast(w, c, ForkInvisibility.ImprovedInvisibility, 9));
        var invis = Find(c, CombatK.EffectInvisibility);
        var cover = Find(c, CombatK.EffectConcealment);
        Assert.NotNull(invis);
        Assert.Equal(CombatK.InvisibilityNormal, invis!.Ints[0]);
        Assert.Equal(9 * 60f, invis.Duration);
        Assert.Equal(50, cover!.Ints[0]);
        Assert.NotEqual(invis.LinkId, cover.LinkId);
        Assert.Equal(1, BreakNormalInvisibility(w, c));
        Assert.NotNull(Find(c, CombatK.EffectConcealment));
    }

    [DataFact]
    public void TheSubRuleIsOnByDefaultAndTheClassicRulesAlwaysPlayTheOriginals()
    {
        var (w, c) = Make();
        Assert.True(w.Pnp(PnpRule.Invisibility));
        var (wc, cc) = Make(classic: true);
        wc.PnpOff3Choice = World.PnpWith3(0, 0, 0, PnpRule.Invisibility, leftOut: false).Off3;
        Assert.False(wc.Pnp(PnpRule.Invisibility));
        Assert.True(Cast(wc, cc, ForkInvisibility.ImprovedInvisibility, 9));
        Assert.Equal(CombatK.InvisibilityNormal, Find(cc, CombatK.EffectInvisibility)!.Ints[0]);
    }

    [DataFact]
    public void ThePrcSwitchNoLongerDecidesIt()
    {
        Assert.False(PrcSwitchCatalog.Find("PRC_BIOWARE_INVISIBILITY")!.Shown);
    }

    static (World W, Creature C) MakeLive(bool classic)
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame();
        var w = new World(rm);
        w.EnableScripts();
        w.Register(w.Module);
        if (classic) w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        var area = new OpenWinter.Game.Areas.Area { ResRef = "areainv", Width = 8, Height = 8 };
        w.Register(area);
        w.Areas.Add(area);
        var c = new Creature { MaxHitPoints = 60, CurrentHitPoints = 60 };
        for (int i = 0; i < 6; i++) c.Abilities[i] = 18;
        CreatureRules.EnsureInit(w, c);
        c.Classes.Add(new CreatureClass { Class = NwRules.ClassWizard, Level = 9 });
        w.Register(c);
        w.AddToArea(c, area, new Vector3(10, 10, 0), 0);
        return (w, c);
    }

    /// <summary>The spell impact runs this handler instead of spells.2da's NW_S0_ImprInvis (PRC's or the base game's).</summary>
    [DataTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheEngineRunsTheSpellInsteadOfTheImpactScript(bool classic)
    {
        var (w, c) = MakeLive(classic);
        w.System<SpellSystem>().RunImpact(c, new SpellCastInfo
        {
            SpellId = ForkInvisibility.ImprovedInvisibility, CasterLevel = 9, Target = c.Id, TargetLocation = c.Location,
        });
        var invis = Find(c, CombatK.EffectInvisibility);
        Assert.NotNull(invis);
        Assert.Equal(classic ? CombatK.InvisibilityNormal : CombatK.InvisibilityImproved, invis!.Ints[0]);
        for (float t = 0; t < 0.5f; t += 0.1f) w.Step(0.1f);
        Assert.Equal(ForkInvisibility.ImprovedInvisibility, c.LastSpellCastAt);
    }
}
