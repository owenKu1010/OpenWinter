using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Skills;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>接口 138: the 3.5 conditions fascinated and sickened (ForkConditions).</summary>
public class ForkConditionTests
{
    const int Hypnotism = 166, MagicMissile = 107;

    static (World W, Creature C) Make()
    {
        var w = new World(ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm")));
        w.Register(w.Module);
        var area = new OpenWinter.Game.Areas.AreaLoader(w).Load("m0q1b");
        w.Areas.Add(area);
        var c = new Creature { RulesInitialised = true, CurrentHitPoints = 30, MaxHitPoints = 30, Race = 6, Name = new LocString("Guard") };
        for (int i = 0; i < 6; i++) c.Abilities[i] = 14;
        c.Classes.Add(new CreatureClass { Class = 4, Level = 3 });
        w.AddToArea(c, area, new(45, 15, 0), 0, exact: true, enterEvent: false);
        return (w, c);
    }

    /// <summary>A link of the given effect types, as EffectLinkEffects makes it, marked as the condition.</summary>
    static void Give(World w, Creature c, string kind, int spell, params string[] types)
    {
        var k = EffectConstants.Of(w);
        var sys = w.System<EffectSystem>();
        string link = sys.NewLinkId();
        var head = new Effect { Type = k["EFFECT_TYPE_" + types[0]], SubType = k.Magical, SpellId = spell, LinkId = link };
        foreach (string t in types)
            head.Linked.Add(new Effect { Type = k["EFFECT_TYPE_" + t], SubType = k.Magical, SpellId = spell, LinkId = link });
        sys.Apply(ForkConditions.MarkEffect(head, kind, 0, 0), k.Temporary, c, 60);
    }

    [DataFact]
    public void SickenedGivesAnAbilityCheckPenaltyAndEnds()
    {
        var (w, c) = Make();
        Assert.Equal(0, ForkClassRules.AbilityCheckPenalty(c));
        Give(w, c, ForkConditions.Sickened, -1, "ATTACK_DECREASE", "SAVING_THROW_DECREASE");
        Assert.True(ForkConditions.Has(c, "sickened"));
        Assert.Equal(-2, ForkClassRules.AbilityCheckPenalty(c));
        Assert.True(ForkConditions.End(w, c, ForkConditions.Sickened));
        Assert.Empty(c.Effects);                                                  // the whole link went
        Assert.False(ForkConditions.End(w, c, ForkConditions.Sickened));
    }

    /// <summary>Request 141: shaken is a condition of the engine's, whoever made it: a script's linked effect, a ZH_Shaken effect of the old kind, or Frighten.</summary>
    [DataFact]
    public void ShakenIsAConditionThatCostsTwoOnEveryAbilityCheckOnceAndEndsWhole()
    {
        var (w, c) = Make();
        Give(w, c, ForkConditions.Shaken, -1, "ATTACK_DECREASE", "SAVING_THROW_DECREASE");
        Assert.True(ForkConditions.Has(c, ForkConditions.Shaken));
        for (int ability = 0; ability < 6; ability++) Assert.Equal(-2, ForkClassRules.AbilityCheck(w, c, ability));
        Assert.True(ForkConditions.End(w, c, ForkConditions.Shaken));
        Assert.Empty(c.Effects);
        Assert.Equal(0, ForkClassRules.AbilityCheckPenalty(c));

        // An effect of the old kind, only tagged, is shaken too; shaken twice over costs two once; sickened on top costs two more.
        var k = EffectConstants.Of(w);
        w.System<EffectSystem>().Apply(new Effect { Type = k["EFFECT_TYPE_ATTACK_DECREASE"], SubType = k.Magical, Tag = ForkClassRules.ShakenTag }, k.Temporary, c, 60);
        Assert.True(ForkConditions.IsShaken(c));
        Assert.Equal(-2, ForkClassRules.AbilityCheckPenalty(c));
        Give(w, c, ForkConditions.Shaken, -1, "SAVING_THROW_DECREASE");
        Assert.Equal(-2, ForkClassRules.AbilityCheckPenalty(c));
        Give(w, c, ForkConditions.Sickened, -1, "ATTACK_DECREASE");
        Assert.Equal(-4, ForkClassRules.AbilityCheckPenalty(c));
    }

    [DataFact]
    public void FrightenWithoutPanicMakesTheShakenConditionAndEndingItTakesAllThreePieces()
    {
        var (w, c) = Make();
        w.System<CombatSystem>().Frighten(c, c, 2, panic: false);
        Assert.True(ForkConditions.Has(c, ForkConditions.Shaken));
        Assert.Equal(-2, ForkClassRules.AbilityCheck(w, c, NwRules.AbilityStr));
        Assert.True(c.Effects.Count >= 3);
        Assert.True(ForkConditions.End(w, c, ForkConditions.Shaken));
        Assert.Empty(c.Effects);
        Assert.Equal(0, ForkClassRules.AbilityCheck(w, c, NwRules.AbilityStr));
    }

    [DataFact]
    public void ObviousThreatsEndAFascination()
    {
        var (w, c) = Make();
        Give(w, c, ForkConditions.Fascinated, Hypnotism, "DAZED", "SKILL_DECREASE");
        ForkConditions.SpellLanded(w, c, c.Id, Hypnotism, harmful: true);          // the fascinating spell's own event
        Assert.True(ForkConditions.Has(c, ForkConditions.Fascinated));
        ForkConditions.SpellLanded(w, c, c.Id, MagicMissile, harmful: false);
        Assert.True(ForkConditions.Has(c, ForkConditions.Fascinated));
        ForkConditions.SpellLanded(w, c, c.Id, MagicMissile, harmful: true);
        Assert.False(ForkConditions.Has(c, ForkConditions.Fascinated));
        Assert.Empty(c.Effects);

        Give(w, c, ForkConditions.Fascinated, Hypnotism, "DAZED", "SKILL_DECREASE");
        HitPoints.Damage(w, c, c.Id, 1, CombatK.DamageMagical);
        Assert.False(ForkConditions.Has(c, ForkConditions.Fascinated));

        // Classic rules: only the game's own effects; damage doesn't end it.
        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        Give(w, c, ForkConditions.Fascinated, Hypnotism, "DAZED", "SKILL_DECREASE");
        HitPoints.Damage(w, c, c.Id, 1, CombatK.DamageMagical);
        Assert.True(ForkConditions.Has(c, ForkConditions.Fascinated));
    }

    [DataFact]
    public void NauseatedCanOnlyTakeAMoveAction()                        // request 647
    {
        var (w, c) = Make();
        Give(w, c, ForkConditions.Nauseated, -1, "VISUALEFFECT");
        Assert.False(CombatSystem.CanAttack(c));
        Assert.False(OpenWinter.Game.Spells.CastSpellAction.CanAct(w, c));
        Assert.NotNull(TurnEconomy.Check(w, c, TurnEconomy.Standard, true));
        c.InCombat = false;
        Assert.Null(TurnEconomy.Check(w, c, TurnEconomy.Move, true));
        Assert.True(ForkConditions.End(w, c, ForkConditions.Nauseated));
        Assert.True(CombatSystem.CanAttack(c));
    }
}
