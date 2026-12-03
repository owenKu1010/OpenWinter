using System.Text.Json;
using OpenWinter.Game;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 332 at character creation: the inherited templates a race may take (chargen-templates) and the template a new character carries.</summary>
public class ChargenTemplateTests
{
    static readonly string Table =
        "  Label Name Desc LA Kind Races Types Excludes\n" +
        "0 Celestial \"Celestial creature\" \"A short text\" 2 1 **** **** ****\n" +
        "1 DragonOnly **** **** 3 1 **** Dragon ****\n" +
        "2 Acquired **** **** 1 2 **** **** ****\n";

    static (ModuleTransitionTests.Fixture F, World W) Setup()
    {
        var f = new ModuleTransitionTests.Fixture();
        f.Join("Chargen");
        var w = f.Server.World; w.EnableScripts();
        var src = new OpenWinter.Game.Persistence.MemorySource("chargen332");
        src.Set(OpenWinter.Aurora.Resources.ResKey.Of(ForkTemplates.Table, OpenWinter.Aurora.Resources.ResType.TwoDA),
            System.Text.Encoding.ASCII.GetBytes("2DA V2.0\n\n" + Table));
        w.Resources.AddFirst(src); w.Resources.ClearCaches();
        return (f, w);
    }

    [DataFact]
    public void TheListHoldsInheritedTemplatesOnlyAndMarksTheOnesTheRaceCannotTake()
    {
        var (f, w) = Setup(); using var fx = f;
        var request = JsonSerializer.SerializeToElement(new { character = new { race = 6, gender = 0 } });
        var answer = JsonSerializer.SerializeToElement(ChargenRequests.Templates(w, request));
        Assert.True(answer.GetProperty("on").GetBoolean());
        var list = answer.GetProperty("templates").EnumerateArray().ToList();
        Assert.Equal(new[] { "Celestial", "DragonOnly" }, list.Select(t => t.GetProperty("label").GetString()).ToArray());
        Assert.True(list[0].GetProperty("ok").GetBoolean());
        Assert.Equal(2, list[0].GetProperty("la").GetInt32());
        Assert.Equal("Celestial creature", list[0].GetProperty("name").GetString());
        Assert.False(list[1].GetProperty("ok").GetBoolean());
        Assert.Equal("race", list[1].GetProperty("why").GetString());
    }

    [DataFact]
    public void ANewCharacterKeepsTheTemplateItAsksFor()
    {
        var json = JsonSerializer.SerializeToElement(new { template = "Celestial", race = 6 });
        Assert.Equal("Celestial", NewCharacter.FromJson(json).Template);
        var back = JsonSerializer.SerializeToElement(NewCharacter.FromJson(json).ToJson());
        Assert.Equal("Celestial", back.GetProperty("template").GetString());
    }
}
