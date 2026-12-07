using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 720: an item that takes in its maker's spells.</summary>
public class ForkRequest720Tests
{
    [DataFact]
    public void OnlyItsMakersSpellsAddUsesWhileTheCapacityLasts()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var pc = f.Join("Harper").Item1.Creature!;
        var other = f.Join("Other").Item1.Creature!;
        var harp = w.Items.FromBlueprint("nw_it_mring001") ?? w.Items.FromBlueprint("nw_it_torch001")!;
        harp.Properties.Clear();
        w.Inventory.CreateOn(harp, pc);
        ForkSpellVessel.Make(w, harp, pc, 100000);
        var spells = w.Resources.TwoDA("iprp_spells");
        int spell = Enumerable.Range(0, spells.RowCount).Select(r => spells.GetInt(r, "SpellIndex", -1)).First(s => s >= 0);
        var info = new SpellCastInfo { SpellId = spell, CasterLevel = 5, ClassType = 1 };

        Assert.False(ForkSpellVessel.TryInfuse(w, other, info, harp));
        for (int use = 8; use <= 12; use++)
        {
            Assert.True(ForkSpellVessel.TryInfuse(w, pc, info, harp));
            Assert.Equal(use, Assert.Single(harp.Properties).CostTableValue);
        }
        Assert.True(ForkSpellVessel.Preview(w, pc, info, harp));
        int left = harp.Locals.Ints[ForkSpellVessel.CapacityLocal];
        Assert.InRange(left, 0, 99999);

        harp.Properties.Clear();
        harp.Locals.Ints[ForkSpellVessel.CapacityLocal] = 0;
        Assert.True(ForkSpellVessel.TryInfuse(w, pc, info, harp));
        Assert.Empty(harp.Properties);
    }
}
