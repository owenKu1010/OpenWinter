using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Players;
using OpenWinter.Game.Skills;
using OpenWinter.Game.WorldObjects;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Survival used on purpose (PH p.83): a window to track, predict the weather or find north.</summary>
public class ForkSurvivalTests
{
    static (World W, Creature Pc, int Skill) Start(ModuleTransitionTests.Fixture f, int roll)
    {
        var (session, _) = f.Join("Ranger");
        var w = f.Server.World;
        var skills = w.System<SkillSystem>();
        skills.Dice = _ => roll;
        var pc = session.Creature!;
        int skill = skills.Added(SkillSystem.SkillSurvival);
        if (skill < 0) skill = WithSurvival(w);
        if (pc.Skills.Length <= skill) Array.Resize(ref pc.Skills, skill + 1);
        return (w, pc, skill);
    }

    /// <summary>The test data predates the added skills: a Survival row (Wisdom, untrained) past the original's, like the fork data.</summary>
    static int WithSurvival(World w)
    {
        var t = w.Resources.TwoDA("skills");
        int model = t.Find("Label", "Listen");
        string Cell(int row, string col)
        {
            string v = t.Get(row, col);
            return v.Length == 0 ? "****" : v.Contains(' ') ? $"\"{v}\"" : v;
        }
        var text = new StringBuilder("2DA V2.0\r\n\r\n   " + string.Join(" ", t.Columns) + "\r\n");
        int row = 0;
        void Add(Func<string, string> cell) => text.Append(row++ + " " + string.Join(" ", t.Columns.Select(cell)) + "\r\n");
        for (int i = 0; i < t.RowCount; i++) { int r = i; Add(col => Cell(r, col)); }
        while (row < 39) Add(col => col == "Label" ? $"Unused{row}" : Cell(model, col));
        int survival = row;
        Add(col => col == "Label" ? SkillSystem.SkillSurvival : Cell(model, col));
        var source = new MemorySource("fork survival row");
        source.Set(ResKey.Of("skills", ResType.TwoDA), Encoding.ASCII.GetBytes(text.ToString()));
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        return survival;
    }

    [DataFact]
    public void UsingItAsksWhatFor()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, skill) = Start(f, 10);
        var sk = w.System<SkillSystem>();
        Assert.Contains(sk.AddedActiveSkills(), s => s.Skill == skill);
        Assert.True(sk.CanUse(pc, skill));
        Assert.True(ForkSurvival.Offer(w, pc, skill));
        Assert.True(sk.UseAdded(pc, skill, pc));
        Assert.NotNull(w.System<NuiService>().Find(pc, ForkSurvival.WindowId));
    }

    [DataFact]
    public void AForecastDecidesTheComingWeatherOneMoreDayForEachFiveOver()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, skill) = Start(f, 20);
        pc.Area!.Are.SetInt("Flags", 0);                                   // outdoors
        pc.Skills[skill] = 0;
        int bonus = w.System<SkillSystem>().Check(pc, skill, 0, feedback: false).Bonus;
        int expected = 1 + (20 + bonus - ForkSurvival.Dc) / ForkSurvival.Step;
        Assert.True(20 + bonus >= ForkSurvival.Dc);
        var env = AreaSettings.Of(w, pc.Area);
        env.ChanceRain = 50;
        Assert.Equal(expected, ForkSurvival.Forecast(w, pc, skill));
        var planned = env.Forecast.ToList();
        Assert.NotEmpty(planned);
        WeatherSystem.Roll(env);
        Assert.Equal(planned[0], env.RolledWeather);                      // the weather comes as foretold
        Assert.Equal(0, ForkSurvival.Forecast(w, pc, skill));             // once a day
    }

    [DataFact]
    public void FiveRanksFindNorthWithoutAChecks()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, skill) = Start(f, 1);
        pc.Skills[skill] = 5;
        pc.Facing = MathF.PI / 2;                                           // facing north
        Assert.Equal("正前方", ForkSurvival.North(w, pc, skill));
        pc.Facing = 0;                                                      // facing east
        Assert.Equal("左方", ForkSurvival.North(w, pc, skill));
        pc.Skills[skill] = 0;
        Assert.Null(ForkSurvival.North(w, pc, skill));                      // a 1 misses DC 15
    }
}
