using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Small spell-casting data tables of request 380 (E44 illusion DC and duration, E42, E58, E67, ...).</summary>
public class ForkSpellCastingTests
{
    const int Illusion = 1, Fireball = 2, FeatIllusionist = 3;

    static World Make(string forkMagic = "", string extra = "")
    {
        var rm = new ResMan(new GamePaths("", ""));
        var src = new MemorySource("fork spell casting");
        void Set(string name, string text) => src.Set(ResKey.Of(name, ResType.TwoDA), Encoding.UTF8.GetBytes(("2DA V2.0\n\n" + text).Replace("\n", "\r\n")));
        Set("spells", """
                Label School Innate
            0   **** **** 0
            1   Mirror_Image I 2
            2   Fireball V 3
            """);
        Set("feat", """
                LABEL SUCCESSOR
            0   a ****
            1   b ****
            2   c ****
            3   d ****
            4   e ****
            """);
        if (forkMagic.Length > 0) Set("fork_magic", forkMagic);
        rm.Add(src);
        return new World(rm);
    }

    [Fact]
    public void AFeatAddsToAcOnlyAgainstSpellTouchAttacks()
    {
        var w = Make();
        var src = new MemorySource("fork spellac");
        src.Set(ResKey.Of("fork_spellac", ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n   Feat Bonus\n0  3 2\n1  4 3\n".Replace("\n", "\r\n")));
        w.Resources.AddFirst(src);
        w.Resources.ClearCaches();
        var c = new Creature();
        Assert.Equal(0, CreatureRules.ForkSpellAc(w, c));
        c.Feats.Add(3);
        Assert.Equal(2, CreatureRules.ForkSpellAc(w, c));
        c.Feats.Add(4);
        Assert.Equal(5, CreatureRules.ForkSpellAc(w, c));
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.Equal(0, CreatureRules.ForkSpellAc(w, c));
    }

    [Fact]
    public void ASpellAcBonusGrowsWithTheClassAndADodgeOneIsLostWithTheDexBonus()
    {
        var w = Make();
        var src = new MemorySource("fork spellac grow");
        src.Set(ResKey.Of("fork_spellac", ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n   Feat Bonus Class Start Every Dodge\n0  3 1 8 3 3 1\n".Replace("\n", "\r\n")));
        w.Resources.AddFirst(src);
        w.Resources.ClearCaches();
        var c = new Creature();
        c.Feats.Add(3);
        c.Classes.Add(new CreatureClass { Class = 8, Level = 2 });
        Assert.Equal(0, CreatureRules.ForkSpellAc(w, c));                       // below Start
        c.Classes[0].Level = 3;
        Assert.Equal(1, CreatureRules.ForkSpellAc(w, c));
        c.Classes[0].Level = 9;
        Assert.Equal(3, CreatureRules.ForkSpellAc(w, c));                       // 3, 6, 9: three steps
        Assert.Equal(0, CreatureRules.ForkSpellAc(w, c, deniedDex: true));
    }

    [Fact]
    public void ASpellCountsAsAnotherSchoolForACasterWithTheFeat()
    {
        var w = Make("    Feat Kind School Bonus\n0   3 DC V 4\n");
        var src = new MemorySource("fork spellschool");
        src.Set(ResKey.Of(SpellTable.SchoolTable, ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n   Spell School Feat\n0  1 V 3\n1  2 N ****\n".Replace("\n", "\r\n")));
        w.Resources.AddFirst(src);
        w.Resources.ClearCaches();
        var c = new Creature();
        Assert.Equal("I", SpellTable.SchoolLetter(w, Illusion, c));
        Assert.Equal(SpellTable.SchoolIllusion, SpellTable.School(w, Illusion, c));
        Assert.Equal("N", SpellTable.SchoolLetter(w, Fireball, c));                       // no feat column: for everyone
        Assert.Equal("N", SpellTable.SchoolLetter(w, Fireball, null));
        c.Feats.Add(FeatIllusionist);
        Assert.Equal(SpellTable.SchoolEvocation, SpellTable.School(w, Illusion, c));
        Assert.Equal("I", SpellTable.SchoolLetter(w, Illusion, null));
        // an evocation now: the DC row for evocation counts
        c.LastSpell = new SpellCastInfo { SpellId = Illusion };
        Assert.Equal(10 + 2 + 4, CreatureRules.SpellSaveDC(w, c));
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.Equal("I", SpellTable.SchoolLetter(w, Illusion, c));
    }

    [Fact]
    public void AFeatChangesTheActionCastingTakes()
    {
        var w = Make();
        var src = new MemorySource("fork spellaction");
        src.Set(ResKey.Of(ForkSpellActions.Table, ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n   Feat Spell School Cost\n0  3 **** I Swift\n1  4 2 **** Free\n".Replace("\n", "\r\n")));
        w.Resources.AddFirst(src);
        w.Resources.ClearCaches();
        var c = new Creature();
        Assert.Equal(TurnEconomy.None, ForkSpellActions.Cost(w, c, Illusion));
        c.Feats.Add(3);
        Assert.Equal(TurnEconomy.Swift, ForkSpellActions.Cost(w, c, Illusion));
        Assert.Equal(TurnEconomy.None, ForkSpellActions.Cost(w, c, Fireball));           // not an illusion
        c.Feats.Add(4);
        Assert.Equal(TurnEconomy.Free, ForkSpellActions.Cost(w, c, Fireball));            // the second row: this spell only
    }

    [Fact]
    public void ARowWithoutAFeatIsTheSpellsOwnCastingTime()
    {
        var w = Make();
        var src = new MemorySource("fork spellaction 429");
        src.Set(ResKey.Of(ForkSpellActions.Table, ResType.TwoDA), Encoding.UTF8.GetBytes(string.Join("\n", "2DA V2.0", "", "   Feat Spell School Cost", "0  3 **** I Swift", "1  **** 2 **** Immediate", "")));
        w.Resources.AddFirst(src);
        w.Resources.ClearCaches();
        var c = new Creature();
        Assert.Equal(TurnEconomy.Immediate, ForkSpellActions.Cost(w, c, Fireball));      // every caster, no feat
        Assert.Equal(TurnEconomy.None, ForkSpellActions.Cost(w, c, Illusion));
        c.Feats.Add(3);
        Assert.Equal(TurnEconomy.Swift, ForkSpellActions.Cost(w, c, Illusion));           // the feat's row first
    }

    [Fact]
    public void ARowCanAskForTheFeatsUsesAndALocal()
    {
        // request 471: Uses (the feat must have uses left; casting by the row spends them) and Local (must not be 0)
        var w = Make();
        var src = new MemorySource("fork spellaction 471");
        src.Set(ResKey.Of(ForkSpellActions.Table, ResType.TwoDA), Encoding.UTF8.GetBytes(string.Join("\r\n", "2DA V2.0", "", "   Feat Spell School Cost Uses Local", $"0  5 {Fireball} **** Standard 1 OW_TEST_SCULPT", "")));
        src.Set(ResKey.Of("feat", ResType.TwoDA), Encoding.UTF8.GetBytes(string.Join("\r\n", "2DA V2.0", "", "   LABEL USESPERDAY", "0 A ****", "1 B ****", "2 C ****", "3 D ****", "4 E ****", "5 Quick 2", "")));
        w.Resources.AddFirst(src);
        w.Resources.ClearCaches();
        var c = new Creature();
        c.Feats.Add(5);
        Assert.Equal(TurnEconomy.None, ForkSpellActions.Cost(w, c, Fireball));           // the local is 0
        c.Locals.Ints["OW_TEST_SCULPT"] = 1;
        Assert.Equal(TurnEconomy.Standard, ForkSpellActions.Cost(w, c, Fireball));
        ForkSpellActions.Spend(w, c, Fireball);
        Assert.Equal(1, CreatureRules.RemainingFeatUses(w, c, 5));
        ForkSpellActions.Spend(w, c, Fireball);
        Assert.Equal(0, CreatureRules.RemainingFeatUses(w, c, 5));
        Assert.Equal(TurnEconomy.None, ForkSpellActions.Cost(w, c, Fireball));           // no uses left: the row no longer counts
        ForkSpellActions.Spend(w, c, Fireball);
        Assert.Equal(0, CreatureRules.RemainingFeatUses(w, c, 5));
    }

    [DataFact]
    public void TheReactionRegistryAnswersByMomentAndHonoursSurprise()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Reactor");
        var w = f.Server.World; var pc = session.Creature!;
        var src = new MemorySource("fork reaction 429");
        src.Set(ResKey.Of(ForkReactions.Table, ResType.TwoDA), Encoding.UTF8.GetBytes(string.Join("\n", "2DA V2.0", "", "   Event Kind Id Cost",
            "0  AttackDeclared Feat 77777 ****", "1  BeforeSave Feat 77777 ****", "2  Any Feat 77778 Free", "")));
        w.Resources.AddFirst(src); w.Resources.ClearCaches();
        var turns = w.System<ForkTurnBased>();
        Assert.Empty(turns.Reactions(pc, ReactionEvent.AttackDeclared));                  // it has neither feat
        pc.Feats.Add(77777);
        var one = Assert.Single(turns.Reactions(pc, ReactionEvent.AttackDeclared));
        Assert.Equal(("Feat", 77777, TurnEconomy.Immediate), (one.Kind, one.Id, one.Cost));
        Assert.True(one.Allowed);
        Assert.Empty(turns.Reactions(pc, ReactionEvent.FoeMoves));                         // another moment
        Assert.Single(turns.Reactions(pc, ReactionEvent.BeforeSave));
        pc.Feats.Add(77778);
        Assert.Equal(2, turns.Reactions(pc, ReactionEvent.AttackDeclared).Count);          // Any answers every moment
        Assert.True(ForkReactions.Watches(w, pc));                                          // an Any row watches for attacks on friends too
        Assert.Equal(9, (int)ReactionEvent.AllyAttacked);                                  // the number scripts pass
        Assert.Null(w.System<OpenWinter.Game.Combat.CombatSystem>().FreeMeleeAttack(pc, pc));   // it can't reach itself
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.Empty(turns.Reactions(pc, ReactionEvent.AttackDeclared));                   // tabletop rules only
    }

    [DataFact]
    public void AnEnergyHealRowWithoutATypeFollowsTheCreaturesChosenEnergy()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var (session, _) = f.Join("Feeder");
        var pc = session.Creature!;
        var src = new MemorySource("fork energyheal choice");
        src.Set(ResKey.Of(ForkEnergyHeal.Table, ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n   Feat Type Mult Uses\n0  20 **** 1 1\n".Replace("\n", "\r\n")));
        w.Resources.AddFirst(src);
        w.Resources.ClearCaches();
        pc.MaxHitPoints = 50; pc.CurrentHitPoints = 30;
        pc.Feats.Add(20);
        HitPoints.Damage(w, pc, pc.Id, 5, 8);
        Assert.Equal(25, pc.CurrentHitPoints);                                          // no energy chosen: it hurts
        pc.Locals.Ints[ForkEnergyHeal.ChoiceLocal] = 8;
        HitPoints.Damage(w, pc, pc.Id, 5, 8);
        Assert.Equal(30, pc.CurrentHitPoints);                                          // the chosen energy heals
        HitPoints.Damage(w, pc, pc.Id, 5, 16);
        Assert.Equal(25, pc.CurrentHitPoints);
    }

    [DataFact]
    public void AFeatHealsFromAnEnergyInsteadOfBeingHurtByIt()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var (session, _) = f.Join("Feeder");
        var pc = session.Creature!;
        var src = new MemorySource("fork energyheal");
        src.Set(ResKey.Of(ForkEnergyHeal.Table, ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n   Feat Type Mult\n0  20 8 2\n".Replace("\n", "\r\n")));
        w.Resources.AddFirst(src);
        w.Resources.ClearCaches();
        pc.MaxHitPoints = 50; pc.CurrentHitPoints = 30;
        HitPoints.Damage(w, pc, pc.Id, 5, 8);
        Assert.Equal(25, pc.CurrentHitPoints);                                          // no feat: it hurts
        pc.Feats.Add(20);
        HitPoints.Damage(w, pc, pc.Id, 5, 8);
        Assert.Equal(35, pc.CurrentHitPoints);                                          // 5 x 2 healed
        HitPoints.Damage(w, pc, pc.Id, 5, 16);
        Assert.Equal(30, pc.CurrentHitPoints);                                          // another type still hurts
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        HitPoints.Damage(w, pc, pc.Id, 5, 8);
        Assert.Equal(25, pc.CurrentHitPoints);
    }

    static Creature Caster(World w, int spell)
    {
        var c = new Creature();
        c.Feats.Add(FeatIllusionist);
        c.LastSpell = new SpellCastInfo { SpellId = spell };
        return c;
    }

    [Fact]
    public void AFeatAddsToTheSaveDcAndDurationOfTheSpellsOfAChosenSchool()
    {
        var w = Make("    Feat Kind School Bonus\n0   3 DC I 2\n1   3 DURATION I 50\n2   3 DC V 1\n");
        var c = Caster(w, Illusion);
        Assert.Equal(10 + 2 + 2, CreatureRules.SpellSaveDC(w, c));                 // 10 + innate 2 + the row
        Assert.Equal(50, CreatureRules.ForkMagicBonus(w, c, CreatureRules.MagicDuration, Illusion));
        Assert.Equal(0, CreatureRules.ForkMagicBonus(w, c, CreatureRules.MagicDuration, Fireball));
        c.LastSpell = new SpellCastInfo { SpellId = Fireball };
        Assert.Equal(10 + 3 + 1, CreatureRules.SpellSaveDC(w, c));
        c.Feats.Clear();
        Assert.Equal(10 + 3, CreatureRules.SpellSaveDC(w, c));
        c.Feats.Add(FeatIllusionist);
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.Equal(10 + 3, CreatureRules.SpellSaveDC(w, c));
    }

    [Fact]
    public void ASpellFailLocalAddsToTheCastersFailureUnderTheTabletopRules()
    {
        var w = Make();
        var c = new Creature();
        Assert.Equal(0, CreatureRules.ForkSpellFailure(w, c));
        c.Locals.Ints["OW_SPELL_FAIL"] = 25;
        Assert.Equal(25, CreatureRules.ForkSpellFailure(w, c));
        c.Locals.Ints["OW_SPELL_FAIL"] = 250;
        Assert.Equal(100, CreatureRules.ForkSpellFailure(w, c));
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.Equal(0, CreatureRules.ForkSpellFailure(w, c));
    }
}
