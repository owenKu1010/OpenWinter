using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 654: the data-driven "choose one" step.</summary>
public class ForkChoiceTests
{
    static (World W, Creature C) Stage()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame();
        var src = new MemorySource("forkchoice");
        void Put(string name, string body) => src.Set(ResKey.Of(name, ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n" + body));
        Put(ForkChoice.Table,
            "   Label Name Trigger Options Count Result Repick Script\n" +
            "0 Skills **** local:HasSkills skills:0;1;2 2 skill:2;local:OW_PICKED_SKILL 1 ****\n" +
            "1 Gift **** local:HasGift feats:0;1 1 feat 0 ****\n" +
            "2 Weapon **** local:HasWeapon weapons:* 1 featmap:WeaponFocusFeat **** ****\n" +
            "3 Named **** local:HasNamed table:fork_choice_test 1 local:OW_NAMED **** ****\n");
        Put("fork_choice_test", "   Value Name\n0 3 Third\n1 5 Fifth\n");
        rm.AddFirst(src);
        rm.ClearCaches();
        var w = new World(rm);
        w.Register(w.Module);
        var c = w.Creatures.FromTemplate(new GffStruct());
        w.Register(c);
        return (w, c);
    }

    [DataFact]
    public void AChoiceIsDueOnceTriggeredAndItsResultIsTakenBackWhenMadeAgain()
    {
        var (w, c) = Stage();
        Assert.Empty(ForkChoice.Pending(w, c));
        c.Locals.Ints["HasSkills"] = 1;
        Assert.Equal(new[] { 0 }, ForkChoice.Pending(w, c));
        Assert.False(ForkChoice.Pick(w, c, "Skills", [0]));           // two are wanted
        Assert.False(ForkChoice.Pick(w, c, "Skills", [0, 7]));        // not offered
        Assert.True(ForkChoice.Pick(w, c, "Skills", [0, 2]));
        Assert.Empty(ForkChoice.Pending(w, c));
        Assert.Equal(2, c.Locals.Ints[ForkChoice.SkillLocal + 0]);
        Assert.Equal(1, c.Locals.Ints["OW_PICKED_SKILL"]);
        Assert.Equal(1, c.Locals.Ints["OW_PICKED_SKILL_2"]);
        Assert.False(ForkChoice.Pick(w, c, "Skills", [1]));           // a bad second try changes nothing
        Assert.Equal(new List<int> { 0, 2 }, ForkChoice.Values(c, "Skills"));
        Assert.Equal(2, c.Locals.Ints[ForkChoice.SkillLocal + 2]);
        Assert.True(ForkChoice.Pick(w, c, "Skills", [1, 2]));
        Assert.False(c.Locals.Ints.ContainsKey(ForkChoice.SkillLocal + 0));
        Assert.False(c.Locals.Ints.ContainsKey("OW_PICKED_SKILL_0"));
        Assert.Equal(2, c.Locals.Ints[ForkChoice.SkillLocal + 1]);
        Assert.Equal(2, c.Locals.Ints[ForkChoice.SkillLocal + 2]);
    }

    [DataFact]
    public void FeatsAreGivenAndOneChoiceWithoutRepickStays()
    {
        var (w, c) = Stage();
        c.Locals.Ints["HasGift"] = 1;
        c.Locals.Ints["HasWeapon"] = 1;
        c.Locals.Ints["HasNamed"] = 1;
        Assert.True(ForkChoice.Pick(w, c, "gift", [1]));              // the label's case doesn't matter
        Assert.Contains(1, c.Feats);
        Assert.False(ForkChoice.Pick(w, c, "Gift", [0]));
        Assert.DoesNotContain(0, c.Feats);

        var weapon = ForkChoice.Options(w, c, 2).First();
        int focus = w.Resources.TwoDA("baseitems").GetInt(weapon.Value, "WeaponFocusFeat", -1);
        Assert.Equal(new[] { focus }, weapon.Feats);
        Assert.True(ForkChoice.Pick(w, c, "Weapon", [weapon.Value]));
        Assert.Contains(focus, c.Feats);
        Assert.DoesNotContain(ForkChoice.Options(w, c, 2), o => o.Value == weapon.Value);   // had already: not offered

        Assert.Equal(new[] { "Third", "Fifth" }, ForkChoice.Options(w, c, 3).Select(o => o.Name).ToArray());
        Assert.True(ForkChoice.Pick(w, c, "Named", [5]));
        Assert.Equal(6, c.Locals.Ints["OW_NAMED"]);
        Assert.Empty(ForkChoice.Pending(w, c));
    }

    static (World W, Creature C) Levels(string rows, params (string Name, string Body)[] tables)
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame();
        var src = new MemorySource("forkchoice2");
        void Put(string name, string body) => src.Set(ResKey.Of(name, ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n" + body));
        Put(ForkChoice.Table, "   Label Trigger Options Count Result Repick Repeat Optional Else Unless\n" + rows);
        foreach (var t in tables) Put(t.Name, t.Body);
        rm.AddFirst(src);
        rm.ClearCaches();
        var w = new World(rm);
        w.Register(w.Module);
        var c = w.Creatures.FromTemplate(new GffStruct());
        w.Register(c);
        return (w, c);
    }

    [DataFact]
    public void OnePickForEachLevelReachedAndThoseOfARestAreMadeAnew()
    {
        var (w, c) = Levels(
            "0 Vow level:0:1|even abilities:* 1 local:OW_VOW **** **** 1 **** ****\n" +
            "1 Each each:4 abilities:0;1 1 local:OW_EACH **** 1 **** **** ****\n" +
            "2 Daily local:HasDaily feats:0;1 1 feat rest **** **** **** ****\n" +
            "3 Old local:HasDaily abilities:* 1 local:OW_OLD **** **** **** **** local:AlreadyAsked\n");
        c.Feats.Add(0);
        c.Classes.Add(new CreatureClass { Class = 4, Level = 4 });
        Assert.Equal(3, ForkChoice.Slots(w, c, 0));                    // character levels 1, 2 and 4
        Assert.True(ForkChoice.Pick(w, c, "Vow", [1]));
        Assert.DoesNotContain(ForkChoice.Options(w, c, 0), o => o.Value == 1);   // not again without Repeat
        Assert.Equal("Already chosen", ForkChoice.Options(w, c, 0, listAll: true).Single(o => o.Value == 1).Why);   // but the window lists it, greyed
        Assert.True(ForkChoice.Pick(w, c, "Vow", []));                 // may be passed over
        Assert.True(ForkChoice.Pick(w, c, "Vow", [2]));
        Assert.False(ForkChoice.Pick(w, c, "Vow", [3]));
        Assert.Equal(new List<int> { 1, 2 }, ForkChoice.Values(c, "Vow"));

        for (int i = 0; i < 4; i++) Assert.True(ForkChoice.Pick(w, c, "Each", [1]));
        Assert.False(ForkChoice.Pick(w, c, "Each", [1]));

        c.Feats.Remove(0);
        c.Locals.Ints["HasDaily"] = 1;
        c.Locals.Ints["AlreadyAsked"] = 1;
        Assert.Equal(0, ForkChoice.Slots(w, c, 3));
        Assert.True(ForkChoice.Pick(w, c, "Daily", [1]));
        Assert.Contains(1, c.Feats);
        ForkChoice.Rested(w, c);
        Assert.DoesNotContain(1, c.Feats);
        Assert.Contains(2, ForkChoice.Pending(w, c));
        Assert.Equal(4, ForkChoice.Values(c, "Each").Count);
    }

    [DataFact]
    public void AFeatHeldForALaterLevelComesThenAndOneAlreadyHadIsOwedAnother()
    {
        var (w, c) = Levels("0 Favoured class:4:1 weapons:* 1 featmap:WeaponFocusFeat@class:4:3 **** **** **** feats:0;1 ****\n");
        c.Classes.Add(new CreatureClass { Class = 4, Level = 1 });
        var weapon = ForkChoice.Options(w, c, 0).First(o => w.Resources.TwoDA("baseitems").GetInt(o.Value, "WeaponFocusFeat", -1) > 1);
        int focus = w.Resources.TwoDA("baseitems").GetInt(weapon.Value, "WeaponFocusFeat", -1);
        Assert.True(ForkChoice.Pick(w, c, "Favoured", [weapon.Value]));
        Assert.DoesNotContain(focus, c.Feats);
        c.Classes[0].Level = 3;
        ForkChoice.Sync(w, c, 0);
        Assert.Contains(focus, c.Feats);
        Assert.Empty(ForkChoice.Pending(w, c));

        var (w2, c2) = Levels("0 Favoured class:4:1 weapons:* 1 featmap:WeaponFocusFeat@class:4:1 **** **** **** feats:0;1 ****\n");
        c2.Classes.Add(new CreatureClass { Class = 4, Level = 1 });
        c2.Feats.Add(focus);
        Assert.True(ForkChoice.Pick(w2, c2, "Favoured", [weapon.Value]));
        Assert.Equal(1, c2.Locals.Ints[ForkChoice.Owed + "Favoured"]);
        Assert.Equal(new[] { 0 }, ForkChoice.Pending(w2, c2));
    }

    [DataFact]
    public void AHiddenTalentIsManifestedByOneWithNoPsionicClass()
    {
        var (w, c) = Levels("0 Talent local:HasTalent powers:1 1 power **** **** **** **** ****\n",
            ("fork_psionics", "   Class Book Powers Ability\n0 1 fork_tbook fork_tpowers CHA\n"),
            ("fork_tbook", "   PowersKnown MaxPowerLevel PowerPoints\n0 1 1 2\n"),
            ("fork_tpowers", "   Level FeatID RealSpellID\n0 1 0 5\n1 2 1 6\n"),
            ("fork_powers", "   Spell Script Augment\n0 5 x 0\n"),
            ("fork_psifeats", "   Feat Points\n0 0 2\n"));
        if (!ForkPsionics.On(w)) return;
        c.Abilities[5] = 13;                                           // the blank creature is a dwarf: 2 less
        c.Locals.Ints["HasTalent"] = 1;
        c.Feats.Add(0);
        Assert.Equal(new[] { 5 }, ForkChoice.Options(w, c, 0).Select(o => o.Value).ToArray());   // 1st-level powers only
        Assert.True(ForkChoice.Pick(w, c, "Talent", [5]));
        Assert.Equal(1, ForkPsionics.TalentOnly(w, c));
        Assert.Equal(1, ForkPsionics.ManifesterLevel(w, c, 1));
        Assert.Equal(2, ForkPsionics.MaxPoints(w, c));                 // the feat's two, none of the class's
        Assert.Equal(1, ForkPsionics.PowerLevel(w, c, 1, 5));
        Assert.Equal((1, 2), (ForkPsionics.MaxPowerLevel(w, c, 1), ForkPsionics.PointsLeft(w, c)));
        Assert.NotNull(ForkPsionics.FindPowerOf(w, c, 1, 5));
    }
}
