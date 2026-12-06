using System.Numerics;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Skills;
using OpenWinter.Game.Society;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 469, items 7-10: what the clockwork steed, the topiary guardian and the clockwork repairer need of the engine (tabletop rules).</summary>
public class ForkClockworkTests
{
    static ForkManeuversTests.Scene Steed(out Creature horse)
    {
        var s = new ForkManeuversTests.Scene();
        horse = s.Spawn(1f, 0);
        CreatureRules.CreatureSize(s.W, s.Pc);
        CreatureRules.CreatureSize(s.W, horse);
        horse.Size = s.Pc.Size + 1;
        horse.Locals.Ints[ForkMountSystem.NeedsRiderLocal] = 1;
        return s;
    }

    void Ticks(ForkManeuversTests.Scene s, int n) { for (int i = 0; i < n; i++) s.F.Server.Tick(.1f); }

    [DataFact]
    public void ASteedThatNeedsARiderStandsStillWithoutOneOrWithOneWhoCannotAct()
    {
        using var s = Steed(out var horse);
        var mounts = s.W.System<ForkMountSystem>();
        Ticks(s, 12);
        Assert.True(mounts.Unridden(horse));
        Assert.True(s.W.ActGates.Count > 0, "gate registered");
        Assert.True(s.W.ActGates.Holds(horse));                       // nobody on it: held, it does not swing or move

        Assert.Equal(ForkMountSystem.Mounted, mounts.Mount(s.Pc, horse));
        Ticks(s, 12);
        Assert.False(mounts.Unridden(horse));
        Assert.False(s.W.ActGates.Holds(horse));                      // a rider who can act: it answers

        var k = EffectConstants.Of(s.W);
        s.W.System<EffectSystem>().Apply(new Effect { Type = NwRules.EffectParalyze, SubType = k.Extraordinary, Creator = s.Pc.Id, Tag = "t" }, k.Permanent, s.Pc, 0);
        Ticks(s, 12);
        Assert.True(mounts.Unridden(horse));                          // a held rider: it stops too
        Assert.True(s.W.ActGates.Holds(horse));
    }

    [DataFact]
    public void ASteedWithoutTheVariableOrUnderClassicRulesIsNeverHeld()
    {
        using var s = Steed(out var horse);
        var plain = s.Spawn(-1f, 0);
        Ticks(s, 12);
        Assert.False(s.W.ActGates.Holds(plain));                      // no variable: an ordinary creature
        s.Classic();
        Ticks(s, 12);
        Assert.False(s.W.System<ForkMountSystem>().Unridden(horse));  // classic rules: the variable does nothing
        Assert.False(s.W.ActGates.Holds(horse));
    }

    [DataFact]
    public void ANaturalBlowCountsAsTheAlignmentTheCreatureStringSaysOnlyInTabletopRules()
    {
        using var s = new ForkManeuversTests.Scene();
        var foe = s.Foe(1.2f, 0);
        var rules = (CreatureCombatRules)s.Combat.Rules;
        const BlowTraits Mask = BlowTraits.Lawful | BlowTraits.Chaotic | BlowTraits.Good | BlowTraits.Evil;
        BlowTraits Natural(bool creatureWeapon) =>
            (ForkReduction.Traits(s.W, rules, rules.Context(s.Pc, foe, null, false, s.Combat.Dice), rules.Stats(null) with { Creature = creatureWeapon }) ?? BlowTraits.None) & Mask;
        Assert.Equal(BlowTraits.None, Natural(true));
        s.Pc.Locals.Strings[ForkReduction.AlignedAttackLocal] = "lawful; Evil;Nonsense";
        Assert.Equal(BlowTraits.Lawful | BlowTraits.Evil, Natural(true));
        Assert.Equal(BlowTraits.None, Natural(false));                  // only its natural weapons, not a sword in its hand
        s.Classic();
        Assert.Null(ForkReduction.Traits(s.W, rules, rules.Context(s.Pc, foe, null, false, s.Combat.Dice), rules.Stats(null) with { Creature = true }));
    }

    [DataTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void TremorsenseFindsWhatStandsOnTheGroundWithinRangeOnlyInTabletopRules(bool classic)
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var w = new World(rm);
        w.Register(w.Module);
        if (classic) w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        var area = new Area(); w.Register(area); w.Areas.Add(area);
        Creature Add(float x)
        {
            var c = new Creature { RulesInitialised = true, CurrentHitPoints = 50, MaxHitPoints = 50, Race = 6, Faction = 1 };
            Array.Fill(c.Abilities, 10);
            w.AddToArea(c, area, new Vector3(x, 0, 0), 0, exact: true, enterEvent: false);
            return c;
        }
        var guardian = Add(0);
        var near = Add(26f);          // 85 ft: out of hearing, within 90 ft
        var far = Add(-40f);          // beyond both
        var perception = w.System<PerceptionSystem>();
        perception.Update(guardian);
        Assert.DoesNotContain(near.Id, guardian.Society.Heard);
        guardian.Locals.Ints[ForkBurrow.TremorLocal] = 90;
        perception.Update(guardian);
        Assert.Equal(!classic, guardian.Society.Heard.Contains(near.Id));
        Assert.DoesNotContain(far.Id, guardian.Society.Heard);
    }

    [DataTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void AMotionlessCreatureIsFoundOnlyByASpotCheckAgainstItsDcAndOnlyWhileItStandsStill(bool classic)
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var w = new World(rm);
        w.Register(w.Module);
        if (classic) w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        var area = new Area(); w.Register(area); w.Areas.Add(area);
        Creature Add(float x)
        {
            var c = new Creature { RulesInitialised = true, CurrentHitPoints = 50, MaxHitPoints = 50, Race = 6, Faction = 1 };
            Array.Fill(c.Abilities, 10);
            w.AddToArea(c, area, new Vector3(x, 0, 0), 0, exact: true, enterEvent: false);
            return c;
        }
        var skills = w.System<SkillSystem>();
        skills.StealthDie = _ => 1;
        var watcher = Add(0);
        var shrub = Add(8f);
        shrub.Locals.Ints[SkillSystem.MotionlessDcLocal] = 30;
        Assert.Equal(classic ? 0 : 30, skills.MotionlessDC(shrub));
        if (!classic)
        {
            int at30 = skills.SpotTotal(watcher, shrub);
            shrub.Locals.Ints[SkillSystem.MotionlessDcLocal] = 50;
            Assert.Equal(20, at30 - skills.SpotTotal(watcher, shrub));      // the DC is what it must beat
            shrub.Locals.Ints[SkillSystem.MotionlessDcLocal] = 30;
            Assert.False(skills.SpotSucceeds(watcher, shrub));
        }
        var perception = w.System<PerceptionSystem>();
        perception.Update(watcher);
        Assert.Equal(classic, watcher.Society.Seen.Contains(shrub.Id));     // unseen while it holds still (classic: the variable does nothing)
        Assert.Equal(classic, watcher.Society.Heard.Contains(shrub.Id));
        shrub.Speed = 1f;                                                    // once it moves it is just a creature
        Assert.Equal(0, skills.MotionlessDC(shrub));
        shrub.Speed = 0f;
        shrub.InCombat = true;
        Assert.Equal(0, skills.MotionlessDC(shrub));
    }
}
