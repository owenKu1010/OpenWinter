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

    static string Tlk(World w, uint strref) => ProgressionRules.StripColors(w.Resources.TlkString(strref));

    /// <summary>
    /// The original offers Learn on any scroll with a spell to a class that learns scrolls and says on use why it can't
    /// (dialog.tlk 68612 and its neighbours); the ring used to lose the entry, so players saw no way to learn at all.
    /// </summary>
    [DataFact]
    public void AScrollTooHighStillOffersLearningAndSaysWhy()
    {
        var (w, c) = WizardOf(6, 0);
        var scroll = Scroll(w, c, 4);
        Assert.DoesNotContain(ScrollScribing.Candidates(w, c, scroll), x => x.Class == Wizard);
        var offer = Assert.Single(ScrollScribing.Offers(w, c, scroll), x => x.Class == Wizard);
        Assert.Equal(-1, offer.Level);
        var (ok, message) = ScrollScribing.Scribe(w, c, scroll, Wizard);
        Assert.False(ok);
        Assert.Equal(Tlk(w, 68612), message);
        Assert.NotNull(w.Get(scroll.Id));
    }

    /// <summary>A specialist can't learn a scroll of its opposition school (dialog.tlk 68614).</summary>
    [DataFact]
    public void ASpecialistCannotLearnItsOppositionSchool()
    {
        var (w, c) = WizardOf(6, 0);
        var schools = w.Resources.TwoDA("spellschools");
        int Opposing(Item s) => Enumerable.Range(1, schools.RowCount - 1).FirstOrDefault(r =>
            schools.GetInt(r, "Opposition", -1) == Game.Spells.SpellTable.School(w, ArchvSpellbook.ScrollSpell(w, s)));
        // A scroll whose school some specialty opposes (abjuration and divination scrolls have none).
        var scroll = Enumerable.Range(1, 19).Select(n => w.Inventory.CreateOn($"nw_it_sparscr1{n:00}", c, 1, ""))
            .First(s => s != null && CreatureRules.SpellLevelFor(w, c, Wizard, ArchvSpellbook.ScrollSpell(w, s)) == 1
                && !c.Classes[0].KnownSpells[1].Contains(ArchvSpellbook.ScrollSpell(w, s)) && Opposing(s) > 0)!;
        int specialty = Opposing(scroll);
        Assert.True(ScrollScribing.Check(w, c, scroll, Wizard).Ok);
        c.Classes[0].School = specialty;
        c.Classes[0].Barred.Clear();
        var check = ScrollScribing.Check(w, c, scroll, Wizard);
        Assert.False(check.Ok);
        Assert.Equal(Tlk(w, 68614), check.Reason);
        Assert.Contains(ScrollScribing.Offers(w, c, scroll), x => x.Class == Wizard);
    }

    /// <summary>Without a class that learns scrolls the ring has no Learn entry.</summary>
    [DataFact]
    public void OnlyScrollLearnersAreOffered()
    {
        var (w, c) = WizardOf(6, 0);
        var scroll = Scroll(w, c, 1);
        c.Classes[0].Class = 4; // Fighter
        Assert.Empty(ScrollScribing.Offers(w, c, scroll));
    }
}
