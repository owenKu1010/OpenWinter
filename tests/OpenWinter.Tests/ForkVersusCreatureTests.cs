using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Skills;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>接口 261: an effect that counts only against one creature (charm-style bonuses).</summary>
public class ForkVersusCreatureTests
{
    const int Persuade = 12;

    static (World W, Creature Caster, Creature Foe, Creature Watcher) Make()
    {
        var rm = ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm"));
        var w = new World(rm);
        w.Register(w.Module);
        var area = new OpenWinter.Game.Areas.AreaLoader(w).Load("m0q1b");
        w.Areas.Add(area);
        Creature Put(float x)
        {
            var c = new Creature { RulesInitialised = true, CurrentHitPoints = 500, MaxHitPoints = 500, BaseHitPoints = 500, Race = 6 };
            for (int i = 0; i < 6; i++) c.Abilities[i] = 10;
            w.AddToArea(c, area, new(x, 15, 0), 0, exact: true, enterEvent: false);
            return c;
        }
        return (w, Put(30), Put(32), Put(33));
    }

    [DataFact]
    public void ASkillAndSaveBonusCountOnlyAgainstTheOneCreature()
    {
        var (w, me, charmed, other) = Make();
        var k = EffectConstants.Of(w);
        int rank = CreatureRules.SkillRank(w, me, Persuade);
        int will = CreatureRules.SavingThrow(w, me, NwRules.SaveWill, NwRules.SaveTypeAll, charmed);

        var skill = new Effect { Type = NwRules.EffectSkillIncrease, SubType = k.Magical };
        skill.Ints[0] = Persuade;
        skill.Ints[1] = 4;
        var save = new Effect { Type = NwRules.EffectSavingThrowIncrease, SubType = k.Magical };
        save.Ints[0] = NwRules.SaveWill;
        save.Ints[1] = 2;
        save.Ints[2] = NwRules.SaveTypeAll;
        var mine = ForkVersusCreature.Mark(skill, charmed.Id);
        Assert.Equal(GameObject.InvalidId, skill.VersusCreature);                    // a copy: the script's effect is unchanged
        w.System<EffectSystem>().Apply(mine, k.Permanent, me, 0);
        w.System<EffectSystem>().Apply(ForkVersusCreature.Mark(save, charmed.Id), k.Permanent, me, 0);

        Assert.Equal(rank, CreatureRules.SkillRank(w, me, Persuade));               // not in the plain rank
        Assert.Equal(4, ForkVersusCreature.SkillBonus(w, me, Persuade, charmed));
        Assert.Equal(0, ForkVersusCreature.SkillBonus(w, me, Persuade, other));
        Assert.Equal(0, ForkVersusCreature.SkillBonus(w, me, Persuade, null));
        Assert.Equal(will + 2, CreatureRules.SavingThrow(w, me, NwRules.SaveWill, NwRules.SaveTypeAll, charmed));
        Assert.Equal(will, CreatureRules.SavingThrow(w, me, NwRules.SaveWill, NwRules.SaveTypeAll, other));
        Assert.Equal(will, CreatureRules.SavingThrow(w, me, NwRules.SaveWill));

        var back = NativeEffects.Read(w, NativeEffects.Write(w, mine), out _);        // kept in a save
        Assert.Equal(charmed.Id, back!.VersusCreature);
    }

    [DataFact]
    public void FeintsAndLiesCountWhatIsOnlyAgainstTheOtherSide()
    {
        // 接口 289
        var (w, me, foe, other) = Make();
        var k = EffectConstants.Of(w);
        var combat = w.System<CombatSystem>();
        w.Module.Locals.Ints[CombatSystem.SenseMotiveSkillVariable] = Persuade;
        int plain = combat.SenseMotive(foe);

        void Give(Creature c, int skill, int n, Creature versus)
        {
            var e = new Effect { Type = NwRules.EffectSkillIncrease, SubType = k.Magical };
            e.Ints[0] = skill;
            e.Ints[1] = n;
            w.System<EffectSystem>().Apply(ForkVersusCreature.Mark(e, versus.Id), k.Permanent, c, 0);
        }
        Give(foe, Persuade, 4, me);
        Assert.Equal(plain + 4, combat.SenseMotive(foe, me));
        Assert.Equal(plain, combat.SenseMotive(foe, other));

        Give(me, SkillIds.Bluff, 40, foe);
        Assert.True(ForkLies.Bluff(w, me, foe, doubt: 20));
        Assert.False(ForkLies.Bluff(w, me, other, doubt: 25));
    }
}
