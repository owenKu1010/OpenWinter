using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Skills;
using OpenWinter.Game.WorldObjects;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>接口 105: the 3.5 wild empathy check and talking with animals and plants (ForkNature).</summary>
[Collection("ForkNature")]
public class ForkNatureTests
{
    const int Druid = 3, Wizard = 10;

    static (World W, Creature User, Creature Animal) Make(int userClass = Druid)
    {
        var w = new World(ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm")));
        w.Register(w.Module);
        w.EnableScripts();
        var area = new OpenWinter.Game.Areas.AreaLoader(w).Load("m0q1b");
        w.Areas.Add(area);
        var user = Add(w, area, 45, 6, userClass);                               // human
        user.Abilities[NwRules.AbilityCha] = 14;
        var animal = Add(w, area, 47, SkillIds.RaceAnimal, -1, "Wolf");
        return (w, user, animal);
    }

    static Creature Add(World w, OpenWinter.Game.Areas.Area area, float x, int race, int cls, string name = "Someone")
    {
        var c = new Creature { RulesInitialised = true, CurrentHitPoints = 10, MaxHitPoints = 10, Race = (ushort)race, Name = new LocString(name) };
        for (int i = 0; i < 6; i++) c.Abilities[i] = 10;
        if (cls >= 0) c.Classes.Add(new CreatureClass { Class = cls, Level = 5 });
        w.AddToArea(c, area, new(x, 15, 0), 0, exact: true, enterEvent: false);
        return c;
    }

    static void Table(World w, string name, string text)
    {
        var source = new MemorySource(name);
        source.Set(ResKey.Of(name, ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n" + text.Replace("\n", "\r\n")));
        w.Resources.AddFirst(source); w.Resources.ClearCaches();
    }

    [Fact]
    public void TheAttitudeTableFollowsThePlayersHandbook()
    {
        Assert.Equal(ForkNature.Hostile, ForkNature.NewAttitude(ForkNature.Hostile, 19));
        Assert.Equal(ForkNature.Unfriendly, ForkNature.NewAttitude(ForkNature.Hostile, 20));
        Assert.Equal(ForkNature.Indifferent, ForkNature.NewAttitude(ForkNature.Unfriendly, 15));
        Assert.Equal(ForkNature.Hostile, ForkNature.NewAttitude(ForkNature.Unfriendly, 4));
        Assert.Equal(ForkNature.Friendly, ForkNature.NewAttitude(ForkNature.Indifferent, 15));
        Assert.Equal(ForkNature.Unfriendly, ForkNature.NewAttitude(ForkNature.Indifferent, 0));
        Assert.Equal(ForkNature.Helpful, ForkNature.NewAttitude(ForkNature.Friendly, 20));
    }

    [DataFact]
    public void WildEmpathyRollsLevelAndCharismaOncePerDay()
    {
        var (w, druid, wolf) = Make();
        try
        {
            ForkNature.Dice = () => 10;
            wolf.Locals.Ints[ForkNature.AttitudeLocal] = ForkNature.Unfriendly;
            var r = ForkNature.WildEmpathy(w, druid, wolf, rushed: false);           // 10 + 5 + 2 = 17
            Assert.Equal((1, 17, ForkNature.Unfriendly, ForkNature.Indifferent), (r.Code, r.Total, r.From, r.To));
            Assert.Equal(ForkNature.Indifferent, wolf.Locals.Ints[ForkNature.AttitudeLocal]);
            Assert.Equal(-1, ForkNature.WildEmpathy(w, druid, wolf, false).Code);    // once a day

            var bear = Add(w, druid.Area!, 48, SkillIds.RaceAnimal, -1, "Bear");
            bear.Locals.Ints[ForkNature.AttitudeLocal] = ForkNature.Unfriendly;
            Assert.Equal(ForkNature.Unfriendly, ForkNature.WildEmpathy(w, druid, bear, rushed: true).To);   // 7

            var beast = Add(w, druid.Area!, 49, SkillIds.RaceMagicalBeast, -1, "Owlbear");
            beast.Abilities[NwRules.AbilityInt] = 2;
            beast.Locals.Ints[ForkNature.AttitudeLocal] = ForkNature.Unfriendly;
            Assert.Equal(13, ForkNature.WildEmpathy(w, druid, beast, false).Total); // -4
            var smart = Add(w, druid.Area!, 50, SkillIds.RaceMagicalBeast, -1, "Sphinx");
            smart.Abilities[NwRules.AbilityInt] = 3;
            Assert.Equal(0, ForkNature.WildEmpathy(w, druid, smart, false).Code);
            var person = Add(w, druid.Area!, 51, 6, -1);
            Assert.Equal(0, ForkNature.WildEmpathy(w, druid, person, false).Code);

            // The skill takes the 3.5 check for a druid.
            var boar = Add(w, druid.Area!, 52, SkillIds.RaceAnimal, -1, "Boar");
            boar.Locals.Ints[ForkNature.AttitudeLocal] = ForkNature.Unfriendly;
            Assert.True(w.System<SkillSystem>().AnimalEmpathy(druid, boar));
            Assert.Equal(ForkNature.Indifferent, boar.Locals.Ints[ForkNature.AttitudeLocal]);

            // Classic rules: not this check.
            w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
            var fox = Add(w, druid.Area!, 53, SkillIds.RaceAnimal, -1, "Fox");
            Assert.Equal(0, ForkNature.WildEmpathy(w, druid, fox, false).Code);
        }
        finally { ForkNature.Dice = null; }
    }

    [DataFact]
    public void AnAnimalTellsWhatPassedThroughTheAreaFromTheWorldsTraces()
    {
        var (w, speaker, wolf) = Make();
        var area = speaker.Area!;
        wolf.Locals.Ints[ForkNature.AttitudeLocal] = ForkNature.Indifferent;
        speaker.Locals.Ints[ForkNature.TalkAnimalsLocal] = 1;
        Assert.Equal("最近没有谁经过这里。", ForkNature.Answer(w, speaker, wolf, ForkNature.TopicPassed));
        var goblin = Add(w, area, 50, 6, -1, "Goblin");
        ForkTraces.Moved(w, goblin, area, true);
        ForkTraces.Moved(w, speaker, area, true);                                             // the speaker's own coming is not news
        w.Clock.AddHours(3);
        string answer = ForkNature.Answer(w, speaker, wolf, ForkNature.TopicPassed);
        Assert.Equal("最近经过这里的：Goblin（约 3 小时前来到）。", answer);
        area.Locals.Strings["OW_TALK_5"] = "一队商人。";
        Assert.Equal("一队商人。", ForkNature.Answer(w, speaker, wolf, ForkNature.TopicPassed));   // the module may still answer for itself
    }

    [DataFact]
    public void AnotherClassGetsWildEmpathyFromTheTable()
    {
        var (w, wizard, wolf) = Make(Wizard);
        try
        {
            ForkNature.Dice = () => 10;
            wolf.Locals.Ints[ForkNature.AttitudeLocal] = ForkNature.Unfriendly;
            Assert.Equal(0, ForkNature.WildEmpathy(w, wizard, wolf, false).Code);
            Table(w, "fork_wildempathy", "   Feat Class Bonus\n0  ****  10  2");
            Assert.Equal((5, 2), ForkNature.Empathy(w, wizard));
            Assert.Equal(19, ForkNature.WildEmpathy(w, wizard, wolf, false).Total);
        }
        finally { ForkNature.Dice = null; }
    }

    [DataFact]
    public void SpeakingWithAnimalsAndPlantsAnswersFromTheWorld()
    {
        var (w, speaker, wolf) = Make();
        var area = speaker.Area!;
        wolf.Locals.Ints[ForkNature.AttitudeLocal] = ForkNature.Indifferent;
        Assert.Equal("", ForkNature.Answer(w, speaker, wolf, ForkNature.TopicCreatures));   // can't talk yet
        speaker.Locals.Ints[ForkNature.TalkAnimalsLocal] = 1;
        Add(w, area, 47, 6, -1, "Goblin"); Add(w, area, 47.5f, 6, -1, "Goblin");
        string near = ForkNature.Answer(w, speaker, wolf, ForkNature.TopicCreatures);
        Assert.StartsWith("附近有：", near);
        Assert.Contains("Goblin×2", near);
        Assert.DoesNotContain("Someone", near);                                               // not the speaker

        var chest = new Placeable { Name = new LocString("Chest") };
        w.AddToArea(chest, area, new(40, 22, 0), 0, exact: true, enterEvent: false);
        Assert.DoesNotContain("西北边", ForkNature.Answer(w, speaker, wolf, ForkNature.TopicTraps));
        ((ITrappable)chest).IsTrapped = true;
        Assert.Contains("西北边", ForkNature.Answer(w, speaker, wolf, ForkNature.TopicTraps));

        Assert.Equal("它不知道哪里有水。", ForkNature.Answer(w, speaker, wolf, ForkNature.TopicWater));
        area.Locals.Ints["OW_DRY"] = 1;
        Assert.Equal("这一带没有水。", ForkNature.Answer(w, speaker, wolf, ForkNature.TopicWater));
        wolf.Locals.Strings["OW_TALK_3"] = "溪水在山后。";
        Assert.Equal("溪水在山后。", ForkNature.Answer(w, speaker, wolf, ForkNature.TopicWater));

        wolf.Locals.Ints[ForkNature.AttitudeLocal] = ForkNature.Unfriendly;
        Assert.Equal("它不理你。", ForkNature.Answer(w, speaker, wolf, ForkNature.TopicWater));

        // A tree: needs speak with plants.
        var tree = new Placeable { Name = new LocString("Oak") };
        tree.Locals.Ints[ForkNature.PlantLocal] = 1;
        w.AddToArea(tree, area, new(44, 15, 0), 0, exact: true, enterEvent: false);
        Assert.False(ForkNature.CanTalk(w, speaker, tree));
        Table(w, "fork_naturetalk", "   Feat Kind\n0  " + NwRules.FeatAlertness + "  2");
        speaker.Feats.Add(NwRules.FeatAlertness);
        Assert.True(ForkNature.CanTalk(w, speaker, tree));
        Assert.Contains("Wolf", ForkNature.Answer(w, speaker, tree, ForkNature.TopicCreatures));
    }

    [DataFact]
    public void AnotherAbilityCanTakeTheChoiceOfCharismaInWildEmpathy()
    {
        var (w, wizard, wolf) = Make(Wizard);
        try
        {
            ForkNature.Dice = () => 10;
            wizard.Abilities[NwRules.AbilityStr] = 18;                                 // +4 against Charisma's +2
            wolf.Locals.Ints[ForkNature.AttitudeLocal] = ForkNature.Unfriendly;
            Table(w, "fork_wildempathy", "   Feat Class Bonus Ability\n0  ****  10  0 ****");
            Assert.Equal(NwRules.AbilityCha, ForkNature.Ability(w, wizard));
            Assert.Equal(17, ForkNature.WildEmpathy(w, wizard, wolf, false).Total);        // 10 + 5 + Charisma 2
            wolf.Locals.Ints.Remove(ForkNature.TriedLocal + wizard.Id);
            Table(w, "fork_wildempathy", "   Feat Class Bonus Ability\n0  ****  10  0 0");
            Assert.Equal(NwRules.AbilityStr, ForkNature.Ability(w, wizard));
            Assert.Equal(19, ForkNature.WildEmpathy(w, wizard, wolf, false).Total);        // 10 + 5 + Strength 4
        }
        finally { ForkNature.Dice = null; }
    }
}
