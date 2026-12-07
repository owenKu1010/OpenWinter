using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 719: several spreading rules for a template, attackers' morale penalty, a lycanthrope's own animals.</summary>
public class ForkRequest719Tests
{
    static (ModuleTransitionTests.Fixture F, World W, Creature C) Setup(params (string Name, string Text)[] tables)
    {
        var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var source = new MemorySource("r719");
        foreach (var (name, text) in tables)
            source.Set(ResKey.Of(name, ResType.TwoDA), Encoding.ASCII.GetBytes(("2DA V2.0\n\n" + text).Replace("\n", "\r\n")));
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        var pc = f.Join("Other").Item1.Creature!;
        return (f, w, Goblin(w, pc));
    }

    static Creature Goblin(World w, Creature near)
    {
        var c = w.Creatures.FromBlueprint("nw_goblina")!;
        w.AddToArea(c, near.Area!, near.Position, 0);
        CreatureRules.EnsureInit(w, c);
        return c;
    }

    [DataFact]
    public void TheFirstSpreadingRuleThatFitsIsTheOneThatWorks()
    {
        var (f, w, c) = Setup(
            (ForkTemplates.Table, "    Label\n0   wyrm\n1   thrall\n2   husk\n"),
            (ForkTemplates.SpreadTable, "    Template Spread SpreadHit MinHD MaxHD SpreadDC\n" +
                "0   wyrm     thrall bite      5     ****  99\n" +
                "1   wyrm     husk   bite      ****  4     99\n")); using var _ = f;
        ForkTemplates.ApplyStage(w, c, "wyrm");
        foreach (var (hd, taken) in new[] { (3, "husk"), (6, "thrall") })
        {
            var victim = Goblin(w, c);
            victim.Classes.Clear();
            victim.Classes.Add(new CreatureClass { Class = 0, Level = hd });
            var given = ForkTemplates.SpreadFrom(w, c, victim, null, true, 3, _ => false);
            Assert.Empty(given);   // no weapon: not a bite
            var teeth = w.Items.FromBlueprint("nw_it_creitem001") ?? new Item();
            teeth.Locals.Strings[ForkTemplates.HitKindLocal] = "bite";
            Assert.Equal([taken], ForkTemplates.SpreadFrom(w, c, victim, teeth, true, 3, _ => false));
        }
    }

    [DataFact]
    public void AttackersLoseHeartAgainstATentacledShape()
    {
        var (f, w, c) = Setup(); using var _ = f;
        var other = Goblin(w, c);
        var rules = (CreatureCombatRules)w.System<CombatSystem>().Rules;
        Assert.Equal(0, rules.AttackedMorale(c, other));
        other.Locals.Ints[CreatureCombatRules.AttackedMoraleLocal] = 1;
        Assert.Equal(1, rules.AttackedMorale(c, other));
    }

    [DataFact]
    public void AWerebearWinsOverItsOwnKindWithoutWildEmpathy()
    {
        var (f, w, c) = Setup((ForkTemplates.Table, "    Label    Kin\n0   werebear bear\n")); using var _ = f;
        var bear = Goblin(w, c);
        bear.Race = OpenWinter.Game.Skills.SkillIds.RaceAnimal;
        ForkTemplates.ApplyStage(w, c, "werebear");
        Assert.Equal(0, ForkTemplates.KinBonus(w, c, bear));
        Assert.Equal(0, ForkNature.WildEmpathy(w, c, bear, false).Code);
        bear.Locals.Strings[ForkTemplates.SpeciesLocal] = "bear";
        Assert.Equal(4, ForkTemplates.KinBonus(w, c, bear));
        Assert.Equal(1, ForkNature.WildEmpathy(w, c, bear, false).Code);
    }

    [DataFact]
    public void AnOptionWithAPrerequisiteIsOfferedOnlyToThoseWhoMeetIt()
    {
        var (f, w, c) = Setup(); using var _ = f;
        c.GoodEvil = 10;
        c.Abilities[NwRules.AbilityStr] = 18;
        Assert.True(ForkReq.Meets(w, c, "align:E;STR:17;living"));
        Assert.False(ForkReq.Meets(w, c, "align:!E"));
        Assert.False(ForkReq.Meets(w, c, "STR:19"));
        Assert.True(ForkReq.Meets(w, c, "race:" + c.Race + "|99"));
        Assert.False(ForkReq.Meets(w, c, "type:Dragon"));
        Assert.False(ForkReq.Meets(w, c, "arcane:2"));
    }

    [DataFact]
    public void ATemplateChangesAClericsDomainsAndMakesItRebuke()
    {
        var (f, w, c) = Setup(
            (ForkTemplates.Table, "    Label\n0   huecuva\n"),
            (ForkTemplates.ClassTable, "    Template Class MinLevel Domains Rebuke Fall\n0   huecuva  2     ****     3;5     1      ****\n1   huecuva  6     ****     ****    ****   1\n")); using var _ = f;
        c.GoodEvil = 90;
        c.Classes.Clear();
        c.Classes.Add(new CreatureClass { Class = 2, Level = 3, Domain1 = 1, Domain2 = 2 });
        ForkTemplates.ApplyStage(w, c, "huecuva");
        Assert.Equal((3, 5), (c.Classes[0].Domain1, c.Classes[0].Domain2));
        Assert.True(ForkTurning.Rebukes(w, c));
        c.Classes.Add(new CreatureClass { Class = 6, Level = 2 });
        ForkTemplates.Refresh(w, c);
        Assert.True(ForkFallen.Is(w, c, 6));
        ForkTemplates.Remove(w, c, "huecuva");
        Assert.Equal((1, 2), (c.Classes[0].Domain1, c.Classes[0].Domain2));
        Assert.False(ForkFallen.Is(w, c, 6));
        Assert.False(ForkTurning.Rebukes(w, c));
    }

    [DataFact]
    public void ABrightBeastLearnsFasterAndATrackerBreedTracksBetter()
    {
        var (f, w, c) = Setup((ForkTemplates.Table, "    Label   TrickCap TrainDC TrainWeeks Tricks TrackBonus\n0   bright  8        -2      -1         1;2    ****\n1   tracker ****     ****    ****       ****   4\n")); using var _ = f;
        var bred = ForkTemplates.Training(w, "bright;tracker");
        Assert.Equal((8, -2, -1), (bred.TrickCap, bred.Dc, bred.Weeks));
        Assert.Equal([1, 2], bred.Tricks);
        ForkTemplates.ApplyStage(w, c, "tracker");
        Assert.Equal(4, ForkTemplates.TrackBonus(w, c));
    }

    [DataFact]
    public void AChosensTemplateTeachesLanguagesAndClassSkills()
    {
        var (f, w, c) = Setup((ForkTemplates.Table, "    Label  LanguagePicks ClassSkills\n0   chosen 3             Know*;Heal\n")); using var _ = f;
        ForkTemplates.ApplyStage(w, c, "chosen");
        Assert.Equal(3, c.Locals.Ints.GetValueOrDefault(OpenWinter.Game.Progression.ForkLanguages.FreeLocal));
        var skills = w.Resources.TwoDA("skills");
        int heal = Enumerable.Range(0, skills.RowCount).First(i => skills.Get(i, "Label").Equals("Heal", StringComparison.OrdinalIgnoreCase));
        Assert.True(ForkTemplates.SkillAsClassSkill(w, c, heal));
        ForkTemplates.Remove(w, c, "chosen");
        Assert.False(c.Locals.Ints.ContainsKey(OpenWinter.Game.Progression.ForkLanguages.FreeLocal));
        Assert.False(ForkTemplates.SkillAsClassSkill(w, c, heal));
    }

    [DataFact]
    public void OneUndeadIsTurnedAloneAndTheGoodShunTheBranded()
    {
        var (f, w, c) = Setup(); using var _ = f;
        c.GoodEvil = 90;
        c.Classes.Clear();
        c.Classes.Add(new CreatureClass { Class = 2, Level = 10 });
        c.Feats.Add(NwRules.FeatTurnUndead);
        var one = Goblin(w, c);
        var other = Goblin(w, c);
        one.Race = other.Race = NwRules.RacialTypeUndead;
        var turning = w.System<ForkTurning>();
        Assert.Equal(-1, turning.TurnOne(c, Goblin(w, c), 4));
        Assert.Equal(1, turning.TurnOne(c, one, 4));
        f.Server.Tick(0.1f);
        Assert.False(other.IsDead);
        Assert.DoesNotContain(other.Effects, e => e.Tag == ForkTurning.TurnedTag);

        var viewer = Goblin(w, c);
        viewer.GoodEvil = 90;
        viewer.Locals.Ints[ForkNature.AttitudeLocal] = ForkNature.Indifferent;
        Assert.Equal(ForkNature.Indifferent, ForkNature.Attitude(w, viewer, other));
        var k = EffectConstants.Of(w);
        w.System<EffectSystem>().Apply(new Effect { Type = k["EFFECT_TYPE_VISUALEFFECT"], SubType = k.Supernatural, Tag = ForkNature.BrandTag }, k.Permanent, other, 0);
        Assert.Equal(ForkNature.Indifferent - 1, ForkNature.Attitude(w, viewer, other));
    }
}
