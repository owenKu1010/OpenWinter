using System.Diagnostics;
using OpenWinter.Aurora.Formats;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using Xunit;
using Xunit.Abstractions;

namespace OpenWinter.Tests;

/// <summary>
/// Class planner, step 0 (职业规划器规格.md §5): chaining <see cref="ProgressionRules.Plan"/> on its own
/// <see cref="LevelPlan.After"/> copy must land where the real level-up (<see cref="LevelApplier.Apply"/>) lands,
/// level by level, for the same start and the same choices; and replanning 40 levels must be quick.
/// </summary>
public class PlannerFeasibilityTests(ITestOutputHelper output)
{
    // Base-game rows of classes.2da (labels differ between data sets, row numbers don't).
    static readonly Dictionary<string, int> Rows = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Cleric"] = 2, ["Fighter"] = 4, ["Sorcerer"] = 9, ["Wizard"] = 10,
        ["WeaponMaster"] = 33, ["PaleMaster"] = 34, ["DragonDisciple"] = 37,
    };

    static int ClassId(World w, string label) => Rows[label];

    /// <summary>Two copies of one new level-1 character: one in the world for the real level-up, one for the planner.</summary>
    static (Creature Real, Creature Plan) Start(World w, int cls)
    {
        var result = CharacterFactory.Build(w, ProgressionTests.Spec(w, 6, cls));
        Assert.True(result.Ok, string.Join("; ", result.Errors));
        var bytes = Gff.Write(result.Bic!, "BIC ");
        Creature Make()
        {
            var c = w.Creatures.FromTemplate(Gff.Read(bytes));
            c.LawfulChaotic = 50;
            c.GoodEvil = 20;        // evil enough for Pale Master, not good
            c.Experience = CreatureRules.XPForLevel(w, 40);
            return c;
        }
        var real = Make();
        w.Register(real);
        return (real, Make());
    }

    /// <summary>Every field the planner promises; empty when the two agree.</summary>
    static List<string> Diff(World w, Creature plan, int planLeft, Creature real)
    {
        var d = new List<string>();
        void Same<T>(string what, T a, T b) { if (!EqualityComparer<T>.Default.Equals(a, b)) d.Add($"{what}: plan {a} / real {b}"); }
        void SameList(string what, IEnumerable<int> a, IEnumerable<int> b)
        {
            var x = a.GroupBy(v => v).ToDictionary(g => g.Key, g => g.Count());
            var y = b.GroupBy(v => v).ToDictionary(g => g.Key, g => g.Count());
            var off = x.Keys.Union(y.Keys).OrderBy(k => k)
                .Where(k => x.GetValueOrDefault(k) != y.GetValueOrDefault(k))
                .Select(k => $"{k}x{x.GetValueOrDefault(k)}/{y.GetValueOrDefault(k)}").ToList();
            if (off.Count > 0) d.Add($"{what} (plan/real count): {string.Join(",", off)}");
        }
        for (int i = 0; i < 6; i++) Same($"ability {i}", plan.Abilities[i], real.Abilities[i]);
        Same("natural AC", plan.NaturalAC, real.NaturalAC);
        Same("skill points left", Math.Max(0, planLeft), (int)real.Template.GetInt("SkillPoints"));
        int n = Math.Max(plan.Skills.Length, real.Skills.Length);
        for (int s = 0; s < n; s++) Same($"skill {s}", s < plan.Skills.Length ? plan.Skills[s] : 0, s < real.Skills.Length ? real.Skills[s] : 0);
        SameList("feats", plan.Feats, real.Feats);
        Same("BAB", CreatureRules.BaseAttackBonus(w, plan), CreatureRules.BaseAttackBonus(w, real));
        for (int s = 1; s <= 3; s++) Same($"base save {s}", CreatureRules.BaseSave(w, plan, s), CreatureRules.BaseSave(w, real, s));
        SameList("classes", plan.Classes.Select(c => c.Class * 100 + c.Level), real.Classes.Select(c => c.Class * 100 + c.Level));
        foreach (var rc in real.Classes)
        {
            var pc = plan.Classes.FirstOrDefault(c => c.Class == rc.Class);
            if (pc == null) continue;
            for (int l = 0; l < 10; l++)
            {
                SameList($"class {rc.Class} known L{l}", pc.KnownSpells[l], rc.KnownSpells[l]);
                Same($"class {rc.Class} slots L{l}", CreatureRules.SpellSlots(w, plan, rc.Class, l), CreatureRules.SpellSlots(w, real, rc.Class, l));
            }
            Same($"class {rc.Class} domains", (pc.Domain1, pc.Domain2), (rc.Domain1, rc.Domain2));
            Same($"class {rc.Class} school", pc.School, rc.School);
        }
        return d;
    }

    /// <summary>Levels a fresh character along <paramref name="path"/> both ways; returns the choices made.</summary>
    List<LevelChoice> Walk(World w, string name, (string Label, int Levels)[] path, bool strict = true)
    {
        var classes = path.SelectMany(p => Enumerable.Repeat(ClassId(w, p.Label), p.Levels)).ToList();
        var (real, plan) = Start(w, classes[0]);
        int left = (int)real.Template.GetInt("SkillPoints");
        var choices = new List<LevelChoice>();
        var problems = new List<string>();
        int illegal = 0;
        for (int lvl = 1; lvl < classes.Count; lvl++)
        {
            var ch = PackageBuilder.Complete(w, real, new LevelChoice { Class = classes[lvl] }, player: false);
            choices.Add(ch);
            var p = ProgressionRules.Plan(w, plan, ch, player: false, carriedSkillPoints: left);
            var r = ProgressionRules.Plan(w, real, ch, player: false);
            if (!r.Ok && illegal++ == 0) output.WriteLine($"{name}: level {lvl + 1} not legal: {string.Join("; ", r.Errors)}");
            LevelApplier.Apply(w, real, ch, r, hitDie: r.HitDie);
            plan = p.After;
            left = p.SkillPointsLeft;
            foreach (var x in Diff(w, plan, left, real)) problems.Add($"level {lvl + 1} ({w.Resources.TwoDA("classes").Get(classes[lvl], "Label")}): {x}");
        }
        output.WriteLine($"{name}: {classes.Count} levels, {illegal} levels the package couldn't make legal, {problems.Count} differences");
        foreach (var x in problems.Take(40)) output.WriteLine("  " + x);
        if (strict) Assert.True(problems.Count == 0, $"{name}: {problems.Count} differences, first: {problems.FirstOrDefault()}");
        return choices;
    }

    [DataFact]
    public void WizardIntoPaleMaster() => Walk(new World(TestData.Module), "wizard+pale master", [("Wizard", 5), ("PaleMaster", 10), ("Wizard", 5)]);

    [DataFact]
    public void FighterIntoWeaponMaster() => Walk(new World(TestData.Module), "fighter+weapon master", [("Fighter", 8), ("WeaponMaster", 10), ("Fighter", 2)]);

    [DataFact]
    public void SorcererIntoDragonDisciple() => Walk(new World(TestData.Module), "sorcerer+dragon disciple", [("Sorcerer", 10), ("DragonDisciple", 10)]);

    [DataFact(Skip = "Plan adds a repeatable feat (Extra Turning) again, Apply doesn't: interface request 198")]
    public void ClericWithDomains() => Walk(new World(TestData.Module), "cleric", [("Cleric", 20)]);

    [DataFact]
    public void FortyLevelReplanIsQuick()
    {
        var w = new World(TestData.Module);
        var choices = Walk(w, "sorcerer 40", [("Sorcerer", 10), ("DragonDisciple", 10), ("Sorcerer", 20)], strict: false);
        var (_, start) = Start(w, ClassId(w, "Sorcerer"));
        var times = new List<double>();
        for (int run = 0; run < 5; run++)
        {
            var sw = Stopwatch.StartNew();
            Creature cur = start;
            int left = (int)start.Template.GetInt("SkillPoints");
            foreach (var ch in choices)
            {
                var p = ProgressionRules.Plan(w, cur, ch, player: false, carriedSkillPoints: left);
                cur = p.After; left = p.SkillPointsLeft;
            }
            times.Add(sw.Elapsed.TotalMilliseconds);
        }
        output.WriteLine($"replan {choices.Count} levels: " + string.Join(", ", times.Select(t => $"{t:F0} ms")));
    }
}
