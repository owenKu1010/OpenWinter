using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Client.Gameplay;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Progression;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// fork_pick.2da (request 271): a class with several kinds of picks, each with its own number and list, beside its
/// bonus feats. A made-up schedule on the fighter: one "Quarry" pick at 2nd level and every five levels from there.
/// </summary>
public class ForkPickGroupsTests
{
    const int Human = 6, Fighter = 4, Dodge = 10, EnemyDwarf = 261, EnemyElf = 262;

    static (World, Creature) Make(bool classic = false)
    {
        var rm = ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm"));
        var src = new MemorySource("pick groups");
        void Set(string name, string text) => src.Set(ResKey.Of(name, ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n" + text));
        Set(ForkPickGroups.Table, $"    Class Group Name Start Every Amount Cap FeatsTable\n0   {Fighter} Quarry **** 2 5 1 **** t_quarry\n");
        Set("t_quarry", $"    FeatIndex GrantedOnLevel\n0   {EnemyDwarf} -1\n1   {EnemyElf} -1\n2   {Dodge} -1\n");
        rm.AddFirst(src);
        rm.ClearCaches();
        var w = new World(rm);
        if (classic) w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        var result = CharacterFactory.Build(w, ProgressionTests.Spec(w, Human, Fighter));
        Assert.True(result.Ok, string.Join("; ", result.Errors));
        var c = w.Creatures.FromTemplate(Gff.Read(Gff.Write(result.Bic!, "BIC ")));
        w.Register(c);
        c.Experience = CreatureRules.XPForLevel(w, 10);
        return (w, c);
    }

    static LevelPlan Plan(World w, Creature c, params int[] feats) =>
        ProgressionRules.Plan(w, c, new LevelChoice { Class = Fighter, Feats = feats.ToList() }, player: false);

    static IEnumerable<string> FeatErrors(LevelPlan p) => p.Errors.Where(e => e.Code.StartsWith("feats")).Select(e => e.Message);

    [DataFact]
    public void AGroupHasItsOwnPickAndList()
    {
        var (w, c) = Make();
        var p = Plan(w, c);
        var g = Assert.Single(p.PickGroups);
        Assert.Equal(("Quarry", 1), (g.Name, g.Slots));
        Assert.Equal(new[] { Dodge, EnemyDwarf, EnemyElf }, g.Choices.OrderBy(f => f));
        Assert.DoesNotContain(Dodge, p.BonusFeatChoices);               // the group keeps its feats to itself
        Assert.Equal(1, p.BonusFeatSlots);
        Assert.Equal(2, FeatErrors(p).Count());                                // the bonus feat and the group's pick

        int bonus = p.BonusFeatChoices[0];
        Assert.Empty(FeatErrors(Plan(w, c, bonus, EnemyDwarf)));
        Assert.Contains(FeatErrors(Plan(w, c, EnemyDwarf, EnemyElf)), m => m == "Only 1 Quarry pick(s) can be chosen at this level.");
        Assert.Contains(FeatErrors(Plan(w, c, bonus)), m => m == "Choose 1 more Quarry pick(s).");
    }

    [DataFact]
    public void RecommendFillsTheGroupAndTheLevelIsMarked()
    {
        var (w, c) = Make();
        var ch = PackageBuilder.Complete(w, c, new LevelChoice { Class = Fighter }, player: false);
        var plan = ProgressionRules.Plan(w, c, ch, player: false);
        Assert.Empty(FeatErrors(plan));
        Assert.Single(ch.Feats, f => plan.PickGroups[0].Feats.ContainsKey(f));
        LevelApplier.Apply(w, c, ch, plan, hitDie: 8);
        Assert.Equal(1, c.Template.GetList("LvlStatList")[^1].GetInt(ForkPickGroups.MarkField));

        // Third level: the schedule has no pick, and the list's feats can't be taken as the level's feats.
        var third = Plan(w, c, EnemyElf);
        Assert.Equal(0, Assert.Single(third.PickGroups).Slots);
        Assert.Contains(third.Errors, e => e.Code == "feats" && e.Message.Contains("can't be chosen"));
        Assert.DoesNotContain(LegalCharacterCheck.Check(w, ObjectSerializer.CreatureGff(w, c, 0, asCharacter: true)), e => e.Code.StartsWith("feats"));
    }

    [DataFact]
    public void ClassicRulesHaveNoGroups()
    {
        var (w, c) = Make(classic: true);
        var p = Plan(w, c);
        Assert.Empty(p.PickGroups);
        Assert.Contains(Dodge, p.BonusFeatChoices);
    }
}
