using System.Text;
using System.Text.Json;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Requests 549, 554, the client's half: the choice a class card of the level-up window carries before the first level.</summary>
public class ClassChoiceTests
{
    const int TemplateClass = 901, ElementClass = 9;

    static (World W, Creature C) Stage()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame();
        var src = new MemorySource("classchoice");
        void Put(string name, string body) => src.Set(ResKey.Of(name, ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n" + body));
        Put(ForkTemplateClass.Table, $"   Class Template Levels Stage Empty GateLocal GateFrom Variants\n0 {TemplateClass} HalfDragon 2 Hd 1 **** 2 Black;Blue\n");
        Put("fork_elemcaster", $"   Class Elements Opposed\n0 {ElementClass} **** air:earth;earth:air;fire:water;water:fire\n");
        Put("fork_sect", $"   Class Label Name Elements S0 S1\n0 {ElementClass} Rain Rain water 10 11\n1 {ElementClass} Eye Eye air;earth 20 21\n");
        rm.AddFirst(src);
        rm.ClearCaches();
        var w = new World(rm);
        w.Register(w.Module);
        var c = w.Creatures.FromTemplate(new GffStruct());
        w.Register(c);
        return (w, c);
    }

    [Fact]
    public void AClassCardCarriesTheChoiceUntilItIsMade()
    {
        var (w, c) = Stage();
        var t = JsonSerializer.SerializeToElement(ClassChoice.Of(w, c, TemplateClass));
        Assert.Equal("template", t.GetProperty("kind").GetString());
        Assert.Equal(["Black", "Blue"], t.GetProperty("options").EnumerateArray().Select(x => x.GetString()).ToArray());
        // request 635: the screen shows names, the tags are what is sent back
        Assert.Equal(new[] { "黑龙", "蓝龙" }, t.GetProperty("names").EnumerateArray().Select(n => n.GetString()!).ToArray());
        Assert.False(ClassChoice.Pick(w, c, TemplateClass, "template", "Pink", "", ""));
        Assert.True(ClassChoice.Pick(w, c, TemplateClass, "template", "Blue", "", ""));
        Assert.Null(ClassChoice.Of(w, c, TemplateClass));
        Assert.Equal("Blue", ForkTemplateClass.Picked(w, c, TemplateClass));

        var e = JsonSerializer.SerializeToElement(ClassChoice.Of(w, c, ElementClass));
        Assert.Equal("element", e.GetProperty("kind").GetString());
        var sects = e.GetProperty("sects").EnumerateArray().ToList();
        Assert.Equal(2, sects.Count);
        Assert.False(ClassChoice.Pick(w, c, ElementClass, "element", "", "Rain", "fire"));    // not an element of that sect
        Assert.True(ClassChoice.Pick(w, c, ElementClass, "element", "", "Rain", "water"));
        Assert.Null(ClassChoice.Of(w, c, ElementClass));
        Assert.Null(ClassChoice.Of(w, c, 0));                                                   // a class with neither
    }
}
