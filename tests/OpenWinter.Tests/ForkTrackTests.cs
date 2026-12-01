using System.Numerics;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.SaveGames;
using OpenWinter.Game.Skills;
using OpenWinter.Game.WorldObjects;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Tracking (Player's Handbook, Track; Dungeon Master's Guide, Scent): the DC, the trails creatures leave, and following them.</summary>
public class ForkTrackTests
{
    [Theory]
    [InlineData(15, 1, 5, 15)]
    [InlineData(15, 2, 5, 15)]
    [InlineData(15, 6, 5, 13)]      // one less for every three
    [InlineData(5, 1, 1, 13)]       // fine
    [InlineData(5, 1, 2, 9)]
    [InlineData(5, 1, 3, 7)]
    [InlineData(5, 1, 4, 6)]
    [InlineData(20, 1, 6, 19)]
    [InlineData(20, 1, 7, 18)]
    [InlineData(20, 1, 8, 16)]
    [InlineData(20, 1, 9, 12)]      // colossal
    public void GroundCountAndSize(int ground, int count, int size, int dc) => Assert.Equal(dc, new TrailConditions(ground, count, size).Dc);

    [Fact]
    public void AgeWeatherHidingAndLight()
    {
        Assert.Equal(15, new TrailConditions(15, Hours: 23.9).Dc);
        Assert.Equal(17, new TrailConditions(15, Hours: 49).Dc);
        Assert.Equal(18, new TrailConditions(15, RainHours: 3.5).Dc);
        Assert.Equal(25, new TrailConditions(15, FreshSnow: true).Dc);
        Assert.Equal(20, new TrailConditions(15, Hidden: true).Dc);
        Assert.Equal(21, new TrailConditions(15, Visibility: 6).Dc);
    }

    [Fact]
    public void ScentIgnoresGroundAndLightAndGoesColdByTheHour()
    {
        Assert.Equal(10, new TrailConditions(20, Visibility: 6, Scent: true).Dc);
        Assert.Equal(16, new TrailConditions(20, Hours: 3.2, Scent: true).Dc);
        Assert.Equal(20, new TrailConditions(5, Scent: true, FalseScent: true).Dc);
    }

    [Theory]
    [InlineData(0.5f, false, 0)]
    [InlineData(1f, false, 5)]
    [InlineData(1.5f, false, 20)]
    [InlineData(1f, true, 0)]
    [InlineData(1.5f, true, 10)]
    public void HasteCosts(float ratio, bool swift, int penalty) => Assert.Equal(penalty, ForkTrails.PacePenalty(ratio, swift));

    // ------------------------------------------------------------------ in the world

    static (World W, Creature Pc, ForkTrails Trails) Start(ModuleTransitionTests.Fixture f)
    {
        var (session, _) = f.Join("Tracker");
        var w = f.Server.World;
        var pc = session.Creature!;
        w.Clock.Set(12, 0, 0, 0);
        AreaSettings.Of(w, pc.Area!).WeatherOverride = 0;
        return (w, pc, w.System<ForkTrails>());
    }

    static Creature Goblin(World w, Creature near, float away = 2)
    {
        var c = w.Creatures.FromBlueprint("nw_goblina")!;
        w.AddToArea(c, near.Area!, near.Position + new Vector3(away, 0, 0), 0);
        return c;
    }

    /// <summary>Walks a creature in a line without the physics, leaving prints.</summary>
    static void Walk(ForkTrails t, Creature c, Vector3 step, int times)
    {
        for (int i = 0; i < times; i++) { c.Position += step; Assert.NotNull(t.Mark(c)); }
    }

    [DataFact]
    public void WalkersLeavePrintsAndTheDeadFlyingAndTracelessDont()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, t) = Start(f);
        var goblin = Goblin(w, pc);
        Assert.NotNull(t.Mark(goblin));
        Assert.Null(t.Mark(goblin, 3));                              // not far enough from its last
        goblin.Locals.Ints[ForkTrails.NoTrace] = 1;
        Assert.Null(t.Mark(goblin));
        goblin.Locals.Ints.Remove(ForkTrails.NoTrace);
        goblin.StealthMode = true;
        Assert.True(t.Mark(goblin)!.Hidden);
        goblin.StealthMode = false;
        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        Assert.Null(t.Mark(goblin));
    }

    [DataFact]
    public void RainAndSnowAreCountedByTheCalendar()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, t) = Start(f);
        var env = AreaSettings.Of(w, pc.Area!);
        var goblin = Goblin(w, pc);
        var first = t.Mark(goblin)!;
        env.WeatherOverride = 1;
        t.Mark(goblin);                                              // sees the rain begin
        w.Clock.AddHours(2);
        env.WeatherOverride = 2;
        var third = t.Mark(goblin)!;
        Assert.Equal(2, (third.Rain - first.Rain) / w.Clock.HourMs, 3);
        Assert.True(third.InSnow);
        Assert.Equal(first.Snow, third.Snow);
        w.Clock.AddHours(1);
        Assert.True(t.Mark(goblin)!.Snow > third.Snow);
    }

    [DataFact]
    public void OnlyTheWorstVisibilityCounts()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, t) = Start(f);
        var area = pc.Area!;
        if (area.IsInterior || area.IsUnderground)
        {
            Assert.Equal(0, t.Visibility(area, pc.Position));
            return;
        }
        var env = AreaSettings.Of(w, area);
        Assert.Equal(0, t.Visibility(area, pc.Position));
        env.WeatherOverride = 1;
        Assert.Equal(3, t.Visibility(area, pc.Position));
        w.Clock.Set(23, 0, 0, 0);
        Assert.Equal(6, t.Visibility(area, pc.Position));
        env.WeatherOverride = 0;
        Assert.Equal(3, t.Visibility(area, pc.Position));
        area.Locals.Ints[ForkTrails.MoonlessLocal] = 1;
        Assert.Equal(6, t.Visibility(area, pc.Position));
    }

    [DataFact]
    public void SearchingTakesARoundAndARangerFollowsWhereItWent()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, t) = Start(f);
        const int skill = SkillIds.Search;                             // any row will do: the modifier is what matters here
        pc.Skills[skill] = 60;
        pc.Classes.Add(new CreatureClass { Class = ForkTrails.RangerClass, Level = 1 });
        var goblin = Goblin(w, pc);
        Walk(t, goblin, new Vector3(0, 1, 0), 5);
        Assert.True(t.Begin(pc, skill));
        Assert.True(t.IsSearching(pc));
        Assert.Null(t.FollowedBy(pc));
        for (int i = 0; i < 70; i++) w.Step(.1f);
        Assert.False(t.IsSearching(pc));
        Assert.Equal(goblin.Id, t.FollowedBy(pc)!.Lead);
    }

    [DataFact]
    public void WithoutTrackHardTracksAreFoundButNotFollowed()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, t) = Start(f);
        int skill = SkillIds.Search;
        pc.Skills[skill] = 60;
        pc.Classes.RemoveAll(x => x.Class == ForkTrails.RangerClass);
        Goblin(w, pc);
        pc.Area!.Locals.Ints[ForkTrails.GroundLocal] = 20;
        Assert.True(t.Resolve(pc, skill));
        Assert.Null(t.FollowedBy(pc));
        pc.Area!.Locals.Ints[ForkTrails.GroundLocal] = 5;            // a small creature: DC 6
        Assert.True(t.Resolve(pc, skill));
        Assert.Equal(6, t.FollowedBy(pc)!.Dc);
        pc.Skills[skill] = 0;
        pc.Feats.Add(ForkTrails.FeatTrack);
        Assert.True(t.HasTrack(pc));
    }

    [DataFact]
    public void AFailedSearchCantBeRepeatedAtOnce()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, t) = Start(f);
        Goblin(w, pc);
        pc.Area!.Locals.Ints[ForkTrails.GroundLocal] = 200;
        Assert.False(t.Resolve(pc, SkillIds.Search));
        Assert.False(t.Begin(pc, SkillIds.Search));
        w.Clock.AddHours(1);
        Assert.True(t.Begin(pc, SkillIds.Search));
    }

    [DataFact]
    public void ThreeOfAFactionTogetherAreOneGroup()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, t) = Start(f);
        pc.Skills[SkillIds.Search] = 60;
        pc.Classes.Add(new CreatureClass { Class = ForkTrails.RangerClass, Level = 1 });
        for (int i = 0; i < 3; i++) Goblin(w, pc, 2 + i);
        pc.Area!.Locals.Ints[ForkTrails.GroundLocal] = 15;
        Assert.True(t.Resolve(pc, SkillIds.Search));
        Assert.Equal(3, t.FollowedBy(pc)!.Quarry.Count);
        Assert.Equal(15, t.FollowedBy(pc)!.Dc);                      // three small: -1 and +1
    }

    [DataFact]
    public void AFollowerWalksTheTrailToItsEnd()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, t) = Start(f);
        pc.Skills[SkillIds.Search] = 60;
        pc.Classes.Add(new CreatureClass { Class = ForkTrails.RangerClass, Level = 1 });
        var goblin = Goblin(w, pc, 1);
        Walk(t, goblin, new Vector3(0, 1, 0), 8);
        Assert.True(t.Resolve(pc, SkillIds.Search));
        var first = t.FollowedBy(pc)!.At;
        for (int i = 0; i < 4; i++)
        {
            var before = pc.Position;
            pc.Position += new Vector3(0, 1, 0);
            t.Moved(pc, before);
        }
        Assert.NotSame(first, t.FollowedBy(pc)!.At);
        Assert.True(t.FollowedBy(pc)!.At.At.Y > first.At.Y);
        for (int i = 0; i < 4; i++)
        {
            var before = pc.Position;
            pc.Position += new Vector3(0, 1, 0);
            t.Moved(pc, before);
        }
        Assert.Null(t.FollowedBy(pc));                               // it stands where the trail ends
    }

    [DataFact]
    public void ATrailOutOfTheAreaSaysWhereTo()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, t) = Start(f);
        var goblin = Goblin(w, pc);
        var print = t.Mark(goblin)!;
        var other = AreaInstancing.Create(w, pc.Area!.ResRef, "other", "Other")!;
        w.Jump(goblin, new Location(other.Id, goblin.Position, 0));
        Assert.Same(other, print.LeftTo);
    }

    [DataFact]
    public void SavedGamesKeepTheTrails()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, t) = Start(f);
        pc.Skills[SkillIds.Search] = 60;
        pc.Classes.Add(new CreatureClass { Class = ForkTrails.RangerClass, Level = 1 });
        var goblin = Goblin(w, pc);
        Walk(t, goblin, new Vector3(0, 1, 0), 5);
        Assert.True(t.Resolve(pc, SkillIds.Search));
        var snapshot = WorldSnapshot.Capture(w, out _);

        using var g = new ModuleTransitionTests.Fixture();
        var restored = WorldSnapshot.Apply(g.Server.World, snapshot);
        Assert.DoesNotContain(restored.Warnings, x => x.Contains("ForkTrails") || x.Contains("Print"));
        var w2 = g.Server.World;
        var again = w2.System<ForkTrails>();
        var area = w2.Get<Creature>(goblin.Id)!.Area!;
        Assert.Equal(t.Prints(pc.Area!).Select(p => (p.At, p.Time, p.Creature)), again.Prints(area).Select(p => (p.At, p.Time, p.Creature)));
        var followed = again.FollowedBy(w2.Get<Creature>(pc.Id)!)!;
        Assert.Contains(followed.At, again.Prints(area));            // the same print, not a copy
    }
}
