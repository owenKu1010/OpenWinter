using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 672: the vampire's weaknesses and blood drain, bigger racial dice.</summary>
public class ForkRequest672Tests
{
    static (ModuleTransitionTests.Fixture F, World W, Creature Vampire) Setup()
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Mind");
        var w = f.Server.World;
        var source = new MemorySource("r672");
        source.Set(ResKey.Of(ForkTemplates.Table, ResType.TwoDA), Encoding.ASCII.GetBytes(
            "2DA V2.0\r\n\r\n    Label Weakness BloodDrain HDStep\r\n0   vamp sun;water;holy 1d4 ****\r\n1   dragonish **** **** 1\r\n2   weakvamp water:5 **** ****\r\n"));
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        var vampire = w.Creatures.FromBlueprint("nw_goblina")!;
        w.AddToArea(vampire, session.Creature!.Area!, session.Creature.Position, 0);
        vampire.Locals.Strings[ForkTemplates.ListLocal] = "vamp";
        return (f, w, vampire);
    }

    [DataFact]
    public void RunningWaterTakesAThirdAndDestroysInTheThirdRound()
    {
        var (f, w, vampire) = Setup(); using var _ = f;
        var system = w.System<ForkTemplateVampire>();
        Assert.False(system.Water(vampire));                     // dry
        vampire.Locals.Ints[ForkTemplateVampire.InWaterLocal] = 1;
        CreatureRules.EnsureInit(w, vampire);
        vampire.MaxHitPoints = vampire.CurrentHitPoints = 30;
        Assert.False(system.Water(vampire));
        Assert.False(system.Water(vampire));
        Assert.True(vampire.CurrentHitPoints <= 10);
        Assert.True(system.Water(vampire));
        Assert.Equal(1, vampire.Locals.Ints[ForkRebirth.NoRebirthLocal]);
    }

    [DataFact]
    public void ALesserVampireLastsFiveRoundsInRunningWater()
    {
        var (f, w, vampire) = Setup(); using var _ = f;
        vampire.Locals.Strings[ForkTemplates.ListLocal] = "weakvamp";
        vampire.Locals.Ints[ForkTemplateVampire.InWaterLocal] = 1;
        CreatureRules.EnsureInit(w, vampire);
        vampire.MaxHitPoints = vampire.CurrentHitPoints = 30;
        var system = w.System<ForkTemplateVampire>();
        for (int round = 1; round <= 4; round++) Assert.False(system.Water(vampire));
        Assert.True(system.Water(vampire));
    }

    [DataFact]
    public void AHolySymbolKeepsItOffOnlyWhatItIsWeakTo()
    {
        var (f, w, vampire) = Setup(); using var _ = f;
        var priest = w.Creatures.FromBlueprint("nw_goblina")!;
        w.AddToArea(priest, vampire.Area!, vampire.Position, 0);
        Assert.False(ForkTemplateVampire.WardOff(w, priest, vampire, "garlic"));
        Assert.True(ForkTemplateVampire.WardOff(w, priest, vampire, "holy"));
        Assert.True(ForkTemplateVampire.WardedFrom(w, vampire, priest.Id));
        Assert.False(ForkTemplateVampire.WardedFrom(w, priest, vampire.Id));
    }

    [DataFact]
    public void RacialDiceGrowAStepAndClassDiceStay()
    {
        var (f, w, c) = Setup(); using var _ = f;
        c.Classes.Clear();
        c.Classes.Add(new CreatureClass { Class = 11, Level = 4 });   // a monster's racial Hit Dice
        c.Classes.Add(new CreatureClass { Class = 4, Level = 3 });    // fighter
        Assert.Equal(0, ForkTemplateVampire.HitDiceBonus(w, c));
        c.Locals.Strings[ForkTemplates.ListLocal] = "dragonish";
        int die = OpenWinter.Game.Progression.ProgressionRules.HitDie(w, 11);
        int more = Math.Min(12, die + 2) - die;
        bool max = w.System<OpenWinter.Game.Progression.ProgressionSystem>().AlwaysMaxHitPoints;
        Assert.Equal(4 * (max ? more : more / 2), ForkTemplateVampire.HitDiceBonus(w, c));
    }
}
