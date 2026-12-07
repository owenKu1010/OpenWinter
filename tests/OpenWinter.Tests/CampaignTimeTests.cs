using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Skills;
using OpenWinter.Net;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>A campaign's time across modules (request 158) and the hours a rest stands for (request 159).</summary>
public class CampaignTimeTests
{
    sealed class NullConnection : IConnection
    {
        public int Id => 0;
        public bool IsConnected => true;
        public void Send(byte[] message, bool reliable = true) { }
        public bool TryReceive(out byte[] message) { message = Array.Empty<byte>(); return false; }
        public void Disconnect() { }
    }

    static World Make()
    {
        var w = new World(new ResMan(new GamePaths("", "")));
        w.Systems.RemoveAll(s => s is ForkAgeSystem);       // these tests are about the bare contract: the world's own age system would answer first
        return w;
    }

    static Creature Player(World w, string name)
    {
        var c = new Creature();
        w.Register(c);
        c.Player = new PlayerSession { Connection = new NullConnection(), PlayerName = name };
        return c;
    }

    [Fact]
    public void TheClockTakesUpALaterCalendarOnly()
    {
        var k = new GameClock();
        long day = k.DayNumber;
        Assert.False(k.ContinueFrom(day - 3, 20));
        Assert.Equal(day, k.DayNumber);
        Assert.True(k.ContinueFrom(day + 40, 7.5));
        Assert.Equal(day + 40, k.DayNumber);
        Assert.Equal(7, k.Hour);
        Assert.Equal(1, k.Minute);      // half of an hour of two minutes
    }

    [Fact]
    public void CampaignHoursCountOnFromTheModuleLeft()
    {
        var w = Make();
        Assert.Equal(0, w.CampaignHours);
        w.Clock.AddHours(50);
        Assert.Equal(50, w.CampaignHours);
        Assert.Equal(2, w.CampaignDays);
        // A saved game from before the count: it starts when first asked.
        w.Module.Locals.Ints.Remove(World.CampaignHourVariable);
        Assert.Equal(0, w.CampaignHours);
        w.Clock.AddHours(5);
        Assert.Equal(5, w.CampaignHours);
    }

    [Fact]
    public void RestMovesTheCalendarOnceEveryPlayerHasRested()
    {
        var w = Make();
        var a = Player(w, "a");
        long start = w.Clock.TotalHours;
        Assert.True(ForkRestTime.Finished(w, a));
        Assert.Equal(start + 8, w.Clock.TotalHours);

        var b = Player(w, "b");
        Assert.False(ForkRestTime.Finished(w, a));
        Assert.Equal(start + 8, w.Clock.TotalHours);
        Assert.True(ForkRestTime.Finished(w, b));
        Assert.Equal(start + 16, w.Clock.TotalHours);
        Assert.False(a.Locals.Ints.ContainsKey(ForkRestTime.WaitLocal));

        // The module's own hours, none, and the classic rules.
        w.Module.Locals.Ints[ForkRestTime.HoursVariable] = 4;
        ForkRestTime.Finished(w, a);
        Assert.True(ForkRestTime.Finished(w, b));
        Assert.Equal(start + 20, w.Clock.TotalHours);
        w.Module.Locals.Ints[ForkRestTime.HoursVariable] = 0;
        Assert.False(ForkRestTime.Finished(w, a));
        w.Module.Locals.Ints.Remove(ForkRestTime.HoursVariable);
        w.PnpOffChoice = 1 << (int)PnpRule.RestHours;
        Assert.False(ForkRestTime.Finished(w, a));
        w.PnpOffChoice = 0;
        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        Assert.False(ForkRestTime.Finished(w, a));
        Assert.Equal(start + 20, w.Clock.TotalHours);
    }

    [Fact]
    public void AnNpcsRestMovesNothing()
    {
        var w = Make();
        var npc = new Creature();
        w.Register(npc);
        long start = w.Clock.TotalHours;
        Assert.False(ForkRestTime.Finished(w, npc));
        Assert.Equal(start, w.Clock.TotalHours);
    }

    sealed class Ages(World world) : IWorldSystem, IAgeRules
    {
        public int Order => 300;
        public void Step(float dt) { }
        public AgeInfo Info(Creature c) => new(c.Age, c.Age >= 35 ? 1 : 0, 0, 0, 0, false);
        public int AgeBy(Creature c, int years, bool magical)
        {
            int before = Info(c).Category;
            c.Age += years;
            if (Info(c).Category != before) ForkAgeRules.Raise(world, c, ForkAgeRules.CategoryChanged, before, Info(c).Category);
            return ForkAgeRules.Done;
        }
        public void SetAgeless(Creature c, int bits, float factor) { }
    }

    [Fact]
    public void WithoutAnAgeSystemOnlyTheYearsChange()
    {
        var w = Make();
        var c = new Creature { Age = 30 };
        w.Register(c);
        var rules = ForkAgeRules.Of(w);
        Assert.Same(ForkAgeRules.Bare, rules);
        Assert.Equal(ForkAgeRules.NotApplicable, rules.AgeBy(c, 10, false));
        Assert.Equal(new AgeInfo(40, -1, 0, 0, 0, false), rules.Info(c));
        rules.SetAgeless(c, ForkAgeRules.NoMagicalAgeing | ForkAgeRules.NoAgeDeath, 2f);
        Assert.Equal(6, rules.Info(c).Ageless);
        Assert.Equal(2f, c.Locals.Floats[ForkAgeRules.FactorVariable]);
        Assert.Equal(ForkAgeRules.Refused, rules.AgeBy(c, 10, true));
        Assert.Equal(40, c.Age);
        rules.AgeBy(c, -5, true);       // growing younger isn't refused
        Assert.Equal(35, c.Age);
        rules.SetAgeless(c, 0, 0);
        Assert.False(c.Locals.Ints.ContainsKey(ForkAgeRules.AgelessVariable));
        Assert.Equal(2f, c.Locals.Floats[ForkAgeRules.FactorVariable]);
    }

    [Fact]
    public void AnAgeSystemInTheWorldAnswers()
    {
        var w = Make();
        w.Systems.Add(new Ages(w));
        var c = new Creature { Age = 30 };
        w.Register(c);
        Assert.Equal(ForkAgeRules.Done, ForkAgeRules.Of(w).AgeBy(c, 10, false));
        Assert.Equal(1, ForkAgeRules.Of(w).Info(c).Category);
        Assert.False(c.Locals.Ints.ContainsKey(ForkAgeRules.EventVariable));
    }
}
