using OpenWinter.Aurora.Formats;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 419: OW_MITHRAL items (3.5 book): fixed cuts to check penalty, arcane failure, Dexterity cap; one category lighter for speed; half weight.</summary>
public class MithralTests
{
    static Item Wear(World w, Creature c, int ac, bool mithral)
    {
        var chest = w.Resources.TwoDA("parts_chest");
        int torso = Enumerable.Range(0, chest.RowCount).First(i => chest.GetInt(i, "ACBONUS", -1) == ac);
        var item = w.Items.FromTemplate(new GffStruct().SetInt("BaseItem", 16).SetByte("ArmorPart_Torso", (byte)torso));
        w.Register(item);
        if (mithral) item.Locals.Ints[ForkMithral.Local] = 1;
        c.Equipment[EquipSlot.Chest] = item;
        item.Possessor = c.Id;
        return item;
    }

    [DataFact]
    public void MithralArmourUsesFixedNumbersAndLighterCategory()
    {
        var (f, pc, w) = MinstrelEdgeTests.Setup(5, 0); using var _ = f;
        var plain = Wear(w, pc, 8, false);
        int check = CreatureRules.ArmourCheckPenalty(w, pc), asf = CreatureRules.ArcaneSpellFailure(w, pc), weight = CreatureRules.ItemWeight(w, plain);
        int baseAc = CreatureRules.ArmourBaseAC(w, pc);
        Assert.True(check > 3 && asf > 10 && weight > 0);
        var mith = Wear(w, pc, 8, true);
        Assert.Equal(check - 3, CreatureRules.ArmourCheckPenalty(w, pc));
        Assert.Equal(asf - 10, CreatureRules.ArcaneSpellFailure(w, pc));
        Assert.Equal(baseAc >= 6 ? 5 : baseAc >= 4 ? 3 : baseAc, CreatureRules.ArmourBaseAC(w, pc));
        Assert.Equal(weight / 2, CreatureRules.ItemWeight(w, mith));
        Assert.Equal(CreatureRules.ArmourItemAC(w, plain), CreatureRules.ArmourItemAC(w, mith));   // AC itself unchanged
        Assert.Equal(4, ForkMithral.MaxDex(w, mith, 2));
        Assert.Equal(100, ForkMithral.MaxDex(w, mith, 100));                                        // no cap stays no cap
        Assert.Equal(0, ForkMithral.Check(w, mith, 2));                                             // at least 0
    }

    [DataFact]
    public void MithralArmourAsksForTheProficiencyOfOneCategoryLighterAndTheCheckCutIsThreeInAll()
    {
        var (f, pc, w) = MinstrelEdgeTests.Setup(5, 0); using var _ = f;
        foreach (int feat in new[] { 2, 3, 4 }) pc.Feats.Remove(feat);
        pc.Feats.Add(4);                                                                        // medium armour proficiency only
        var plate = Wear(w, pc, 8, false);
        Assert.False(w.Inventory.HasProficiency(pc, plate));                                    // heavy armour: needs the heavy feat
        var mith = Wear(w, pc, 8, true);
        Assert.True(w.Inventory.HasProficiency(pc, mith));                                      // mithral heavy counts as medium (MIC: also for proficiency)
        Assert.Equal(CreatureRules.ArmourItemAC(w, plate) >= 0 ? 3 : 0, ForkMithral.Check(w, mith, 6));   // full plate -6 becomes -3, the masterwork -1 already in it
        Assert.Equal(2, ForkMithral.Check(w, mith, 5));                                          // chain mail -5 becomes -2
    }

    [DataFact]
    public void ClassicRulesIgnoreMithral()
    {
        var (f, pc, w) = MinstrelEdgeTests.Setup(5, 0, classic: true); using var _ = f;
        var plain = Wear(w, pc, 8, false);
        int check = CreatureRules.ArmourCheckPenalty(w, pc), asf = CreatureRules.ArcaneSpellFailure(w, pc), weight = CreatureRules.ItemWeight(w, plain);
        var mith = Wear(w, pc, 8, true);
        Assert.Equal(check, CreatureRules.ArmourCheckPenalty(w, pc));
        Assert.Equal(asf, CreatureRules.ArcaneSpellFailure(w, pc));
        Assert.Equal(weight, CreatureRules.ItemWeight(w, mith));
    }
}
