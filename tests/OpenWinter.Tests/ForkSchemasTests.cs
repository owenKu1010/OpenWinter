using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Skills;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>接口 585: who may use a minor schema (MoE p.122).</summary>
public class ForkSchemasTests
{
    const int Wizard = 10, Cleric = 2, MageArmor = 102;

    static (World W, Creature C, int Row) Make(int cls)
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var w = new World(rm);
        var c = new Creature();
        c.Classes.Add(new CreatureClass { Class = cls, Level = 5 });
        var iprp = w.Resources.TwoDA("iprp_spells");
        int row = Enumerable.Range(0, iprp.RowCount).First(r => iprp.GetInt(r, "SpellIndex", -1) == MageArmor);
        return (w, c, row);
    }

    static Item Schema(int row, int level)
    {
        var item = new Item { BaseItem = 46, StackSize = 1, ResRef = "t", Tag = "t" };
        item.Properties.Add(new OpenWinter.Game.Scripting.ItemProperty { Type = 15, SubType = row });
        item.Locals.Ints[ForkSchemas.Local] = level;
        return item;
    }

    [DataFact]
    public void ASchemaIsUsedOnlyByWhoseListHasItsSpellAndWhoCanReadIt()
    {
        var (w, c, row) = Make(Cleric);                              // mage armor is not on a cleric's list
        c.Skills[SkillIds.Spellcraft] = 40;
        var schema = Schema(row, 1);
        Assert.True(ForkSchemas.Barred(w, c, schema));
        Assert.False(ForkSchemas.Use(w, c, schema));
        Assert.False(ForkSchemas.Barred(w, c, new Item { BaseItem = 46, StackSize = 1, ResRef = "t", Tag = "t" }));   // not a schema: nobody is held back
        Assert.True(ForkSchemas.Use(w, c, new Item { BaseItem = 46, StackSize = 1, ResRef = "t", Tag = "t" }));

        var (w2, wizard, row2) = Make(Wizard);
        var plain = Schema(row2, 1);
        Assert.False(ForkSchemas.Barred(w2, wizard, plain));         // asking only judges: it is on its list and not yet tried
        Assert.False(plain.Locals.Strings.ContainsKey(ForkSchemas.ReadLocal));   // and nothing was rolled or written
        Assert.False(ForkSchemas.Use(w2, wizard, plain));            // on its list, but untrained in Spellcraft: it can't read it (DC 21)
        Assert.True(ForkSchemas.Barred(w2, wizard, plain));          // and now it is barred until it trains
        wizard.Skills[SkillIds.Spellcraft] = 40;
        var easy = Schema(row2, 1);
        Assert.True(ForkSchemas.Use(w2, wizard, easy));              // read: DC 21 against +40
        Assert.Contains("|" + wizard.Id + "|", easy.Locals.Strings[ForkSchemas.ReadLocal]);
        Assert.False(ForkSchemas.Barred(w2, wizard, easy));
        Assert.True(ForkSchemas.Use(w2, wizard, easy));              // once read, free

        var (w3, novice, row3) = Make(Wizard);
        novice.Skills[SkillIds.Spellcraft] = 1;
        var hard = Schema(row3, 9);                                  // DC 29 against about +1
        Assert.False(ForkSchemas.Use(w3, novice, hard));
        Assert.True(ForkSchemas.Barred(w3, novice, hard));
        Assert.False(ForkSchemas.Use(w3, novice, hard));             // no second try at the same Spellcraft
        novice.Skills[SkillIds.Spellcraft] = 60;
        Assert.False(ForkSchemas.Barred(w3, novice, hard));
        Assert.True(ForkSchemas.Use(w3, novice, hard));              // better trained: reads it
    }
}
