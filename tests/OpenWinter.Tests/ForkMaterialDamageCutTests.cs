using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 532: fork_material DamageCut - alchemical silver does 1 less damage a hit (DMG p.284), by label or by the material property.</summary>
public class ForkMaterialDamageCutTests
{
    const string Materials = """
2DA V2.0

   Label Name Weap Note DamageCut
0 alchemical_silver 鍍銀金屬 1 x 1
1 mithral 秘銀 1 x ****
""";

    static World Make(bool classic = false)
    {
        var rm = ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm"));
        var source = new MemorySource("damagecut");
        source.Set(ResKey.Of(ForkMaterial.Table, ResType.TwoDA), Encoding.UTF8.GetBytes(Materials));
        rm.AddFirst(source);
        rm.ClearCaches();
        var w = new World(rm);
        if (classic) w.Module.Locals.Ints[OpenWinter.Game.Skills.SkillSystem.ClassicRulesVariable] = 1;
        w.Register(w.Module);
        return w;
    }

    [DataFact]
    public void AnItemNamedByLabelOrMadeOfTheMaterialCutsOneDamage()
    {
        var w = Make(); using var _ = w.Resources;
        var template = new GffStruct(0);
        template.SetString(ForkMaterial.MaterialField, "alchemical_silver");
        Assert.Equal(1, ForkMaterial.DamageCut(w, new Item { BaseItem = 1, Template = template }));

        var made = new Item { BaseItem = 1 };                                   // K2's: the material property, iprp_material 14
        Assert.Equal(0, ForkMaterial.DamageCut(w, made));
        made.Properties.Add(new ItemProperty { Type = 85, CostTableValue = 14 });
        Assert.Equal(1, ForkMaterial.DamageCut(w, made));

        var mithral = new GffStruct(0);
        mithral.SetString(ForkMaterial.MaterialField, "mithral");
        Assert.Equal(0, ForkMaterial.DamageCut(w, new Item { BaseItem = 1, Template = mithral }));   // **** = none
        Assert.Equal(0, ForkMaterial.DamageCut(w, null));
    }

    [DataFact]
    public void TheClassicRulesDoNotCut()
    {
        var w = Make(classic: true); using var _ = w.Resources;
        var made = new Item { BaseItem = 1 };
        made.Properties.Add(new ItemProperty { Type = 85, CostTableValue = 14 });
        Assert.Equal(0, ForkMaterial.DamageCut(w, made));
    }
}
