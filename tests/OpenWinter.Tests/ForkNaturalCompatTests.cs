using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Creature weapons in the slots, natural attacks without a slot and PRC8's unarmed strike with the rest of the combat rules.</summary>
public class ForkNaturalCompatTests
{
    const int Monk = 5, Fighter = 4, Longsword = 1, Slashing = 69, Piercing = 70, Bludgeoning = 71, Both = 72;

    // Race 6 (human) gets a bite and two claws.
    static (World W, CreatureCombatRules Rules) Make()
    {
        string dir = Directory.CreateTempSubdirectory().FullName;
        File.WriteAllText(Path.Combine(dir, "fork_natural.2da"),
            "2DA V2.0\n\n    Race Feat Name BaseItem Count NumDice Die Secondary Armed SizeScale Label\n"
            + "0   6    **** **** 70       1     1       6   0         1     0         race_bite\n"
            + "1   6    **** **** 72       2     1       4   0         0     0         race_claw\n"
            + "2   **** 9999 **** 70       1     1       8   0         0     0         form_bite\n");
        File.WriteAllText(Path.Combine(dir, "fork_form.2da"), "2DA V2.0\n\n    Label Natural\n0   wolfy form_bite\n");
        var rm = ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm"));
        rm.AddFirst(new DirectorySource(dir));
        var w = new World(rm);
        w.Register(w.Module);
        return (w, (CreatureCombatRules)w.System<CombatSystem>().Rules);
    }

    static Creature New(World w, int race = 1, int cls = Fighter)
    {
        var c = new Creature { Race = (ushort)race };
        w.Register(c);
        c.Classes.Add(new CreatureClass { Class = cls, Level = 6 });
        CreatureRules.EnsureInit(w, c);
        c.CurrentHitPoints = 40;
        return c;
    }

    static Item Weapon(World w, int baseItem, string tag = "")
    {
        var item = new Item { BaseItem = baseItem, Tag = tag };
        var costs = w.Resources.TwoDA("iprp_monstcost");
        for (int r = 1; r < costs.RowCount; r++)
            if (costs.GetInt(r, "NumDice", 0) == 1 && costs.GetInt(r, "Die", 0) == 6)
            {
                item.Properties.Add(new ItemProperty { Type = CombatK.IpMonsterDamage, CostTableValue = r });
                break;
            }
        w.Register(item);
        return item;
    }

    static void Classic(World w) => w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;

    static int Of(IEnumerable<PlannedAttack> plan, int baseItem) => plan.Count(p => p.Weapon?.BaseItem == baseItem);

    [DataFact]
    public void ASingleBlowUsesTheSlotsClaw()
    {
        var (w, rules) = Make();
        var c = New(w);
        var claw = Weapon(w, Both);
        c.Equipment[EquipSlot.CreatureLeft] = claw;
        Assert.Same(claw, NaturalWeapons.Single(w, rules, c));
        Assert.Same(claw, NaturalWeapons.Melee(w, rules, c));
        Assert.True(NaturalWeapons.ArmedByNature(w, rules, c));
        Classic(w);
        Assert.Null(NaturalWeapons.Single(w, rules, c));
        Assert.Null(NaturalWeapons.Melee(w, rules, c));
    }

    [DataFact]
    public void PrcsUnarmedStrikeIsAnUnarmedStrike()
    {
        var (w, rules) = Make();
        var c = New(w, cls: Monk);
        var fist = Weapon(w, Bludgeoning, "PRC_UNARMED_B");
        c.Equipment[EquipSlot.CreatureLeft] = fist;
        var a = rules.Context(c, New(w), fist, false, new RandomDice());
        Assert.True(a.Unarmed);
        Assert.True(ForkClassRules.StunningFistAllowed(w, c, fist));
        Assert.False(ForkClassRules.StunningFistAllowed(w, c, Weapon(w, Both)));
        Assert.False(NaturalWeapons.ArmedByNature(w, rules, c));
        Assert.Same(fist, NaturalWeapons.Single(w, rules, c));
        c.Locals.Strings[CreatureCombatRules.UnarmedDiceLocal] = "2d8";
        Assert.Equal((2, 8), rules.WeaponDiceOf(a, rules.Stats(fist)));
        Classic(w);
        Assert.False(a.Unarmed);
        Assert.Equal((1, 6), rules.WeaponDiceOf(a, rules.Stats(fist)));
    }

    [DataFact]
    public void AScriptsExtraClawsStrikeOnceBesidePrcsFist()
    {
        var (w, rules) = Make();
        var c = New(w, cls: Monk);
        c.Equipment[EquipSlot.CreatureLeft] = Weapon(w, Bludgeoning, "PRC_UNARMED_B");
        c.Locals.Strings[NaturalWeapons.ExtraLocal] = "69,2,1d6";
        Assert.Equal(2, Of(rules.PlanRound(c), Slashing));
        c.Equipment.Remove(EquipSlot.CreatureLeft);
        c.Equipment[EquipSlot.CreatureBite] = Weapon(w, Piercing);   // a real slot weapon: still once
        Assert.Equal(2, Of(rules.PlanRound(c), Slashing));
    }

    [DataFact]
    public void ClawsInTheSlotsGoWithTheRacesBite()
    {
        var (w, rules) = Make();
        var c = New(w, race: 6);
        var claw = Weapon(w, Both, "prc_claw_1d6l_m");
        c.Equipment[EquipSlot.CreatureLeft] = claw;
        var plan = rules.PlanRound(c);
        var bite = Assert.Single(plan, p => p.Weapon!.BaseItem == Piercing);
        Assert.Equal(NaturalWeapons.SecondaryPenalty, bite.Penalty);
        Assert.All(plan.Where(p => p.Weapon!.BaseItem == Both), p => Assert.Same(claw, p.Weapon));   // the race's claws are the same limbs
        Assert.Equal(Piercing, Assert.Single(NaturalWeapons.Items(w, c)).Item.BaseItem);   // the natural items window too
        c.Equipment[EquipSlot.CreatureBite] = Weapon(w, Piercing, "a_bite");
        Assert.DoesNotContain(rules.PlanRound(c), p => p.Weapon != null && NaturalWeapons.Is(p.Weapon));
        Classic(w);
        Assert.DoesNotContain(rules.PlanRound(c), p => p.Weapon != null && NaturalWeapons.Is(p.Weapon));
    }

    [DataFact]
    public void ASlotsBiteFollowsAWeaponInHandAndClawsDont()
    {
        var (w, rules) = Make();
        var c = New(w, race: 6);
        var sword = new Item { BaseItem = Longsword };
        w.Register(sword);
        c.Equipment[EquipSlot.RightHand] = sword;
        var bite = Weapon(w, Piercing, "wolf_bite");
        c.Equipment[EquipSlot.CreatureBite] = bite;
        c.Equipment[EquipSlot.CreatureLeft] = Weapon(w, Both, "wolf_claw");
        var plan = rules.PlanRound(c);
        var second = Assert.Single(plan, p => p.Weapon == bite);
        Assert.True(second.Secondary);
        Assert.Equal(NaturalWeapons.SecondaryPenalty, second.Penalty);
        // the race's bite is the same limb, its claws don't strike beside a weapon
        Assert.All(plan, p => Assert.True(p.Weapon == bite || p.Weapon == sword));
        Classic(w);
        Assert.DoesNotContain(rules.PlanRound(c), p => p.Weapon == bite);
    }

    [DataFact]
    public void AFormsNaturalWeaponsComeBackAfterALoad()
    {
        var (w, _) = Make();
        var c = New(w);
        c.Locals.Strings[ForkForms.FormLocal] = "wolfy";   // as a loaded creature: the shape is saved, the grant isn't
        var kind = Assert.Single(NaturalWeapons.Of(w, c));
        Assert.Equal(2, kind.Row);
        Assert.Single(NaturalWeapons.Of(w, c));
    }

    [DataFact]
    public void ImprovedNaturalAttackReachesSlotsAndScriptsClaws()
    {
        var (w, rules) = Make();
        var c = New(w);
        var claw = Weapon(w, Both);
        c.Equipment[EquipSlot.CreatureLeft] = claw;
        var a = rules.Context(c, New(w), claw, false, new RandomDice());
        Assert.Equal((1, 6), rules.WeaponDiceOf(a, rules.Stats(claw)));
        c.Locals.Ints[NaturalWeapons.StepLocal] = 1;
        Assert.Equal((1, 8), rules.WeaponDiceOf(a, rules.Stats(claw)));
        c.Locals.Strings[NaturalWeapons.ExtraLocal] = "69,1,1d6";
        var extra = Assert.Single(rules.PlanRound(c), p => p.Weapon!.BaseItem == Slashing);
        Assert.Equal("1d8", extra.Weapon!.Locals.Strings[NaturalWeapons.DiceLocal]);
    }

    [DataFact]
    public void ARacesNaturalWeaponIsOneInAGrappleToo()
    {
        var (w, rules) = Make();
        var c = New(w, race: 6);
        var a = rules.Context(c, New(w), NaturalWeapons.Single(w, rules, c), false, new RandomDice());
        Assert.True(NaturalWeapons.Is(a.Weapon));
        Assert.Equal(CombatSystem.HitNatural, w.System<CombatSystem>().GrabHitKind(c, a.Weapon, true));
        var fist = Weapon(w, Bludgeoning, "PRC_UNARMED_B");
        Assert.Equal(CombatSystem.HitUnarmed, w.System<CombatSystem>().GrabHitKind(c, fist, true));
    }
}
