using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 726: a race that casts as a class under the classic rules.</summary>
public class ForkRequest726Tests
{
    [DataFact]
    public void TheRacesLevelsGiveSlotsAndOwedSpellsAndAddToTheClass()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var pc = f.Join("Serpent").Item1.Creature!;
        var table = w.Resources.TwoDA("racialtypes");
        var text = new StringBuilder("2DA V2.0\r\n\r\n    Label ForkRaceCast\r\n");
        for (int i = 0; i < table.RowCount; i++) text.Append($"{i} x {(i == pc.Race ? "1:6" : "****")}\r\n");
        var source = new MemorySource("r726");
        source.Set(ResKey.Of("racialtypes", ResType.TwoDA), Encoding.ASCII.GetBytes(text.ToString()));
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = 4, Level = 2 });
        pc.Abilities[NwRules.AbilityCha] = 16;
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;

        ForkRaceCast.Sync(w, pc);
        Assert.Equal(2, pc.Classes.Count);
        Assert.Equal(0, pc.Classes[1].Level);
        Assert.Equal(2, pc.TotalLevel);
        Assert.Equal(6, CreatureRules.CasterLevel(w, pc, 1));
        Assert.True(CreatureRules.SpellSlotBreakdown(w, pc, 1, 2).Total > 0);
        Assert.Equal(1, SpellRelearn.OwedClass(w, pc));
        Assert.Equal(1, ForkRaceCast.Count(pc));

        pc.Classes[1].Level = 2;
        Assert.Equal(8, CreatureRules.CasterLevel(w, pc, 1));

        w.Module.Locals.Ints.Remove("OW_RULES_CLASSIC");
        Assert.Equal(2, CreatureRules.CasterLevel(w, pc, 1));
    }
}
