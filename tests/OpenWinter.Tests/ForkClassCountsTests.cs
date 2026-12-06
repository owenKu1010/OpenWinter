using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Skills;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// Request 251: the class numbers the engine works out itself (trap sense, the monk's speed, smites a day, Remove
/// Disease a week, blindsense, a feat's uses by fork_extenduses.2da, a class's owed languages) and the
/// fork_classextend.2da rows that carry them past the class table.
/// </summary>
public class ForkClassCountsTests
{
    const int Barbarian = 0, Monk = 5, Paladin = 6, Rogue = 8, Delver = 289, Loremaster = 277;
    const int Smite = 301, Disease = 302, Augury = 700;

    static World Make(bool classic = false, bool table = true)
    {
        var rm = new ResMan(new GamePaths("", ""));
        var src = new MemorySource("class counts");
        void Set(string name, string text) => src.Set(ResKey.Of(name, ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n" + text));
        Set("feat", $"    LABEL FEAT USESPERDAY SUCCESSOR\n{Smite} SmiteEvil 1 1 ****\n{Disease} RemoveDisease 1 1 ****\n{Augury} Augury 1 3 ****\n");
        if (table)
        {
            Set(ForkClassExtend.Table, $"""
    Class Effect Feat Start Every Amount Cap Pick
0   {Barbarian} TRAP_SENSE **** 21 3 1 **** 0
1   {Monk} MONK_SPEED **** 21 3 10 **** 0
2   {Paladin} REMOVE_DISEASE_PER_WEEK **** 21 3 1 **** 0
3   {Paladin} SMITE_PER_DAY **** 25 5 1 **** 0
4   {Rogue} TRAP_SENSE **** 21 3 1 **** 0
5   {Loremaster} BONUS_LANGUAGE **** 4 4 1 **** 1
6   {Delver} AUGURY_PER_DAY **** 12 3 1 **** 0
7   {Delver} BLINDSENSE **** 15 5 10 **** 0
""");
            Set(ForkClassCounts.UsesTable, $"    Feat Class Effect Week\n0   {Augury} {Delver} AUGURY_PER_DAY 0\n");
        }
        SparseRows.Densify(src);
        rm.Add(src);
        var w = new World(rm);
        if (classic) w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        return w;
    }

    static Creature Pc(World w, params (int Class, int Level)[] classes)
    {
        var c = new Creature { Template = new GffStruct() };
        foreach (var (cls, level) in classes) c.Classes.Add(new CreatureClass { Class = cls, Level = level });
        w.Register(c);
        return c;
    }

    [Fact]
    public void TrapSenseGrowsEveryThreeLevelsAndStacks()
    {
        var w = Make();
        Assert.Equal(0, ForkClassCounts.TrapSense(w, Pc(w, (Rogue, 2))));
        Assert.Equal(3, ForkClassCounts.TrapSense(w, Pc(w, (Rogue, 9))));
        Assert.Equal(6, ForkClassCounts.TrapSense(w, Pc(w, (Rogue, 20))));
        Assert.Equal(7, ForkClassCounts.TrapSense(w, Pc(w, (Rogue, 21))));          // the epic row takes over
        Assert.Equal(10, ForkClassCounts.TrapSense(w, Pc(w, (Barbarian, 30))));
        Assert.Equal(3, ForkClassCounts.TrapSense(w, Pc(w, (Barbarian, 6), (Rogue, 3))));
        Assert.Equal(6, ForkClassCounts.TrapSense(Make(table: false), Pc(w, (Rogue, 30))));   // without the table the class table's last number
        Assert.Equal(0, ForkClassCounts.TrapSense(Make(classic: true), Pc(w, (Rogue, 30))));
    }

    [Fact]
    public void MonkSpeedGoesOnPastSixtyFeet()
    {
        var w = Make();
        Assert.Equal(0, ForkClassCounts.MonkSpeed(w, Pc(w, (Monk, 20))));
        Assert.Equal(10, ForkClassCounts.MonkSpeed(w, Pc(w, (Monk, 21))));
        Assert.Equal(40, ForkClassCounts.MonkSpeed(w, Pc(w, (Monk, 30))));
        Assert.Equal(0, ForkClassCounts.MonkSpeed(Make(classic: true), Pc(w, (Monk, 30))));
    }

    static int Max(World w, int feat, params (int Class, int Level)[] classes)
    {
        var c = Pc(w, classes);
        c.Feats.Add(feat);
        return CreatureRules.MaxFeatUses(w, c, feat);
    }

    [Fact]
    public void SmitesADayFollowThePaladinsLevel()
    {
        var w = Make();
        Assert.Equal(1, Max(w, Smite, (Paladin, 1)));
        Assert.Equal(2, Max(w, Smite, (Paladin, 5)));
        Assert.Equal(5, Max(w, Smite, (Paladin, 20)));
        Assert.Equal(5, Max(w, Smite, (Paladin, 24)));
        Assert.Equal(7, Max(w, Smite, (Paladin, 30)));
        Assert.Equal(1, Max(w, Smite, (Rogue, 30)));                      // the feat from elsewhere: as feat.2da says
        Assert.Equal(1, Max(Make(classic: true), Smite, (Paladin, 30)));
    }

    [Fact]
    public void RemoveDiseaseComesBackByTheWeek()
    {
        var w = Make();
        Assert.Equal(1, Max(w, Disease, (Paladin, 6)));
        Assert.Equal(2, Max(w, Disease, (Paladin, 9)));
        Assert.Equal(5, Max(w, Disease, (Paladin, 18)));
        Assert.Equal(7, Max(w, Disease, (Paladin, 24)));

        var c = Pc(w, (Paladin, 9));
        c.Feats.Add(Disease);
        CreatureRules.AdjustFeatUses(w, c, Disease, -1);
        Assert.Equal(1, CreatureRules.RemainingFeatUses(w, c, Disease));
        CreatureRules.RestoreFeatUses(w, c);                              // a night's rest gives none back
        Assert.Equal(1, CreatureRules.RemainingFeatUses(w, c, Disease));
        w.Clock.AddHours(3 * 24);
        CreatureRules.AdjustFeatUses(w, c, Disease, -1);
        Assert.Equal(0, CreatureRules.RemainingFeatUses(w, c, Disease));
        Assert.False(CreatureRules.HasFeat(w, c, Disease));
        w.Clock.AddHours(4 * 24 - 1);
        Assert.Equal(0, CreatureRules.RemainingFeatUses(w, c, Disease));
        w.Clock.AddHours(1);                                              // a week after the first one
        Assert.Equal(2, CreatureRules.RemainingFeatUses(w, c, Disease));

        // classic rules: once a day, back at rest
        var cw = Make(classic: true);
        var d = Pc(cw, (Paladin, 9));
        d.Feats.Add(Disease);
        CreatureRules.AdjustFeatUses(cw, d, Disease, -1);
        Assert.Equal(0, CreatureRules.RemainingFeatUses(cw, d, Disease));
        CreatureRules.RestoreFeatUses(cw, d);
        Assert.Equal(1, CreatureRules.RemainingFeatUses(cw, d, Disease));
    }

    [Fact]
    public void AFeatsUsesGrowByItsClassRow()
    {
        var w = Make();
        Assert.Equal(3, Max(w, Augury, (Delver, 10)));
        Assert.Equal(4, Max(w, Augury, (Delver, 12)));
        Assert.Equal(6, Max(w, Augury, (Delver, 20)));
        Assert.Equal(3, Max(Make(classic: true), Augury, (Delver, 20)));
        Assert.Equal(3, Max(Make(table: false), Augury, (Delver, 20)));
    }

    [Fact]
    public void BlindsenseReachesFurtherWithTheRows()
    {
        var w = Make();
        var c = Pc(w, (Delver, 20));
        Assert.Equal(0, ForkRogueClassRules.Blindsense(w, c));
        c.Effects.Add(new Effect { Tag = ForkRogueClassRules.BlindsenseTag });
        Assert.Equal(50, ForkRogueClassRules.Blindsense(w, c));           // 30 and the rows' 15th and 20th level
        var low = Pc(w, (Delver, 10));
        low.Effects.Add(new Effect { Tag = ForkRogueClassRules.BlindsenseTag });
        Assert.Equal(30, ForkRogueClassRules.Blindsense(w, low));
    }

    [Fact]
    public void AClassOwesItsBonusLanguages()
    {
        var w = Make();
        var c = Pc(w, (Loremaster, 8));
        Assert.Equal(0, ForkClassCounts.LanguagesOwed(w, c));
        ForkClassExtend.Settle(w, c);                                     // 4th and 8th level
        Assert.Equal(2, ForkClassCounts.LanguagesOwed(w, c));
        Assert.Equal(1, ForkClassCounts.LanguagePaid(w, c));
        Assert.Equal(1, ForkClassCounts.LanguagesOwed(w, c));
        Assert.Equal(1, ForkClassCounts.LanguagePaid(w, c));
        Assert.Equal(-1, ForkClassCounts.LanguagePaid(w, c));
        Assert.Equal(0, ForkClassCounts.LanguagesOwed(w, c));
    }

    [DataFact]
    public void TrapSenseAlsoAppliesToASaveAgainstAMarkedNaturalHazardInTabletopRules()
    {
        using var s = new ForkManeuversTests.Scene();
        s.Pc.Classes.Add(new CreatureClass { Class = Rogue, Level = 9 });
        var lava = new Creature { RulesInitialised = true };
        s.W.Register(lava);
        int Reflex(GameObject? versus, int type = NwRules.SaveTypeAll) => CreatureRules.SavingThrow(s.W, s.Pc, NwRules.SaveReflex, type, versus);
        int plain = Reflex(lava);
        lava.Locals.Ints[CreatureRules.TerrainHazardLocal] = 1;
        Assert.Equal(plain + 3, Reflex(lava));                                                    // trap sense +3 against the marked hazard
        Assert.Equal(Reflex(null, NwRules.SaveTypeTrap), Reflex(lava, NwRules.SaveTypeTrap));    // a real trap is not counted twice
        Assert.Equal(plain, Reflex(null));                                                        // no source, no bonus
        Assert.Equal(CreatureRules.SavingThrow(s.W, s.Pc, NwRules.SaveFort, NwRules.SaveTypeAll, lava), CreatureRules.SavingThrow(s.W, s.Pc, NwRules.SaveFort));   // only Reflex
        s.Classic();
        Assert.Equal(plain, Reflex(lava));                                                        // classic rules: nothing
    }

    sealed class FixedDie(int value) : IDice { public int Roll(int sides) => Math.Min(value, sides); }

    [DataFact]
    public void ACombatSaveAgainstANaturalHazardGetsTrapSenseToo()
    {
        using var s = new ForkManeuversTests.Scene();
        s.Pc.Classes.Add(new CreatureClass { Class = Rogue, Level = 9 });          // trap sense +3
        var lava = new Creature { RulesInitialised = true };
        s.W.Register(lava);
        var combat = s.W.System<CombatSystem>();
        int plain = CreatureRules.SavingThrow(s.W, s.Pc, NwRules.SaveReflex, NwRules.SaveTypeAll, lava);
        combat.Dice = new FixedDie(10);
        int dc = 10 + plain + 3;                                                    // a 10 made the save only with the +3
        Assert.Equal(0, combat.SavingThrow(s.Pc, NwRules.SaveReflex, dc, NwRules.SaveTypeAll, lava));   // not marked: no bonus
        lava.Locals.Ints[CreatureRules.TerrainHazardLocal] = 1;
        Assert.Equal(1, combat.SavingThrow(s.Pc, NwRules.SaveReflex, dc, NwRules.SaveTypeAll, lava));   // marked: the +3 counts in the fight too
        Assert.Equal(0, combat.SavingThrow(s.Pc, NwRules.SaveReflex, dc, NwRules.SaveTypeAll, null));   // no source, no bonus
    }
}
