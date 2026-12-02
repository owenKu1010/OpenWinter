using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>The Spell Focus feats' DC in the three rule sets, and the ability a spell's DC uses where classes.2da names none.</summary>
public class SpellDCTests
{
    const int Wizard = 10, Evocation = 1, Illusion = 2, Level = 3;
    // six different modifiers, so a wrong ability can't give the right DC
    static readonly int[] Scores = [12, 14, 16, 18, 20, 22];

    static World Make(string ruleset = "")
    {
        var classes = new StringBuilder("2DA V2.0\n\n    Label SpellCaster SpellGainTable SpellcastingAbil\n");
        for (int i = 0; i <= 247; i++)
            classes.Append(i switch
            {
                Wizard => "10 Wizard 1 gain INT\n",
                64 => "64 Healer 1 gain WIS\n",
                65 => "65 Other 1 gain WIS\n",
                _ => $"{i} Class{i} 1 gain ****\n",
            });
        var src = new MemorySource("spell dc");
        src.Set(ResKey.Of("classes", ResType.TwoDA), Encoding.UTF8.GetBytes(classes.ToString()));
        src.Set(ResKey.Of("gain", ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n    SpellLevel0 SpellLevel1\n0   3 1\n1   3 1\n2   3 1\n3   3 1\n4   3 1\n"));
        src.Set(ResKey.Of("spells", ResType.TwoDA), Encoding.UTF8.GetBytes($"2DA V2.0\n\n    Label School Innate\n0   None G {Level}\n1   Fire V {Level}\n2   Trick I {Level}\n"));
        src.Set(ResKey.Of("feat", ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n    LABEL SUCCESSOR\n" + string.Concat(Enumerable.Range(0, 620).Select(i => $"{i} Feat{i} ****\n"))));
        if (ruleset.Length > 0) src.Set(ResKey.Of("ruleset", ResType.TwoDA), Encoding.UTF8.GetBytes(ruleset));
        var rm = new ResMan(new GamePaths("", ""));
        rm.Add(src);
        return new World(rm);
    }

    static Creature Caster(int cls, params int[] feats)
    {
        var c = new Creature { RulesInitialised = true, CurrentHitPoints = 10, MaxHitPoints = 10 };
        for (int i = 0; i < 6; i++) c.Abilities[i] = Scores[i];
        c.Classes.Add(new CreatureClass { Class = cls, Level = 5 });
        foreach (int f in feats) c.Feats.Add(f);
        return c;
    }

    static int DC(World w, Creature c, int spell = 0)
    {
        c.LastSpell = new SpellCastInfo { SpellId = spell, ClassType = c.Classes[0].Class, SpellLevel = Level, SaveDC = -1 };
        return CreatureRules.SpellSaveDC(w, c);
    }

    static void Rules(World w, string rules)
    {
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = rules == "classic" ? 1 : 0;
        w.Module.Locals.Ints["OW_RULES_30"] = rules == "3.0" ? 1 : 0;
    }

    [Theory]
    [InlineData("3.5", 1, 2, 3)]
    [InlineData("3.0", 2, 4, 6)]
    [InlineData("classic", 2, 4, 6)]
    public void SpellFocus(string rules, int focus, int greater, int epic)
    {
        var w = Make(); Rules(w, rules);
        int plain = DC(w, Caster(Wizard), Evocation);
        Assert.Equal(10 + Level + 4, plain);                                   // Intelligence 18
        Assert.Equal(plain + focus, DC(w, Caster(Wizard, 169), Evocation));
        Assert.Equal(plain + greater, DC(w, Caster(Wizard, 169, 397), Evocation));
        Assert.Equal(plain + epic, DC(w, Caster(Wizard, 169, 397, 614), Evocation));
        Assert.Equal(plain, DC(w, Caster(Wizard, 169, 397, 614), Illusion));   // another school
        // the spellbook's list of schools says the same
        Assert.Empty(CreatureRules.SpellFocusBySchool(w, Caster(Wizard)));
        Assert.Equal([focus], CreatureRules.SpellFocusBySchool(w, Caster(Wizard, 169)).Select(f => f.Bonus));
        Assert.Equal([greater], CreatureRules.SpellFocusBySchool(w, Caster(Wizard, 169, 397)).Select(f => f.Bonus));
        Assert.Equal([epic], CreatureRules.SpellFocusBySchool(w, Caster(Wizard, 169, 397, 614)).Select(f => f.Bonus));
    }

    [Fact]
    public void AModulesOwnNumbersCountOnlyWithoutTheTabletopRules()
    {
        var w = Make("2DA V2.0\n\n    Label Value\n0   FEAT_SPELL_FOCUS_BONUS 5\n");
        int plain = DC(w, Caster(Wizard), Evocation);
        Rules(w, "3.5");
        Assert.Equal(plain + 1, DC(w, Caster(Wizard, 169), Evocation));
        Rules(w, "classic");
        Assert.Equal(plain + 5, DC(w, Caster(Wizard, 169), Evocation));
    }

    [Theory]
    [InlineData(28, NwRules.AbilityCha)]
    [InlineData(61, NwRules.AbilityCha)]
    [InlineData(62, NwRules.AbilityInt)]
    [InlineData(79, NwRules.AbilityInt)]
    [InlineData(93, NwRules.AbilityCha)]
    [InlineData(104, NwRules.AbilityCha)]
    [InlineData(157, NwRules.AbilityWis)]
    [InlineData(187, NwRules.AbilityCha)]
    [InlineData(190, NwRules.AbilityInt)]
    [InlineData(224, NwRules.AbilityCha)]
    [InlineData(225, NwRules.AbilityWis)]
    [InlineData(237, NwRules.AbilityCha)]
    public void ABlankCastingAbilityComesFromTheEnginesTable(int cls, int ability)
    {
        var w = Make();
        foreach (string rules in new[] { "3.5", "3.0", "classic" })
        {
            Rules(w, rules);
            Assert.Equal(10 + Level + CreatureRules.Modifier(Scores[ability]), DC(w, Caster(cls)));
        }
    }

    [Fact]
    public void HealersUseCharismaByTheBookOnly()
    {
        var w = Make();
        Rules(w, "3.5"); Assert.Equal(10 + Level + 6, DC(w, Caster(64)));
        Assert.Equal((NwRules.AbilityWis, "WIS / CHA"), (PrcCastingAbility.Slots(w, 64), PrcCastingAbility.Shown(PrcCastingAbility.Slots(w, 64), PrcCastingAbility.DC(w, 64))));
        Rules(w, "classic"); Assert.Equal(10 + Level + 5, DC(w, Caster(64)));
        Rules(w, "3.5"); Assert.Equal(10 + Level + 5, DC(w, Caster(65)));      // classes.2da's own ability
    }

    [Fact]
    public void AClassInNeitherAddsNothing() => Assert.Equal(10 + Level, DC(Make(), Caster(5)));

    [Fact]
    public void BonusSlotsKeepTheirOwnAbility()
    {
        var w = Make();
        Assert.Equal((NwRules.AbilityCha, NwRules.AbilityWis), (PrcCastingAbility.Slots(w, 225), PrcCastingAbility.DC(w, 225)));
        Assert.Equal((NwRules.AbilityWis, NwRules.AbilityInt), (PrcCastingAbility.Slots(w, 190), PrcCastingAbility.DC(w, 190)));
        Assert.Equal(("CHA / WIS", "WIS / INT", "INT", ""), (PrcCastingAbility.Shown(5, 4), PrcCastingAbility.Shown(4, 3), PrcCastingAbility.Shown(3, 3), PrcCastingAbility.Shown(-1, -1)));
        // Knight of the Weave (Charisma 22) and Justice of Weald and Woe (Wisdom 20): one slot and two more
        Assert.Equal((3, 3), (CreatureRules.SpellSlots(w, Caster(104), 104, 1), CreatureRules.SpellSlots(w, Caster(157), 157, 1)));
        var weak = Caster(104); weak.Abilities[NwRules.AbilityCha] = 10;
        Assert.Equal(0, CreatureRules.SpellSlots(w, weak, 104, 1));            // a first-level spell needs 11
    }
}
