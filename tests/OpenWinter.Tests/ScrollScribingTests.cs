using OpenWinter.Aurora.Formats;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// A wizard learns from scrolls up to the spell level it can cast: prestige classes that advance its casting count,
/// as they do for the spells picked at level up and for its spells per day.
/// </summary>
public class ScrollScribingTests
{
    const int Wizard = NwRules.ClassWizard, PaleMaster = 34;

    static (World, Creature) WizardOf(int level, int paleMaster)
    {
        var w = new World(TestData.Module);
        var result = CharacterFactory.Build(w, ProgressionTests.Spec(w, 6, Wizard));
        Assert.True(result.Ok, string.Join("; ", result.Errors));
        var c = w.Creatures.FromTemplate(Gff.Read(Gff.Write(result.Bic!, "BIC ")));
        w.Register(c);
        c.Classes[0].Level = level;
        if (paleMaster > 0) c.Classes.Add(new CreatureClass { Class = PaleMaster, Level = paleMaster });
        c.Abilities[NwRules.AbilityInt] = 18;
        return (w, c);
    }

    /// <summary>A scroll of a wizard spell of the level, whatever the module's blueprints are called.</summary>
    static Item Scroll(World w, Creature c, int level)
    {
        for (int n = 1; n < 20; n++)
        {
            var item = w.Inventory.CreateOn($"nw_it_sparscr{level}{n:00}", c, 1, "");
            if (item == null) continue;
            int spell = ArchvSpellbook.ScrollSpell(w, item);
            if (spell >= 0 && CreatureRules.SpellLevelFor(w, c, Wizard, spell) == level
                && !c.Classes[0].KnownSpells[level].Contains(spell)) return item;
        }
        throw new InvalidOperationException($"no level {level} scroll");
    }

    [DataTheory]
    [InlineData(6, 0, 3, true)]
    [InlineData(6, 0, 4, false)]  // Wizard 6 casts level 3 spells.
    [InlineData(7, 0, 4, true)]
    [InlineData(6, 1, 4, true)]   // Pale Master 1 makes it caster level 7.
    [InlineData(6, 2, 5, false)]
    [InlineData(6, 5, 5, true)]   // Pale Master 1, 3 and 5: caster level 9.
    public void TheCasterLevelDecidesHowHighAScrollCanBeLearnt(int wizard, int paleMaster, int spellLevel, bool learns)
    {
        var (w, c) = WizardOf(wizard, paleMaster);
        var scroll = Scroll(w, c, spellLevel);
        Assert.Equal(learns, ScrollScribing.Candidates(w, c, scroll).Any(x => x.Class == Wizard));
        var (ok, message) = ScrollScribing.Scribe(w, c, scroll, Wizard);
        Assert.True(learns == ok, message);
        Assert.Equal(learns, c.Classes[0].KnownSpells[spellLevel].Contains(ArchvSpellbook.ScrollSpell(w, scroll)));
    }
}
