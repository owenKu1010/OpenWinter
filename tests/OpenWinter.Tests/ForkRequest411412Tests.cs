using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Skills;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Requests 411 (OpenWinter.NoAir: a slime cloud with no air to breathe) and 412 (fork_spelllike.2da: at-will spell-like abilities from race or feat).</summary>
public class ForkRequest411412Tests
{
    const int Human = 6, Wizard = 10, Darkness = 36, Light = 0, Feat = 39041;

    static World Make(string? table = null, bool classic = false)
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        if (table != null)
        {
            var source = new MemorySource("r412");
            source.Set(ResKey.Of(ForkSpellLikeTable.Table, ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n" + table.Replace("\n", "\r\n")));
            rm.AddFirst(source);
        }
        var w = new World(rm);
        if (classic) w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        return w;
    }

    static Creature Member(World w, int race = Human, int levels = 5)
    {
        var c = new Creature { Race = (ushort)race };
        c.Classes.Add(new CreatureClass { Class = Wizard, Level = levels });
        for (int a = 0; a < 6; a++) c.Abilities[a] = 10;
        c.Abilities[NwRules.AbilityCon] = 12;
        w.Register(c);
        c.MaxHitPoints = c.CurrentHitPoints = 20;
        c.RulesInitialised = true;
        return c;
    }

    [DataFact]
    public void ATableRowGivesAtWillAndDailyAbilitiesAndTakesThemBack()
    {
        var w = Make($"    Race Feat Spell AtWill Uses CL DcAbility MinHD\n0   {Human} **** {Darkness} 1 **** 16 5 ****\n1   **** {Feat} {Light} 0 2 **** **** 9\n");
        var c = Member(w);
        ForkSpellLikeTable.Sync(w, c);
        var atWill = Assert.Single(c.SpellAbilities, a => a.Spell == Darkness);
        Assert.True(atWill.AtWill);
        Assert.Equal(16, atWill.CasterLevel);
        Assert.Equal(5, atWill.DcAbility);
        Assert.DoesNotContain(c.SpellAbilities, a => a.Spell == Light);       // no feat yet

        c.Feats.Add(Feat);
        ForkSpellLikeTable.Sync(w, c);
        Assert.DoesNotContain(c.SpellAbilities, a => a.Spell == Light);       // not enough hit dice
        c.Classes[0].Level = 9;
        ForkSpellLikeTable.Sync(w, c);
        Assert.Equal(2, c.SpellAbilities.Count(a => a.Spell == Light && !a.AtWill));
        ForkSpellLikeTable.Sync(w, c);                                         // looking again adds nothing
        Assert.Equal(3, c.SpellAbilities.Count);

        for (int i = 0; i < 5; i++) CreatureRules.SpendSpell(w, c, Darkness);
        Assert.True(atWill.Ready);                                             // at will: never spent
        CreatureRules.SpendSpell(w, c, Light);
        Assert.Single(c.SpellAbilities, a => a.Spell == Light && a.Ready);
        Assert.Equal(1, CreatureRules.SpellCount(w, c, Light));
        CreatureRules.RestoreSpells(w, c);
        Assert.All(c.SpellAbilities, a => Assert.True(a.Ready));

        c.Feats.Remove(Feat);
        ForkSpellLikeTable.Sync(w, c);
        Assert.Single(c.SpellAbilities);
        c.Race = 1;
        ForkSpellLikeTable.Sync(w, c);
        Assert.Empty(c.SpellAbilities);
    }

    [DataFact]
    public void ClassicRulesGiveNothingAndTheCastUsesTheRowsAbilityForTheSaveDc()
    {
        var w = Make($"    Race Feat Spell AtWill Uses CL DcAbility MinHD\n0   {Human} **** {Darkness} 1 **** 16 5 ****\n", classic: true);
        var c = Member(w);
        ForkSpellLikeTable.Sync(w, c);
        Assert.Empty(c.SpellAbilities);

        var pnp = Make($"    Race Feat Spell AtWill Uses CL DcAbility MinHD\n0   {Human} **** {Darkness} 1 **** 16 4 ****\n");
        var d = Member(pnp);
        d.Abilities[NwRules.AbilityCha] = 10; d.Abilities[NwRules.AbilityWis] = 20;
        ForkSpellLikeTable.Sync(pnp, d);
        int innate = pnp.Resources.TwoDA("spells").GetInt(Darkness, "Innate");
        d.LastSpell = new SpellCastInfo { SpellId = Darkness, SpellLike = true, SlaDcAbility = d.SpellAbilities[0].DcAbility };
        Assert.Equal(10 + innate + 5, CreatureRules.SpellSaveDC(pnp, d));      // Wisdom 20, not Charisma 10
        d.LastSpell = new SpellCastInfo { SpellId = Darkness, SpellLike = true };
        Assert.Equal(10 + innate, CreatureRules.SpellSaveDC(pnp, d));
    }

    [DataFact]
    public void NoAirMakesAnAirBreatherHoldItsBreathThenSuffocateAndLetsItGoWhenTheTimeIsUp()
    {
        var w = Make();
        var area = new OpenWinter.Game.Areas.Area { Width = 1, Height = 1 };
        w.Register(area); w.Areas.Add(area);
        var c = Member(w); var undead = Member(w, race: 24); var fish = Member(w);
        fish.Locals.Ints["OW_WATERBREATH"] = 1;
        foreach (var x in new[] { c, undead, fish }) w.AddToArea(x, area, default, 0);

        Assert.Equal(SwimmingSystem.NoAirGiven, SwimmingSystem.NoAir(w, c, 30));
        Assert.Equal(SwimmingSystem.NoAirNotApplicable, SwimmingSystem.NoAir(w, undead, 30));
        Assert.Equal(SwimmingSystem.NoAirNotApplicable, SwimmingSystem.NoAir(w, fish, 30));
        var swimming = w.System<SwimmingSystem>();
        swimming.Step(1);
        Assert.Equal(1, c.Locals.Ints.GetValueOrDefault(SwimmingSystem.LocalAirCount));
        Assert.False(undead.Locals.Ints.ContainsKey(SwimmingSystem.LocalAirCount));
        Assert.False(fish.Locals.Ints.ContainsKey(SwimmingSystem.LocalAirCount));
        for (int i = 1; i < 24; i++) swimming.AirlessRound(c, 1);
        Assert.Equal(0, c.Locals.Ints.GetValueOrDefault(CreatureRules.LocalDrowning));
        swimming.AirlessRound(c, 1);
        Assert.Equal(1, c.Locals.Ints.GetValueOrDefault(CreatureRules.LocalDrowning));

        for (int i = 0; i < 64; i++) w.Step(0.5f);
        swimming.Step(1);
        Assert.False(c.Locals.Ints.ContainsKey(SwimmingSystem.LocalAirCount));
        Assert.False(c.Locals.Ints.ContainsKey(CreatureRules.LocalDrowning));
        Assert.False(c.Locals.Ints.ContainsKey(SwimmingSystem.LocalNoAirUntil));

        var again = Member(w);                                                 // seconds 0 lets a creature breathe again
        w.AddToArea(again, area, default, 0);
        Assert.Equal(SwimmingSystem.NoAirGiven, SwimmingSystem.NoAir(w, again, 30));
        Assert.True(again.Locals.Ints.ContainsKey(SwimmingSystem.LocalNoAirUntil));
        Assert.Equal(SwimmingSystem.NoAirGiven, SwimmingSystem.NoAir(w, again, 0));
        Assert.False(again.Locals.Ints.ContainsKey(SwimmingSystem.LocalNoAirUntil));
    }

    [DataFact]
    public void ATemplateColumnGivesAbilitiesWithoutAMarkerFeat()
    {
        var w = Make($"    Race Feat Template Spell AtWill Uses CL DcAbility MinHD\n0   **** **** half_fey {Darkness} 0 3 HALF **** ****\n1   **** **** half_fey;other {Light} 1 **** **** **** ****\n");
        var c = Member(w, levels: 6);
        ForkSpellLikeTable.Sync(w, c);
        Assert.Empty(c.SpellAbilities);
        c.Locals.Strings[ForkTemplates.ListLocal] = "half_fey";
        ForkSpellLikeTable.Sync(w, c);
        Assert.Equal(3, c.SpellAbilities.Count(a => a.Spell == Darkness));      // all of the templates are needed for the second row
        Assert.DoesNotContain(c.SpellAbilities, a => a.Spell == Light);
        Assert.Equal(3, c.SpellAbilities.First().CasterLevel);
        c.Locals.Strings[ForkTemplates.ListLocal] = "half_fey;other";
        ForkSpellLikeTable.Sync(w, c);
        Assert.Contains(c.SpellAbilities, a => a.Spell == Light && a.AtWill);
        c.Locals.Strings.Remove(ForkTemplates.ListLocal);
        ForkSpellLikeTable.Sync(w, c);
        Assert.Empty(c.SpellAbilities);
    }
}
