using System.Numerics;
using System.Reflection;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>The Champion of Bane: its levels add to a blackguard's on the damage of Smite Good.</summary>
public class ChampionBaneTests
{
    const int Longsword = 1, ChampionBane = 523;

    static (ModuleTransitionTests.Fixture F, Creature Pc, World W, CreatureCombatRules Rules) Setup(int level)
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("ChampionBane");
        var w = f.Server.World;
        var pc = session.Creature!;
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = ChampionBane, Level = level });
        pc.Equipment.Clear();
        var rules = (CreatureCombatRules)typeof(CombatSystem).GetProperty("Creature", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(w.System<CombatSystem>())!;
        return (f, pc, w, rules);
    }

    [DataFact]
    public void SmiteGoodAddsChampionAndBlackguardLevels()
    {
        var (f, pc, w, rules) = Setup(7); using var _ = f;
        pc.Feats.Add(NwRules.FeatSmiteGood);
        var foe = w.Creatures.FromBlueprint("nw_goblina")!;
        w.AddToArea(foe, pc.Area!, pc.Position + new Vector3(1f, 0, 0), 0);
        foe.GoodEvil = 85;
        var sword = w.Items.FromTemplate(new GffStruct().SetInt("BaseItem", Longsword).SetInt("StackSize", 1));
        w.Register(sword);
        pc.Equipment[EquipSlot.RightHand] = sword;
        sword.Possessor = pc.Id;
        int Hit(int feat)
        {
            var a = rules.Context(pc, foe, sword, false, new ScriptedDice());
            a.SpecialFeat = feat;
            return rules.Damage(a, false).ByType.Values.Sum();
        }
        Assert.Equal(Hit(-1) + 7, Hit(NwRules.FeatSmiteGood));
        pc.Classes.Add(new CreatureClass { Class = NwRules.ClassBlackguard, Level = 3 });
        Assert.Equal(Hit(-1) + 10, Hit(NwRules.FeatSmiteGood));
    }
}
