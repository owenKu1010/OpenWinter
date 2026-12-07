using System.Text;
using System.Text.RegularExpressions;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 694: a legacy item's abilities (Weapons of Legacy).</summary>
public class ForkRequest694Tests
{
    const int MageArmor = 102;

    static byte[] Ascii(string text) => Encoding.ASCII.GetBytes(text);

    static void Tables(World w)
    {
        var src = new MemorySource("legacy694");
        string spell = w.Resources.TwoDA("spells").Get(MageArmor, "Label");
        src.Set(ResKey.Of(LegacyDiscovery.AbilityTable, ResType.TwoDA), Ascii(
            "2DA V2.0\n\n  Label Name List Kind Param1 Param2 UsesPerDay CL DC Desc Prop\n"
            + $"0 Armor Armor A SPELL {spell} self 1 5 **** **** ****\n"
            + "1 Edge Edge A PROP enh_weapon 1/5 **** **** **** **** ****\n"
            + $"2 Other Other A SPELL {spell} self 2 3 **** **** ****\n"
            + $"3 High High D SPELL {spell} self 1 9 **** **** ****\n"));
        src.Set(ResKey.Of(LegacyAbilities.ItemTable, ResType.TwoDA), Ascii(
            "2DA V2.0\n\n  ItemTag LegacyLevel Ability\n0 legacy694 5 0\n1 legacy694 6 1\n2 legacy694 13 3\n"));
        // the champion's class, under its label, in the fighter's row
        var classes = Encoding.Latin1.GetString(w.Resources.Read(ResKey.Of("classes", ResType.TwoDA))!);
        var renamed = new Regex(@"(?m)^(4\s+)Fighter\b").Replace(classes, "$1LegacyChampion", 1);
        Assert.NotEqual(classes, renamed);
        src.Set(ResKey.Of("classes", ResType.TwoDA), Encoding.Latin1.GetBytes(renamed));
        w.Resources.AddFirst(src);
        w.Resources.ClearCaches();
    }

    static void Run(ModuleTransitionTests.Fixture f, float seconds)
    {
        for (int i = 0; i < seconds * GameServer.TickRate; i++) f.Server.Tick(1f / GameServer.TickRate);
    }

    [Fact]
    public void TheChampionsChangesFitTheLevelsThatGrantThem()
    {
        int[] swaps = [2, 5, 10];
        Assert.False(LegacyAbilities.Fits(1, swaps, [], 1));
        Assert.True(LegacyAbilities.Fits(2, swaps, [], 1));
        Assert.False(LegacyAbilities.Fits(2, swaps, [], 2));
        Assert.False(LegacyAbilities.Fits(2, swaps, [1], 1));
        Assert.True(LegacyAbilities.Fits(5, swaps, [1], 2));
        Assert.True(LegacyAbilities.Fits(5, swaps, [1], 1));    // a higher grant may be spent on a lower tier
        Assert.False(LegacyAbilities.Fits(5, swaps, [2], 2));
        Assert.True(LegacyAbilities.Fits(10, swaps, [1, 2], 3));
        Assert.False(LegacyAbilities.Fits(10, swaps, [3], 3));
    }

    [DataFact]
    public void AnItemsAbilitiesWakeAreUsedAndComeBackWithRest()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        w.EnableScripts();
        Tables(w);
        var pc = f.Join("Heir").Item1.Creature!;
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = 4, Level = 10 });
        var sword = w.Inventory.CreateOn("nw_wswls001", pc, 1, "")!;
        sword.Tag = "legacy694";
        Assert.True(w.Inventory.Equip(pc, sword, 4, force: true));

        var first = LegacyAbilities.List(w, pc);
        Assert.Equal(3, first.Count);
        Assert.False(first[0].Open);                                   // no ritual yet
        Assert.NotEqual("", LegacyAbilities.Use(w, pc, 1));

        pc.Feats.Add(LegacyWeapons.FeatLeast);
        LegacyAbilities.Apply(w, pc);
        var list = LegacyAbilities.List(w, pc);
        Assert.True(list[0].Open && list[1].Open && !list[2].Open);
        Assert.Contains(sword.Properties, p => p.Tag == LegacyAbilities.PropertyTag && p.CostTableValue == 1);

        Assert.Equal("", LegacyAbilities.Use(w, pc, 1));
        Run(f, 8);
        Assert.Contains(pc.Effects, e => e.SpellId == MageArmor);
        Assert.Equal(0, LegacyAbilities.List(w, pc)[0].Left);
        Assert.NotEqual("", LegacyAbilities.Use(w, pc, 1));
        CreatureRules.Rest(w, pc);
        Assert.Equal(1, LegacyAbilities.List(w, pc)[0].Left);

        // the champion exchanges and adds a use
        Assert.NotEqual("", LegacyAbilities.Swap(w, pc, 1, 2));        // without the feats
        pc.Feats.Add(LegacyAbilities.FeatSwap);
        pc.Feats.Add(LegacyAbilities.FeatExtraUse);
        Assert.Equal([1, 2], LegacyAbilities.Choices(w, pc, 1).Select(a => a.Row).Where(r => r != 0).Order());
        Assert.NotEqual("", LegacyAbilities.Swap(w, pc, 1, 3));        // list D for a least ability
        Assert.Equal("", LegacyAbilities.Swap(w, pc, 1, 2));
        var after = LegacyAbilities.List(w, pc)[0];
        Assert.Equal((2, 2, true), (after.Ability.Row, after.Max, after.Swapped));
        Assert.Equal("", LegacyAbilities.AddUse(w, pc, 1));
        Assert.Equal(3, LegacyAbilities.List(w, pc)[0].Max);
        Assert.NotEqual("", LegacyAbilities.AddUse(w, pc, 1));

        // another holder finds the item as the book wrote it
        var other = f.Join("Next").Item1.Creature!;
        w.Inventory.Unequip(pc, sword);
        Assert.NotNull(w.Inventory.MoveTo(sword, other));
        var theirs = LegacyAbilities.List(w, other)[0];
        Assert.Equal((0, 1, false), (theirs.Ability.Row, theirs.Max, theirs.Swapped));
    }
}
