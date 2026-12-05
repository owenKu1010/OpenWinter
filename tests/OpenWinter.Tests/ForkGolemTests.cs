using System.Numerics;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Requests 438 and 440: golems' own damage reduction (OW_DR), spell immunity (OW_SPELL_IMMUNE) and the phylactery golem.</summary>
public class ForkGolemTests
{
    const BlowTraits Adamantine = BlowTraits.Adamantine, Blunt = BlowTraits.Bludgeoning, Slash = BlowTraits.Slashing, Evil = BlowTraits.Evil, Magic = BlowTraits.Magic;

    static (World W, Creature Golem) Make(bool classic = false)
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame();
        var w = new World(rm);
        w.Register(w.Module);
        if (classic) w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        var area = new Area { ResRef = "golem", Tag = "golem" };
        w.Register(area);
        w.Areas.Add(area);
        var c = w.Creatures.FromTemplate(new GffStruct());
        c.Classes.Add(new CreatureClass { Class = 4, Level = 1 });
        c.Race = 6;
        c.MaxHitPoints = c.CurrentHitPoints = 200;
        c.Faction = FactionTable.Merchant;
        w.Register(c);
        CreatureRules.EnsureInit(w, c);
        c.Size = 3;
        w.AddToArea(c, area, new Vector3(5, 2, 0), 0);
        return (w, c);
    }

    static int Through(World w, Creature target, BlowTraits traits) =>
        HitPoints.Defend(w, target, GameObject.InvalidId, new Dictionary<int, int> { [CombatK.DamageSlashing] = 20 }, 0, false, false, null, null, false, traits).GetValueOrDefault(CombatK.DamageSlashing);

    [DataFact]
    public void ACreaturesOwnReductionIsOvercomeByWhatItSays()
    {
        var (w, g) = Make();
        g.Locals.Strings[ForkReduction.InnateLocal] = "10/adamantine+bludgeoning";
        Assert.Equal(10, Through(w, g, Adamantine | Slash));                    // both are needed
        Assert.Equal(10, Through(w, g, Blunt));
        Assert.Equal(20, Through(w, g, Adamantine | Blunt));
        g.Locals.Strings[ForkReduction.InnateLocal] = "15/piercing|slashing;10/evil";
        Assert.Equal(20, Through(w, g, Slash | Evil));
        Assert.Equal(5, Through(w, g, Blunt | Evil));                           // the 10 is overcome, the 15 is not
        Assert.Equal(5, Through(w, g, Magic | Blunt));
        g.Locals.Strings[ForkReduction.InnateLocal] = "10/-";
        Assert.Equal(10, Through(w, g, Adamantine | Magic | Slash));
        var (c, g2) = Make(classic: true);
        g2.Locals.Strings[ForkReduction.InnateLocal] = "10/adamantine";
        Assert.Equal(20, Through(c, g2, Blunt));                                // the classic rules leave it out
    }

    [DataFact]
    public void ASpellImmuneCreatureShrugsOffEverySpellButTheListedOnes()
    {
        var (w, g) = Make();
        Assert.False(SpellDefense.MagicImmune(w, g, null, 1));
        g.Locals.Ints[SpellDefense.SpellImmuneLocal] = 1;
        Assert.True(SpellDefense.MagicImmune(w, g, null, 1));
        g.Locals.Strings[SpellDefense.SpellImmuneExceptLocal] = "5, 1";
        Assert.False(SpellDefense.MagicImmune(w, g, null, 1));
        Assert.True(SpellDefense.MagicImmune(w, g, null, 2));
        var (c, g2) = Make(classic: true);
        g2.Locals.Ints[SpellDefense.SpellImmuneLocal] = 1;
        Assert.False(SpellDefense.MagicImmune(c, g2, null, 2));
    }

    [DataFact]
    public void APhylacteryGolemHasItsTenSpellsOnceADayAtHalfLevelDifficulty()
    {
        var (w, g) = Make();
        g.Locals.Strings[ForkGrisgol.SpellsLocal] = "1,2,3,x,999999";
        Assert.Equal(3, ForkGrisgol.Prepare(w, g));
        Assert.Equal(0, ForkGrisgol.Prepare(w, g));                              // not twice
        Assert.Equal(3, g.SpellAbilities.Count(a => a.CasterLevel == 20 && a.Ready));
        g.LastSpell = new SpellCastInfo { SpellId = 1, SpellLike = true, SaveDC = -1 };
        int innate = w.Resources.TwoDA("spells").GetInt(1, "Innate");
        Assert.Equal(10 + innate / 2, CreatureRules.SpellSaveDC(w, g));
    }

    [DataFact]
    public void AFistOnAPhylacteryGolemRaisesDustParalysesAndBurns()
    {
        var (w, g) = Make();
        g.Locals.Ints[ForkGrisgol.Local] = 1;
        var foe = w.Creatures.FromTemplate(new GffStruct());
        foe.Classes.Add(new CreatureClass { Class = 4, Level = 1 });
        foe.Race = 6;
        foe.MaxHitPoints = foe.CurrentHitPoints = 200;
        w.Register(foe);
        CreatureRules.EnsureInit(w, foe);
        w.AddToArea(foe, g.Area!, g.Position + new Vector3(1, 0, 0), 0);
        var combat = w.System<CombatSystem>();
        combat.Dice = new ScriptedDice(1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1);      // every save fails
        int hp = foe.CurrentHitPoints;
        ForkGrisgol.Defend(w, new AttackContext { World = w, Attacker = foe, Target = g, Dice = combat.Dice }, 5);
        Assert.True(foe.CurrentHitPoints < hp);                                  // the negative energy
        Assert.Contains(foe.Effects, e => e.Tag == ForkGrisgol.ParalysisTag);
        Assert.Contains(foe.Effects, e => e.Type == EffectConstants.Of(w)["EFFECT_TYPE_ABILITY_DECREASE"]);
    }
}
