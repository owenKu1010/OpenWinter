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
        ForkBeholderTests.Table(w, ForkSpellThematics.Parts,
            "  Slot Label Name Head Hand Ground CastHand Model Sound Vfx\n0 CAST fire Fire h1 h2 **** **** **** **** ****\n1 PROJ fire Fire **** **** **** **** vpr_x spr_x ****\n2 IMPACT fire Fire **** **** **** **** **** **** 61\n");
        ForkBeholderTests.Table(w, ForkSpellThematics.Table, "  Label Name Cast Proj Impact\n0 fire Fire 0 1 2\n");
        Assert.Equal("own", ForkSpellThematics.Look(w, pc, ForkSpellThematics.Cast, "Head", "own"));
        Assert.NotNull(ForkSpellThematics.ChooseTheme(w, pc, 5));
        Assert.NotNull(ForkSpellThematics.ChoosePart(w, pc, ForkSpellThematics.Cast, 1));  // a projectile row
        Assert.Null(ForkSpellThematics.ChooseTheme(w, pc, 0));
        Assert.Equal("h1", ForkSpellThematics.Look(w, pc, ForkSpellThematics.Cast, "Head", "own"));
        Assert.Equal("own", ForkSpellThematics.Look(w, pc, ForkSpellThematics.Cast, "Ground", "own"));
        Assert.Equal("vpr_x", ForkSpellThematics.Missile(w, pc.Id));
        ForkSpellThematics.Hit(w, pc, pc, pc.Location);
        Assert.Null(ForkSpellThematics.ChoosePart(w, pc, ForkSpellThematics.Projectile, -1));
        Assert.Null(ForkSpellThematics.Missile(w, pc.Id));
        var state = System.Text.Json.JsonSerializer.Serialize(ForkSpellThematics.State(w, pc));
        Assert.Contains("\"chosen\":107", state);
        Assert.Contains("\"slot\":\"impact\",\"chosen\":2", state);
    }
}
