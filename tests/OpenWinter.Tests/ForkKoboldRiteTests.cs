using System.Text;
using System.Text.Json;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Skills;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 436: the kobold's Dragon Rite and Greater Dragon Rite (conditions, fast, trance, cost, the ability, the sub-rule).</summary>
public class ForkKoboldRiteTests
{
    const int StorageFeat = 26682, SleepSpell = 39;

    static (ModuleTransitionTests.Fixture F, World W, Creature Pc) Make()
    {
        var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var source = new MemorySource("kobold rite");
        source.Set(ResKey.Of("fork_koboldrite", ResType.TwoDA), Encoding.ASCII.GetBytes($"2DA V2.0\r\n\r\n Label Feat\r\n0 storage {StorageFeat}\r\n"));
        w.Resources.AddFirst(source);
        var (session, _) = f.Join("Kobold");
        var pc = session.Creature!;
        pc.Subrace = "Kobold";
        Assert.True(ForkKoboldRite.IsKobold(w, pc));
        pc.Equipment.Clear();
        CreatureRules.EnsureInit(w, pc);
        w.System<SkillSystem>().Dice = _ => 20;
        return (f, w, pc);
    }

    static Item Gem(World w, Creature pc, int value)
    {
        var gem = new Item { BaseItem = ForkKoboldRite.GemBase, Tag = "gem" };
        w.Register(gem);
        pc.Inventory.Add(gem);
        gem.Possessor = pc.Id;
        gem.BaseValueOverride = value;
        return gem;
    }

    static void Hours(World w, Creature pc, int hours)
    {
        w.Clock.AddHours(hours);
        w.System<ForkKoboldRite>().Tick(pc);
    }

    static int FirstSorcererSpell(World w)
    {
        var spells = ForkKoboldRite.Spells(w);
        Assert.NotEmpty(spells);
        return spells[0].Spell;
    }

    [DataFact]
    public void TheRiteNeedsAKoboldAndAGemAndPaysOnlyAtTheEnd()
    {
        var (f, w, pc) = Make();
        using var _ = f;
        int spell = FirstSorcererSpell(w);
        int maxBefore = pc.MaxHitPoints;
        Assert.Equal(ForkKoboldRite.Refusal.Conditions, ForkKoboldRite.Start(w, pc, false, spell, GameObject.InvalidId));
        var poor = Gem(w, pc, 50);
        Assert.Equal(ForkKoboldRite.Refusal.Conditions, ForkKoboldRite.Start(w, pc, false, spell, poor.Id));
        var gem = Gem(w, pc, 150);
        Assert.Equal(ForkKoboldRite.Refusal.Conditions, ForkKoboldRite.Start(w, pc, false, 99999, gem.Id));      // not a spell
        Assert.Equal(ForkKoboldRite.Refusal.None, ForkKoboldRite.Start(w, pc, false, spell, gem.Id));
        Assert.Equal(ForkKoboldRite.Refusal.Busy, ForkKoboldRite.Start(w, pc, false, spell, gem.Id));
        var tick = w.System<ForkKoboldRite>();
        tick.Tick(pc);                                                       // the watch begins
        Hours(w, pc, 200);
        Assert.Equal(1, ForkKoboldRite.Stage(pc));                          // 9 days = 216 hours
        Assert.False(gem.IsDestroyed);
        Hours(w, pc, 20);
        Assert.Equal(2, ForkKoboldRite.Stage(pc));                          // the trance, after the Concentration check
        Hours(w, pc, 23);
        Assert.Equal(2, ForkKoboldRite.Stage(pc));
        Hours(w, pc, 2);
        Assert.Equal(0, ForkKoboldRite.Stage(pc));
        Assert.True(ForkKoboldRite.HasRite(pc));
        Assert.True(gem.IsDestroyed);
        Assert.Equal(maxBefore - 1, pc.MaxHitPoints);
        tick.Sync(pc);
        Assert.Single(pc.SpellAbilities.Where(a => a.TableRow == ForkKoboldRite.SpellRow && a.Spell == spell));
        var again = Gem(w, pc, 150);
        Assert.Equal(ForkKoboldRite.Refusal.Conditions, ForkKoboldRite.Start(w, pc, false, spell, again.Id));    // once
    }

    [DataFact]
    public void ACombatBreaksItAndAFailedCheckStartsTheFastAgain()
    {
        var (f, w, pc) = Make();
        using var _ = f;
        int spell = FirstSorcererSpell(w);
        var gem = Gem(w, pc, 150);
        w.Module.Locals.Ints[World.PnpOff2Variable] = World.PnpWith(w.PnpOff, w.PnpOff2, PnpRule.KoboldRiteFast, leftOut: false).Off2;   // the fast is an hour
        Assert.True(w.Pnp(PnpRule.KoboldRiteFast));
        Assert.Equal(ForkKoboldRite.Refusal.None, ForkKoboldRite.Start(w, pc, false, spell, gem.Id));
        w.System<ForkKoboldRite>().Tick(pc);
        w.System<SkillSystem>().Dice = _ => 1;                              // the check fails
        Hours(w, pc, 2);
        Assert.Equal(1, ForkKoboldRite.Stage(pc));
        Assert.Equal(0, pc.Locals.Ints.GetValueOrDefault(ForkKoboldRite.ProgressLocal));
        w.System<SkillSystem>().Dice = _ => 20;
        Hours(w, pc, 2);
        Assert.Equal(2, ForkKoboldRite.Stage(pc));
        pc.InCombat = true;
        Hours(w, pc, 1);
        Assert.Equal(0, ForkKoboldRite.Stage(pc));                          // broken: nothing was paid
        Assert.False(gem.IsDestroyed);
        Assert.False(ForkKoboldRite.HasRite(pc));
        Assert.False(pc.Locals.Ints.ContainsKey(ForkKoboldRite.SpellLocal));
    }

    [DataFact]
    public void TheGreaterRiteNeedsTheRiteTheFeatAndASorcererAndAddsALevel()
    {
        var (f, w, pc) = Make();
        using var _ = f;
        pc.Locals.Ints[ForkKoboldRite.DoneLocal] = 1;
        pc.Locals.Ints[ForkKoboldRite.SpellLocal] = FirstSorcererSpell(w) + 1;
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = NwRules.ClassSorcerer, Level = 6 });
        pc.Subrace = "Kobold";
        pc.Feats.Add(StorageFeat);
        var gem = Gem(w, pc, 1500);
        var greater = ForkKoboldRite.Checks(w, pc, true, -1, gem);
        Assert.All(greater, k => Assert.True(k.Ok, k.Code));
        int before = CreatureRules.CasterLevel(w, pc, NwRules.ClassSorcerer);
        pc.Feats.Remove(StorageFeat);
        Assert.Contains(ForkKoboldRite.Checks(w, pc, true, -1, gem), k => k is { Code: "feat", Ok: false });
        pc.Feats.Add(StorageFeat);
        w.Module.Locals.Ints[World.PnpOff2Variable] = World.PnpWith(w.PnpOff, w.PnpOff2, PnpRule.KoboldRiteFast, leftOut: false).Off2;
        Assert.Equal(ForkKoboldRite.Refusal.None, ForkKoboldRite.Start(w, pc, true, -1, gem.Id));
        w.System<ForkKoboldRite>().Tick(pc);
        w.System<SkillSystem>().Dice = _ => 20;
        Hours(w, pc, 2);
        Hours(w, pc, 25);
        Assert.True(ForkKoboldRite.HasGreater(pc));
        Assert.Equal(before + 1, CreatureRules.CasterLevel(w, pc, NwRules.ClassSorcerer));
        w.System<ForkKoboldRite>().Sync(pc);
        Assert.Equal(3, pc.SpellAbilities.Count(a => a.TableRow == ForkKoboldRite.SpellRow));      // the feat: three a day
        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        Assert.Equal(before, CreatureRules.CasterLevel(w, pc, NwRules.ClassSorcerer));
        w.System<ForkKoboldRite>().Sync(pc);
        Assert.Empty(pc.SpellAbilities.Where(a => a.TableRow == ForkKoboldRite.SpellRow));
    }

    [DataFact]
    public void TheStateIsSentAsJson()
    {
        var (f, w, pc) = Make();
        using var _ = f;
        Gem(w, pc, 150);
        var state = JsonDocument.Parse(JsonSerializer.Serialize(ForkKoboldRite.Describe(w, pc))).RootElement;
        Assert.Equal("check", state.GetProperty("stage").GetString());
        Assert.Equal(216, state.GetProperty("fastHours").GetInt32());
        Assert.Equal(1, state.GetProperty("gems").GetArrayLength());
        Assert.True(state.GetProperty("spells").GetArrayLength() > 0);
    }
}
