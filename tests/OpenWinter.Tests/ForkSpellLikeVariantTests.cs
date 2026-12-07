using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 617: fork_spelllike columns Variant, Req, Swift, Per, Pool and the formulas in Uses and CL.</summary>
public class ForkSpellLikeVariantTests
{
    const int Wizard = 10, Paladin = 6, Darkness = 36, Light = 0, Daze = 1;

    // Row 0: a variant, uses 1 + the Intelligence modifier, swift, shared with row 1. Row 2: a week, paladin level / 3 uses. Row 3: needs Paladin:6.
    const string Table = "    Race Feat Spell AtWill Uses CL DcAbility MinHD Variant Req Swift Per Pool\n"
        + "0   **** **** 36 0 1+INT Wizard 3 **** Stunt **** 1 **** Tricks\n"
        + "1   **** **** 0 0 1+INT Wizard 3 **** Stunt **** 1 **** Tricks\n"
        + "2   **** **** 1 0 Paladin/3 Paladin 5 **** Breaker **** **** week ****\n"
        + "3   **** **** 36 1 **** **** **** **** Stunt Paladin:6 **** **** ****\n";

    static World Make()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var source = new MemorySource("r617");
        source.Set(ResKey.Of(ForkSpellLikeTable.Table, ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n" + Table.Replace("\n", "\r\n")));
        rm.AddFirst(source);
        return new World(rm);
    }

    static Creature Member(World w, int wizard, int paladin, params string[] variants)
    {
        var c = new Creature { Race = 6 };
        if (wizard > 0) c.Classes.Add(new CreatureClass { Class = Wizard, Level = wizard });
        if (paladin > 0) c.Classes.Add(new CreatureClass { Class = Paladin, Level = paladin });
        for (int a = 0; a < 6; a++) c.Abilities[a] = 10;
        c.Abilities[3] = 16;                                                     // Intelligence 16: +3
        w.Register(c);
        c.MaxHitPoints = c.CurrentHitPoints = 20;
        c.RulesInitialised = true;
        c.Locals.Strings[ForkVariants.Local + Wizard] = string.Join(';', variants);
        return c;
    }

    [DataFact]
    public void AVariantAndARequirementGateTheRowsAndUsesAreAFormula()
    {
        var w = Make();
        var c = Member(w, 5, 0);
        ForkSpellLikeTable.Sync(w, c);
        Assert.Empty(c.SpellAbilities);                                           // took nothing
        c = Member(w, 5, 0, "Stunt");
        ForkSpellLikeTable.Sync(w, c);
        Assert.Equal(4, c.SpellAbilities.Count(a => a.Spell == Darkness && a.TableRow == 0));   // 1 + Int modifier 3
        Assert.Equal(4, c.SpellAbilities.Count(a => a.Spell == Light));
        Assert.All(c.SpellAbilities.Where(a => a.TableRow <= 1), a => { Assert.True(a.Swift); Assert.Equal(5, a.CasterLevel); });
        Assert.DoesNotContain(c.SpellAbilities, a => a.TableRow == 3);           // Paladin:6 not met
        var p = Member(w, 5, 6, "Stunt");
        ForkSpellLikeTable.Sync(w, p);
        Assert.Contains(p.SpellAbilities, a => a.TableRow == 3 && a.AtWill);
    }

    [DataFact]
    public void APoolSpendsOneOfEveryRowAndAWeeklyUseDoesNotComeBackWithARest()
    {
        var w = Make();
        var c = Member(w, 5, 3, "Stunt", "Breaker");
        ForkSpellLikeTable.Sync(w, c);
        Assert.Equal(1, c.SpellAbilities.Count(a => a.TableRow == 2));            // Paladin 3 / 3 = 1 use
        var first = c.SpellAbilities.First(a => a.TableRow == 0);
        first.Ready = false; ForkSpellLikeTable.Spent(w, c, first);
        Assert.Equal(3, c.SpellAbilities.Count(a => a.TableRow == 0 && a.Ready));
        Assert.Equal(3, c.SpellAbilities.Count(a => a.TableRow == 1 && a.Ready));  // the pool-mate lost one too
        var weekly = c.SpellAbilities.First(a => a.TableRow == 2);
        Assert.True(weekly.Weekly);
        weekly.Ready = false; ForkSpellLikeTable.Spent(w, c, weekly);
        CreatureRules.RestoreSpells(w, c);
        Assert.Equal(4, c.SpellAbilities.Count(a => a.TableRow == 0 && a.Ready));  // the day's uses come back
        Assert.False(weekly.Ready);                                                // the week's has not
        w.Clock.AddMilliseconds(7 * 24 * w.Clock.HourMs + 1000);
        CreatureRules.RestoreSpells(w, c);
        Assert.True(weekly.Ready);
    }
}
