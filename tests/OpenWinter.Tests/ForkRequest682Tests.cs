using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 682: a cleared spellbook is chosen again without a level.</summary>
public class ForkRequest682Tests
{
    const int Sorcerer = 9;

    [DataFact]
    public void ASorcerersSpellsAreForgottenAndOwedAgain()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Mind");
        var w = f.Server.World;
        var c = session.Creature!;
        c.Classes.Clear();
        var cc = new CreatureClass { Class = Sorcerer, Level = 4 };
        c.Classes.Add(cc);
        c.Abilities[NwRules.AbilityCha] = 18;
        int old = CreatureRules.ClassSpellsFor(w, c, Sorcerer, 1).First();
        cc.KnownSpells[1].Add(old);

        Assert.True(SpellbookReset.Clear(w, c, cc));
        Assert.All(cc.KnownSpells, l => Assert.Empty(l));
        var (levels, advanced, _) = SpellbookReset.Owed(w, c, cc);
        Assert.Equal(0, advanced);
        var first = levels.First(l => l.Level == 1);
        Assert.Equal(ProgressionRules.KnownCount(w, Sorcerer, 4, 1, c), first.Count);
        Assert.False(SpellbookReset.Learn(w, c, cc, first.Choices.Take(first.Count + 1).ToList()));   // too many
        Assert.Empty(cc.KnownSpells[1]);
        Assert.True(SpellbookReset.Learn(w, c, cc, first.Choices.Take(first.Count).ToList()));
        Assert.Equal(first.Count, cc.KnownSpells[1].Count);
        Assert.DoesNotContain(SpellbookReset.Owed(w, c, cc).Levels, l => l.Level == 1);
        Assert.False(SpellbookReset.Has(w, 4));                  // a fighter has no book
    }
}
