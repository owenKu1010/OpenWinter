using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Where picked legacy abilities land on the slots of levels 5 to 20 (Weapons of Legacy ch.4).</summary>
public class LegacyDiscoveryTests
{
    static int[] Levels(string lists) => LegacyDiscovery.Place(lists).Select(p => p.Level).ToArray();

    [Fact]
    public void A_bigger_list_takes_the_slots_before_it_too()
    {
        Assert.Equal([5, 7, 10], Levels("ABC"));
    }

    [Fact]
    public void A_higher_list_waits_for_its_tier_and_a_lower_one_takes_one_slot()
    {
        Assert.Equal([5, 11, 12, 17], Levels("ADCG"));
    }

    [Fact]
    public void An_ability_does_not_cross_into_the_next_tier()
    {
        var placed = LegacyDiscovery.Place("AAAAAC");
        Assert.Equal(0, placed[^1].Level);
        Assert.NotEqual("", placed[^1].Problem);
    }

    [Theory]
    [InlineData('A', false, 0, 1)]
    [InlineData('A', false, 1, 0)]
    [InlineData('C', true, 2, 2)]
    [InlineData('G', true, 3, 4)]
    [InlineData('H', false, 2, 4)]
    [InlineData('I', false, 8, 2)]
    [InlineData('H', true, 8, 2)]
    public void Enhancement_abilities_follow_the_chapter_tables(char list, bool armour, int current, int gain)
    {
        Assert.Equal(gain, LegacyDiscovery.EnhancementGain(list, armour, current));
    }

    [Fact]
    public void Nothing_fits_after_level_twenty()
    {
        Assert.Equal([19, 20, 0], Levels("IAA"));
    }

    [Fact]
    public void A_script_ability_nothing_carries_out_cannot_be_chosen()
    {
        Assert.False(LegacyDiscovery.Works("SCRIPT", "no_such_code"));
        Assert.True(LegacyDiscovery.Works("SCRIPT", "darkvision"));
        Assert.True(LegacyDiscovery.Works("SCRIPT", "speed"));
        Assert.True(LegacyDiscovery.Works("PROP", "deflect"));
    }

    /// <summary>A recipe's spell is the spell of that name, not another whose label merely starts the same way.</summary>
    [DataFact]
    public void A_recipe_spell_is_not_matched_in_the_middle_of_a_word()
    {
        using var s = new ForkManeuversTests.Scene(table: false);
        Table(s, "spells", "   Label Name\r\n0 Flying_Debris 1\r\n1 MountainFortressStance 1\r\n2 Antimagic_Field 1\r\n3 ZH_Fly 1\r\n");
        Assert.Equal(3, ConstructMaking.SpellNamed(s.W, "fly"));
        Assert.Equal(-1, ConstructMaking.SpellNamed(s.W, "mount"));
        Assert.Equal(2, ConstructMaking.SpellNamed(s.W, "antimagic"));
    }

    static void Table(ForkManeuversTests.Scene s, string name, string text)
    {
        var source = new MemorySource(name);
        source.Set(ResKey.Of(name, ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n" + text));
        s.W.Resources.AddFirst(source);
        s.W.Resources.ClearCaches();
    }

    [DataFact]
    public void An_unearthed_legacy_is_woken_raised_and_given_up()
    {
        using var s = new ForkManeuversTests.Scene(table: false);
        Table(s, LegacyDiscovery.AbilityTable, "   Label Name List Kind Param1 Param2 UsesPerDay CL DC Desc Prop\r\n" +
            "0  Enh Enh A PROP enh_weapon 1/1 **** 5 **** **** ****\r\n" +
            "1  Resist Resist D PROP save_resist 1/5 **** 10 **** **** ****\r\n" +
            "2  Speed Speed A SCRIPT speed 5 **** 5 **** **** ****\r\n" +
            "3  Mind Mind A SCRIPT sentient 13 **** 5 **** **** ****\r\n");
        string rows = "";
        for (int level = 5; level <= 20; level++)
            rows += $"{level - 5}  T1 T1 1500 11000 39000 {level} {(level == 5 ? "1" : "****")} **** **** **** **** **** {(level == 11 ? "4" : "****")} **** **** ****\r\n";
        Table(s, LegacyDiscovery.CostTable, "   Table Name Least Lesser Greater Level Attack Save OneSave Skill CasterLevel ManifesterLevel HitPoints SkillPoints PowerPoints SpellSlot\r\n" + rows);
        Table(s, LegacyAbilities.ItemTable, "   ItemTag Ability LegacyLevel\r\n");
        var pc = s.Pc;
        pc.Classes[0].Level = 12;
        var sword = s.W.Inventory.CreateOn("nw_wswls001", pc, 1, "")!;
        List<(int, int)> picks = [(0, -1), (2, 0), (3, -1), (1, -1)];
        Assert.True(s.W.Inventory.Equip(pc, sword, OpenWinter.Game.Objects.EquipSlot.RightHand, force: true));

        pc.Gold = 100;
        Assert.Equal("You need 1500 gold.", LegacyDiscovery.Perform(s.W, pc, sword.Id, "T1", picks, 0));
        Assert.False(ForkLegacyCost.Has(pc));

        pc.Gold = 50000;
        Assert.Equal("", LegacyDiscovery.Perform(s.W, pc, sword.Id, "T1", picks, 0));
        Assert.Equal(48500, pc.Gold);
        Assert.Contains(LegacyWeapons.FeatLeast, pc.Feats);
        Assert.Equal([(1, 0, 5), (2, 2, 6), (3, 3, 7), (4, 1, 11)], LegacyAbilities.Slots(s.W, sword));
        Assert.True(sword.Locals.Ints.GetValueOrDefault(LegacyAbilities.ItemIntLocal) > 0);
        Assert.Equal(5, LegacyAbilities.Speed(pc, 0));
        Assert.Equal(1, ForkLegacyCost.Attack(pc));
        Assert.Equal(0, ForkLegacyCost.HitPoints(pc));
        Assert.Contains(sword.Properties, p => p.Tag == LegacyAbilities.PropertyTag);
        Assert.DoesNotContain(sword, LegacyDiscovery.Candidates(s.W, pc));
        var second = s.W.Inventory.CreateOn("nw_wswls001", pc, 1, "")!;
        Assert.Equal("You already have a legacy item.", LegacyDiscovery.Perform(s.W, pc, second.Id, "T1", picks, 0));

        var next = LegacyDiscovery.Next(s.W, pc)!;
        Assert.Equal((2, 11000), (next.Tier, next.Cost));
        Assert.Equal("", LegacyDiscovery.PerformNext(s.W, pc));
        Assert.Equal(37500, pc.Gold);
        Assert.Equal(4, ForkLegacyCost.HitPoints(pc));
        Assert.Null(LegacyDiscovery.Next(s.W, pc));                       // nothing of the greater tier was planned

        // more abilities later: they take the next free levels, at no price
        Assert.Equal("", LegacyDiscovery.Perform(s.W, pc, sword.Id, "", [(1, -1)], 0));
        Assert.Equal(37500, pc.Gold);
        Assert.Equal((5, 1, 12), LegacyAbilities.Slots(s.W, sword)[^1]);

        // destroyed: the costs come back; the remains are bound again by redoing the highest ritual
        LegacyDiscovery.Broken(s.W, sword);
        Assert.True(LegacyDiscovery.IsRemains(sword));
        var end = LegacyDiscovery.Destroying(s.W, pc, sword)!;
        Assert.Equal((1500, 0), (end.Cost, end.Problems.Count));
        Assert.False(ForkLegacyCost.Has(pc));
        Assert.Equal(0, ForkLegacyCost.HitPoints(pc));
        Assert.Empty(LegacyAbilities.Slots(s.W, sword));
        Assert.DoesNotContain(LegacyWeapons.FeatLeast, pc.Feats);
        Assert.Equal("", LegacyDiscovery.Reforge(s.W, pc, sword, 0));
        Assert.Equal(26500, pc.Gold);
        Assert.False(LegacyDiscovery.IsRemains(sword));
        Assert.Equal(5, LegacyAbilities.Slots(s.W, sword).Count);
        Assert.Contains(LegacyWeapons.FeatLesser, pc.Feats);
        Assert.Equal(4, ForkLegacyCost.HitPoints(pc));

        var companion = s.Spawn(2, 0);
        companion.Master = pc.Id;
        companion.Locals.Ints[LegacyAbilities.CompanionLocal] = 1;
        Assert.Equal("", LegacyDiscovery.Abandon(s.W, pc));
        Assert.True(companion.IsDestroyed || companion.Destroying);
        Assert.False(sword.Locals.Ints.ContainsKey(LegacyAbilities.ItemIntLocal));
        Assert.Equal(25500, pc.Gold);
        Assert.False(ForkLegacyCost.Has(pc));
        Assert.Equal(0, ForkLegacyCost.Attack(pc));
        Assert.Equal(0, ForkLegacyCost.HitPoints(pc));
        Assert.DoesNotContain(LegacyWeapons.FeatLeast, pc.Feats);
        Assert.DoesNotContain(LegacyWeapons.FeatLesser, pc.Feats);
        Assert.Empty(LegacyAbilities.Slots(s.W, sword));
        Assert.Equal(0, LegacyAbilities.Speed(pc, 0));
        Assert.DoesNotContain(sword.Properties, p => p.Tag == LegacyAbilities.PropertyTag);
        Assert.Contains(sword, LegacyDiscovery.Candidates(s.W, pc));

        // woken again, broken and ended for good: the least ritual is paid and the remains are gone
        Assert.Equal("", LegacyDiscovery.Perform(s.W, pc, sword.Id, "T1", picks, 0));
        LegacyDiscovery.Broken(s.W, sword);
        int gold = pc.Gold;
        // somebody else's remains: studied before anything is done with them
        sword.Locals.Strings[LegacyDiscovery.BrokenOwner] = "someone else";
        sword.Locals.Ints[LegacyDiscovery.ResearchDcLocal] = -100;
        Assert.Equal("Study the remains first.", LegacyDiscovery.DestroyRemains(s.W, pc, sword));
        pc.Feats.Add(197);                                   // bardic knowledge, in case the scene has no history skill ranks
        Assert.Equal("", LegacyDiscovery.Study(s.W, pc, sword));
        Assert.Equal(2, LegacyDiscovery.Known(s.W, pc, sword));
        Assert.Equal("", LegacyDiscovery.DestroyRemains(s.W, pc, sword));
        Assert.Equal(gold - 1500, pc.Gold);
        Assert.True(sword.IsDestroyed || sword.Destroying);
    }
}
