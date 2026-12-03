using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Players;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Skills;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>The ranger's favoured enemies by the book (Player's Handbook p.46): each with its own bonus, raised by choice.</summary>
public class ForkFavoredEnemyTests
{
    const int Ranger = 7, Goblinoid = 12, Orc = 14, Undead = 24;
    static int Feat(int race) => CombatK.FavoredEnemies.First(x => x.Race == race).Feat;

    static (World W, Creature Pc) Start(ModuleTransitionTests.Fixture f, int level)
    {
        var (session, _) = f.Join("Ranger");
        var pc = session.Creature!;
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = Ranger, Level = level });
        return (f.Server.World, pc);
    }

    static Creature Foe(World w, int race)
    {
        var c = w.Creatures.FromBlueprint("nw_goblina")!;
        c.Race = (ushort)race;
        return c;
    }

    static int Skill(World w, string label) => w.Resources.TwoDA("skills").Find("Label", label);

    static void Click(World w, Creature pc, string element)
    {
        var nui = w.System<NuiService>();
        nui.HandleEvent(pc, nui.Find(pc, ForkFavoredEnemy.WindowId)!.Token, "click", $"{element}_{pc.Id}", -1, null);
    }

    static void Use(World w, string table, string text)
    {
        var source = new MemorySource("fork favored");
        source.Set(ResKey.Of(table, ResType.TwoDA), Encoding.ASCII.GetBytes(text.Replace("|", "\r\n")));
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();                                       // entering already looked for the table
    }

    [DataFact]
    public void EveryFifthLevelRaisesTheChosenOne()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc) = Start(f, 10);
        pc.Feats.Add(Feat(Goblinoid)); pc.Feats.Add(Feat(Undead)); pc.Feats.Add(Feat(Orc));
        var goblin = Foe(w, Goblinoid); var undead = Foe(w, Undead);
        Assert.Equal(2, ForkFavoredEnemy.Bonus(w, pc, goblin));              // nothing placed yet
        Assert.Equal(2, ForkFavoredEnemy.Open(w, pc));
        ForkFavoredEnemy.Offer(w, pc);
        Click(w, pc, $"setfeat{Feat(Goblinoid)}");
        Click(w, pc, $"feat{Feat(Goblinoid)}");                         // asks first
        Assert.Equal(1, ForkFavoredEnemy.Open(w, pc));
        Click(w, pc, "back");
        Click(w, pc, $"setfeat{Feat(Undead)}");
        Assert.Equal(4, ForkFavoredEnemy.Bonus(w, pc, goblin));
        Assert.Equal(4, ForkFavoredEnemy.Bonus(w, pc, undead));
        Assert.Equal(2, ForkFavoredEnemy.Bonus(w, pc, Foe(w, Orc)));
        Assert.Equal(0, ForkFavoredEnemy.Bonus(w, pc, Foe(w, 8)));
        Assert.Null(w.System<NuiService>().Find(pc, ForkFavoredEnemy.WindowId));
        // Level 10 lost: its rise is gone; taken again, it is chosen again.
        pc.Classes[0].Level = 9;
        Assert.Equal(2, ForkFavoredEnemy.Bonus(w, pc, undead));
        pc.Classes[0].Level = 10;
        ForkFavoredEnemy.LevelTaken(w, pc, Ranger);
        Assert.Equal(1, ForkFavoredEnemy.Open(w, pc));
        Click(w, pc, $"setfeat{Feat(Goblinoid)}");
        Assert.Equal(6, ForkFavoredEnemy.Bonus(w, pc, goblin));
        Assert.Equal(2, ForkFavoredEnemy.Bonus(w, pc, undead));
    }

    [DataFact]
    public void TheWindowTakesOnlyWhatIsOffered()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc) = Start(f, 5);
        ForkFavoredEnemy.Offer(w, pc);
        Assert.Null(w.System<NuiService>().Find(pc, ForkFavoredEnemy.WindowId));   // no favoured enemy at all
        pc.Feats.Add(Feat(Goblinoid));
        ForkFavoredEnemy.Offer(w, pc);
        Click(w, pc, $"setfeat{Feat(Undead)}");
        Click(w, pc, "setkind2");
        Assert.Equal(1, ForkFavoredEnemy.Open(w, pc));
        Assert.False(pc.Locals.Ints.ContainsKey(ForkFavoredEnemy.KindLocal));
        Click(w, pc, $"setfeat{Feat(Goblinoid)}");
        ForkFavoredEnemy.Clicked(w, pc, "click", $"setfeat{Feat(Goblinoid)}_{pc.Id}");
        Assert.Equal(4, ForkFavoredEnemy.Amount(w, pc, Feat(Goblinoid)));
    }

    [DataFact]
    public void ItHelpsTheFiveSkillsAndDamageAndClassicKeepsTheGamesOwn()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc) = Start(f, 5);
        pc.Feats.Add(Feat(Goblinoid));
        var goblin = Foe(w, Goblinoid);
        pc.Locals.Strings[ForkFavoredEnemy.StepsLocal] = $"{Feat(Goblinoid)}";
        Assert.Equal(4, ForkClassRules.FoeSkillBonus(w, pc, goblin, Skill(w, "Spot")));
        Assert.Equal(4, ForkClassRules.FoeSkillBonus(w, pc, goblin, Skill(w, "Listen")));
        Assert.Equal(0, ForkClassRules.FoeSkillBonus(w, pc, goblin, Skill(w, "Hide")));
        Assert.Equal(0, ForkClassRules.FoeSkillBonus(w, pc, pc, Skill(w, "Spot")));
        var rules = (CreatureCombatRules)w.System<CombatSystem>().Rules;
        Assert.True(rules.FavoredEnemy(pc, goblin));
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.Equal(0, ForkClassRules.FoeSkillBonus(w, pc, goblin, Skill(w, "Spot")));
        Assert.Equal(0, ForkFavoredEnemy.Open(w, pc));
        Assert.True(rules.FavoredEnemy(pc, goblin));
    }

    [DataFact]
    public void OutsidersAreChosenBySubtype()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc) = Start(f, 1);
        pc.Feats.Add(ForkFavoredEnemy.FeatOutsider);
        var devil = Foe(w, 20); devil.GoodEvil = 0; devil.LawfulChaotic = 100;
        var angel = Foe(w, 20); angel.GoodEvil = 100; angel.LawfulChaotic = 50;
        Assert.Equal(0, ForkFavoredEnemy.Bonus(w, pc, devil));
        ForkFavoredEnemy.Offer(w, pc);
        Click(w, pc, $"setkind{(int)FoeKind.Evil}");
        Assert.Equal(2, ForkFavoredEnemy.Bonus(w, pc, devil));
        Assert.Equal(0, ForkFavoredEnemy.Bonus(w, pc, angel));
        Assert.Equal(FoeKind.Evil | FoeKind.Lawful, ForkFavoredEnemy.KindsOf(w, devil));
        // An NPC is asked nothing: all outsiders, and its rises go to its first favoured enemy.
        var npc = Foe(w, 6);
        npc.Classes.Clear(); npc.Classes.Add(new CreatureClass { Class = Ranger, Level = 15 });
        npc.Feats.Add(ForkFavoredEnemy.FeatOutsider); npc.Feats.Add(Feat(Undead));
        Assert.Equal(8, ForkFavoredEnemy.Bonus(w, npc, angel));
        Assert.Equal(2, ForkFavoredEnemy.Bonus(w, npc, Foe(w, Undead)));
    }

    [DataFact]
    public void TheTableAddsSubtypesAndTheBestOfThoseThatFitCounts()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc) = Start(f, 5);
        Use(w, "fork_favored_enemy", "2DA V2.0||   Feat Race Kind|0 27080 20 Fire|1 27081 20 Evil|2 27082 -1 Gnoll|");
        // The plain outsider gives way to the subtypes; classic rules keep it and hide the table's feats instead.
        Assert.True(ForkFavoredEnemy.Hidden(w, 281)); Assert.False(ForkFavoredEnemy.Hidden(w, 27080));
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.False(ForkFavoredEnemy.Hidden(w, 281)); Assert.True(ForkFavoredEnemy.Hidden(w, 27080)); Assert.False(ForkFavoredEnemy.Hidden(w, 261));
        w.Module.Locals.Ints.Remove("OW_RULES_CLASSIC");
        pc.Feats.Add(27080); pc.Feats.Add(27081);
        pc.Locals.Strings[ForkFavoredEnemy.StepsLocal] = "27081";
        var devil = Foe(w, 20); devil.GoodEvil = 0;
        Assert.Equal(4, ForkFavoredEnemy.Bonus(w, pc, devil));                // not 6
        Assert.Equal(2, ForkFavoredEnemy.Bonus(w, pc, 20, FoeKind.Fire | FoeKind.Lawful));
        Assert.Equal(0, ForkFavoredEnemy.Bonus(w, pc, 20, FoeKind.Good));
        // Gnolls have a feat of their own, so they are no monstrous humanoids.
        pc.Feats.Add(Feat(13));
        Assert.Equal(0, ForkFavoredEnemy.Bonus(w, pc, 13, FoeKind.Gnoll));
        pc.Feats.Add(27082);
        Assert.Equal(2, ForkFavoredEnemy.Bonus(w, pc, 13, FoeKind.Gnoll));
        Assert.Equal(2, ForkFavoredEnemy.Bonus(w, pc, 13, FoeKind.None));
        // Half-orcs are orcs, half-elves elves.
        pc.Feats.Add(Feat(Orc)); pc.Feats.Add(Feat(1));
        Assert.Equal(2, ForkFavoredEnemy.Bonus(w, pc, 5, FoeKind.None));
        Assert.Equal(2, ForkFavoredEnemy.Bonus(w, pc, 4, FoeKind.None));
    }

    [DataFact]
    public void TracksRememberTheSubtype()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc) = Start(f, 1);
        Use(w, "fork_favored_enemy", "2DA V2.0||   Feat Race Kind|0 27081 20 Evil|");
        w.Clock.Set(12, 0, 0, 0);
        var devil = Foe(w, 20); devil.GoodEvil = 0;
        w.AddToArea(devil, pc.Area!, pc.Position, 0);
        var t = w.System<ForkTrails>();
        var print = t.Mark(devil)!;
        devil.GoodEvil = 100;                                            // it was evil when it passed
        Assert.Equal(FoeKind.Evil, print.Kinds);
        int skill = w.System<SkillSystem>().Added(SkillSystem.SkillSurvival);
        if (skill < 0) return;                                           // the original's own skills have no Survival
        int plain = t.TrailBonus(pc, skill, print);
        pc.Feats.Add(27081);
        Assert.Equal(plain + 2, t.TrailBonus(pc, skill, print));
    }
}
