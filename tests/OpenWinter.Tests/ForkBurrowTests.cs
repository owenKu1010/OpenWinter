using System.Numerics;
using System.Reflection;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Skills;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>What can be done about a burrower (tabletop rules), and what Scent is good for beyond noticing.</summary>
public class ForkBurrowTests
{
    static (World W, Creature Pc, Creature Beast) Setup(ModuleTransitionTests.Fixture f, bool classic = false, float away = 1.5f)
    {
        var (session, _) = f.Join("Digger");
        var w = f.Server.World; var pc = session.Creature!;
        if (classic) w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        CreatureRules.EnsureInit(w, pc);
        pc.Area!.Are.SetInt("Flags", 4);                       // natural ground
        var beast = w.Creatures.FromBlueprint("x0_wyrmling_red")!;
        w.AddToArea(beast, pc.Area!, pc.Position + new Vector3(away, 0, 0), 0);
        CreatureRules.EnsureInit(w, beast);
        w.Factions.SetTemporary(beast, pc, 0, false, 0);
        beast.MaxHitPoints = beast.CurrentHitPoints = 1000;
        beast.Locals.Ints[CreatureRules.BurrowSpeedLocal] = 20;
        Assert.True(w.Factions.IsEnemyOf(pc, beast));
        return (w, pc, beast);
    }

    static void Bury(Creature c)
    {
        c.Locals.Ints[CreatureRules.BurrowingLocal] = 1;
        c.Locals.Ints[CreatureRules.BurrowWantLocal] = 1;
    }

    static int Opportunities(World w, Creature c) => w.System<CombatSystem>().State(c).AttacksOfOpportunity;

    [DataTheory]
    [InlineData(true, false, 0, 1)]        // fighting: strikes as it comes up
    [InlineData(false, false, 0, 0)]       // taken by surprise
    [InlineData(false, false, 60, 1)]      // feels it coming
    [InlineData(true, true, 60, 0)]        // classic rules: nothing new
    public void AReadyFoeStrikesWhatComesUp(bool fighting, bool classic, int tremor, int attacks)
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, beast) = Setup(f, classic);
        Bury(beast);
        pc.Locals.Ints[ForkBurrow.TremorLocal] = tremor;
        pc.InCombat = fighting;
        beast.Locals.Ints.Remove(CreatureRules.BurrowWantLocal);
        CreatureRules.StepBurrow(w, beast);
        Assert.False(CreatureRules.IsBurrowing(beast));
        Assert.Equal(attacks, Opportunities(w, pc));
    }

    [DataFact]
    public void TremorsenseFeelsItOnlyInRangeAndOnTheGround()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, beast) = Setup(f, away: 5);
        Bury(beast);
        Assert.False(ForkBurrow.Pinpoints(w, pc, beast));
        pc.Locals.Ints[ForkBurrow.TremorLocal] = 30;
        Assert.True(ForkBurrow.Pinpoints(w, pc, beast));
        Assert.False(CombatVision.CanSee(w, pc, beast));       // feeling it is not reaching it
        pc.Locals.Ints[ForkBurrow.TremorLocal] = 10;
        Assert.False(ForkBurrow.Pinpoints(w, pc, beast));
        pc.Locals.Ints[ForkBurrow.TremorLocal] = 30;
        pc.Locals.Ints["OW_FLY"] = 3;
        Assert.False(ForkBurrow.Pinpoints(w, pc, beast));
    }

    [DataTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnEarthquakeDrivesItOutAndItCannotDigInAtOnce(bool classic)
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, beast) = Setup(f, classic, away: 5);
        Bury(beast);
        var spells = w.Resources.TwoDA("spells");
        int quake = Enumerable.Range(0, spells.RowCount).First(i => spells.Get(i, "Label").Contains("earthquake", StringComparison.OrdinalIgnoreCase));
        ForkBurrow.SpellLanded(w, pc, new SpellCastInfo { SpellId = 0, TargetLocation = pc.Location });
        CreatureRules.StepBurrow(w, beast);
        Assert.True(CreatureRules.IsBurrowing(beast));
        ForkBurrow.SpellLanded(w, pc, new SpellCastInfo { SpellId = quake, TargetLocation = pc.Location });
        CreatureRules.StepBurrow(w, beast);
        Assert.Equal(classic, CreatureRules.IsBurrowing(beast));
        if (classic) return;
        beast.Locals.Ints[CreatureRules.BurrowWantLocal] = 1;
        CreatureRules.StepBurrow(w, beast);
        Assert.False(CreatureRules.IsBurrowing(beast));        // not for a round
        Assert.False(ForkBurrow.MayDig(w, beast));
    }

    [DataFact]
    public void AfterASwingItStaysUpForARound()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, _, beast) = Setup(f);
        Assert.True(ForkBurrow.MayDig(w, beast));
        w.System<CombatSystem>().State(beast).LastSwingAt = w.Time - 2;
        Assert.False(ForkBurrow.MayDig(w, beast));
        w.System<CombatSystem>().State(beast).LastSwingAt = w.Time - 6.1;
        Assert.True(ForkBurrow.MayDig(w, beast));
        w.System<CombatSystem>().State(beast).LastSwingAt = w.Time - 2;
        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        Assert.True(ForkBurrow.MayDig(w, beast));
    }

    [DataFact]
    public void AnAreaOfEffectDoesNotReachUnderTheGroundUntilItComesUp()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, beast) = Setup(f, away: 2);
        Bury(beast);
        var k = EffectConstants.Of(w);
        var fx = w.System<EffectSystem>();
        fx.ApplyAtLocation(new Effect { Type = k.AreaOfEffect, Ints = [2], Creator = pc.Id }, k.Temporary, beast.Location, 60);
        var aoe = pc.Area!.Objects.OfType<AreaOfEffect>().Single();
        Assert.True(aoe.Contains(beast.Position));
        Assert.DoesNotContain(beast.Id, aoe.Inside);
        beast.Locals.Ints.Remove(CreatureRules.BurrowWantLocal);
        CreatureRules.StepBurrow(w, beast);
        typeof(EffectSystem).GetMethod("StepAreaOfEffect", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(fx, [aoe, w.Time, false]);
        Assert.Contains(beast.Id, aoe.Inside);
    }

    [DataFact]
    public void AHunterGoesUnderToADistantFoe()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, beast) = Setup(f);
        beast.Locals.Ints[ForkBurrow.HuntsLocal] = 1;
        var combat = w.System<CombatSystem>();
        combat.State(beast).Target = pc.Id;
        CreatureRules.StepBurrow(w, beast);
        Assert.False(CreatureRules.IsBurrowing(beast));        // in reach: it just fights
        var away = new[] { new Vector3(9, 0, 0), new Vector3(-9, 0, 0), new Vector3(0, 9, 0), new Vector3(0, -9, 0) }
            .Select(d => pc.Position + d).First(p => { beast.Position = p; return CreatureRules.CanDigHere(w, beast); });
        beast.Position = away;
        CreatureRules.StepBurrow(w, beast);
        Assert.True(CreatureRules.IsBurrowing(beast));
        CreatureRules.StepBurrow(w, beast);
        Assert.Equal(pc.Id, Assert.IsType<MoveAction>(beast.Actions[0]).TargetObject);
        beast.Position = pc.Position + new Vector3(1.5f, 0, 0);
        CreatureRules.StepBurrow(w, beast);
        Assert.False(CreatureRules.IsBurrowing(beast));        // up beside it, and at it
        Assert.Equal(pc.Id, Assert.IsType<AttackAction>(beast.Actions[0]).Target);
    }

    [DataTheory]
    [InlineData(0, 30)]
    [InlineData(1, 30)]
    [InlineData(2, 60)]
    [InlineData(3, 90)]
    [InlineData(9, 90)]
    public void AStrongOdourIsSmelledFromFartherOff(int odour, float feet)
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, beast) = Setup(f);
        if (odour > 0) beast.Locals.Ints[ForkScent.OdourLocal] = odour;
        Assert.Equal(feet, ForkScent.RangeFeet(w, pc, beast));
    }

    [DataFact]
    public void ScentFollowsTracksWithoutTheTrackFeat()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, _) = Setup(f, away: 5);
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = 4, Level = 1 });        // a fighter
        pc.Abilities[NwRules.AbilityWis] = 100;                            // beats any DC here by Wisdom alone
        var trails = w.System<ForkTrails>();
        bool Track() => trails.Resolve(pc, SkillIds.Heal);
        pc.Area!.Locals.Ints["OW_TRACK_GROUND"] = 15;
        Assert.True(Track());                                              // finds them, but only plain tracks can be followed without the feat
        Assert.Null(trails.FollowedBy(pc));
        foreach (var key in pc.Locals.Ints.Keys.Where(x => x.StartsWith("OW_TRACK_AGAIN")).ToList()) pc.Locals.Ints.Remove(key);
        pc.Feats.Add(ForkClassRules.FeatScent);
        Assert.True(Track());
        Assert.NotNull(trails.FollowedBy(pc));
        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        Assert.False(ForkClassRules.HasScent(w, pc));
    }
}
