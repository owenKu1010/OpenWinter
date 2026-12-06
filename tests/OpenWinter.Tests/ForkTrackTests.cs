using System.Numerics;
using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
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
    [InlineData(2f, false, 20)]
    [InlineData(2.2f, false, null)]
    [InlineData(2.2f, true, null)]
    public void HasteCosts(float ratio, bool swift, int? penalty) => Assert.Equal(penalty, ForkTrails.PacePenalty(ratio, swift));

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
    public void AFailedSearchAsksForAnHourOfSearching()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, t) = Start(f);
        var goblin = Goblin(w, pc);
        t.Mark(goblin);
        w.Destroy(goblin);                                           // or it fights
        pc.Area!.Locals.Ints[ForkTrails.GroundLocal] = 200;
        Assert.False(t.Resolve(pc, SkillIds.Search));
        w.Clock.AddHours(24);                                        // time alone doesn't help
        Assert.True(t.Begin(pc, SkillIds.Search));
        double hour = (pc.Area!.IsInterior ? w.Clock.HourMs / 6 : w.Clock.HourMs) / 1000;
        Assert.Equal(hour, t.SearchLeft(pc), 1);
        for (int i = 0; i < 70; i++) w.Step(.1f);
        pc.Position += new Vector3(5, 0, 0);                         // walking about in it is fine
        w.Step(.1f);
        Assert.True(t.IsSearching(pc));
        var at = pc.Position;
        pc.Position += new Vector3(100, 0, 0);
        w.Step(.1f);
        Assert.False(t.IsSearching(pc));
        pc.Position = at;
        Assert.True(t.Begin(pc, SkillIds.Search));
        Assert.InRange(t.SearchLeft(pc), 1, hour - 6);               // what was searched counts
        pc.Area!.Locals.Ints[ForkTrails.GroundLocal] = 5;
        pc.Skills[SkillIds.Search] = 60;
        for (int i = 0; i < hour * 10 + 20 && t.IsSearching(pc); i++) w.Step(.1f);
        Assert.False(t.IsSearching(pc));
        Assert.True(t.Begin(pc, SkillIds.Search));
        Assert.Equal(6, t.SearchLeft(pc), 1);                        // it succeeded: a round again
    }

    [DataFact]
    public void RangersTrackTheirFavouredEnemiesBetter()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, t) = Start(f);
        var goblin = Goblin(w, pc);
        var favored = CombatK.FavoredEnemies.First(x => x.Race == goblin.Race).Feat;
        int skill = w.System<SkillSystem>().Added(SkillSystem.SkillSurvival);
        if (skill < 0) return;
        var print = t.Mark(goblin)!;
        Assert.Equal(goblin.Race, print.Race);
        int plain = t.TrailBonus(pc, skill, print);
        pc.Feats.Add(favored);
        Assert.Equal(plain + 2, t.TrailBonus(pc, skill, print));
    }

    [DataFact]
    public void WithoutTrackAGoodSearcherStillFollowsPlainTracksBySurvival()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, t) = Start(f);
        int skill = w.System<SkillSystem>().Added(SkillSystem.SkillSurvival);
        if (skill < 0) return;
        pc.Classes.RemoveAll(x => x.Class == ForkTrails.RangerClass);
        pc.Skills[skill] = 40;
        pc.Skills[SkillIds.Search] = 100;
        Goblin(w, pc);
        pc.Area!.Locals.Ints[ForkTrails.GroundLocal] = 5;
        Assert.True(t.Resolve(pc, skill));
        Assert.NotNull(t.FollowedBy(pc));
    }

    [DataFact]
    public void ATrailThatTurnsBackOrPartsIsCheckedAgain()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, t) = Start(f);
        int skill = w.System<SkillSystem>().Added(SkillSystem.SkillSurvival);
        if (skill < 0) return;
        pc.Skills[SkillIds.Search] = pc.Skills[skill] = 100;
        pc.Classes.Add(new CreatureClass { Class = ForkTrails.RangerClass, Level = 1 });
        pc.Area!.Locals.Ints[ForkTrails.GroundLocal] = 15;
        var a = Goblin(w, pc, 1);
        var b = Goblin(w, pc, 2);
        for (int i = 0; i < 8; i++)
        {
            Walk(t, a, new Vector3(0, 3, 0), 1);
            Walk(t, b, new Vector3(6, 0, 0), 1);
        }
        Assert.True(t.Resolve(pc, skill));
        var follow = t.FollowedBy(pc)!;
        bool two = follow.Quarry.Count == 2;
        Assert.True(two);
        pc.Area.Locals.Ints[ForkTrails.GroundLocal] = 300;           // the next check fails
        var lead = follow.Lead == a.Id ? a : b;
        foreach (var print in t.Prints(pc.Area).Where(p => p.Creature == lead.Id).ToList())
        {
            if (t.FollowedBy(pc) == null) break;
            var before = pc.Position;
            pc.Position = print.At;
            t.Moved(pc, before);
        }
        Assert.Null(t.FollowedBy(pc));

        // A trail that doubles back.
        pc.Area.Locals.Ints[ForkTrails.GroundLocal] = 15;
        pc.Position += new Vector3(0, 70, 0);
        var c = Goblin(w, pc, 1);
        t.Mark(c);
        Walk(t, c, new Vector3(0, 3, 0), 6);
        Walk(t, c, new Vector3(0, -3, 0), 4);
        Walk(t, c, new Vector3(30, 0, 0), 1);
        Assert.True(t.Resolve(pc, skill));
        Assert.Equal(c.Id, t.FollowedBy(pc)!.Lead);
        pc.Area.Locals.Ints[ForkTrails.GroundLocal] = 300;
        foreach (var print in t.Prints(pc.Area).Where(p => p.Creature == c.Id).ToList())
        {
            if (t.FollowedBy(pc) == null) break;
            var before = pc.Position;
            pc.Position = print.At;
            t.Moved(pc, before);
        }
        Assert.Null(t.FollowedBy(pc));
    }

    [DataFact]
    public void AMileOfTrailIsKept()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, t) = Start(f);
        var goblin = Goblin(w, pc);
        Walk(t, goblin, new Vector3(0, 3, 0), 560);                  // more than 1609 m
        Assert.True(t.Prints(pc.Area!).Count(p => p.Creature == goblin.Id) >= 560);
        w.Clock.AddHours(24 * 30);
        for (int i = 0; i < 30; i++) w.Step(.1f);
        Assert.True(t.Prints(pc.Area!).Count(p => p.Creature == goblin.Id) >= 560);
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

    [DataFact]
    public void AFeatMarkedForkTrackCountsAsTrack()
    {
        // Request 416 item 4: the wolf totem barbarian's Track (a feat of its own) is the Track feat.
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, t) = Start(f);
        const int Marked = 1;
        pc.Classes.RemoveAll(x => x.Class == ForkTrails.RangerClass);
        pc.Feats.Remove(ForkTrails.FeatTrack);
        pc.Feats.Add(Marked);
        Assert.False(t.HasTrack(pc));
        var lines = Encoding.Latin1.GetString(w.Resources.Read("feat", ResType.TwoDA)!).Replace("\r", "").Split('\n').ToList();
        int header = -1;
        for (int i = 1; i < lines.Count; i++)
        {
            if (lines[i].Trim().Length == 0 || lines[i].StartsWith("DEFAULT", StringComparison.OrdinalIgnoreCase)) continue;
            if (header < 0) { header = i; lines[i] = lines[i].TrimEnd() + " " + ForkTrails.TrackColumn; continue; }
            int row = int.Parse(lines[i].TrimStart().Split([' ', '\t'], 2)[0]);
            lines[i] = lines[i].TrimEnd() + (row == Marked ? " 1" : " ****");
        }
        var s = new MemorySource("track feat");
        s.Set(ResKey.Of("feat", ResType.TwoDA), Encoding.Latin1.GetBytes(string.Join("\r\n", lines)));
        w.Resources.AddFirst(s);
        w.Resources.ClearCaches();
        Assert.Equal([Marked], ForkTrails.TrackFeats(w));
        Assert.True(t.HasTrack(pc));
    }
}
