using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 686: Spell Thematics.</summary>
public class ForkSpellThematicsTests
{
    [DataFact]
    public void OneChosenSpellALevelAndAHarderRead()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Thematic");
        var w = f.Server.World;
        var pc = session.Creature!;
        const int wizard = 10, missile = 107, armor = 102;
        pc.Classes[0].Class = wizard;
        pc.Classes[0].KnownSpells[1].Add(missile);
        pc.Classes[0].KnownSpells[1].Add(armor);
        Assert.Equal(0, ForkSpellThematics.Dc(w, pc));
        Assert.NotNull(ForkSpellThematics.ChooseSpell(w, pc, missile));                    // no feat
        ForkBeholderTests.Table(w, "feat", "  LABEL\n0 other\n1 ZH_SpellThematics\n");
        pc.Feats.Add(1);
        Assert.Equal(4, ForkSpellThematics.Dc(w, pc));
        Assert.Equal(0, ForkSpellThematics.Bonus(w, pc, missile));
        Assert.Null(ForkSpellThematics.ChooseSpell(w, pc, missile));
        Assert.NotNull(ForkSpellThematics.ChooseSpell(w, pc, armor));                      // the level is taken
        Assert.Equal(1, ForkSpellThematics.Bonus(w, pc, missile));
        Assert.Equal(0, ForkSpellThematics.Bonus(w, pc, armor));
        ForkBeholderTests.Table(w, ForkSpellThematics.Table, "  Label Name Vfx\n0 storm Storm 197\n");
        Assert.NotNull(ForkSpellThematics.ChooseTheme(w, pc, 5));
        Assert.Null(ForkSpellThematics.ChooseTheme(w, pc, 0));
        ForkSpellThematics.Casting(w, pc);
        var state = System.Text.Json.JsonSerializer.Serialize(ForkSpellThematics.State(w, pc));
        Assert.Contains("\"chosen\":107", state);
        Assert.Contains("\"theme\":0", state);
    }
}
