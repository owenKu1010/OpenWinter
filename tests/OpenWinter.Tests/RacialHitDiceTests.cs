using System.Text.Json;
using OpenWinter.Client.Gameplay.Logic;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>The level-up windows offer only the racial class while racial Hit Dice are owed (a black dragon: 4 in Dragon).</summary>
public class RacialHitDiceTests
{
    static string Ecl(int row, string column) => (row, column) switch
    {
        (282, "RaceHD") => "4", (282, "RaceClass") => "18",
        (260, "RaceHD") => "2", (260, "RaceClass") => "15",
        _ => "****",
    };

    static JsonElement Summary(int race, string levels) => JsonDocument.Parse($$"""
        { "race": {{race}}, "classLevels": [{{levels}}],
          "classes": [ { "id": 4, "available": true, "reasons": [] }, { "id": 18, "available": true, "reasons": [] },
                       { "id": 15, "available": true, "reasons": [] }, { "id": 10, "available": false, "reasons": ["Needs Int 11"] } ] }
        """).RootElement;

    static bool Open(JsonElement s, int id) => s.GetProperty("classes").EnumerateArray().Single(c => c.GetProperty("id").GetInt32() == id).GetProperty("available").GetBoolean();

    [Fact]
    public void OwedRacialLevelsLeaveOnlyTheRacialClass()
    {
        var locked = RacialHitDice.Lock(Summary(282, """{ "id": 18, "level": 1 }"""), Ecl, (left, cls) => $"{left} of {cls}", out int racial);
        Assert.Equal(18, racial);
        Assert.True(Open(locked, 18));
        Assert.False(Open(locked, 4));
        Assert.Contains("3 of 18", locked.GetProperty("classes")[0].GetProperty("reasons")[0].GetString());
        Assert.Single(locked.GetProperty("classes")[3].GetProperty("reasons").EnumerateArray());   // a closed class keeps its own reasons

        // A race with 2 in Monstrous Humanoid (260), none taken yet.
        RacialHitDice.Lock(Summary(260, ""), Ecl, (_, _) => "", out racial);
        Assert.Equal(15, racial);
    }

    [Fact]
    public void NothingChangesOnceTheyAreTaken()
    {
        var s = Summary(282, """{ "id": 18, "level": 4 }""");
        var after = RacialHitDice.Lock(s, Ecl, (_, _) => "", out int racial);
        Assert.Equal(-1, racial);
        Assert.True(Open(after, 4));
        RacialHitDice.Lock(Summary(6, ""), Ecl, (_, _) => "", out racial);      // a race without racial Hit Dice
        Assert.Equal(-1, racial);
        Assert.Equal((-1, 0), RacialHitDice.Owed(0, 18, []));
    }
}
