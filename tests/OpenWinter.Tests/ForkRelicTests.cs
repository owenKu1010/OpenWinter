using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 568: a relic's property groups, the kept slot of the divine connection, and the day's rest.</summary>
public class ForkRelicTests
{
    [DataFact]
    public void TheBaseEffectFollowsTheAlignmentAndThePowersFollowTheKeptSlot()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Believer");
        var w = f.Server.World;
        var pc = session.Creature!;
        var src = new MemorySource("relic568");
        src.Set(ResKey.Of(ForkDeity.Table, ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n   Deity Align Pantheon Name\n0 Moradin LG Core Moradin\n"));
        w.Resources.AddFirst(src); w.Resources.ClearCaches();
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = 2, Level = 9 });
        pc.Abilities[4] = 20;
        pc.Deity = "Moradin";
        pc.GoodEvil = 100; pc.LawfulChaotic = 100;

        var item = w.Inventory.CreateOn("nw_wswls001", pc, 1, "")!;
        item.Locals.Strings[ForkRelic.RelicLocal] = "TestAxe";
        item.Locals.Strings[ForkRelic.DeityLocal] = "Moradin";
        item.Locals.Ints["OW_RELIC_SLOT1"] = 3;
        var baseP = new ItemProperty { Type = 0, Tag = ForkRelic.BaseTag };
        var power = new ItemProperty { Type = 0, Tag = ForkRelic.Tier1Tag };
        item.Properties.Add(baseP); item.Properties.Add(power);

        ForkRelic.Refresh(w, item);
        Assert.Equal(1, ForkRelic.State(w, pc, item));
        Assert.True(ItemPropertyEffects.Active(baseP));
        Assert.False(ItemPropertyEffects.Active(power));

        int slots = CreatureRules.SpellSlots(w, pc, 2, 3);
        Assert.True(slots > 0);
        Assert.False(ForkRelic.OpenConnection(w, pc, item, 2, 0));              // no second tier
        Assert.True(ForkRelic.OpenConnection(w, pc, item, 1, 0));
        Assert.Equal(slots - 1, CreatureRules.SpellSlots(w, pc, 2, 3));
        Assert.Equal(2, ForkRelic.State(w, pc, item));
        Assert.True(ItemPropertyEffects.Active(power));
        Assert.Equal(1, item.Locals.Ints[ForkRelic.TierLocal]);
        Assert.Single(ForkRelic.Reservations(pc));

        pc.Deity = "Someone else";                                              // another god: no connection, the base effect still follows alignment
        Assert.Equal(1, ForkRelic.State(w, pc, item));
        pc.Deity = "Moradin";
        pc.GoodEvil = 0;                                                        // evil: the base effect stops
        Assert.Equal(2, ForkRelic.State(w, pc, item));                          // the connection is worship, not alignment
        ForkRelic.Refresh(w, item);
        Assert.False(ItemPropertyEffects.Active(baseP));
        pc.GoodEvil = 100;

        CreatureRules.RestoreSpells(w, pc);                                     // the rest gives the slot back and ends the connection
        Assert.Equal(slots, CreatureRules.SpellSlots(w, pc, 2, 3));
        Assert.Empty(ForkRelic.Reservations(pc));
        ForkRelic.Refresh(w, item);
        Assert.False(ItemPropertyEffects.Active(power));
        Assert.True(ItemPropertyEffects.Active(baseP));
    }

    [DataFact]
    public void ATrueBelieverGetsOneSaveBonusADayAndUnusedOnesDoNotPileUp()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Believer");
        var w = f.Server.World;
        var pc = session.Creature!;
        int Count() => pc.Effects.Count(e => e.Strings.Length > 2 && e.Strings[2] == ForkRelic.BonusMark);
        Assert.True(ForkRelic.GrantDaily(w, pc));
        Assert.False(ForkRelic.GrantDaily(w, pc));                              // once a day
        Assert.Equal(1, Count());
        Assert.Equal(2, ForkOnceEffect.TakeSave(w, pc, 2));                     // spent on a save it turns into a success
        Assert.Equal(0, Count());
        Assert.False(ForkRelic.GrantDaily(w, pc));                              // and not again today
        w.Clock.AddHours(25);
        Assert.True(ForkRelic.GrantDaily(w, pc));
        w.Clock.AddHours(25);
        Assert.True(ForkRelic.GrantDaily(w, pc));
        Assert.Equal(1, Count());                                               // yesterday's unused one went
    }

    [DataFact]
    public void ARelicTierRaisesTheLevelOfAClassAbilityWhileItIsOpen()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Believer");
        var w = f.Server.World;
        var pc = session.Creature!;
        var src = new MemorySource("relic598");
        src.Set(ResKey.Of(ForkDeity.Table, ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n   Deity Align Pantheon Name\n0 Moradin LG Core Moradin\n"));
        w.Resources.AddFirst(src); w.Resources.ClearCaches();
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = 2, Level = 9 });
        pc.Classes.Add(new CreatureClass { Class = NwRules.ClassMonk, Level = 4 });
        pc.Abilities[4] = 20;
        pc.Deity = "Moradin";
        pc.GoodEvil = 100; pc.LawfulChaotic = 100;
        var item = w.Inventory.CreateOn("nw_wswls001", pc, 1, "")!;
        item.Locals.Strings[ForkRelic.RelicLocal] = "Gloves";
        item.Locals.Strings[ForkRelic.DeityLocal] = "Moradin";
        item.Locals.Ints["OW_RELIC_SLOT1"] = 3;
        item.Locals.Strings[ForkRelicEffects.EffectLocal + 1] = "ClassLevel:monk:3";
        pc.Equipment[EquipSlot.Arms] = item;

        Assert.Equal(4, ForkRelicEffects.AbilityLevel(w, pc, NwRules.ClassMonk));          // the connection isn't made
        Assert.True(ForkRelic.OpenConnection(w, pc, item, 1, 0));
        Assert.Equal(7, ForkRelicEffects.AbilityLevel(w, pc, NwRules.ClassMonk));
        Assert.Equal(9, ForkRelicEffects.AbilityLevel(w, pc, 2));                            // another class: unchanged
        pc.Equipment.Remove(EquipSlot.Arms);
        Assert.Equal(4, ForkRelicEffects.AbilityLevel(w, pc, NwRules.ClassMonk));          // not worn
    }

    [DataFact]
    public void AFailedLoreTryOnAnItemWithADcWaitsForABetterBonus()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Lorer");
        var w = f.Server.World;
        var pc = session.Creature!;
        var item = w.Inventory.CreateOn("nw_wswls001", pc, 1, "")!;
        item.Identified = false;
        item.Locals.Ints[OpenWinter.Game.Skills.SkillSystem.LoreDcLocal] = 200;     // never made
        var skills = w.System<OpenWinter.Game.Skills.SkillSystem>();
        pc.Skills[OpenWinter.Game.Skills.SkillIds.Lore] = 3;
        Assert.False(skills.TryIdentify(pc, item));
        int tried = item.Locals.Ints[OpenWinter.Game.Skills.SkillSystem.LoreTriedLocal + pc.Id];
        Assert.Equal(skills.Bonus(pc, OpenWinter.Game.Skills.SkillIds.Lore), tried);
        item.Locals.Ints[OpenWinter.Game.Skills.SkillSystem.LoreDcLocal] = 1;       // an easy one now: still waits, no new try
        Assert.False(skills.TryIdentify(pc, item));
        pc.Skills[OpenWinter.Game.Skills.SkillIds.Lore] = 12;                       // a better bonus: tries again
        Assert.True(skills.TryIdentify(pc, item));
    }

    [DataFact]
    public void ARelicsCodesAndPropsWorkWithTheBaseAndTheConnection()                 // request 651
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Champion");
        var w = f.Server.World;
        var pc = session.Creature!;
        var src = new MemorySource("relic651");
        src.Set(ResKey.Of(ForkDeity.Table, ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n   Deity Align Pantheon Name\n0 Moradin LG Core Moradin\n"));
        src.Set(ResKey.Of(ForkRelic.RelicTable, ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n   Relic BaseEffect\n0 TestHood Blindsense30\n"));
        src.Set(ResKey.Of(ForkRelic.PowerTable, ResType.TwoDA), Encoding.UTF8.GetBytes(
            "2DA V2.0\n\n   Relic Tier SlotLevel MinHD Props Effect\n0 TestHood 1 3 **** \"Str check +5 ability; SaveVs Fear +4 morale; Grapple +4 competence\" \"Coup_Stack5;Fear_Heroism10;Belt_FearOff1h\"\n"));
        w.Resources.AddFirst(src); w.Resources.ClearCaches();
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = 2, Level = 9 });
        pc.Abilities[4] = 20;
        pc.Deity = "Moradin";
        pc.GoodEvil = 100; pc.LawfulChaotic = 100;
        var item = w.Inventory.CreateOn("nw_wswls001", pc, 1, "")!;
        item.Locals.Strings[ForkRelic.RelicLocal] = "TestHood";
        item.Locals.Strings[ForkRelic.DeityLocal] = "Moradin";
        pc.Equipment[EquipSlot.Head] = item;

        Assert.True(ForkRelicEffects.Has(w, pc, "Blindsense30"));                // the base effect needs no connection
        Assert.Equal(0, ForkRelicEffects.Grapple(w, pc));
        Assert.True(ForkRelic.OpenConnection(w, pc, item, 1, 0));
        Assert.Equal(4, ForkRelicEffects.Grapple(w, pc));
        Assert.Equal(5, ForkRelicEffects.Check(w, pc, 0));
        Assert.Equal(4, ForkRelicEffects.SaveVs(w, pc, NwRules.SaveTypeFear));
        ForkRelicEffects.CoupDone(w, pc);
        ForkRelicEffects.CoupDone(w, pc);
        Assert.Equal(3, pc.Effects.Count(e => e.Tag == ForkRelicEffects.CoupTag));   // two of them stacked, one of each effect
        ForkRelicEffects.FearSave(w, pc, made: true);
        Assert.Equal(3, pc.Effects.Count(e => e.Tag == ForkRelicEffects.HeroismTag));
        ForkRelicEffects.FearSave(w, pc, made: false);
        Assert.Equal(0, ForkRelic.OpenTier(w, pc, item));                          // shut for an hour
    }

    [DataFact]
    public void AOneUseGrantIsGoneWhenUsedAndWhenItsTimeIsUp()                        // request 656
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Drinker");
        var w = f.Server.World;
        var pc = session.Creature!;
        var system = w.System<ForkTempSpellLike>();
        int before = pc.SpellAbilities.Count;
        Assert.Equal(ForkTempSpellLike.Granted, ForkTempSpellLike.GiveOnce(w, pc, 0, 600f, 3, "elixir"));
        Assert.Equal(before + 1, pc.SpellAbilities.Count);
        pc.SpellAbilities[^1].Ready = false;                                       // used
        system.Step(1f);
        Assert.Equal(before, pc.SpellAbilities.Count);
        Assert.Equal(1, ForkTempSpellLike.Count(w, pc));                            // its time still runs
        Assert.Equal(1, ForkTempSpellLike.End(w, pc, "elixir"));
    }

    [DataFact]
    public void ScryingKnowledgeAndAnAskedPick()                                      // request 655
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Seer");
        var (other, _) = f.Join("Mark");
        var w = f.Server.World;
        var pc = session.Creature!;
        var mark = other.Creature!;
        OpenWinter.Game.Rules.ForkScryKnowledge.Set(w, pc, mark, ForkScryKnowledge.Secondhand);
        Assert.Equal(5 - 4, ForkScryKnowledge.SaveModifier(w, pc, mark, ForkScryKnowledge.Possession));
        ForkScryKnowledge.Set(w, pc, mark, -1);
        Assert.NotEqual(ForkScryKnowledge.Secondhand, ForkScryKnowledge.Level(w, pc, mark));

        int at = ForkPlaces.Add(w, pc, "Home", pc.Location);
        Assert.True(ForkPlaces.Rename(pc, at, "Inn|room"));
        Assert.Equal("Inn/room", ForkPlaces.List(pc)[at].Name);
        ForkPickAsk.Wait(pc, ForkPickAsk.Places, "zh_nothing");
        Assert.Equal(-1, ForkPlaces.Picked(pc));
        Assert.True(ForkPickAsk.Answered(w, pc, ForkPickAsk.Places));
        Assert.False(ForkPickAsk.Answered(w, pc, ForkPickAsk.Places));
    }

    [DataFact]
    public void EberronBypassWordsAndATrappedSoul()                                   // request 581
    {
        Assert.NotNull(ReductionBypass.Parse("byeshk|targath"));
        Assert.True(ReductionBypass.Parse("byeshk")!.OvercomeBy(BlowTraits.Byeshk | BlowTraits.Magic));
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Blade");
        var w = f.Server.World;
        var pc = session.Creature!;
        var sword = new Item { BaseItem = 1 }; w.Register(sword);
        ForkMaterialMore.Trap(pc, sword);
        Assert.True(ForkSoulBind.IsBound(w, pc));
    }
}
