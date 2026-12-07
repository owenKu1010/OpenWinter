using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 597 items 2–6, 8, 17, 22, 24: save sources, death source, kinds, inhalation, forbidden actions, creation, polymorph keeps, waiting energy dice.</summary>
public class ForkRequest597Tests
{
    static void Table(World w, string name, string body)
    {
        var source = new MemorySource("r597" + name);
        source.Set(ResKey.Of(name, ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n" + body));
        w.Resources.AddFirst(source);
    }

    [DataFact]
    public void ASaveBonusCanBeOnlyAgainstSpellsOrOnlyAgainstSpellLikeAbilities()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Shielded").Item1.Creature!;
        var w = f.Server.World;
        int before = CreatureRules.SpellSaveBonus(w, pc, 100, null, NwRules.SaveWill);
        w.System<EffectSystem>().Apply(ForkSaveVersus.Make(NwRules.SaveAll, 3, "SRC_SPELL"), EffectConstants.Of(w).Permanent, pc, 0);
        Assert.Equal(before + 3, CreatureRules.SpellSaveBonus(w, pc, 100, null, NwRules.SaveWill, 0, new SpellCastInfo { SpellId = 100 }));
        Assert.Equal(before, CreatureRules.SpellSaveBonus(w, pc, 100, null, NwRules.SaveWill, 0, new SpellCastInfo { SpellId = 100, SpellLike = true }));
        Assert.Contains("SRC_SPELLLIKE", ForkSaveVersus.SpellKinds(w, 100, new SpellCastInfo { SpellLike = true }));
    }

    [DataFact]
    public void AMarkedCorpseComesBackOnlyByTheResurrectionClass()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Slain").Item1.Creature!;
        var w = f.Server.World;
        Table(w, ForkDeathSource.Table, "   Spell\r\n0  5\r\n");
        Assert.False(CreatureRules.ResurrectionRefused(w, pc, 6));
        ForkDeathSource.Mark(pc, true);
        Assert.True(CreatureRules.ResurrectionRefused(w, pc, 6));
        Assert.False(CreatureRules.ResurrectionRefused(w, pc, 5));
        ForkDeathSource.Raised(pc);
        Assert.False(ForkDeathSource.Marked(pc));
    }

    [DataFact]
    public void AKindComesFromTheTableOrTheLocalAndHeldBreathStopsGas()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Breather").Item1.Creature!;
        var w = f.Server.World;
        Table(w, ForkCreatureKind.Table, "   Kind Race Appearance Feat\r\n0  SUNLIGHT " + pc.Race + " **** ****\r\n");
        Assert.True(ForkCreatureKind.Has(w, pc, "sunlight"));
        ForkCreatureKind.Set(pc, "SUNLIGHT", -1);
        Assert.False(ForkCreatureKind.Has(w, pc, "SUNLIGHT"));
        Assert.False(ForkCreatureKind.Has(w, pc, "UNDEADLIKE"));
        pc.Race = NwRules.RacialTypeUndead;
        Assert.True(ForkCreatureKind.Has(w, pc, "UNDEADLIKE"));
        Table(w, "fork_spell_effect", "   Spell Effect\r\n0  200 INHALED;POISON\r\n");
        Assert.True(ForkCreatureKind.Inhaled(w, 200));
        Assert.False(ForkCreatureKind.Immune(w, pc, 200));
        pc.Locals.Ints[ForkCreatureKind.NoInhaleLocal] = 1;
        Assert.True(ForkCreatureKind.Immune(w, pc, 200));
        Assert.False(ForkCreatureKind.Immune(w, pc, 201));
        Assert.Equal(CreatureRules.SaveImmune, CreatureRules.RollSpellSave(w, pc, NwRules.SaveFort, 10, 0, null, 200));
        Assert.Equal(0, ForkCreatureKind.DispelDarkness(w, pc.Location, 10f, 5));
    }

    [DataFact]
    public void AForbiddingEffectRefusesTheKindsInItsMask()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Disturbed").Item1.Creature!;
        var w = f.Server.World;
        Assert.False(ForkForbid.Refuses(pc, true, false, false, false, 0));
        w.System<EffectSystem>().Apply(ForkForbid.Make(w, ForkForbid.SpellLike | ForkForbid.Items | ForkForbid.Metapsionic), EffectConstants.Of(w).Permanent, pc, 0);
        Assert.Equal(ForkForbid.SpellLike | ForkForbid.Items | ForkForbid.Metapsionic, ForkForbid.Of(pc));
        Assert.True(ForkForbid.Refuses(pc, false, false, false, true, 0));      // a spell-like ability
        Assert.False(ForkForbid.Refuses(pc, false, false, true, true, 0));      // a psi-like one is not in the mask
        Assert.True(ForkForbid.Refuses(pc, true, false, false, false, 0));      // a wand
        Assert.False(ForkForbid.Refuses(pc, true, true, false, false, 0));      // a potion is drunk
        Assert.True(ForkForbid.Refuses(pc, false, false, true, false, 4));      // a power with a metapsionic feat
        Assert.False(ForkForbid.Refuses(pc, false, false, false, false, 4));    // a spell with metamagic is not in the mask
    }

    [DataFact]
    public void ACreationIsCheckedForSizeStuffAndRawItemThenLandsBeforeTheMaker()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Maker").Item1.Creature!;
        var w = f.Server.World;
        const string blade = "nw_wswss001";
        Table(w, ForkCreation.Table, $"   Type Key Stuff\r\n0  Resref {blade} MINERAL\r\n");
        var (none, code) = ForkCreation.Make(w, pc, blade, 60f, 0, ForkCreation.Mineral, null, false);
        Assert.Null(none);
        Assert.Equal(ForkCreation.TooBig, code);                       // volume unknown counts as 1 cubic foot
        (none, code) = ForkCreation.Make(w, pc, blade, 60f, 5, ForkCreation.Vegetable, null, false);
        Assert.Equal(ForkCreation.WrongStuff, code);
        (none, code) = ForkCreation.Make(w, pc, "nothing_here", 60f, 5, ForkCreation.Mineral, null, false);
        Assert.Equal(ForkCreation.NoBlueprint, code);
        var (made, ok) = ForkCreation.Make(w, pc, blade, 60f, 5, ForkCreation.Mineral, null, true);
        Assert.Equal(0, ok);
        Assert.NotNull(made);
        Assert.True(ForkTempItems.IsTemporary(made!));
        Assert.Equal(pc.Area, made.Area);
        Assert.Contains(made.Properties, p => p.Type == 86);           // masterwork
    }

    [DataFact]
    public void APolymorphedCreatureThatKeepsItsPowersIsMarkedSo()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Shifter").Item1.Creature!;
        Assert.False(ForkPolyKeep.Keeps(pc));
        pc.Locals.Ints[ForkPolyKeep.Local] = 1;
        Assert.True(ForkPolyKeep.Keeps(pc));
    }

    [DataFact]
    public void AWaitingEnergyEffectDoesNothingUntilItIsArmed()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Manipulator").Item1.Creature!;
        var w = f.Server.World;
        w.System<EffectSystem>().Apply(ForkEnergyDice.Make(w, 5, 0f, waiting: true), EffectConstants.Of(w).Permanent, pc, 0);
        Assert.Equal(1, ForkEnergyDice.Arm(w, pc));
        Assert.Equal(0, ForkEnergyDice.Arm(w, pc));
    }

    [DataFact]
    public void ABreathstealerGivesUpEvenDiceAndTheDragonCannotBreatheForHalfAsManyRounds()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var rogue = f.Join("Thief").Item1.Creature!;
        var w = f.Server.World;
        w.Module.Locals.Ints.Remove("OW_RULES_CLASSIC");
        var dragon = new Creature { Race = 11 };
        w.Register(dragon);
        Assert.Equal(0, ForkBreathSteal.Dice(w, rogue, dragon, 6));                 // nothing chosen
        rogue.Locals.Ints[ForkBreathSteal.Local] = 5;
        Assert.Equal(4, ForkBreathSteal.Dice(w, rogue, dragon, 6));                 // an odd one over is not given up
        Assert.Equal(2, ForkBreathSteal.Dice(w, rogue, dragon, 2));                 // no more than it has
        Assert.Equal(0, ForkBreathSteal.Dice(w, rogue, dragon, 1));                 // two at least
        Assert.Equal(0, ForkBreathSteal.Dice(w, rogue, new Creature { Race = 6 }, 6));   // only dragons
        ForkBreathSteal.Delay(w, dragon, 4);
        Assert.True(ForkBreathSteal.Blocked(w, dragon));
        float until = dragon.Locals.Floats[ForkBreathSteal.BlockedLocal];
        ForkBreathSteal.Delay(w, dragon, 2);                                         // a shorter one does not shorten it
        Assert.Equal(until, dragon.Locals.Floats[ForkBreathSteal.BlockedLocal]);
        Assert.Equal(w.Time + 12, until, 1);
    }

    [DataFact]
    public void PoisonUseHurtsItsUserOnlyUntrained()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Poisoner").Item1.Creature!;
        var w = f.Server.World;
        w.Module.Locals.Ints.Remove("OW_RULES_CLASSIC");
        Assert.False(ForkPoisonUse.Mishap(w, pc, 3, ForkPoisonUse.WhenApplying, _ => 50));   // 50 on d100: no mishap
        Assert.True(ForkPoisonUse.Mishap(w, pc, 3, ForkPoisonUse.WhenApplying, _ => 5));     // 5%: it poisons its user
        foreach (var fx in pc.Effects.ToList()) w.System<EffectSystem>().Remove(pc, fx);
        pc.Locals.Ints[ForkPoisonUse.TrainedLocal] = 1;
        Assert.False(ForkPoisonUse.Mishap(w, pc, 3, ForkPoisonUse.WhenApplying, _ => 1));    // trained: never
        Assert.False(EffectQueries.Has(pc, EffectConstants.Of(w)["EFFECT_TYPE_POISON"]));
    }

    // ---- request 624 items 2 and 5: extra blast dice, hellfire blast, shield and infusion

    [DataFact]
    public void AClassThatDoesNotAddInvokerLevelsStillAddsBlastDiceByTheTable()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Spirit").Item1.Creature!;
        var w = f.Server.World;
        Table(w, ForkInvocationsCast.ExtraDiceTable, "   Class From Every Dice Max\r\n0  394 2 2 1 5\r\n");
        Assert.Equal(0, ForkInvocationsCast.ExtraDice(w, pc));
        pc.Classes.Add(new CreatureClass { Class = 394, Level = 1 });
        Assert.Equal(0, ForkInvocationsCast.ExtraDice(w, pc));
        pc.Classes[^1].Level = 5;
        Assert.Equal(2, ForkInvocationsCast.ExtraDice(w, pc));     // levels 2 and 4
        pc.Classes[^1].Level = 10;
        Assert.Equal(5, ForkInvocationsCast.ExtraDice(w, pc));     // 2, 4, 6, 8, 10
    }

    [DataFact]
    public void HellfireCostsConstitutionAndAddsTwoDiceAHellfireLevelAndInfusionIsSwiftAndLimited()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Hellfire").Item1.Creature!;
        var w = f.Server.World;
        w.Module.Locals.Ints[ForkSystems.Variable(ForkInvocations.System)] = ForkSystems.New;
        Assert.Equal(0, ForkHellfire.BeginBlast(w, pc));                                        // no levels, no mode
        pc.Classes.Add(new CreatureClass { Class = ForkInvocationsClass.HellfireWarlock, Level = 3 });
        Assert.Equal(0, ForkHellfire.BeginBlast(w, pc));                                        // not in hellfire mode
        pc.Locals.Ints[ForkHellfire.ModeLocal] = 1;
        int con = CreatureRules.AbilityScore(w, pc, NwRules.AbilityCon);
        Assert.Equal(6, ForkHellfire.BeginBlast(w, pc));                                        // 2d6 a level
        Assert.Equal(con - 1, CreatureRules.AbilityScore(w, pc, NwRules.AbilityCon));           // one point of Constitution damage
        Assert.True(ForkHellfire.Infuse(w, pc, 1));
        Assert.Equal(NwRules.MetaEmpower, ForkHellfire.TakeInfusion(pc));
        Assert.Equal(0, ForkHellfire.TakeInfusion(pc));                                         // spent
        Assert.False(ForkHellfire.Infuse(w, pc, 99));                                           // no such kind
    }
}
