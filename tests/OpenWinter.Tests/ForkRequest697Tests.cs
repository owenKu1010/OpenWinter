using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 697: a legacy's personal costs (Weapons of Legacy).</summary>
public class ForkRequest697Tests
{
    static void Tables(World w)
    {
        var t = new StringBuilder("2DA V2.0\n\n  Table Name Level Attack Save OneSave Skill CasterLevel ManifesterLevel HitPoints SkillPoints PowerPoints SpellSlot Least Lesser Greater\n");
        string[] rows =
        [
            "5 **** **** **** **** **** **** **** **** **** ****",
            "6 **** **** **** **** **** **** 4 2 **** ****",
            "7 1 **** 1 2 **** **** 2 **** **** ****",
            "8 **** 1 **** **** **** **** **** **** **** 9",
            "9 2 **** **** **** **** **** **** **** **** ****",
        ];
        for (int i = 0; i < rows.Length; i++) t.Append($"{i} 4-1 Test {rows[i]} 1000 2000 3000\n");
        var src = new MemorySource("legacy697");
        src.Set(ResKey.Of(LegacyDiscovery.CostTable, ResType.TwoDA), Encoding.ASCII.GetBytes(t.ToString()));
        w.Resources.AddFirst(src);
        w.Resources.ClearCaches();
    }

    [DataFact]
    public void CostsArePaidByLevelStopAtWhatCantBePaidAndComeBack()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        Tables(w);
        var pc = f.Join("Debtor").Item1.Creature!;
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = 4, Level = 7 });
        CreatureRules.SyncHitPoints(w, pc);
        int hp = CreatureRules.MaxHitPoints(w, pc), fort = CreatureRules.SavingThrow(w, pc, 1), will = CreatureRules.SavingThrow(w, pc, 3);
        for (int s = 0; s < pc.Skills.Length; s++) pc.Skills[s] = 0;
        pc.Skills[3] = 5;
        pc.Template.SetWord("SkillPoints", 1);
        var sword = w.Inventory.CreateOn("nw_wswls001", pc, 1, "")!;

        Assert.NotEqual("", ForkLegacyCost.Begin(w, pc, sword, "4-9", 1));
        Assert.NotEqual("", ForkLegacyCost.Begin(w, pc, sword, "4-1"));          // the single save is not said
        Assert.Equal("", ForkLegacyCost.Begin(w, pc, sword, "4-1", 1));
        Assert.Equal(4, ForkLegacyCost.PaidLevel(pc));                            // no ritual yet
        Assert.NotEqual("", ForkLegacyCost.Begin(w, pc, sword, "4-1", 1));

        pc.Feats.Add(LegacyWeapons.FeatLeast);
        Assert.True(ForkLegacyCost.Update(w, pc));
        Assert.Equal(7, ForkLegacyCost.PaidLevel(pc));
        Assert.Equal(1, ForkLegacyCost.Attack(pc));
        Assert.Equal(2, ForkLegacyCost.Skill(pc));
        Assert.Equal(hp - 6, CreatureRules.MaxHitPoints(w, pc));
        Assert.Equal(fort - 1, CreatureRules.SavingThrow(w, pc, 1));             // the one save
        Assert.Equal(will, CreatureRules.SavingThrow(w, pc, 3));
        Assert.Equal(0, (int)pc.Template.GetInt("SkillPoints"));
        Assert.Equal(4, pc.Skills[3]);

        pc.Classes[0].Level = 9;                                                  // a fighter has no 9th-level slot to give
        Assert.False(ForkLegacyCost.Update(w, pc));
        Assert.Equal(7, ForkLegacyCost.PaidLevel(pc));
        Assert.True(ForkLegacyCost.Allows(w, pc, sword, 7));
        Assert.False(ForkLegacyCost.Allows(w, pc, sword, 9));
        pc.Classes[0].Level = 7;

        ForkLegacyCost.Abandon(w, pc);
        Assert.False(ForkLegacyCost.Has(pc));
        Assert.Equal(hp, CreatureRules.MaxHitPoints(w, pc));
        Assert.Equal(fort, CreatureRules.SavingThrow(w, pc, 1));
        Assert.Equal(1, (int)pc.Template.GetInt("SkillPoints"));
        Assert.Equal(5, pc.Skills[3]);

        // a destroyed item gives everything back too
        Assert.Equal("", ForkLegacyCost.Begin(w, pc, sword, "4-1", 1));
        Assert.Equal(7, ForkLegacyCost.PaidLevel(pc));
        w.Destroy(sword);
        for (int i = 0; i < 3 * GameServer.TickRate; i++) f.Server.Tick(1f / GameServer.TickRate);
        Assert.False(ForkLegacyCost.Has(pc));
        Assert.Equal(hp, CreatureRules.MaxHitPoints(w, pc));
    }
}
