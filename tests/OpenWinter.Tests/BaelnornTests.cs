using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>The Baelnorn: natural armor under both rule sets, and by the book no Hit Dice, d12, fortification and the requirements.</summary>
public class BaelnornTests
{
    const int Wizard = 10, Lich = 90;

    static (ModuleTransitionTests.Fixture F, Creature Pc) Setup(int wizard, int baelnorn)
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Baelnorn");
        var pc = session.Creature!;
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = Wizard, Level = wizard });
        if (baelnorn > 0) pc.Classes.Add(new CreatureClass { Class = BaelnornRules.Class, Level = baelnorn });
        return (f, pc);
    }

    static void Classic(OpenWinter.Game.World w) => w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;

    [DataFact]
    public void ByTheBookTheLevelsGiveNoHitDie()
    {
        var (f, pc) = Setup(11, 4); using var _ = f;
        var w = f.Server.World;
        Assert.Equal(0, ProgressionRules.HitDie(w, BaelnornRules.Class, 1));
        Assert.Equal(11, ForkMonsterClass.HitDice(w, pc));
        Assert.Equal(44, BaelnornRules.HitPoints(w, pc));       // 11 d4 raised to d12
        Assert.Equal(50, BaelnornRules.Fortification(w, pc));
        Assert.Equal(5, BaelnornRules.NaturalArmor(pc, 0));
        Assert.Equal(7, BaelnornRules.NaturalArmor(pc, 7));
        Classic(w);
        Assert.Equal(15, ForkMonsterClass.HitDice(w, pc));
        Assert.Equal(0, BaelnornRules.HitPoints(w, pc));
        Assert.Equal(0, BaelnornRules.Fortification(w, pc));
        Assert.Equal(5, BaelnornRules.NaturalArmor(pc, 0));
    }

    [DataFact]
    public void FirstLevelNeedsCasterLevelElevenAndLaterOnesThePhylactery()
    {
        var (f, pc) = Setup(10, 0); using var _ = f;
        var w = f.Server.World;
        Assert.NotNull(BaelnornRules.Refusal(w, pc, BaelnornRules.Class));
        pc.Classes[0].Level = 11;
        Assert.Null(BaelnornRules.Refusal(w, pc, BaelnornRules.Class));
        pc.Classes.Add(new CreatureClass { Class = BaelnornRules.Class, Level = 1 });
        Assert.NotNull(BaelnornRules.Refusal(w, pc, BaelnornRules.Class));
        pc.Locals.Ints[BaelnornRules.PhylacteryLocal] = 1;
        Assert.Null(BaelnornRules.Refusal(w, pc, BaelnornRules.Class));
        Classic(w);
        pc.Locals.Ints.Remove(BaelnornRules.PhylacteryLocal);
        Assert.Null(BaelnornRules.Refusal(w, pc, BaelnornRules.Class));
        pc.Classes.Add(new CreatureClass { Class = Lich, Level = 1 });
        Assert.NotNull(BaelnornRules.Refusal(w, pc, BaelnornRules.Class));
    }
}
