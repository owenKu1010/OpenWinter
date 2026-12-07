using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 592: fork_template ClassBan and NoMagicItems.</summary>
public class ForkTemplateBansTests
{
    const int Wizard = 10, Fighter = 4, Cleric = 2;

    static World Make()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var source = new MemorySource("r592");
        source.Set(ResKey.Of(ForkTemplates.Table, ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n    Label ClassBan NoMagicItems\r\n0   deadcult arcane;4 ****\r\n1   musk **** 1\r\n"));
        rm.AddFirst(source);
        return new World(rm);
    }

    [DataFact]
    public void ATemplateBansClassesAndMagicItems()
    {
        var w = Make();
        var c = new Creature();
        w.Register(c);
        Assert.Null(ForkTemplates.ClassRefusal(w, c, Wizard));
        c.Locals.Strings[ForkTemplates.ListLocal] = "deadcult";
        Assert.NotNull(ForkTemplates.ClassRefusal(w, c, Wizard));      // arcane
        Assert.NotNull(ForkTemplates.ClassRefusal(w, c, Fighter));     // by row
        Assert.Null(ForkTemplates.ClassRefusal(w, c, Cleric));

        var magic = new Item { BaseItem = 1 };
        magic.Properties.Add(new ItemProperty { Type = 0, CostTableValue = 1 });
        Assert.False(ForkTemplates.BarsMagicItem(w, c, magic));
        c.Locals.Strings[ForkTemplates.ListLocal] = "musk";
        Assert.True(ForkTemplates.BarsMagicItem(w, c, magic));
        Assert.False(ForkTemplates.BarsMagicItem(w, c, new Item { BaseItem = 1 }));   // not magic
    }
}
