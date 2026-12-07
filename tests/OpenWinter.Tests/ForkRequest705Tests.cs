using System.Text;
using System.Text.Json.Nodes;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;
using Mounts = OpenWinter.Game.Rules.ForkOwnedMounts;

namespace OpenWinter.Tests;

/// <summary>Request 705: bought mounts, their stable, gear and luggage, training, raising the young, death.</summary>
public class ForkRequest705Tests
{
    static (ModuleTransitionTests.Fixture F, World W, Creature Pc) Setup()
    {
        var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Mind").Item1.Creature!;
        var w = f.Server.World;
        var source = new MemorySource("r705");
        void Table(string name, string text) => source.Set(ResKey.Of(name, ResType.TwoDA), Encoding.UTF8.GetBytes(("2DA V2.0\n\n" + text).Replace("\n", "\r\n")));
        Table(Mounts.Table,
            "   Label  Name  Price Resref     Size Trained Task LightLoad HeavyLoad Young AdultRow RaiseWeeks HD\n" +
            "0  horse  horse 75    nw_goblina L    RIDE    1    150       450       ****  ****     ****       ****\n" +
            "1  wolf   wolf  ****  nw_goblina M    ****    **** ****      ****      ****  ****     ****       2\n" +
            "2  pup    pup   100   nw_goblina S    ****    **** ****      ****      1     1        6          2\n");
        Table(Mounts.TrickTable, "   Label  Name  DC Slots Req   Command Weeks\n0  attack a     20 1     ****  ATTACK  1\n1  come   c     15 1     ****  FOLLOW  1\n2  track  t     20 1     SCENT ****    1\n");
        Table(Mounts.TaskTable, "   Label     Name DC Weeks Tricks MinInt Upgrade UpgradeWeeks\n0  warriding w    20 6     0;1    2      1       3\n1  riding    r    15 3     1      1      ****    ****\n");
        Table(Mounts.SaddleTable, "   Label    Name Price RideBonus StayChance Bags Exotic Pack Weight Slot\n0  military m    20    2         75         0    0      0    30     SADDLE\n1  bags     b    4     0         0          1    0      0    8      BAGS\n2  exotic   e    30    0         50         0    1      0    30     SADDLE\n");
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        pc.Gold = 1000;
        pc.Skills[0] = 40;
        return (f, w, pc);
    }

    /// <summary>Moves every time of the owner's records back, as if that long had passed.</summary>
    static void Pass(World w, Creature pc, int days)
    {
        var list = JsonNode.Parse(pc.Locals.Strings[Mounts.Data])!.AsArray();
        long by = days * 24L * w.Clock.HourMs;
        foreach (var m in list)
            foreach (var key in new[] { "StabledMs", "TrainStartMs", "TrainEndMs" })
                m![key] = m[key]!.GetValue<long>() - by;
        pc.Locals.Strings[Mounts.Data] = list.ToJsonString();
    }

    [DataFact]
    public void BoughtMountsFollowOrWaitInTheStable()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        Assert.Equal(Mounts.NotForSale, Mounts.Buy(w, pc, 1));
        int first = Mounts.Buy(w, pc, 0), second = Mounts.Buy(w, pc, 0);
        Assert.Equal((1, 2, 850), (first, second, pc.Gold));
        var body = Mounts.Live(w, pc, first)!;
        Assert.Equal(Mounts.Associate, body.AssociateType);
        Assert.Equal(pc.Id, body.Master);
        Assert.Equal(body.MaxHitPoints, body.CurrentHitPoints);   // a mount just bought is unhurt, never over its maximum
        Assert.Null(Mounts.Live(w, pc, second));
        Assert.Equal(new[] { 1 }, Mounts.Of(pc)[0].Tricks);

        Pass(w, pc, 10);
        Assert.Equal(5, Mounts.StableFee(w, Mounts.Of(pc)[1]));
        Assert.Equal(Mounts.Done, Mounts.Retrieve(w, pc, second));
        Assert.Equal(845, pc.Gold);
        Assert.NotNull(Mounts.Live(w, pc, second));
        Assert.True(Mounts.Of(pc)[0].Stabled);
        Assert.Null(Mounts.Live(w, pc, first));
    }

    [DataFact]
    public void GearLuggageAndWhatDeathLeaves()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        int id = Mounts.Buy(w, pc, 0);
        var body = Mounts.Live(w, pc, id)!;
        Assert.Equal(Mounts.NotSuited, Mounts.OpenLuggage(w, pc, id));
        Assert.Null(Mounts.GearPrice(w, 0, "saddle", 2));                 // an exotic saddle isn't for a horse
        Assert.Equal(Mounts.Done, Mounts.BuyGear(w, pc, id, "saddle", 0));
        Assert.Equal(Mounts.Done, Mounts.BuyGear(w, pc, id, "bags", 1));
        Assert.Equal(1000 - 75 - 24, pc.Gold);
        Assert.True(Mounts.CarriesLuggage(w, Mounts.Of(pc)[0]));
        int ac = CreatureRules.AbilityScore(w, body, 0);
        Assert.NotNull(Mounts.GearPrice(w, 0, "barding", 1));
        Assert.Equal(Mounts.Done, Mounts.BuyGear(w, pc, id, "barding", 1));
        Assert.Contains(body.Effects, e => e.Tag == Mounts.GearTag);

        Mounts.Died(w, body);
        Assert.Empty(Mounts.Of(pc));
        Assert.True(ac > 0);
    }

    [DataFact]
    public void TrainingTakesWeeksAndReplacesThePurpose()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        int id = Mounts.Buy(w, pc, 0);
        var record = Mounts.Of(pc)[0];
        Assert.Equal(Mounts.NotSuited, Mounts.CanTrain(w, pc, record, Mounts.Trick, 2).Result);   // no scent
        Assert.Equal(3, Mounts.CanTrain(w, pc, record, Mounts.Purpose, 0).Weeks);                  // an upgrade from riding
        Assert.Equal(Mounts.Done, Mounts.Train(w, pc, id, Mounts.Purpose, 0));
        Assert.Equal(Mounts.NotNow, Mounts.Train(w, pc, id, Mounts.Trick, 0));
        var system = w.System<Mounts>();
        // a natural 1 can't fail a skill check, so a rank of 40 always passes
        Pass(w, pc, 22);
        system.Step(4f);
        record = Mounts.Of(pc)[0];
        Assert.Equal((0, -1), (record.Task, record.TrainKind));
        Assert.Equal(new[] { 0, 1 }, record.Tricks.OrderBy(x => x));

        pc.Skills[0] = 0;
        Assert.Equal(Mounts.NoSkill, Mounts.CanTrain(w, pc, record, Mounts.Trick, 2).Result);
    }

    [DataFact]
    public void TheYoungAreRaisedAndThenGrown()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        int id = Mounts.Buy(w, pc, 2);
        var record = Mounts.Of(pc)[0];
        Assert.Equal(Mounts.Raising, record.TrainKind);
        Assert.False(Mounts.CanBeRidden(w, Mounts.Live(w, pc, id)!));
        Assert.Equal(Mounts.NotSuited, Mounts.BuyGear(w, pc, id, "saddle", 0));
        Mounts.Buy(w, pc, 2); Mounts.Buy(w, pc, 2);
        Assert.Equal(Mounts.TooManyYoung, Mounts.Buy(w, pc, 2));

        Pass(w, pc, 43);
        w.System<Mounts>().Step(4f);
        record = Mounts.Of(pc).First(m => m.Id == id);
        Assert.Equal(1, record.Row);
        Assert.True(Mounts.CanBeRidden(w, Mounts.Live(w, pc, id)!));
    }
}
