using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 345 (psionic disciplines): bonuses that count only while psionically focused, and the like.</summary>
public class ForkDisciplineTests
{
    static (ModuleTransitionTests.Fixture F, World W, Creature Pc) Setup()
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Disciplined");
        var w = f.Server.World; w.EnableScripts();
        return (f, w, session.Creature!);
    }

    static void Focus(Creature c, bool on) => c.Locals.Ints[ForkClassRules.PsionicFocusLocal] = on ? 1 : 0;

    [DataFact]
    public void BonusesWithTheFocusConditionCountOnlyWhileFocused()
    {
        var (f, w, pc) = Setup(); using var fx = f;
        Assert.Equal(ForkBonuses.Result.Done, ForkBonuses.Grant(w, pc, "disc/Force", "AC", "deflection", 1, "Session;Focus"));
        Assert.Equal(ForkBonuses.Result.Done, ForkBonuses.Grant(w, pc, "disc/Time", "Initiative", "untyped", 2, "Session;Focus"));
        Assert.Equal(ForkBonuses.Result.Done, ForkBonuses.Grant(w, pc, "disc/Liberty", "Speed", "untyped", 10, "Session;Focus"));
        Assert.Equal(ForkBonuses.Result.Done, ForkBonuses.Grant(w, pc, "disc/Know", "Trained:0", "untyped", 1, "Session;Focus"));
        Focus(pc, false);
        Assert.Equal(0, ForkBonuses.ToArmorClass(w, pc));
        Assert.Equal(0, ForkBonuses.ToInitiative(w, pc));
        Assert.Equal(0, ForkBonuses.ToSpeed(w, pc));
        Assert.False(ForkBonuses.Trained(w, pc, 0));
        float before = CreatureRules.MovementRateFactor(w, pc);
        Focus(pc, true);
        Assert.Equal(1, ForkBonuses.ToArmorClass(w, pc));
        Assert.Equal(2, ForkBonuses.ToInitiative(w, pc));
        Assert.Equal(10, ForkBonuses.ToSpeed(w, pc));
        Assert.True(ForkBonuses.Trained(w, pc, 0));
        Assert.True(CreatureRules.MovementRateFactor(w, pc) > before);
        Focus(pc, false);
        Assert.Equal(0, ForkBonuses.ToArmorClass(w, pc));
    }

    [DataFact]
    public void ANextRollBonusIsSpentOnTheCheckItIsFor()
    {
        var (f, w, pc) = Setup(); using var fx = f;
        pc.Locals.Ints["OW_NEXT_ROLL_BONUS_GRAPPLE"] = 5;
        Assert.Equal(0, ForkOnceBonus.TakeNext(w, pc, "SPELLRESISTANCE", pc));       // another kind
        Assert.Equal(5, ForkOnceBonus.TakeNext(w, pc, "GRAPPLE", pc));
        Assert.Equal(0, ForkOnceBonus.TakeNext(w, pc, "GRAPPLE", pc));               // spent
        // against a type only
        pc.Locals.Ints["OW_NEXT_ROLL_BONUS_SPELLRESISTANCE"] = 4;
        pc.Locals.Strings["OW_NEXT_ROLL_VS_SPELLRESISTANCE"] = "Outsider";
        Assert.Equal(0, ForkOnceBonus.TakeNext(w, pc, "SPELLRESISTANCE", pc));       // a humanoid: neither added nor cleared
        Assert.Equal(4, pc.Locals.Ints["OW_NEXT_ROLL_BONUS_SPELLRESISTANCE"]);
        pc.Locals.Strings["OW_NEXT_ROLL_VS_SPELLRESISTANCE"] = pc.Race.ToString();
        Assert.Equal(4, ForkOnceBonus.TakeNext(w, pc, "SPELLRESISTANCE", pc));
        Assert.False(pc.Locals.Ints.ContainsKey("OW_NEXT_ROLL_BONUS_SPELLRESISTANCE"));
    }

    [DataFact]
    public void ANextSaveBonusIsAddedToTheNextSaveAndSpent()
    {
        // Request 470 item 6: OW_NEXT_ROLL_BONUS_SAVE (the shadowy halfling's lucky touch).
        var (f, w, pc) = Setup(); using var fx = f;
        pc.Locals.Ints["OW_NEXT_ROLL_BONUS_SAVE"] = 2;
        int plain = CreatureRules.SavingThrow(w, pc, 1);
        // a die of 10 against a DC the plain bonus misses by exactly 1: the lucky +2 makes it
        int dc = 10 + plain + 1;
        Assert.Equal(1, CreatureRules.RollSave(w, pc, 1, dc, random: _ => 9));
        Assert.False(pc.Locals.Ints.ContainsKey("OW_NEXT_ROLL_BONUS_SAVE"));
        Assert.Equal(0, CreatureRules.RollSave(w, pc, 1, dc, random: _ => 9));       // spent
        // OW_NEXT_ROLL_VS_SAVE: a source of another type neither adds nor clears it
        pc.Locals.Ints["OW_NEXT_ROLL_BONUS_SAVE"] = 2;
        pc.Locals.Strings["OW_NEXT_ROLL_VS_SAVE"] = "Outsider";
        Assert.Equal(0, CreatureRules.RollSave(w, pc, 1, dc, versus: pc, random: _ => 9));
        Assert.Equal(2, pc.Locals.Ints["OW_NEXT_ROLL_BONUS_SAVE"]);
    }

    [DataFact]
    public void ANextAttackMarkCanLeaveOutAlignments()
    {
        var (f, w, pc) = Setup(); using var fx = f;
        var k = OpenWinter.Game.Scripting.EffectConstants.Of(w);
        var plain = new OpenWinter.Game.Scripting.Effect { Type = k["EFFECT_TYPE_DAMAGE_INCREASE"], Tag = "OW_NEXT_ATTACK|NOT:Good" };
        var forTarget = new OpenWinter.Game.Scripting.Effect { Type = k["EFFECT_TYPE_DAMAGE_INCREASE"], Tag = "OW_NEXT_ATTACK:" + pc.Id.ToString("X") + "|NOT:Evil;Chaotic" };
        pc.GoodEvil = 90; pc.LawfulChaotic = 50;
        Assert.False(ForkNextAttack.Fits(plain, pc));              // a good target
        Assert.True(ForkNextAttack.Fits(forTarget, pc));           // not evil, not chaotic, and the one named
        pc.GoodEvil = 10;
        Assert.True(ForkNextAttack.Fits(plain, pc));
        Assert.False(ForkNextAttack.Fits(forTarget, pc));          // evil
        Assert.True(ForkNextAttack.Excluded("Evil", pc));
        Assert.False(ForkNextAttack.Excluded("Good;Lawful", pc));
    }

    [DataFact]
    public void ANearDamageScriptIsAttachedAndFindsCreaturesInRangeOnly()
    {
        var (f, w, pc) = Setup(); using var fx = f;
        Assert.Empty(ForkDamageScripts.Bystanders(pc));
        Assert.True(ForkDamageScripts.Add(pc, "guard", "my_guard", ForkDamageScripts.NearLocal));
        Assert.False(ForkDamageScripts.Add(pc, "bad;tag", "x", ForkDamageScripts.NearLocal));
        Assert.Equal("guard=my_guard", pc.Locals.Strings[ForkDamageScripts.NearLocal]);
        // a creature is not its own bystander
        Assert.Empty(ForkDamageScripts.Bystanders(pc));
        Assert.True(ForkDamageScripts.Remove(pc, "guard", ForkDamageScripts.NearLocal));
        Assert.False(pc.Locals.Strings.ContainsKey(ForkDamageScripts.NearLocal));
    }

    [DataFact]
    public void ALockedFormHasOnlyTheAbilitiesAScriptAllowed()
    {
        var (f, w, pc) = Setup(); using var fx = f;
        var k = OpenWinter.Game.Scripting.EffectConstants.Of(w);
        var table = w.Resources.TwoDA("polymorph");
        int row = Enumerable.Range(0, table.RowCount).FirstOrDefault(r => table.GetInt(r, "SPELL1", -1) >= 0, -1);
        if (row < 0) return;                                                         // this data has no form with abilities
        var e = new OpenWinter.Game.Scripting.Effect { Type = k["EFFECT_TYPE_POLYMORPH"], SubType = k.Extraordinary, Creator = pc.Id };
        e.Ints[0] = row;
        w.System<EffectSystem>().Apply(e, k.Permanent, pc, 0);
        Assert.True(EffectSystem.FormAbilities(w, pc)[0] >= 0);
        pc.Locals.Ints[EffectSystem.FormAbilitiesLockedLocal] = 1;
        Assert.All(EffectSystem.FormAbilities(w, pc), s => Assert.Equal(-1, s));
        pc.Locals.Strings[EffectSystem.FormAbilitiesAllowedLocal] = "1";
        Assert.True(EffectSystem.FormAbilities(w, pc)[0] >= 0);
        Assert.Equal(-1, EffectSystem.FormAbilities(w, pc)[1]);
    }
}
