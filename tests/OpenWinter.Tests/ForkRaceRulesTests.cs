using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Skills;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Race languages, feats that add to one kind of saving throw, Endurance, a save bonus on one save, nondetection.</summary>
public class ForkRaceRulesTests
{
    const int Race = 101, Plain = 100, ColdEndurance = 5318, Nondetection = 4731, Druidic = 3, Glimmer = 18, AnySpell = 16;
    const int TrueSeeing = 64, SeeInvisible = 65;

    static World Make(bool classic, string enduranceLabel = "FEAT_ENDURANCE")
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var source = new MemorySource("race rules");
        void Set(string name, string text) => source.Set(ResKey.Of(name, ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n " + text));
        Set("racialtypes", "Label ForkLangAuto ForkLangBonus ForkLangClassSkill\r\n"
            + string.Concat(Enumerable.Range(0, Race + 1).Select(r => r == Race ? $"{r} R{r} 0;{Glimmer} * 1\r\n" : $"{r} R{r} **** **** ****\r\n")));
        Set("fork_language", "Label Name Auto Bonus Classes Secret\r\n"
            + string.Concat(Enumerable.Range(0, 20).Select(r => $"{r} {(r == Druidic ? "Druidic" : "L" + r)} **** 0 0 0 {(r == Druidic ? 1 : 0)}\r\n")));
        Set("fork_feat_save", $"Feat SaveType Bonus Pnp\r\n0 {ColdEndurance} {NwRules.SaveTypeCold} 2 ****\r\n1 {ColdEndurance} {NwRules.SaveTypeFire} 1 0\r\n");
        Set("fork_magic", $"Race Feat Local Kind Descriptor Subschool School Caster CasterRace CapToLevel Bonus Save\r\n0 {Race} **** **** SAVE **** **** **** **** **** **** 2 3\r\n1 {Race} **** **** SAVE **** **** **** **** **** **** 1 ****\r\n");
        Set("fork_nondetect", $"Feat Level Self\r\n0 {Nondetection} **** 0\r\n");
        Set("feat", "LABEL\r\n" + string.Concat(Enumerable.Range(0, CreatureRules.FeatEndurance + 1)
            .Select(r => $"{r} {(r == CreatureRules.FeatEndurance ? enduranceLabel : "F" + r)}\r\n")));
        rm.AddFirst(source);
        var w = new World(rm);
        if (classic) w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        return w;
    }

    [DataFact]
    public void ARaceRowNamesItsLanguages()
    {
        var w = Make(classic: false);
        var c = new Creature { Race = Race };
        var pick = ForkLanguages.ForNew(w, c, -1)!;
        Assert.Equal(new[] { 0, Glimmer }, pick.Own);
        Assert.Equal(17, pick.Choices.Count);                           // the other 18 but the secret one
        Assert.DoesNotContain(Druidic, pick.Choices);
        Assert.True(ForkLanguages.ClassSkill(w, c));
        var plain = new Creature { Race = Plain };
        var other = ForkLanguages.ForNew(w, plain, -1)!;
        Assert.Empty(other.Own);
        Assert.Equal(19, other.Choices.Count);                          // a row that says nothing: all but the secret one
        Assert.False(ForkLanguages.ClassSkill(w, plain));
        Assert.Null(ForkLanguages.ForNew(Make(classic: true), c, -1));
    }

    [DataFact]
    public void AnOldCharacterGetsItsRaceLanguagesAndKeepsItsOwn()
    {
        var w = Make(classic: false);
        var c = new Creature { Race = Race };
        c.Locals.Ints[ForkLanguages.Local] = 1 << 5;
        ForkLanguages.GrantRaceAuto(w, c);
        Assert.Equal(1 << 5, c.Locals.Ints[ForkLanguages.Local]);       // not yet given its first languages: creation does it
        c.Locals.Ints[ForkLanguages.InitLocal] = 1;
        ForkLanguages.GrantRaceAuto(w, c);
        Assert.Equal(1 << 5 | 1 | 1 << Glimmer, c.Locals.Ints[ForkLanguages.Local]);
        Assert.True(ForkLanguages.Speaks(w, c, Glimmer));
        Assert.False(ForkLanguages.Speaks(w, c, 7));
    }

    [DataTheory]
    [InlineData(false, 2, 1)]
    [InlineData(true, 0, 1)]
    public void AFeatAddsToSavesOfOneType(bool classic, int cold, int fire)
    {
        var w = Make(classic);
        var c = new Creature { Race = Plain };
        Assert.Equal(0, CreatureRules.FeatSaveBonus(w, c, NwRules.SaveTypeCold));
        c.Feats.Add(ColdEndurance);
        Assert.Equal(cold, CreatureRules.FeatSaveBonus(w, c, NwRules.SaveTypeCold));
        Assert.Equal(fire, CreatureRules.FeatSaveBonus(w, c, NwRules.SaveTypeFire));     // Pnp 0: under either rules
        Assert.Equal(0, CreatureRules.FeatSaveBonus(w, c, NwRules.SaveTypeAll));
        // a roll of 10 against DC 12 succeeds with the +2 only (the creature's own Fortitude is 0)
        int own = CreatureRules.SavingThrow(w, c, NwRules.SaveFort, NwRules.SaveTypeCold, null);
        int result = CreatureRules.RollSave(w, c, NwRules.SaveFort, 12 + own, NwRules.SaveTypeCold, null, _ => 9);
        Assert.Equal(classic ? CreatureRules.SaveFailed : CreatureRules.SaveSucceeded, result);
    }

    [DataTheory]
    [InlineData(false, "FEAT_ENDURANCE", 4)]
    [InlineData(true, "FEAT_ENDURANCE", 0)]
    [InlineData(false, "Endurance", 4)]
    [InlineData(false, "FEAT_COLD_ENDURANCE", 0)]
    [InlineData(false, "SomethingElse", 0)]
    public void EnduranceAddsFourToItsChecks(bool classic, string label, int bonus)
    {
        var w = Make(classic, label);
        var c = new Creature { Race = Plain };
        Assert.Equal(0, CreatureRules.EnduranceBonus(w, c));
        c.Feats.Add(CreatureRules.FeatEndurance);
        Assert.Equal(bonus, CreatureRules.EnduranceBonus(w, c));
    }

    [DataTheory]
    [InlineData(false, 3, 1)]
    [InlineData(true, 0, 0)]
    public void ASaveBonusCanBeForOneSaveOnly(bool classic, int will, int fortitude)
    {
        var w = Make(classic);
        var c = new Creature { Race = Race };
        Assert.Equal(will, CreatureRules.ForkMagicBonus(w, c, CreatureRules.MagicSave, AnySpell, save: NwRules.SaveWill));
        Assert.Equal(fortitude, CreatureRules.ForkMagicBonus(w, c, CreatureRules.MagicSave, AnySpell, save: NwRules.SaveFort));
        Assert.Equal(fortitude, CreatureRules.ForkMagicBonus(w, c, CreatureRules.MagicSave, AnySpell));
        Assert.Equal(0, CreatureRules.ForkMagicBonus(w, new Creature { Race = Plain }, CreatureRules.MagicSave, AnySpell, save: NwRules.SaveWill));
    }

    [DataTheory]
    [InlineData(false, 16)]
    [InlineData(true, 0)]
    public void NondetectionTakesACasterLevelCheck(bool classic, int dc)
    {
        var w = Make(classic);
        var hidden = new Creature { Race = Plain };
        hidden.Classes.Add(new CreatureClass { Class = 4, Level = 5 });
        var caster = new Creature { Race = Plain };
        Assert.Equal(0, ForkNondetection.Difficulty(w, hidden));
        hidden.Feats.Add(Nondetection);
        Assert.Equal(dc, ForkNondetection.Difficulty(w, hidden));        // 11 + its hit dice
        try
        {
            ForkNondetection.Dice = () => 10;
            Assert.Equal(!classic, ForkNondetection.StopsSpell(w, hidden, caster, SpellTable.SchoolDivination, 5));
            Assert.False(ForkNondetection.StopsSpell(w, hidden, caster, SpellTable.SchoolDivination, 6));
            Assert.False(ForkNondetection.StopsSpell(w, hidden, caster, SpellTable.SchoolEvocation, 1));
            Assert.False(ForkNondetection.StopsSpell(w, hidden, hidden, SpellTable.SchoolDivination, 1));

            hidden.Locals.Ints[ForkNondetection.LevelLocal] = 9;         // a spell on it, cast by itself: 15 + 9
            hidden.Locals.Ints[ForkNondetection.SelfLocal] = 1;
            Assert.Equal(classic ? 0 : 24, ForkNondetection.Difficulty(w, hidden));
        }
        finally { ForkNondetection.Dice = null; }
    }

    /// <summary>接口 309, 325: an item, door or placeable with the local is as hard to divine, under both rule sets.</summary>
    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 0)]
    [InlineData(false, 1)]
    [InlineData(true, 1)]
    [InlineData(false, 2)]
    [InlineData(true, 2)]
    public void AnItemMayHaveNondetectionToo(bool classic, int kind)
    {
        var w = Make(classic);
        GameObject item = kind switch { 1 => new Door(), 2 => new Placeable(), _ => new Item() };
        w.Register(item);
        var caster = new Creature { Race = Plain };
        Assert.Equal(0, ForkNondetection.Difficulty(item));
        Assert.True(ForkDivination.CanDivine(w, caster, item, 1));
        item.Locals.Ints[ForkNondetection.LevelLocal] = 9;
        item.Locals.Ints[ForkNondetection.SelfLocal] = 1;
        Assert.Equal(24, ForkNondetection.Difficulty(item));
        try
        {
            ForkNondetection.Dice = () => 10;
            ForkDivination.Dice = () => 10;
            Assert.True(ForkNondetection.StopsSpell(w, item, caster, SpellTable.SchoolDivination, 13));
            Assert.False(ForkNondetection.StopsSpell(w, item, caster, SpellTable.SchoolDivination, 14));
            Assert.False(ForkNondetection.StopsSpell(w, item, caster, SpellTable.SchoolEvocation, 1));
            Assert.False(ForkDivination.CanDivine(w, caster, item, 13));
            Assert.True(ForkDivination.CanDivine(w, caster, item, 14));
        }
        finally { ForkNondetection.Dice = null; ForkDivination.Dice = null; }
    }

    [DataFact]
    public void NondetectionHidesFromTrueSeeingOnceRolled()
    {
        var w = Make(classic: false);
        var hidden = new Creature { Race = Plain };
        hidden.Classes.Add(new CreatureClass { Class = 4, Level = 5 });
        hidden.Feats.Add(Nondetection);
        var plain = new Creature { Race = Plain };
        var observer = new Creature { Race = Plain };
        observer.Classes.Add(new CreatureClass { Class = 4, Level = 3 });
        Assert.False(ForkNondetection.Sees(w, observer, plain, TrueSeeing));          // no such effect on it
        observer.Effects.Add(new Effect { Type = TrueSeeing });
        Assert.True(ForkNondetection.Sees(w, observer, plain, TrueSeeing));
        Assert.False(ForkNondetection.Sees(w, observer, plain, SeeInvisible));
        try
        {
            ForkNondetection.Dice = () => 10;                             // 10 + 3 against 16
            Assert.False(ForkNondetection.Sees(w, observer, hidden, TrueSeeing));
            ForkNondetection.Dice = () => 20;                             // the roll for this effect stands
            Assert.False(ForkNondetection.Sees(w, observer, hidden, TrueSeeing));
            observer.Effects.Add(new Effect { Type = TrueSeeing });       // another casting rolls again
            Assert.True(ForkNondetection.Sees(w, observer, hidden, TrueSeeing));
        }
        finally { ForkNondetection.Dice = null; }
    }
}
