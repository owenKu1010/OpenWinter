using System.Text;
using System.Text.RegularExpressions;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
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

    static readonly string[] FeatLabels =
        [LegacyAbilities.LabelChannel, LegacyAbilities.LabelCurative, LegacyAbilities.LabelEmpower, LegacyAbilities.LabelFocus,
         LegacyAbilities.LabelMaster, LegacyAbilities.LabelQuicken, LegacyAbilities.LabelTransfer];

    /// <summary>The seven legacy feats under their labels, in feat rows 0-6.</summary>
    static void Feats(World w)
    {
        var text = Encoding.Latin1.GetString(w.Resources.Read(ResKey.Of("feat", ResType.TwoDA))!);
        for (int row = 0; row < FeatLabels.Length; row++)
            text = new Regex(@"(?m)^(" + row + @"\s+)\S+").Replace(text, "${1}" + FeatLabels[row], 1);
        var src = new MemorySource("legacy694feats");
        src.Set(ResKey.Of("feat", ResType.TwoDA), Encoding.Latin1.GetBytes(text));
        w.Resources.AddFirst(src);
        w.Resources.ClearCaches();
    }

    [DataFact]
    public void TheLegacyFeatsActOnTheChosenAbility()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        w.EnableScripts();
        Tables(w);
        Feats(w);
        var pc = f.Join("Master").Item1.Creature!;
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = 4, Level = 5 });
        pc.Feats.Add(LegacyWeapons.FeatLeast);
        var sword = w.Inventory.CreateOn("nw_wswls001", pc, 1, "")!;
        sword.Tag = "legacy694";
        Assert.True(w.Inventory.Equip(pc, sword, 4, force: true));
        int spell = LegacyAbilities.SpellOf(w, w.Resources.TwoDA("spells").Get(MageArmor, "Label"));
        var armor = LegacyAbilities.Read(w, 0)!;
        int plain = LegacyAbilities.SaveDc(w, pc, armor, spell);
        for (int feat = 0; feat < FeatLabels.Length; feat++) pc.Feats.Add(feat);
        Assert.Equal(plain + 1, LegacyAbilities.SaveDc(w, pc, armor, spell));                    // focus

        Assert.False(LegacyAbilities.List(w, pc)[1].Open);
        Assert.Equal("", LegacyAbilities.Master(w, pc));
        Assert.True(LegacyAbilities.List(w, pc)[1].Open);
        Assert.NotEqual("", LegacyAbilities.Master(w, pc));

        Assert.Equal("", LegacyAbilities.Pick(w, pc, 1, "curative"));
        Assert.Equal("", LegacyAbilities.Pick(w, pc, 1, "channel"));
        Assert.Equal("", LegacyAbilities.Pick(w, pc, 1, "empower"));
        Assert.NotEqual("", LegacyAbilities.Pick(w, pc, 1, "empower"));
        pc.CurrentHitPoints = 1;
        Assert.NotEqual("", LegacyAbilities.Use(w, pc, 1, quicken: true));                       // not chosen
        Assert.Equal("", LegacyAbilities.Use(w, pc, 1, empower: true));
        Assert.True(pc.CurrentHitPoints > 1);
        Run(f, 8);

        Assert.NotEqual("", LegacyAbilities.Channel(w, pc, 1));                                  // not every use is left
        CreatureRules.Rest(w, pc);
        Assert.Equal("", LegacyAbilities.Channel(w, pc, 1));
        Assert.Equal(3, pc.Effects.Count(e => e.Tag == LegacyAbilities.ChannelTag));
        Assert.Equal(0, LegacyAbilities.List(w, pc)[0].Left);

        CreatureRules.Rest(w, pc);
        var other = f.Join("Borrower").Item1.Creature!;
        other.Position = pc.Position;
        var second = w.Inventory.CreateOn("nw_wswls001", other, 1, "")!;
        Assert.NotEqual("", LegacyAbilities.Transfer(w, pc, 1, second));                         // not magic
        w.System<OpenWinter.Game.Rules.EffectSystem>().AddItemProperty(second, new ItemProperty { Type = 56, SubType = 0, CostTable = 2, CostTableValue = 1 },
            OpenWinter.Game.Scripting.EffectConstants.Of(w).Permanent, 0);
        Assert.True(w.Inventory.Equip(other, second, 4, force: true));
        Assert.Equal("", LegacyAbilities.Transfer(w, pc, 1, second));
        Assert.NotEqual("", LegacyAbilities.Use(w, pc, 1));
        var lent = Assert.Single(LegacyAbilities.List(w, other));
        Assert.Equal((LegacyAbilities.LentIndex, 1), (lent.Index, lent.Left));
        Assert.Equal("", LegacyAbilities.Use(w, other, lent.Index));
        Assert.Equal(0, LegacyAbilities.List(w, other)[0].Left);
    }

    [DataFact]
    public void WizardryRangedReductionAndAnExchangedCompositeBonus()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        w.EnableScripts();
        var src = new MemorySource("legacy694gaps");
        src.Set(ResKey.Of(LegacyDiscovery.AbilityTable, ResType.TwoDA), Ascii(
            "2DA V2.0\n\n  Label Name List Kind Param1 Param2 UsesPerDay CL DC Desc Prop\n"
            + "0 Wizardry Wizardry F PROP wizardry 1 **** **** **** **** ****\n"
            + "1 Ward Ward D PROP dr_ranged 10 **** **** **** **** ****\n"
            + "2 Low Low A PRC **** **** **** **** **** **** 0,1,1,2,-1,-1\n"
            + "3 High High A PRC **** **** **** **** **** **** 0,1,1,4,-1,-1\n"));
        src.Set(ResKey.Of(LegacyAbilities.ItemTable, ResType.TwoDA), Ascii(
            "2DA V2.0\n\n  ItemTag LegacyLevel Ability\n0 gaps694 5 0\n1 gaps694 5 1\n2 gaps694 5 2\n3 gaps694 6 3\n"));
        w.Resources.AddFirst(src);
        w.Resources.ClearCaches();
        var pc = f.Join("Mage").Item1.Creature!;
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = 10, Level = 8 });
        pc.Abilities[3] = 16;
        pc.Feats.Add(LegacyWeapons.FeatLeast);
        int slots = CreatureRules.SpellSlots(w, pc, 10, 1);
        int table = CreatureRules.SpellSlotBreakdown(w, pc, 10, 1).Table;
        var sword = w.Inventory.CreateOn("nw_wswls001", pc, 1, "")!;
        sword.Tag = "gaps694";
        Assert.True(w.Inventory.Equip(pc, sword, 4, force: true));
        LegacyAbilities.Apply(w, pc);
        Assert.Equal(slots + table, CreatureRules.SpellSlots(w, pc, 10, 1));
        var ward = Assert.Single(pc.Effects, e => e.Tag == LegacyAbilities.ReductionTag);
        Assert.Equal((10, 1), (ward.Ints[0], ward.Ints[3]));

        // the lower of two composite abilities is exchanged: PRC8 would leave only the difference
        sword.Locals.Strings[LegacyAbilities.HolderLocal] = w.System<PersistenceSystem>().GetUuid(pc);
        sword.Locals.Ints[LegacyAbilities.SwapLocal + 3] = 1;
        w.System<EffectSystem>().AddItemProperty(sword, new ItemProperty { Type = 0, SubType = 1, CostTable = 1, CostTableValue = 2 }, EffectConstants.Of(w).Permanent, 0);
        LegacyAbilities.Apply(w, pc);
        var bonus = Assert.Single(sword.Properties, p => p.Type == 0 && p.SubType == 1);
        Assert.Equal((4, LegacyAbilities.PropertyTag), (bonus.CostTableValue, bonus.Tag));

        Assert.True(w.Inventory.Unequip(pc, sword, force: true));
        Run(f, 2);
        Assert.Equal(slots, CreatureRules.SpellSlots(w, pc, 10, 1));
        Assert.DoesNotContain(pc.Effects, e => e.Tag == LegacyAbilities.ReductionTag);
    }

    [DataFact]
    public void AMadeItemsEnhancementStandsWhereItSaysAndEnhancedMovementGoesToTheChosenWay()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var src = new MemorySource("legacy712");
        src.Set(ResKey.Of(LegacyDiscovery.AbilityTable, ResType.TwoDA), Ascii(
            "2DA V2.0\n\n  Label Name List Kind Param1 Param2 UsesPerDay CL DC Desc Prop\n"
            + "0 Edge Edge A PROP enh_weapon table **** **** **** **** ****\n"
            + "1 Stride Stride A SCRIPT speed 10 **** **** **** **** ****\n"));
        w.Resources.AddFirst(src);
        w.Resources.ClearCaches();
        var pc = f.Join("Smith").Item1.Creature!;
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = 4, Level = 8 });
        pc.Feats.Add(LegacyWeapons.FeatLeast);
        var sword = w.Inventory.CreateOn("nw_wswls001", pc, 1, "")!;
        sword.Locals.Ints[LegacyAbilities.CountLocal] = 3;
        for (int i = 1; i <= 3; i++)
        {
            sword.Locals.Ints[LegacyAbilities.AbilityLocal + i] = i == 3 ? 1 : 0;
            sword.Locals.Ints[LegacyAbilities.LevelLocal + i] = 5;
        }
        sword.Locals.Ints[LegacyAbilities.ChoiceLocal + 1] = 2;
        sword.Locals.Ints[LegacyAbilities.ChoiceLocal + 2] = 4;        // a list that raises the bonus by two at once
        sword.Locals.Ints[LegacyAbilities.ChoiceLocal + 3] = 0;        // on land
        int land = ForkFeatGifts.Land(w, pc), swim = ForkFeatGifts.Swim(w, pc);
        Assert.True(w.Inventory.Equip(pc, sword, 4, force: true));
        LegacyAbilities.Apply(w, pc);
        Assert.Contains(sword.Properties, p => p.Tag == LegacyAbilities.PropertyTag && p.CostTableValue == 4);
        Assert.Equal(land + 10, ForkFeatGifts.Land(w, pc));
        Assert.Equal(swim, ForkFeatGifts.Swim(w, pc));

        Assert.True(w.Inventory.Unequip(pc, sword, force: true));
        Run(f, 2);
        Assert.Equal(land, ForkFeatGifts.Land(w, pc));
    }
}
