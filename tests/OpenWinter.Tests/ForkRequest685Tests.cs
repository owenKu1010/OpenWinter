using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 685: fork_template SizeAdd/SizeFrom/SizeSpeed, AlsoRace, Vision, Untrained; any spell of a level by fork_choice.</summary>
public class ForkRequest685Tests
{
    static (ModuleTransitionTests.Fixture F, World W, Creature C) Setup(string choice = "", string spelllike = "")
    {
        var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var source = new MemorySource("r685");
        void Table(string name, string text) => source.Set(ResKey.Of(name, ResType.TwoDA), Encoding.ASCII.GetBytes(("2DA V2.0\n\n" + text).Replace("\n", "\r\n")));
        Table(ForkTemplates.Table,
            "    Label SizeAdd SizeFrom SizeSpeed Str NatAC AlsoRace Vision Untrained Immune UndeadTraits SizeLA\n" +
            "0   ogre  1       3        10        4   2     Giant    ****   ****      ****   ****   1\n" +
            "1   blood ****    ****     ****      **** ****  ****     lowlight Spellcraft ****   ****   ****\n" +
            "2   chosen ****   ****     ****      **** ****  ****     ****   ****      choice:Ward   ****   ****\n" +
            "3   husk  ****    ****     ****      **** ****  ****     ****   ****      ****   all   ****\n");
        if (choice.Length > 0) Table(ForkChoice.Table, choice);
        if (spelllike.Length > 0) Table(ForkSpellLikeTable.Table, spelllike);
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        var c = w.Creatures.FromBlueprint("nw_goblina")!;
        var pc = f.Join("Other").Item1.Creature!;
        w.AddToArea(c, pc.Area!, pc.Position, 0);
        CreatureRules.EnsureInit(w, c);
        return (f, w, c);
    }

    [DataFact]
    public void ATemplateMakesTheCreatureLargerAndTakesItBack()
    {
        var (f, w, c) = Setup(); using var _ = f;
        c.Size = 3;
        int str = CreatureRules.AbilityScore(w, c, NwRules.AbilityStr), dex = CreatureRules.AbilityScore(w, c, NwRules.AbilityDex);
        int natural = CreatureRules.AbilityScore(w, c, NwRules.AbilityCon);
        Assert.Equal(ForkTemplates.Done, ForkTemplates.ApplyStage(w, c, "ogre"));
        Assert.Equal(4, c.Size);
        Assert.Equal(1, c.SizeShift);
        Assert.Equal(str + 12, CreatureRules.AbilityScore(w, c, NwRules.AbilityStr));   // 4 of its own and 8 of the size
        Assert.Equal(dex - 2, CreatureRules.AbilityScore(w, c, NwRules.AbilityDex));
        Assert.Equal(natural + 4, CreatureRules.AbilityScore(w, c, NwRules.AbilityCon));
        Assert.Equal(10, ForkTemplates.SpeedAdd(c));
        Assert.Equal(1, ForkTemplates.TemplateLA(w, c));
        Assert.True(c.IsRace(CombatK.RaceGiant));
        Assert.True(c.CountsAsRace(CombatK.RaceGiant));

        // a temporary step on top of it, and back
        Assert.Equal(ForkSizeChange.Done, ForkSizeChange.Change(w, c, 1, 60));
        Assert.Equal(5, c.Size);
        ForkSizeChange.End(w, c);
        Assert.Equal(4, c.Size);

        Assert.Equal(1, ForkTemplates.Remove(w, c, "ogre"));
        Assert.Equal(3, c.Size);
        Assert.Equal(str, CreatureRules.AbilityScore(w, c, NwRules.AbilityStr));
        Assert.Equal(0, ForkTemplates.SpeedAdd(c));
        Assert.False(c.IsRace(CombatK.RaceGiant));
    }

    [DataFact]
    public void ALargeCreatureDoesNotGrow()
    {
        var (f, w, c) = Setup(); using var _ = f;
        c.Size = 4;
        ForkTemplates.ApplyStage(w, c, "ogre");
        Assert.Equal(4, c.Size);
        Assert.Equal(0, ForkTemplates.SpeedAdd(c));
        Assert.Equal(0, ForkTemplates.TemplateLA(w, c));
        Assert.True(c.IsRace(CombatK.RaceGiant));
    }

    [DataFact]
    public void SightAndUntrainedSkills()
    {
        var (f, w, c) = Setup(); using var _ = f;
        c.Feats.Add(CreatureRules.FeatDarkvision);
        var skills = w.Resources.TwoDA("skills");
        int craft = Enumerable.Range(0, skills.RowCount).First(r => skills.Get(r, "Label").Equals("Spellcraft", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(NightSight.Dark, CreatureRules.NightSightOf(w, c));
        Assert.False(CreatureRules.HasSkill(w, c, craft));
        ForkTemplates.ApplyStage(w, c, "blood");
        Assert.Equal(NightSight.LowLight, CreatureRules.NightSightOf(w, c));
        Assert.Equal(0, CreatureRules.DarkvisionFeetOf(w, c));
        Assert.True(CreatureRules.HasSkill(w, c, craft));
        ForkTemplates.Remove(w, c, "blood");
        Assert.Equal(NightSight.Dark, CreatureRules.NightSightOf(w, c));
        Assert.False(CreatureRules.HasSkill(w, c, craft));
    }

    [DataFact]
    public void ASpellOfALevelIsPickedAndBecomesAnAbilityAndAnImmunity()
    {
        var (f, w, c) = Setup(
            "   Label Name Trigger         Options      Count Result Repick Script\n" +
            "0  Ward  **** template:chosen spelllevel:1 1     ****   ****   ****\n",
            "   Race Feat Spell        AtWill Uses CL DcAbility MinHD Template\n" +
            "0  **** **** choice:Ward  0      1    20 ****      ****  chosen\n");
        using var _ = f;
        ForkTemplates.ApplyStage(w, c, "chosen");
        int row = Assert.Single(ForkChoice.Pending(w, c));
        var options = ForkChoice.Options(w, c, row);
        Assert.NotEmpty(options);
        int spell = options[0].Value;
        ForkSpellLikeTable.Sync(w, c);
        Assert.DoesNotContain(c.SpellAbilities, a => a.TableRow == 0);
        Assert.False(ForkTemplates.ImmuneToSpell(w, c, spell));
        Assert.True(ForkChoice.Pick(w, c, "Ward", [spell]));
        ForkSpellLikeTable.Sync(w, c);
        Assert.Equal(spell, Assert.Single(c.SpellAbilities, a => a.TableRow == 0).Spell);
        Assert.True(ForkTemplates.ImmuneToSpell(w, c, spell));
        Assert.False(ForkTemplates.ImmuneToSpell(w, c, options[1].Value));
    }

    [DataFact]
    public void AStruckRowRunsAtEveryBlowEvenFromAFriend()
    {
        var (f, w, c) = Setup(); using var _ = f;
        var other = w.Creatures.FromBlueprint("nw_goblina")!;
        w.AddToArea(other, c.Area!, c.Position, 0);
        c.Locals.Strings[ForkOnAttackSystem.ScriptLocal] = "ow_nothing";
        c.Locals.Ints[ForkOnAttackSystem.WhenLocal] = ForkOnAttackSystem.WhenStruck;
        var system = w.System<ForkOnAttackSystem>();
        Assert.Equal(1, system.Trigger(c, other, ForkOnAttackSystem.WhenStruck, 5, false, 3));
        Assert.Equal(1, system.Trigger(c, other, ForkOnAttackSystem.WhenStruck, 5, false, 3));
        Assert.Equal(0, system.Trigger(c, other, ForkOnAttackSystem.WhenAttack));
    }

    [DataFact]
    public void ATemplateGivesUndeadTraits()
    {
        var (f, w, c) = Setup(); using var _ = f;
        Assert.False(ForkUndeadTraits.Has(c, ForkUndeadTraits.NoBreath));
        ForkTemplates.ApplyStage(w, c, "husk");
        Assert.True(ForkUndeadTraits.Has(c, ForkUndeadTraits.NoConstitution));
        Assert.True(ForkUndeadTraits.Has(c, ForkUndeadTraits.PhysicalAbility));
        ForkTemplates.Refresh(w, c);
        Assert.Single(c.Effects, e => e.Strings.Length >= 4 && e.Strings[3]?.StartsWith(ForkUndeadTraits.Mark) == true);
        ForkTemplates.Remove(w, c, "husk");
        Assert.False(ForkUndeadTraits.Has(c, ForkUndeadTraits.NoBreath));
    }
}
