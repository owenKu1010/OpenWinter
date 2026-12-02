using System.Numerics;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Skills;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>What a plane's dominant element and energy do round by round (DMG 3.5 p.149).</summary>
public class ForkPlaneEnergyTests
{
    const int Human = 6, Undead = 24;

    static (World W, ForkPlaneEnergy Energy) Make()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var w = new World(rm);
        var energy = w.System<ForkPlaneSystem>().Energy;
        energy.Dice = _ => 1;                                   // a save of 1 always fails, and a die shows 1
        return (w, energy);
    }

    static Area Add(World w, string plane, string element = "", string energy = "")
    {
        var a = new Area { ResRef = "a" + w.Areas.Count };
        a.Locals.Strings["OW_PLANE"] = plane;
        if (element.Length > 0) a.Locals.Strings["OW_PLANE_ELEMENT"] = element;
        if (energy.Length > 0) a.Locals.Strings["OW_PLANE_ENERGY"] = energy;
        w.Register(a);
        w.Areas.Add(a);
        return a;
    }

    static Creature Put(World w, Area a, int race = Human, int hp = 100)
    {
        var c = new Creature { Race = (ushort)race };
        c.Abilities[NwRules.AbilityCon] = 10;
        c.BaseHitPoints = hp;
        c.MaxHitPoints = c.CurrentHitPoints = hp;
        w.Register(c);
        w.AddToArea(c, a, new Vector3(1, 1, 0), 0);
        CreatureRules.SyncHitPoints(w, c);
        return c;
    }

    static void Move(World w, Creature c, Area to) => w.AddToArea(c, to, new Vector3(1, 1, 0), 0);

    [DataFact]
    public void TheFirePlaneBurnsThreeD10ARoundButNotItsNativesOrWhoIsMarked()
    {
        var (w, energy) = Make();
        var fire = Add(w, "fire");
        var pc = Put(w, fire);
        energy.Round(pc);
        Assert.Equal(97, HitPoints.Current(pc));                // 3d10 of ones

        var native = Put(w, fire);
        native.Locals.Strings[ForkPlanes.HomeLocal] = "fire";
        var marked = Put(w, fire);
        marked.Locals.Ints[ForkPlaneEnergy.ImmuneLocal] = 1;
        energy.Round(native);
        energy.Round(marked);
        Assert.Equal(100, HitPoints.Current(native));
        Assert.Equal(100, HitPoints.Current(marked));

        var town = Put(w, Add(w, "material"));
        energy.Round(town);
        Assert.Equal(100, HitPoints.Current(town));
    }

    [DataFact]
    public void ClassicRulesOrTheRuleOffLeaveTheElementsAlone()
    {
        var (w, energy) = Make();
        var pc = Put(w, Add(w, "fire"));
        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        energy.Step();
        Assert.Equal(100, HitPoints.Current(pc));
    }

    [DataFact]
    public void PositiveEnergyHealsAndTheMajorKindPilesUpTemporaryHitPointsThatFadeAfterLeaving()
    {
        var (w, energy) = Make();
        var minor = Put(w, Add(w, "ysgard"));
        HitPoints.Damage(w, minor, GameObject.InvalidId, 10, 8);
        energy.Round(minor);
        Assert.Equal(92, HitPoints.Current(minor));             // fast healing 2

        energy.Dice = sides => sides;                           // saves pass
        var plane = Add(w, "positive");
        var pc = Put(w, plane);
        energy.Round(pc);
        energy.Round(pc);
        var boost = pc.Effects.Single(e => e.Tag == ForkPlaneEnergy.BoostTag);
        Assert.Equal(10, boost.Ints[0]);
        Assert.Equal(EffectConstants.Of(w).Permanent, boost.DurationType);

        Move(w, pc, Add(w, "material"));
        energy.Round(pc);
        boost = pc.Effects.Single(e => e.Tag == ForkPlaneEnergy.BoostTag);
        Assert.Equal(10, boost.Ints[0]);
        Assert.Equal(EffectConstants.Of(w).Temporary, boost.DurationType);   // goes 1d20 rounds later
    }

    [DataFact]
    public void ComingIntoMajorPositiveEnergyBlindsOnAFailedSave()
    {
        var (w, energy) = Make();
        var pc = Put(w, Add(w, "positive"));
        energy.Round(pc);
        Assert.Contains(pc.Effects, e => e.Tag == ForkPlaneEnergy.BoostTag + "_BLIND");
    }

    [DataFact]
    public void TooManyTemporaryHitPointsBurstTheCreatureOnAFailedSave()
    {
        var (w, energy) = Make();
        var pc = Put(w, Add(w, "positive"), hp: 4);
        energy.Dice = sides => sides;
        energy.Round(pc);                                       // 5 over 4 hit points, but the save passes
        Assert.False(pc.IsDead);
        energy.Dice = _ => 1;
        energy.Round(pc);
        Assert.True(pc.IsDead);
    }

    [DataFact]
    public void NegativeEnergyHurtsTheLivingAndDrainsThemWhereItIsMajor()
    {
        var (w, energy) = Make();
        var minor = Add(w, "material", energy: "negative-minor");
        var pc = Put(w, minor);
        var dead = Put(w, minor, Undead);
        energy.Round(pc);
        energy.Round(dead);
        Assert.Equal(99, HitPoints.Current(pc));
        Assert.Equal(100, HitPoints.Current(dead));

        var major = Put(w, Add(w, "negative"));
        major.Classes.Add(new CreatureClass { Class = 4, Level = 5 });
        energy.Round(major);
        Assert.Equal(1, major.Effects.Where(e => e.Type == NwRules.EffectNegativeLevel).Sum(e => e.Ints[0]));
        energy.Dice = sides => sides;
        energy.Round(major);
        Assert.Equal(1, major.Effects.Where(e => e.Type == NwRules.EffectNegativeLevel).Sum(e => e.Ints[0]));
    }

    [DataFact]
    public void AlignedPlanesCostThoseOfOtherAlignmentsOnTheirChecks()
    {
        var (w, _) = Make();
        const int Cha = NwRules.AbilityCha, Wis = NwRules.AbilityWis, Str = NwRules.AbilityStr;
        var celestia = Add(w, "celestia");                      // mildly good, mildly lawful
        var fiend = Put(w, celestia);
        fiend.GoodEvil = 0;
        fiend.LawfulChaotic = 0;
        Assert.Equal(-4, ForkPlaneAlignment.Penalty(w, fiend, Cha));   // opposed on both axes
        Assert.Equal(0, ForkPlaneAlignment.Penalty(w, fiend, Wis));    // mild: Charisma only
        Assert.Equal(0, ForkPlaneAlignment.Penalty(w, fiend, Str));

        var elysium = Add(w, "elysium");                        // strongly good
        var neutral = Put(w, elysium);
        neutral.GoodEvil = neutral.LawfulChaotic = 50;
        Assert.Equal(-2, ForkPlaneAlignment.Penalty(w, neutral, Wis));
        var saint = Put(w, elysium);
        saint.GoodEvil = 100;
        Assert.Equal(0, ForkPlaneAlignment.Penalty(w, saint, Cha));

        var outlands = Add(w, "outlands", "");                  // mildly neutral: nothing
        outlands.Locals.Strings["OW_PLANE_GOODEVIL"] = "neutral-strong";
        outlands.Locals.Strings["OW_PLANE_LAWCHAOS"] = "neutral-strong";
        var paladin = Put(w, outlands);
        paladin.GoodEvil = paladin.LawfulChaotic = 100;
        Assert.Equal(-4, ForkPlaneAlignment.Penalty(w, paladin, Wis));
        Assert.Equal(0, ForkPlaneAlignment.Penalty(w, Put(w, Add(w, "material")), Cha));

        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        Assert.Equal(0, ForkPlaneAlignment.Penalty(w, fiend, Cha));
    }

    [DataFact]
    public void OnTheWaterPlaneWhoNeedsAirHoldsItsBreathAndThenDrowns()
    {
        var (w, energy) = Make();
        var water = Add(w, "water");
        var pc = Put(w, water);
        int rounds = CreatureRules.BreathRounds(w, pc);
        for (int i = 0; i < rounds; i++) energy.Round(pc);
        Assert.Equal(100, HitPoints.Current(pc));
        energy.Round(pc);                                       // the check fails: 0 hit points (where a creature not a player dies)
        Assert.True(HitPoints.Current(pc) <= 0);

        var dead = Put(w, water, Undead);
        for (int i = 0; i <= rounds; i++) energy.Round(dead);
        Assert.Equal(100, HitPoints.Current(dead));
        Assert.False(dead.Locals.Ints.ContainsKey(ForkPlaneEnergy.BreathLocal));
    }
}
