using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Skills;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 485: light fortification, no natural healing, healing by halves and inert at -1 to -9 (living constructs), from fork_fortify and fork_heal.</summary>
public class ForkConstructTests
{
    const int Race = 149, Medical = 0x10, Other = 0x20;

    static (ModuleTransitionTests.Fixture F, World W, Creature Pc) Setup(string fortify, string heal)
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Warforged");
        var w = f.Server.World;
        var source = new MemorySource("fork construct 485");
        source.Set(ResKey.Of(ForkConstruct.FortifyTable, ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\r\n\r\n   Race Feat Class MinLevel Percent\r\n" + fortify));
        source.Set(ResKey.Of(ForkConstruct.HealTable, ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\r\n\r\n   Race Feat Class MinLevel Kind Percent School Descriptor Subschool\r\n" + heal));
        source.Set(ResKey.Of("prc_spells", ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\r\n\r\n   Descriptor Subschool\r\n0 **** ****\r\n1 **** ****\r\n2 **** ****\r\n3 **** ****\r\n4 **** ****\r\n5 **** 0x10\r\n6 **** 0x20\r\n"));
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        var pc = session.Creature!;
        pc.Race = Race;
        return (f, w, pc);
    }

    const string Fortify = "0 149 **** **** **** 25\r\n", All = "0 149 **** **** **** NATURAL 100 **** **** ****\r\n1 149 **** **** **** SPELL 50 **** **** 0x10\r\n2 149 **** **** **** INERT 100 **** **** ****\r\n";

    [DataFact]
    public void AFortifiedRaceTurnsCriticalsAtTheTablesPercentAndOnlyUnderTheTabletopRules()
    {
        var (f, w, pc) = Setup(Fortify, All); using var _ = f;
        Assert.Equal(25, ForkConstruct.Fortify(w, pc));
        pc.Race = 6;
        Assert.Equal(0, ForkConstruct.Fortify(w, pc));
        pc.Race = Race;
        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        Assert.Equal(0, ForkConstruct.Fortify(w, pc));
    }

    [DataFact]
    public void ARowForAClassNeedsItsLevelsAndTheBestRowCounts()
    {
        var (f, w, pc) = Setup("0 **** **** 519 2 25\r\n1 **** **** 519 3 50\r\n", All); using var _ = f;
        Assert.Equal(0, ForkConstruct.Fortify(w, pc));
        pc.Classes.Add(new CreatureClass { Class = 519, Level = 2 });
        Assert.Equal(25, ForkConstruct.Fortify(w, pc));
        pc.Classes[^1].Level = 3;
        Assert.Equal(50, ForkConstruct.Fortify(w, pc));
    }

    [DataFact]
    public void RestingGivesBackNoHitPointsToWhatDoesNotHealNaturally()
    {
        var (f, w, pc) = Setup(Fortify, All); using var _ = f;
        CreatureRules.EnsureInit(w, pc);
        pc.MaxHitPoints = 50; pc.CurrentHitPoints = 5;
        CreatureRules.Rest(w, pc);
        Assert.True(pc.CurrentHitPoints < 50);
        pc.Race = 6;
        CreatureRules.Rest(w, pc);
        Assert.Equal(pc.MaxHitPoints, pc.CurrentHitPoints);
    }

    [DataFact]
    public void HealingBySpellsOfTheMedicalSubschoolWorksByHalvesAndTheOthersWhole()
    {
        var (f, w, pc) = Setup(Fortify, All); using var _ = f;
        CreatureRules.EnsureInit(w, pc);
        var k = EffectConstants.Of(w);
        pc.MaxHitPoints = 100;
        int Healed(int spell, int amount)
        {
            pc.CurrentHitPoints = 1;
            var e = new Effect { Type = k["EFFECT_TYPE_HEAL"], SubType = k.Magical, Creator = pc.Id, SpellId = spell };
            e.Ints[0] = amount;
            w.System<EffectSystem>().Apply(e, k.Instant, pc, 0);
            return pc.CurrentHitPoints - 1;
        }
        Assert.Equal(5, Healed(5, 10));          // the medical one (0x10)
        Assert.Equal(10, Healed(6, 10));         // another
        Assert.Equal(10, Healed(-1, 10));        // no spell at all
        pc.Race = 6;
        Assert.Equal(10, Healed(5, 10));         // not a living construct
    }

    [DataFact]
    public void ACreatureOfTheWorldIsInertFromMinusOneToMinusNineAndWakesWhenHealedToZeroOrMore()
    {
        var (f, w, pc) = Setup(Fortify, All); using var _ = f;
        var npc = w.Creatures.FromBlueprint("nw_goblina")!;
        w.AddToArea(npc, pc.Area!, pc.Position, 0, exact: true, enterEvent: false);
        npc.Race = Race;
        CreatureRules.EnsureInit(w, npc);
        npc.CurrentHitPoints = 20;
        HitPoints.Damage(w, npc, pc.Id, 20, CombatK.DamageBludgeoning);
        Assert.False(npc.IsDead);                                                       // 0: disabled, up
        Assert.DoesNotContain(npc.Effects, e => e.Tag == ForkConstruct.InertTag);
        HitPoints.Damage(w, npc, pc.Id, 4, CombatK.DamageBludgeoning);
        Assert.False(npc.IsDead);
        Assert.Contains(npc.Effects, e => e.Tag == ForkConstruct.InertTag);             // -4: inert
        HitPoints.Heal(w, npc, 10);
        Assert.DoesNotContain(npc.Effects, e => e.Tag == ForkConstruct.InertTag);
        HitPoints.Damage(w, npc, pc.Id, 30, CombatK.DamageBludgeoning);
        Assert.True(npc.IsDead);                                                        // past -10: dead as any
        var plain = w.Creatures.FromBlueprint("nw_goblina")!;
        w.AddToArea(plain, pc.Area!, pc.Position, 0, exact: true, enterEvent: false);
        CreatureRules.EnsureInit(w, plain);
        plain.CurrentHitPoints = 5;
        HitPoints.Damage(w, plain, pc.Id, 8, CombatK.DamageBludgeoning);
        Assert.True(plain.IsDead);                                                      // not a construct: unchanged
    }

    [DataFact]
    public void ADyingPlayerWarforgedIsHeldStableAtOnce()
    {
        var (f, w, pc) = Setup(Fortify, All); using var _ = f;
        CreatureRules.EnsureInit(w, pc);
        pc.CurrentHitPoints = 5;
        HitPoints.Damage(w, pc, pc.Id, 8, CombatK.DamageBludgeoning);
        Assert.True(pc.IsDying);
        Assert.True(EffectSystem.IsStable(pc));
    }

    [DataFact]
    public void AtZeroAWarforgedIsDisabledUpWithOneMoveOrStandardActionARound()
    {
        var (f, w, pc) = Setup(Fortify, All); using var _ = f;
        CreatureRules.EnsureInit(w, pc);
        pc.CurrentHitPoints = 5;
        HitPoints.Damage(w, pc, pc.Id, 5, CombatK.DamageBludgeoning);
        Assert.Equal(0, pc.CurrentHitPoints);
        pc.Ferocious ??= c => ForkFerocity.Fights(w, c);                                // a character from a blueprint has it
        Assert.False(pc.IsDying);                                                       // 0: up and commandable
        Assert.True(ForkConstruct.Disabled(w, pc));
        pc.InCombat = true;
        TurnEconomy.NewRound(pc);
        Assert.NotNull(TurnEconomy.Check(w, pc, TurnEconomy.FullRound, true));
        Assert.Null(TurnEconomy.Check(w, pc, TurnEconomy.Move, true));
        TurnEconomy.Note(w, pc, TurnEconomy.Move);
        Assert.NotNull(TurnEconomy.Check(w, pc, TurnEconomy.Standard, true));          // the move was this round's one
        TurnEconomy.NewRound(pc);
        Assert.Null(TurnEconomy.Check(w, pc, TurnEconomy.Standard, true));
        pc.Race = 6;                                                                    // not one: unchanged
        Assert.Null(TurnEconomy.Check(w, pc, TurnEconomy.FullRound, true));
    }
}
