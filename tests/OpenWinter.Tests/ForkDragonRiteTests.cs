using System.Numerics;
using System.Text;
using System.Text.Json;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Skills;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 425: the dragonborn's rite of rebirth (conditions, cost, the 48 hours and what breaks them, the finish).</summary>
public class ForkDragonRiteTests
{
    const int Human = 6, Dwarf = 0, Search = 14, Heart = 26679, Mind = 26680, DragonTail = 3837;

    static MemorySource Tables(params (string Name, string Text)[] tables)
    {
        var source = new MemorySource("dragon rite");
        foreach (var (name, text) in tables)
            source.Set(ResKey.Of(name, ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n " + text));
        return source;
    }

    static readonly (string, string)[] Data =
    [
        ("fork_dragonrite", "Race Overlay\r\n0 6 0\r\n"),
        ("fork_dragonaspect", $"Label Name Desc Feat\r\n0 Heart Heart Heart_desc {Heart}\r\n1 Mind Mind Mind_desc {Mind}\r\n"),
        ("fork_dragonblood", $"Feat\r\n0 {DragonTail}\r\n"),
    ];

    /// <summary>A player with the tables, rich, with a scale in the pack and no gear.</summary>
    static (ModuleTransitionTests.Fixture F, World W, Creature Pc) Make(bool tables = true)
    {
        var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        if (tables) w.Resources.AddFirst(Tables(Data));
        var (session, _) = f.Join("Reborn");
        var pc = session.Creature!;
        pc.Race = Human;
        pc.GoodEvil = 60;
        pc.Gold = 500;
        pc.Equipment.Clear();
        return (f, w, pc);
    }

    static void GiveScale(World w, Creature pc, int count = 1)
    {
        var scale = new Item { ResRef = ForkDragonRite.ScaleResRef, StackSize = count };
        w.Register(scale);
        pc.Inventory.Add(scale);
        scale.Possessor = pc.Id;
    }

    static void Hours(World w, Creature pc, int hours)
    {
        w.Clock.AddHours(hours);
        w.System<ForkDragonRite>().Tick(pc);
    }

    static Creature Running(World w, Creature pc)
    {
        GiveScale(w, pc);
        Assert.True(ForkDragonRite.Start(w, pc));
        w.System<ForkDragonRite>().Tick(pc);                     // the watch begins
        return pc;
    }

    [DataFact]
    public void TheRiteNeedsEveryConditionAndTakesGoldAndAScale()
    {
        var (f, w, pc) = Make();
        using var _ = f;
        Assert.False(ForkDragonRite.Start(w, pc));               // no scale
        Assert.Contains(ForkDragonRite.Checks(w, pc), k => k is { Code: "scale", Ok: false });
        GiveScale(w, pc, 2);
        Assert.All(ForkDragonRite.Checks(w, pc), k => Assert.True(k.Ok, k.Code));
        pc.Gold = 99;
        Assert.False(ForkDragonRite.Start(w, pc));
        pc.Gold = 500;
        pc.GoodEvil = 10;
        Assert.False(ForkDragonRite.Start(w, pc));               // evil
        pc.GoodEvil = 60;
        pc.Equipment[EquipSlot.Head] = new Item { ResRef = "helm" };
        Assert.False(ForkDragonRite.Start(w, pc));               // gear
        pc.Equipment.Clear();
        pc.Race = 12;
        Assert.Contains(ForkDragonRite.Checks(w, pc), k => k is { Code: "race", Ok: false });   // not on the table
        pc.Race = Human;

        Assert.True(ForkDragonRite.Start(w, pc));
        Assert.Equal(400, pc.Gold);
        Assert.Equal(1, ForkDragonRite.Scales(w, pc));
        Assert.Equal(1, ForkDragonRite.Stage(pc));
        Assert.False(ForkDragonRite.Start(w, pc));               // once begun
        Assert.True(ForkDragonRite.Abandon(w, pc));
        Assert.Equal(400, pc.Gold);                              // not given back
        Assert.Equal(0, ForkDragonRite.Stage(pc));
    }

    [DataFact]
    public void TheHoursRunFastingThenSleepingAndTheStateSaysSo()
    {
        var (f, w, pc) = Make();
        using var _ = f;
        Running(w, pc);
        Hours(w, pc, 10);
        Assert.Equal((10, 0), ForkDragonRite.Done(pc));
        var state = JsonDocument.Parse(JsonSerializer.Serialize(ForkDragonRite.Describe(w, pc))).RootElement;
        Assert.Equal("running", state.GetProperty("stage").GetString());
        Assert.Equal(10, state.GetProperty("running").GetProperty("fast").GetInt32());
        Assert.Equal(48, state.GetProperty("hours").GetInt32());
        Hours(w, pc, 30);
        Assert.Equal((24, 0), ForkDragonRite.Done(pc));          // the fast is full; awake hours no longer count
        Hours(w, pc, 5);
        Assert.Equal((24, 0), ForkDragonRite.Done(pc));
        pc.IsResting = true;
        Hours(w, pc, 12);
        Assert.Equal((24, 12), ForkDragonRite.Done(pc));
        ForkDragonRite.Slept([pc], 8);                           // a finished rest's hours pass at once
        Assert.Equal((24, 20), ForkDragonRite.Done(pc));
        Hours(w, pc, 12);
        Assert.Equal(2, ForkDragonRite.Stage(pc));
        pc.IsResting = false;
        var choose = JsonDocument.Parse(JsonSerializer.Serialize(ForkDragonRite.Describe(w, pc))).RootElement;
        Assert.Equal("choose", choose.GetProperty("stage").GetString());
        Assert.Equal(2, choose.GetProperty("choose").GetProperty("aspects").GetArrayLength());
        Assert.Equal(DragonTail, choose.GetProperty("choose").GetProperty("swapTo")[0].GetProperty("feat").GetInt32());
    }

    [DataFact]
    public void MovingOrPuttingOnGearStartsItOverWithNothingGivenBack()
    {
        var (f, w, pc) = Make();
        using var _ = f;
        Running(w, pc);
        Hours(w, pc, 6);
        Assert.Equal((6, 0), ForkDragonRite.Done(pc));
        pc.Position += new Vector3(5, 0, 0);
        w.System<ForkDragonRite>().Tick(pc);
        Assert.Equal((0, 0), ForkDragonRite.Done(pc));
        Assert.Equal(1, ForkDragonRite.Stage(pc));               // still on, from the start
        Hours(w, pc, 6);
        Assert.Equal((6, 0), ForkDragonRite.Done(pc));
        pc.Equipment[EquipSlot.Boots] = new Item { ResRef = "boots" };
        w.System<ForkDragonRite>().Tick(pc);
        Assert.Equal((0, 0), ForkDragonRite.Done(pc));
        Assert.Equal(400, pc.Gold);
    }

    [DataFact]
    public void ProgressIsKeptInTheCharactersLocals()
    {
        var (f, w, pc) = Make();
        using var _ = f;
        Running(w, pc);
        Hours(w, pc, 7);
        Assert.Equal(1, pc.Locals.Ints[ForkDragonRite.StageLocal]);
        Assert.Equal(7000, pc.Locals.Ints[ForkDragonRite.FastLocal]);
    }

    [DataFact]
    public void FinishingLaysTheRowPaysTheDebtsAndRecordsTheAspect()
    {
        var (f, w, pc) = Make();
        using var _ = f;
        Running(w, pc);
        pc.Template.SetWord("SkillPoints", 0);
        pc.Feats.AddRange([200, 201, 202]);
        pc.Skills[Search] = 100;
        pc.AgePhysical = pc.AgeMental = 2;
        pc.AgeRules = 1;
        Hours(w, pc, 30);
        pc.IsResting = true;
        Hours(w, pc, 30);
        pc.IsResting = false;
        Assert.Equal(2, ForkDragonRite.Stage(pc));

        var (skillDebt, featDebt) = ForkRaceOverlay.Preview(w, pc, Dwarf);
        Assert.True(skillDebt > 0 && featDebt == 1);
        var choose = JsonDocument.Parse(JsonSerializer.Serialize(ForkDragonRite.Describe(w, pc))).RootElement.GetProperty("choose");
        Assert.Equal(skillDebt, choose.GetProperty("skillDebt").GetInt32());
        var own = choose.GetProperty("feats").EnumerateArray().Select(e => e.GetProperty("feat").GetInt32()).ToList();
        Assert.Contains(200, own);

        var skills = new[] { (Search, skillDebt) };
        // refused: nothing laid, the rite stays
        Assert.Equal(ForkDragonRite.Refusal.BadFeats, ForkDragonRite.Finish(w, pc, new([], skills, 0, 0, 0)));
        Assert.Equal(ForkDragonRite.Refusal.BadSkills, ForkDragonRite.Finish(w, pc, new([200], [(Search, skillDebt - 1)], 0, 0, 0)));
        Assert.Equal(ForkDragonRite.Refusal.BadAspect, ForkDragonRite.Finish(w, pc, new([200], skills, 7, 0, 0)));
        Assert.Equal(ForkDragonRite.Refusal.BadSwap, ForkDragonRite.Finish(w, pc, new([200], skills, 0, 201, 0)));
        Assert.Equal(ForkDragonRite.Refusal.BadSwap, ForkDragonRite.Finish(w, pc, new([200], skills, 0, 200, DragonTail)));   // already given back
        Assert.Equal(-1, ForkRaceOverlay.Of(pc));
        Assert.Equal(2, ForkDragonRite.Stage(pc));

        Assert.Equal(ForkDragonRite.Refusal.None, ForkDragonRite.Finish(w, pc, new([200], skills, 1, 201, DragonTail)));
        Assert.Equal(Dwarf, ForkRaceOverlay.Of(pc));
        Assert.Equal(1, ForkDragonRite.AspectOf(pc));
        Assert.Contains(Mind, pc.Feats);
        Assert.DoesNotContain(200, pc.Feats);                    // given back
        Assert.DoesNotContain(201, pc.Feats);                    // swapped
        Assert.Contains(DragonTail, pc.Feats);
        Assert.Contains(202, pc.Feats);
        Assert.Equal(100 - skillDebt, pc.Skills[Search]);
        Assert.False(pc.Locals.Ints.ContainsKey(ForkRaceOverlay.SkillDebtLocal));
        Assert.False(pc.Locals.Ints.ContainsKey(ForkRaceOverlay.FeatDebtLocal));
        Assert.Equal(0, ForkDragonRite.Stage(pc));
        Assert.Equal(0, pc.AgePhysical + pc.AgeMental);
        Assert.Contains(ForkRaceOverlay.Carried(pc), s => s.GetString("Name") == ForkDragonRite.AspectLocal);
        Assert.Equal("done", JsonDocument.Parse(JsonSerializer.Serialize(ForkDragonRite.Describe(w, pc))).RootElement.GetProperty("stage").GetString());
        Assert.Contains(ForkDragonRite.Checks(w, pc), k => k is { Code: "once", Ok: false });
        Assert.Equal(ForkDragonRite.Refusal.NotChoosing, ForkDragonRite.Finish(w, pc, new([], [], 0, 0, 0)));
    }

    [DataFact]
    public void ClassicRulesHaveNoRiteAndMissingTablesLetNobodyTakeIt()
    {
        var (f, w, pc) = Make();
        using var _ = f;
        GiveScale(w, pc);
        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        Assert.Equal("classic", ForkDragonRite.Describe(w, pc)["stage"]);
        Assert.False(ForkDragonRite.Start(w, pc));
        w.Module.Locals.Ints.Remove(SkillSystem.ClassicRulesVariable);

        var (g, w2, pc2) = Make(tables: false);
        using var __ = g;
        GiveScale(w2, pc2);
        Assert.Contains(ForkDragonRite.Checks(w2, pc2), k => k is { Code: "race", Ok: false });
        Assert.False(ForkDragonRite.Start(w2, pc2));
        Assert.Empty(ForkDragonRite.Aspects(w2));
        Assert.Empty(ForkDragonRite.Blood(w2));
    }

    [DataFact]
    public void TheEntryFeatAndSpellOpenTheWindowAndNothingElseDoes()
    {
        var (f, w, pc) = Make();
        using var _ = f;
        Assert.True(ForkDragonRite.Entered(w, pc, ForkDragonRite.EntryFeat, -1));
        Assert.True(ForkDragonRite.Entered(w, pc, -1, ForkDragonRite.EntrySpell));
        Assert.False(ForkDragonRite.Entered(w, pc, 28, 1));
    }
}
