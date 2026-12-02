using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Race looks: kept skeleton bodies and hidden parts (request 20), race heads and starting looks (request 21).</summary>
public class ForkRaceLooksTests
{
    static TwoDA Table(string text) => TwoDA.Parse(System.Text.Encoding.ASCII.GetBytes("2DA V2.0\n\n" + text));

    [Fact]
    public void AnAppearanceKeepsItsBodyAndHidesItsLegs()
    {
        var appearance = Table("LABEL RACE MODELTYPE ForkKeepBody ForkHideParts\n" +
                               "0 Human h P **** ****\n" +
                               "1 Centaur cen P 1 \"pelvis;legs;feet\"\n" +
                               "2 Odd h P 0 \"HandR;wings;belt\"\n");
        Assert.False(ForkRaceLooks.KeepsBody(appearance, 0));
        Assert.Empty(ForkRaceLooks.HiddenParts(appearance, 0));
        Assert.True(ForkRaceLooks.KeepsBody(appearance, 1));
        Assert.Equal(new[] { "footl", "footr", "legl", "legr", "pelvis", "shinl", "shinr" }, ForkRaceLooks.HiddenParts(appearance, 1).OrderBy(x => x));
        Assert.False(ForkRaceLooks.KeepsBody(appearance, 2));
        Assert.Equal(new[] { "belt", "handr" }, ForkRaceLooks.HiddenParts(appearance, 2).OrderBy(x => x));   // unknown names ignored
    }

    [Fact]
    public void AnAppearanceCanWearOneGendersPartsForBoth()
    {
        var appearance = Table("LABEL RACE MODELTYPE ForkPartGender\n0 Human h P ****\n1 Gith q P m\n2 Other o P F\n");
        Assert.Equal(('m', 'f'), (ForkRaceLooks.PartGender(appearance, 0, 0), ForkRaceLooks.PartGender(appearance, 0, 1)));
        Assert.Equal(('m', 'm'), (ForkRaceLooks.PartGender(appearance, 1, 0), ForkRaceLooks.PartGender(appearance, 1, 1)));
        Assert.Equal('f', ForkRaceLooks.PartGender(appearance, 2, 0));
    }

    [Fact]
    public void ARaceHasItsOwnStartingHairAndTattooColours()
    {
        // request 320
        var t = Table("LABEL Race Gender Heads Head Skin Wings Tail Scale Hair Tattoo1 Tattoo2\n" +
                      "0 Drow 40 **** **** **** **** **** **** **** 16 **** ****\n" +
                      "1 Painted 41 **** **** **** 3 **** **** **** 0 7 9\n");
        var colors = new[] { 1, 2, 3, 4 };
        int wings = 0, tail = 0;
        ForkRaceLooks.ApplyDefaults(t, 40, 0, new[] { 1 }, new[] { 1 }, colors, ref wings, ref tail);
        Assert.Equal(new[] { 1, 16, 3, 4 }, colors);
        ForkRaceLooks.ApplyDefaults(t, 41, 1, new[] { 1 }, new[] { 1 }, colors, ref wings, ref tail);
        Assert.Equal(new[] { 3, 0, 7, 9 }, colors);
        var old = Table("LABEL Race Gender Heads Head Skin Wings Tail Scale\n0 Drow 40 **** **** **** 5 **** **** ****\n");
        ForkRaceLooks.ApplyDefaults(old, 40, 0, new[] { 1 }, new[] { 1 }, colors, ref wings, ref tail);
        Assert.Equal(new[] { 5, 0, 7, 9 }, colors);                                  // a table without the columns: as before
    }

    [Fact]
    public void AnAppearanceCanKeepItsOwnPartsOverArmour()
    {
        var appearance = Table("LABEL RACE MODELTYPE ForkOwnParts\n0 Human h P ****\n1 Owl e P feet;shinr;shinl;nonsense\n2 Bull h P legs\n");
        Assert.Empty(ForkRaceLooks.OwnParts(appearance, 0));
        Assert.Equal(new[] { "footl", "footr", "shinl", "shinr" }, ForkRaceLooks.OwnParts(appearance, 1).OrderBy(p => p));
        Assert.Equal(4, ForkRaceLooks.OwnParts(appearance, 2).Count);
        Assert.Empty(ForkRaceLooks.HiddenParts(appearance, 1));
    }

    [Fact]
    public void APartialPackFallsBackToTheCreaturesOwnBodyParts()
    {
        var appearance = Table("LABEL RACE MODELTYPE ForkPartGender\n0 Human h P ****\n1 Lizard 9 P m\n");
        Assert.False(ForkRaceLooks.HasPartialParts(appearance, 0));
        Assert.True(ForkRaceLooks.HasPartialParts(appearance, 1));
        Assert.Equal(new[] { 2, 1 }, ForkRaceLooks.PartNumbers(false, 2, 235));      // other rows: as before
        Assert.Equal(new[] { 2, 235, 1 }, ForkRaceLooks.PartNumbers(true, 2, 235));
        Assert.Equal(new[] { 1, 235 }, ForkRaceLooks.PartNumbers(true, 1, 235));
        Assert.Equal(new[] { 7, 1 }, ForkRaceLooks.PartNumbers(true, 7, 0));         // no body part there (belt)
        Assert.Equal(new[] { 235, 1 }, ForkRaceLooks.PartNumbers(true, 235, 235));
    }

    [Fact]
    public void ARaceChoosesAmongItsOwnHeads()
    {
        var t = Table("LABEL Race Gender Heads Head Skin Wings Tail Scale\n" +
                      "0 Lamia 30 **** 1;40-42 41 12 **** 3 1.2\n" +
                      "1 LamiaF 30 1 50;51 51 **** **** **** ****\n" +
                      "2 Ghost 31 **** 99 **** **** **** **** ****\n");
        var existing = new[] { 1, 2, 3, 40, 41, 51 };
        Assert.Equal(new[] { 1, 40, 41 }, ForkRaceLooks.Heads(t, 30, 0, existing));
        Assert.Equal(new[] { 51 }, ForkRaceLooks.Heads(t, 30, 1, existing));          // the gender's own row wins
        Assert.Equal(existing, ForkRaceLooks.Heads(t, 31, 0, existing));              // its heads aren't installed: all stay
        Assert.Equal(existing, ForkRaceLooks.Heads(t, 6, 0, existing));               // no row: as before

        var parts = new[] { 1, 1, 1 };
        var colors = new[] { 0, 5, 0, 0 };
        int wings = 0, tail = 0;
        ForkRaceLooks.ApplyDefaults(t, 30, 0, ForkRaceLooks.Heads(t, 30, 0, existing), parts, colors, ref wings, ref tail);
        Assert.Equal(41, parts[0]);
        Assert.Equal(new[] { 12, 5, 0, 0 }, colors);
        Assert.Equal((0, 3), (wings, tail));
        Assert.Equal(1.2f, ForkRaceLooks.Defaults(t, 30, 0).Scale);

        parts[0] = 1;
        ForkRaceLooks.ApplyDefaults(t, 30, 1, new[] { 51 }, parts, colors, ref wings, ref tail);
        Assert.Equal(51, parts[0]);
        Assert.Null(ForkRaceLooks.Defaults(t, 30, 1).Scale);
        Assert.Equal(new[] { 3, 4, 5, 9 }, ForkRaceLooks.Numbers("3-5; 9,x").OrderBy(x => x));
    }
}
