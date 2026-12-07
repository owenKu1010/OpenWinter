using System.Numerics;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Skills;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Magic Fang by the PHB: anyone's unarmed strike, whatever they hold.</summary>
public class ForkMagicFangTests
{
    static (World W, Creature C) Make(bool classic = false)
    {
        var w = new World(ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm")));
        w.Register(w.Module);
        var area = new OpenWinter.Game.Areas.AreaLoader(w).Load("m0q1b");
        w.Areas.Add(area);
        if (classic) w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        var c = new Creature();
        w.Register(c);
        c.Classes.Add(new CreatureClass { Class = 3, Level = 13 });   // a druid
        CreatureRules.EnsureInit(w, c);
        c.MaxHitPoints = c.CurrentHitPoints = 80;
        w.AddToArea(c, area, new Vector3(30, 15, 0), 0);
        Assert.False(HitPoints.IsDead(c));
        return (w, c);
    }

    static bool Cast(World w, Creature c, int spell, int level) =>
        ForkMagicFang.Handle(w, c, new SpellCastInfo { SpellId = spell, CasterLevel = level, Target = c.Id }, 0);

    static int Enhancement(World w, Creature c, Item? weapon) => ((CreatureCombatRules)w.System<CombatSystem>().Rules)
        .Enhancement(new AttackContext { World = w, Attacker = c, Target = c, Dice = w.System<CombatSystem>().Dice, Weapon = weapon });

    [DataFact]
    public void AnyonesFistsTakeItAndAHeldWeaponDoesNot()
    {
        var (w, c) = Make();
        var sword = new Item { BaseItem = 1 };
        c.Equipment[EquipSlot.RightHand] = sword;
        Assert.True(Cast(w, c, ForkMagicFang.MagicFang, 1));
        Assert.Equal(1, Enhancement(w, c, null));
        Assert.Equal(0, Enhancement(w, c, sword));
    }

    [DataFact]
    public void GreaterIsOnePerFourLevels()
    {
        var (w, c) = Make();
        Assert.True(Cast(w, c, ForkMagicFang.GreaterMagicFang, 13));
        Assert.Contains(c.Effects, e => e.Tag == "OW_FANG:3:fists");
        Assert.Equal(3, Enhancement(w, c, null));
    }

    [DataFact]
    public void TheClassicRulesKeepTheScript()
    {
        var (w, c) = Make(classic: true);
        Assert.False(Cast(w, c, ForkMagicFang.MagicFang, 1));
    }
}
