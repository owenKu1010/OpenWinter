using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>A race's natural weapons still follow an unarmed strike that PRC8 keeps in a creature weapon slot.</summary>
public class ForkNaturalBesideUnarmedTests
{
    [DataFact]
    public void ABiteFollowsPrcsUnarmedStrike()
    {
        string dir = Directory.CreateTempSubdirectory().FullName;
        File.WriteAllText(Path.Combine(dir, "fork_natural.2da"),
            "2DA V2.0\n\n    Race Feat Name BaseItem Count NumDice Die Secondary Armed SizeScale\n0   6    **** **** 70       1     1       6   0         0     0\n");
        var rm = ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm"));
        rm.AddFirst(new DirectorySource(dir));
        var w = new World(rm);
        w.Register(w.Module);
        var c = new Creature { Race = 6 };
        w.Register(c);
        c.Classes.Add(new CreatureClass { Class = 5, Level = 1 });   // a monk
        CreatureRules.EnsureInit(w, c);
        var fist = new Item { BaseItem = 71, Tag = "prc_unarmed_b" };
        c.Equipment[EquipSlot.CreatureLeft] = fist;
        var rules = (CreatureCombatRules)w.System<CombatSystem>().Rules;
        var beside = NaturalWeapons.Beside(w, rules, c).ToList();
        Assert.Single(beside);
        Assert.Equal(70, beside[0].Weapon!.BaseItem);

        c.Equipment[EquipSlot.CreatureLeft] = new Item { BaseItem = 72 };   // a claw of its own: the slots are the routine
        Assert.Empty(NaturalWeapons.Beside(w, rules, c));
    }
}
