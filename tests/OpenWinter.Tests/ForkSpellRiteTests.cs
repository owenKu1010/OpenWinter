using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Skills;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>接口 111: the Book of Exalted Deeds' archon, celestial, abstinence and sacrifice components (ForkSpellRites).</summary>
[Collection("ForkSpellRites")]
public class ForkSpellRiteTests
{
    const int Cleric = 2, Mystic = 10, CrownOfFlame = 100, LastJudgment = 101, Channel = 102, Fury = 103;

    static (World W, Creature Caster) Make()
    {
        var w = new World(ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm")));
        w.Register(w.Module);
        var area = new OpenWinter.Game.Areas.AreaLoader(w).Load("m0q1b");
        w.Areas.Add(area);
        var c = new Creature { RulesInitialised = true, CurrentHitPoints = 30, MaxHitPoints = 30, Race = 6, Name = new LocString("Cleric") };
        for (int i = 0; i < 6; i++) c.Abilities[i] = 14;
        c.Classes.Add(new CreatureClass { Class = Cleric, Level = 9 });
        w.AddToArea(c, area, new(45, 15, 0), 0, exact: true, enterEvent: false);
        Table(w, ForkSpellRites.Table,
            "   Spell Component  Ability Dice Die  Death\n" +
            "0  100   ARCHON     ****    **** **** ****\n" +
            "1  101   CELESTIAL  ****    **** **** ****\n" +
            "2  102   ABSTINENCE ****    **** **** ****\n" +
            "3  102   SACRIFICE  0       1    6    ****\n" +
            "4  102   SACRIFICE  1       1    6    ****\n" +
            "5  103   SACRIFICE  6       2    4    ****\n" +
            "6  103   SACRIFICE  ****    **** **** 1");
        return (w, c);
    }

    static void Table(World w, string name, string text)
    {
        var source = new MemorySource(name);
        source.Set(ResKey.Of(name, ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n" + text.Replace("\n", "\r\n")));
        w.Resources.AddFirst(source); w.Resources.ClearCaches();
    }

    [DataFact]
    public void OnlyTheRightCelestialCastsAndAClassCanCountAsOne()
    {
        var (w, c) = Make();
        Assert.Equal("celestial", ForkSpellRites.Check(w, c, CrownOfFlame));
        Assert.Equal("celestial", ForkSpellRites.Check(w, c, LastJudgment));
        Assert.Equal("celestial", ForkPreCast.Check(w, c, CrownOfFlame, Cleric, 4, 0, 0));
        Assert.Null(ForkSpellRites.Check(w, c, 0));                                   // no special component

        // A class "casts as an archon" from its 2nd level: archon and celestial spells, not eladrin ones.
        Table(w, ForkSpellRites.CasterTable, "   Component Race Class Level Feat\n0  ARCHON    **** 10    2     ****");
        c.Classes.Add(new CreatureClass { Class = Mystic, Level = 1 });
        Assert.Equal("celestial", ForkSpellRites.Check(w, c, CrownOfFlame));
        c.Classes[1].Level = 2;
        Assert.Null(ForkSpellRites.Check(w, c, CrownOfFlame));
        Assert.Null(ForkSpellRites.Check(w, c, LastJudgment));
        Assert.False(ForkSpellRites.Is(w, c, ForkSpellRites.Eladrin));

        // A script's local, and Classic rules: no components at all.
        c.Locals.Ints[ForkSpellRites.KindLocal + ForkSpellRites.Eladrin] = 1;
        Assert.True(ForkSpellRites.Is(w, c, ForkSpellRites.Eladrin));
        c.Classes.RemoveAt(1);
        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        Assert.Null(ForkSpellRites.Check(w, c, CrownOfFlame));
    }

    [DataFact]
    public void ASacrificeLeavesAbilityDamageThatBreaksAbstinence()
    {
        var (w, c) = Make();
        try
        {
            ForkSpellRites.Die = size => size / 2;
            Assert.Null(ForkSpellRites.Check(w, c, Channel));
            ForkSpellRites.AfterImpact(w, c, Channel);                                // 1d6 Str and 1d6 Dex
            Assert.Equal(11, CreatureRules.AbilityScore(w, c, NwRules.AbilityStr));
            Assert.Equal(11, CreatureRules.AbilityScore(w, c, NwRules.AbilityDex));
            Assert.Equal("abstinence", ForkSpellRites.Check(w, c, Channel));          // not again until healed

            var (w2, c2) = Make();
            c2.Locals.Ints[ForkSpellRites.BrokenLocal] = 1;
            Assert.Equal("abstinence", ForkSpellRites.Check(w2, c2, Channel));

            // Hit points, then death.
            ForkSpellRites.AfterImpact(w2, c2, Fury);
            Assert.True(c2.CurrentHitPoints <= 0);
        }
        finally { ForkSpellRites.Die = null; }
    }
}
