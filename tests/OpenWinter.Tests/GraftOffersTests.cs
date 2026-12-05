using System.Text.Json;
using OpenWinter.Client.Gameplay.Logic;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>The graft panel reads the server's "graft-offers" notify (ForkGraftPanel.Offers) the way docs/NOTIFY.md names its fields.</summary>
public class GraftOffersTests
{
    const string Notify = """
    {"bearer":77,"gold":4200,"pool":1500,"fast":true,"job":-1,"removal":false,
     "offers":[
       {"graft":2,"label":"ABOLETH_ARM","name":"","kind":"ABOLETH","slot":"Arm","hp":10,"gold":6000,"xp":240,"fromPool":240,"hours":6,"code":-7,"missingSpell":-1,"spare":0,"suits":false},
       {"graft":1,"label":"ABOLETH_EYE","name":"Aboleth eye","kind":"ABOLETH","slot":"Eyes","hp":6,"gold":1800,"xp":72,"fromPool":72,"hours":3,"code":1,"missingSpell":-1,"spare":0,"suits":true},
       {"graft":7,"label":"ILLITHID_HEART","name":"Illithid heart","kind":"ILLITHID","slot":"Heart","hp":12,"gold":8000,"xp":320,"fromPool":0,"hours":8,"code":-13,"missingSpell":168,"spare":5,"suits":true}
     ],
     "worn":[{"graft":4,"label":"SILTHILAR_EYE","name":"Silthilar eye","slot":"Eyes","hp":3,"witherLeft":36}]}
    """;

    [Fact]
    public void ReadsEveryFieldAndPutsWhatCanStartFirst()
    {
        var o = GraftOffers.Parse(JsonDocument.Parse(Notify).RootElement);
        Assert.Equal(77u, o.Bearer);
        Assert.Equal(4200, o.Gold);
        Assert.Equal(1500, o.Pool);
        Assert.True(o.Fast);
        Assert.Equal(-1, o.Job);
        Assert.Equal([1, 2, 7], o.Offers.Select(x => x.Graft));
        Assert.True(o.Offers[0].Ready);
        var arm = o.Offers[1];
        Assert.False(arm.Suits);
        Assert.Equal((10, 6000, 240, 240, 6, -7), (arm.HitPoints, arm.Gold, arm.Xp, arm.FromPool, arm.Hours, arm.Code));
        var heart = o.Offers[2];
        Assert.Equal((168, 5), (heart.MissingSpell, heart.Spare));
        var worn = Assert.Single(o.WornGrafts);
        Assert.Equal((4, "Eyes", 3, 36), (worn.Graft, worn.Slot, worn.HitPoints, worn.WitherLeft));
    }

    [Fact]
    public void AMissingFieldIsHarmless()
    {
        var o = GraftOffers.Parse(JsonDocument.Parse("""{"offers":[{"graft":3}]}""").RootElement);
        Assert.Equal(-1, o.Job);
        Assert.Empty(o.WornGrafts);
        var only = Assert.Single(o.Offers);
        Assert.True(only.Suits);
        Assert.Equal(-1, only.MissingSpell);
        Assert.False(only.Ready);
    }

    [Fact]
    public void EveryRefusalCodeHasItsOwnText()
    {
        int[] codes = [0, -1, -2, -3, -4, -5, -6, -7, -8, -9, -10, -11, -12, -13, -14, -15, -16];
        var texts = codes.Select(GraftOffers.Reason).ToList();
        Assert.All(texts, t => Assert.False(string.IsNullOrEmpty(t)));
        Assert.Equal(texts.Count, texts.Distinct().Count());
        Assert.Equal("", GraftOffers.Reason(GraftOffers.Ok));
        Assert.Contains("{0}", GraftOffers.Reason(-13));
    }

    [Theory]
    [InlineData("HEAD", GraftOffers.Spot.Head)]
    [InlineData("Eyes", GraftOffers.Spot.Eyes)]
    [InlineData("ARMS", GraftOffers.Spot.Arms)]
    [InlineData("Hand", GraftOffers.Spot.Hands)]
    [InlineData("LEGS", GraftOffers.Spot.Legs)]
    [InlineData("Heart", GraftOffers.Spot.Chest)]
    [InlineData("SKIN", GraftOffers.Spot.Whole)]
    [InlineData("FLESH", GraftOffers.Spot.Whole)]
    [InlineData("", GraftOffers.Spot.None)]
    [InlineData("SOUL", GraftOffers.Spot.None)]
    public void ASlotIsDrawnWhereItsWordsSay(string slot, GraftOffers.Spot spot) => Assert.Equal(spot, GraftOffers.SpotOf(slot));

    [Theory]
    [InlineData("ABOLETH", "Aboleth grafts")]
    [InlineData("Illithid", "Illithid grafts")]
    [InlineData("MIND_FLAYER", "Illithid grafts")]
    [InlineData("SILTHILAR", "Silthilar grafts")]
    [InlineData("YUAN-TI", "Yuan-ti grafts")]
    [InlineData("KAORTI", "")]
    public void AKindIsNamedAsTheBookNamesIt(string kind, string key) => Assert.Equal(key, GraftOffers.KindKey(kind));

    [Fact]
    public void ALabelIsAlsoLookedUpAsWords()
    {
        Assert.Equal(["DARKSIGHT_EYES", "Darksight Eyes"], GraftOffers.NameKeys("DARKSIGHT_EYES"));
        Assert.Equal(["Inksac"], GraftOffers.NameKeys("Inksac"));
        Assert.Empty(GraftOffers.NameKeys(""));
    }

    [Fact]
    public void EveryPlaceHasItsOwnKey()
    {
        var keys = Enum.GetValues<GraftOffers.Spot>().Where(s => s != GraftOffers.Spot.None).Select(GraftOffers.SpotKey).ToList();
        Assert.All(keys, k => Assert.StartsWith("Body part: ", k));
        Assert.Equal(keys.Count, keys.Distinct().Count());
    }
}
