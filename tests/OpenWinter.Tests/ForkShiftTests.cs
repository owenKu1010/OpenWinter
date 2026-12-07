using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 657: changing shape into a creature blueprint by a fork_shiftprofile row.</summary>
public class ForkShiftTests
{
    const string Profiles =
        "  Label Abilities Gear Natural NatAC Move Cast Heal Rest\n" +
        "0 wild replace meld 1 1 1 nospeech 1 end\n" +
        "1 changeshape keep keep 1 0 1 free 0 stay\n";

    static (ModuleTransitionTests.Fixture F, World W, Creature Pc) Setup()
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Shifter");
        var w = f.Server.World; w.EnableScripts();
        ForkBeholderTests.Table(w, ForkShift.Table, Profiles);
        w.Module.Locals.Ints[ForkSystems.Variable(ForkShift.System)] = ForkSystems.New;
        return (f, w, session.Creature!);
    }

    [DataFact]
    public void AWildShapeTakesTheBodyAndGivesItAllBack()
    {
        var (f, w, pc) = Setup(); using var fx = f;
        var wolf = ForkShift.Blueprint(w, "nw_wolf");
        Assert.NotNull(wolf);
        int app = pc.AppearanceType, wis = CreatureRules.BaseAbility(w, pc, NwRules.AbilityWis);
        int max = CreatureRules.MaxHitPoints(w, pc), tail = pc.Tail, gear = pc.Equipment.Count;
        var parts = (ushort[])pc.BodyParts.Clone();
        float run = pc.RunRate;
        Assert.Equal(ForkShift.NoSuchProfile, ForkShift.To(w, pc, "nw_wolf", "nothing", 0));
        Assert.Equal(ForkShift.Done, ForkShift.To(w, pc, "nw_wolf", "wild", 0));
        Assert.Equal((int)wolf!.GetInt("Appearance_Type"), pc.AppearanceType);
        Assert.Equal("wild", ForkShift.State(pc)!.Profile);
        Assert.Equal((int)wolf.GetInt("Str"), pc.PolymorphForm!.Str);              // the form's Strength
        Assert.Equal(wis, CreatureRules.BaseAbility(w, pc, NwRules.AbilityWis));
        Assert.Equal(max, CreatureRules.MaxHitPoints(w, pc));                       // hit points are kept
        Assert.True(pc.Equipment.Keys.All(s => s >= EquipSlot.CreatureLeft));       // the gear melds
        Assert.True(ForkPolyKeep.Keeps(pc));
        // a copy or a character file holds the creature's own shape
        var saved = OpenWinter.Game.Persistence.ObjectSerializer.CreatureGff(w, pc, 0, asCharacter: true);
        Assert.Equal(app, (int)saved.GetInt("Appearance_Type"));
        Assert.Equal((int)wolf.GetInt("Appearance_Type"), pc.AppearanceType);       // and the shape is still on
        Assert.True(ForkShift.Back(w, pc));
        Assert.Equal(app, pc.AppearanceType);
        Assert.Equal(parts, pc.BodyParts);
        Assert.Equal(tail, pc.Tail);
        Assert.Equal(run, pc.RunRate);
        Assert.Equal(gear, pc.Equipment.Count);
        Assert.False(ForkShift.Back(w, pc));
    }

    [DataFact]
    public void AChangedShapeKeepsItsScoresAndGearAndTheSwitchOffDoesNothing()
    {
        var (f, w, pc) = Setup(); using var fx = f;
        int str = CreatureRules.BaseAbility(w, pc, NwRules.AbilityStr), worn = pc.Equipment.Count;
        Assert.Equal(ForkShift.Done, ForkShift.To(w, pc, "nw_bandit001", "changeshape", 0));
        Assert.Equal(str, CreatureRules.BaseAbility(w, pc, NwRules.AbilityStr));
        Assert.True(pc.Equipment.Count >= worn);
        Assert.False(pc.PolymorphForm!.GearLocked);
        Assert.True(ForkShift.Back(w, pc));
        w.Module.Locals.Ints[ForkSystems.Variable(ForkShift.System)] = ForkSystems.Prc;
        Assert.Equal(ForkShift.Classic, ForkShift.To(w, pc, "nw_wolf", "wild", 0));
    }
}
