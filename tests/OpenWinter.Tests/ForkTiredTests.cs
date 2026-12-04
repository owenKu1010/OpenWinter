using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Skills;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Requests 177-179: a tired creature walks, a rest says how long it was, breath counts the Constitution it has now.</summary>
public class ForkTiredTests
{
    static (World W, Creature Pc) Start(ModuleTransitionTests.Fixture f)
    {
        var (session, _) = f.Join("Traveller");
        return (f.Server.World, session.Creature!);
    }

    [DataFact]
    public void AFatiguedCreatureWalks()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, c) = Start(f);
        float run = Movement.MaxSpeed(w, c, out bool walking);
        Assert.False(walking);
        c.WalkRequested = true;
        float walk = Movement.MaxSpeed(w, c, out _);
        c.WalkRequested = false;
        Assert.True(walk < run);
        ForkFatigue.Tire(w, c);
        Assert.Equal(walk, Movement.MaxSpeed(w, c, out walking), 3);
        Assert.True(walking);
        ForkFatigue.Cure(w, c);
        Assert.Equal(run, Movement.MaxSpeed(w, c, out walking), 3);
        Assert.False(walking);
    }

    [DataFact]
    public void RageFatigueTagStopsRunningAndTiredAgainExhausts()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, c) = Start(f);
        float run = Movement.MaxSpeed(w, c, out _);
        var fx = w.System<EffectSystem>();
        var k = EffectConstants.Of(w);
        fx.Apply(new Effect { Type = NwRules.EffectAbilityDecrease, Tag = ForkFatigue.RageFatigue, Creator = c.Id }, k.Permanent, c, 0);
        Assert.Equal(ForkFatigue.Fatigued, ForkFatigue.Level(w, c));
        Assert.True(ForkRunGate.Walks(w, c));
        Assert.True(ForkFatigue.BlocksCharge(w, c));
        ForkFatigue.Tire(w, c);
        Assert.Equal(ForkFatigue.Exhausted, ForkFatigue.Level(w, c));
        ForkFatigue.Cure(w, c);
        fx.RemoveWhere(c, e => e.Tag == ForkFatigue.RageFatigue);
        Assert.Equal(0, ForkFatigue.Level(w, c));
        Assert.Equal(run, Movement.MaxSpeed(w, c, out _), 3);
    }

    [DataFact]
    public void ClassicRulesLetItRun()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, c) = Start(f);
        ForkFatigue.Tire(w, c);
        Assert.True(ForkRunGate.Walks(w, c));
        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        Assert.False(ForkRunGate.Walks(w, c));
        Assert.Equal(0, ForkRestTime.Length(w));
    }

    [DataFact]
    public void ARestSaysHowLongItWas()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, c) = Start(f);
        Assert.Equal(0, ForkRestTime.LastHours(c));
        CreatureRules.Rest(w, c);
        Assert.Equal(8, ForkRestTime.LastHours(c));
        w.Module.Locals.Ints[ForkRestTime.HoursVariable] = 1;
        CreatureRules.Rest(w, c);
        Assert.Equal(1, ForkRestTime.LastHours(c));
    }

    [DataFact]
    public void BreathCountsTheConstitutionItHasNow()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, c) = Start(f);
        int con = CreatureRules.AbilityScore(w, c, NwRules.AbilityCon);
        int per = CreatureRules.BreathRounds(w, c) / con;
        var k = EffectConstants.Of(w);
        var e = new Effect { Type = k["EFFECT_TYPE_ABILITY_INCREASE"], Creator = c.Id };
        e.Ints[0] = NwRules.AbilityCon; e.Ints[1] = 4;
        w.System<EffectSystem>().Apply(e, k.Permanent, c, 0);
        Assert.Equal(con + 4, CreatureRules.AbilityScore(w, c, NwRules.AbilityCon));
        Assert.Equal(per * (con + 4), CreatureRules.BreathRounds(w, c));
    }
}

/// <summary>Request 164: who of the same order owes a character aid.</summary>
public class ForkOrdersTests
{
    [DataFact]
    public void ALowerMemberOfTheSameOrderOwesAid()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Warlord");
        var w = f.Server.World;
        var pc = session.Creature!;
        Creature Npc(float x)
        {
            var c = new Creature { Faction = FactionTable.Commoner };
            w.Register(c);
            w.AddToArea(c, pc.Area!, pc.Position + new System.Numerics.Vector3(x, 0, 0), 0, exact: true, enterEvent: false);
            return c;
        }
        var far = Npc(6); var near = Npc(2); var senior = Npc(1); var stranger = Npc(1);
        ForkOrders.Join(pc, "kensai", 10);
        ForkOrders.Join(far, "Kensai", 3);
        ForkOrders.Join(near, "kensai", 9);
        ForkOrders.Join(senior, "kensai", 10);
        ForkOrders.Join(stranger, "monks", 1);
        Assert.Equal(ForkOrders.Owes, ForkOrders.Owed(w, pc, near));
        Assert.Equal(ForkOrders.NotLower, ForkOrders.Owed(w, pc, senior));
        Assert.Equal(ForkOrders.NotOfTheOrder, ForkOrders.Owed(w, pc, stranger));
        Assert.Equal(new[] { near, far }, ForkOrders.Members(w, pc));
        Assert.Equal(ForkOrders.NoScript, ForkOrders.Ask(w, pc, near, 1));
        Assert.Equal(ForkOrders.NotLower, ForkOrders.Ask(w, pc, senior, 1));
        ForkOrders.Join(near, "", 0);
        Assert.Equal(ForkOrders.NotOfTheOrder, ForkOrders.Owed(w, pc, near));
        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        Assert.Equal(ForkOrders.NotOfTheOrder, ForkOrders.Owed(w, pc, far));
    }
}

public class ForkDominationTests
{
    [DataFact]
    public void ADominatedPlayerCharacterTakesNoOrdersAndFightsItsLordsEnemies()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Thrall");
        var w = f.Server.World;
        var pc = session.Creature!;
        var rule = w.System<OpenWinter.Game.Players.ForkDomination>();
        var lord = new Creature { Faction = FactionTable.Hostile };
        var friend = new Creature { Faction = FactionTable.Commoner };
        w.Register(lord); w.Register(friend);
        w.AddToArea(lord, pc.Area!, pc.Position + new System.Numerics.Vector3(2, 0, 0), 0, exact: true, enterEvent: false);
        w.AddToArea(friend, pc.Area!, pc.Position + new System.Numerics.Vector3(0, 2, 0), 0, exact: true, enterEvent: false);

        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        Assert.Equal(OpenWinter.Game.Players.ForkDomination.Classic, rule.Begin(pc, lord));
        w.Module.Locals.Ints.Remove(SkillSystem.ClassicRulesVariable);
        Assert.Equal(OpenWinter.Game.Players.ForkDomination.NotPlayerCharacter, rule.Begin(friend, lord));
        Assert.Equal(OpenWinter.Game.Players.ForkDomination.BadLord, rule.Begin(pc, pc));

        Assert.Equal(OpenWinter.Game.Players.ForkDomination.Done, rule.Begin(pc, lord, "OW_TEST_ENSLAVE"));
        Assert.True(OpenWinter.Game.Players.ForkDomination.Is(pc));
        Assert.Same(lord, OpenWinter.Game.Players.ForkDomination.Lord(w, pc));
        Assert.False(OpenWinter.Game.Requests.ClientRequests.Handle(w, pc, "rest", ""));
        Assert.True(OpenWinter.Game.Requests.ClientRequests.Handle(w, pc, "character", ""));

        // The effect it hangs on is not there: the next look gives the character back.
        rule.Step(1f);
        Assert.False(OpenWinter.Game.Players.ForkDomination.Is(pc));

        // With no tag it lasts, follows the lord, and ends when the lord dies.
        Assert.Equal(OpenWinter.Game.Players.ForkDomination.Done, rule.Begin(pc, lord));
        rule.Step(1f);
        Assert.True(OpenWinter.Game.Players.ForkDomination.Is(pc));
        Assert.Contains(pc.Actions, a => a.ActionType == 35);
        lord.IsDead = true;
        rule.Step(1f);
        Assert.False(OpenWinter.Game.Players.ForkDomination.Is(pc));
    }
}

public class ForkCompanionLossTests
{
    [DataFact]
    public void AMasterIsMarkedWhenItsAnimalCompanionIsSentAwayAndNotUnderClassicRules()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Druid");
        var w = f.Server.World;
        var pc = session.Creature!;
        Creature Companion()
        {
            var c = new Creature { Faction = pc.Faction, Master = pc.Id, AssociateType = OpenWinter.Game.Society.AssociateService.AnimalCompanion };
            w.Register(c);
            w.AddToArea(c, pc.Area!, pc.Position, 0, exact: true, enterEvent: false);
            return c;
        }

        var first = Companion();
        ForkCompanionLoss.Mark(w, pc, first);
        Assert.True(ForkCompanionLoss.Lost(pc));
        ForkCompanionLoss.Clear(pc);
        Assert.False(ForkCompanionLoss.Lost(pc));

        // A familiar is not an animal companion.
        first.AssociateType = OpenWinter.Game.Society.AssociateService.Familiar;
        ForkCompanionLoss.Mark(w, pc, first);
        Assert.False(ForkCompanionLoss.Lost(pc));
        first.AssociateType = OpenWinter.Game.Society.AssociateService.AnimalCompanion;

        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        ForkCompanionLoss.Mark(w, pc, first);
        Assert.False(ForkCompanionLoss.Lost(pc));
        w.Module.Locals.Ints.Remove(SkillSystem.ClassicRulesVariable);
    }

    [Fact]
    public void EveryPartOfTheTabletopRulesCanBeAskedByName()
    {
        foreach (var name in Enum.GetNames<PnpRule>())
            Assert.Contains(name, OpenWinter.Game.Nwnx.Plugins.OpenWinterPlugin.RuleNames, StringComparer.OrdinalIgnoreCase);
    }
}
