using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 707: Count "HD/4", ReqClass, one spell's save bonus and SR cap, needs with saves, rising after a drain.</summary>
public class ForkRequest707Tests
{
    static (ModuleTransitionTests.Fixture F, World W, Creature C) Setup(string templates, string choice = "", string cond = "")
    {
        var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var source = new MemorySource("r707");
        void Table(string name, string text) => source.Set(ResKey.Of(name, ResType.TwoDA), Encoding.ASCII.GetBytes(("2DA V2.0\n\n" + text).Replace("\n", "\r\n")));
        Table(ForkTemplates.Table, templates);
        if (choice.Length > 0) Table(ForkRaceChoice.Table, choice);
        if (cond.Length > 0) Table(ForkTemplateCond.Table, cond);
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        var c = w.Creatures.FromBlueprint("nw_goblina")!;
        var pc = f.Join("Other").Item1.Creature!;
        w.AddToArea(c, pc.Area!, pc.Position, 0);
        CreatureRules.EnsureInit(w, c);
        return (f, w, c);
    }

    static void Level(Creature c, int cls, int level)
    {
        c.Classes.Clear();
        c.Classes.Add(new CreatureClass { Class = cls, Level = level });
    }

    [DataFact]
    public void APickForEveryFourHitDiceButNeverNone()
    {
        var (f, w, c) = Setup("    Label\n0   shade\n",
            "   Race Template Group Count Min Name Feat Row\n0  **** shade    G     HD/4  1   **** 10   ****\n1  **** shade    G     HD/4  1   **** 11   ****\n2  **** shade    G     HD/4  1   **** 12   ****\n");
        using var _ = f;
        ForkTemplates.ApplyStage(w, c, "shade");
        foreach (var (hd, picks) in new[] { (2, 1), (4, 1), (8, 2) })
        {
            Level(c, 0, hd);
            var g = Assert.Single(ForkTemplatePick.Groups(w, c));
            Assert.Equal((picks, picks), (g.Count, g.Min));
        }
    }

    [DataFact]
    public void ATemplateAsksForClassLevels()
    {
        var (f, w, c) = Setup("    Label  ReqClass\n0   husk   2:1|3:1\n1   dread  ANY:3\n"); using var _ = f;
        Level(c, 4, 2);
        Assert.Equal(ForkTemplates.WrongClass, ForkTemplates.CanTake(w, c, "husk"));
        Assert.Equal(ForkTemplates.WrongClass, ForkTemplates.CanTake(w, c, "dread"));
        Level(c, 3, 3);
        Assert.Equal(ForkTemplates.Done, ForkTemplates.CanTake(w, c, "husk"));
        Assert.Equal(ForkTemplates.Done, ForkTemplates.CanTake(w, c, "dread"));
    }

    [DataFact]
    public void OneSpellsSaveBonusAndACappedResistance()
    {
        var (f, w, c) = Setup("    Label SaveMod    SRVsSpells  SRMax\n0   necro spell:12:2 15+HD:48    20\n"); using var _ = f;
        Level(c, 0, 12);
        ForkTemplates.ApplyStage(w, c, "necro");
        Assert.Equal(2, ForkTemplates.SchoolSaveMod(w, c, 12));
        Assert.Equal(0, ForkTemplates.SchoolSaveMod(w, c, 13));
        Assert.Equal(20, ForkTemplates.SpellResistanceAgainst(w, c, 48));
    }

    [DataFact]
    public void AnUnfedNeedCallsForSavesAndFeedingLiftsWhatTheyCost()
    {
        var (f, w, c) = Setup("    Label\n0   dhamp\n1   umbra\n", "",
            "   Template Cond       Kind Param Period Penalty\n" +
            "0  dhamp    need:blood ****  ****  24     SAVE:fort:99:1:fatigue>SAVE:fort:99:1:exhaust:168\n" +
            "1  umbra    need:food  ****  ****  24     SAVE:will:99:0:Wis=3\n");
        using var _ = f;
        ForkTemplates.ApplyStage(w, c, "dhamp");
        var cond = w.System<ForkTemplateCond>();
        void Days(string need, double days)
        {
            string key = ForkTemplateCond.FedPrefix + need;
            c.Locals.Floats[key] = (float)(w.GameTime - days * 24 * 3600 - 10);
            cond.Sync(c);
        }
        cond.Sync(c);
        // a save of 99 fails but on a natural 20
        for (int i = 0; i < 6 && ForkFatigue.Level(w, c) < 1; i++) Days("BLOOD", 1);
        Assert.Equal(ForkFatigue.Fatigued, ForkFatigue.Level(w, c));
        for (int i = 0; i < 6 && ForkFatigue.Level(w, c) < 2; i++) Days("BLOOD", 7);
        Assert.Equal(ForkFatigue.Exhausted, ForkFatigue.Level(w, c));
        ForkTemplateCond.Fed(w, c, "blood");
        Assert.Equal(ForkFatigue.Fatigued, ForkFatigue.Level(w, c));
        ForkTemplateCond.Fed(w, c, "blood");
        Assert.Equal(0, ForkFatigue.Level(w, c));

        ForkTemplates.ApplyStage(w, c, "umbra");
        c.Abilities[NwRules.AbilityWis] = 16;
        int wis = CreatureRules.AbilityScore(w, c, NwRules.AbilityWis);
        cond.Sync(c);
        for (int i = 0; i < 6 && CreatureRules.AbilityScore(w, c, NwRules.AbilityWis) == wis; i++) Days("FOOD", 1);
        Assert.True(CreatureRules.AbilityScore(w, c, NwRules.AbilityWis) < wis);
        ForkTemplateCond.Fed(w, c, "food");
        Assert.Equal(wis, CreatureRules.AbilityScore(w, c, NwRules.AbilityWis));
    }

    [DataFact]
    public void OnlyThoseOfSpreadTypesRise()
    {
        var (f, w, c) = Setup("    Label Spread        SpreadHit             SpreadDelay SpreadTypes\n0   umbra bp:nw_goblina killed_by_drain:str   0           Dragon\n"); using var _ = f;
        var victim = w.Creatures.FromBlueprint("nw_goblina")!;
        w.AddToArea(victim, c.Area!, c.Position, 0);
        CreatureRules.EnsureInit(w, victim);
        ForkTemplates.ApplyStage(w, c, "umbra");
        var k = EffectConstants.Of(w);
        var drain = new Effect { Type = k["EFFECT_TYPE_ABILITY_DECREASE"], SubType = k.Supernatural, Creator = c.Id };
        drain.Ints[0] = NwRules.AbilityStr; drain.Ints[1] = 100;
        w.System<EffectSystem>().Apply(drain, k.Permanent, victim, 0);
        for (int i = 0; i < 20; i++) f.Server.Tick(0.1f);
        Assert.False(victim.IsDead);
    }

    [DataFact]
    public void ADrainedCreatureDiesAndRises()
    {
        var (f, w, c) = Setup("    Label Spread        SpreadHit             SpreadDelay\n0   umbra bp:nw_goblina killed_by_drain:str   0\n"); using var _ = f;
        var victim = w.Creatures.FromBlueprint("nw_goblina")!;
        w.AddToArea(victim, c.Area!, c.Position, 0);
        CreatureRules.EnsureInit(w, victim);
        ForkTemplates.ApplyStage(w, c, "umbra");
        int before = c.Area!.Objects.OfType<Creature>().Count();
        var k = EffectConstants.Of(w);
        var drain = new Effect { Type = k["EFFECT_TYPE_ABILITY_DECREASE"], SubType = k.Supernatural, Creator = c.Id };
        drain.Ints[0] = NwRules.AbilityStr; drain.Ints[1] = 100;
        w.System<EffectSystem>().Apply(drain, k.Permanent, victim, 0);
        for (int i = 0; i < 20; i++) f.Server.Tick(0.1f);
        Assert.True(victim.IsDead);
        Assert.Contains(c.Area.Objects.OfType<Creature>(), o => o.Locals.Objects.GetValueOrDefault(ForkTemplates.SpawnMasterLocal) == c.Id);
    }
}
