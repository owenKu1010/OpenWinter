using System.Numerics;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Metamagic that was lost on the way: item casts, ranges, durations, saved areas and the aiming preview.</summary>
public class ForkMetaGapTests
{
    const int Fireball = 58, Wizard = 10;

    static (World W, Creature C) Make()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame();
        var w = new World(rm);
        w.EnableScripts();
        w.Register(w.Module);
        var area = new Area { ResRef = "metagap", Width = 16, Height = 16 };
        w.Register(area);
        w.Areas.Add(area);
        var c = new Creature { MaxHitPoints = 60, CurrentHitPoints = 60 };
        for (int i = 0; i < 6; i++) c.Abilities[i] = 18;
        CreatureRules.EnsureInit(w, c);
        c.Classes.Add(new CreatureClass { Class = Wizard, Level = 12 });
        w.Register(c);
        w.AddToArea(c, area, new Vector3(10, 10, 0), 0, exact: true);
        return (w, c);
    }

    static void Script(World w, string name, string body)
    {
        var bytes = OpenWinter.Game.Scripting.Compiler.NssCompiler.Compile("void main(){" + body + "}", name, w.Scripts!.Definitions, _ => null, out var error);
        Assert.True(bytes != null, error);
        w.Scripts.Register(name, new NcsProgram(name, bytes!));
    }

    static void Step(World w, float seconds) { for (float t = 0; t < seconds; t += .25f) w.Step(.25f); }

    static Item Wand(World w, int baseItem = 46)
    {
        var iprp = w.Resources.TwoDA("iprp_spells");
        int row = Enumerable.Range(0, iprp.RowCount).First(r => iprp.GetInt(r, "SpellIndex", -1) == Fireball);
        var item = new Item { BaseItem = baseItem, StackSize = 1, ResRef = "t", Tag = "t", Charges = 10 };
        item.Properties.Add(new ItemProperty { Type = 15, SubType = row, CostTable = 3, CostTableValue = 6 });
        w.Register(item);
        return item;
    }

    /// <summary>
    /// Runs <paramref name="act"/> with this world's Fireball script replaced by one that notes the PRC adjustment, the
    /// metamagic and the DC of each time it runs.
    /// </summary>
    static List<(int Local, int Meta, int Dc)> Landings(World w, Creature c, Action act)
    {
        var m = w.Module.Locals.Ints;
        m.Remove("mg_n");
        Script(w, SpellTable.ImpactScript(w, Fireball), "int n = GetLocalInt(GetModule(), \"mg_n\") + 1; SetLocalInt(GetModule(), \"mg_n\", n); string s = IntToString(n);"
            + "SetLocalInt(GetModule(), \"mg_local\" + s, GetLocalInt(OBJECT_SELF, \"PRC_METAMAGIC_ADJUSTMENT\"));"
            + "SetLocalInt(GetModule(), \"mg_meta\" + s, GetMetaMagicFeat()); SetLocalInt(GetModule(), \"mg_dc\" + s, GetSpellSaveDC());");
        act();
        return Enumerable.Range(1, m.GetValueOrDefault("mg_n"))
            .Select(i => (m.GetValueOrDefault("mg_local" + i), m.GetValueOrDefault("mg_meta" + i), m.GetValueOrDefault("mg_dc" + i))).ToList();
    }

    static void Cast(World w, Creature c, Item wand, int meta) =>
        w.System<SpellSystem>().CastFromItem(c, wand, wand.Properties[0].SubType, null, c.Location, meta);

    [DataFact]
    public void AnItemCastsMetamagicIsWherePrcScriptsLookForItAndOnlyWhileTheyRun()
    {
        var (w, c) = Make();
        var wand = Wand(w);
        var seen = Landings(w, c, () => Cast(w, c, wand, NwRules.MetaMaximize));
        Assert.Equal(NwRules.MetaMaximize, Assert.Single(seen).Local);
        Assert.False(c.Locals.Ints.ContainsKey(ForkMetaMagic.PrcAdjustmentLocal));

        c.Locals.Ints[ForkMetaMagic.PrcAdjustmentLocal] = NwRules.MetaExtend;     // the module's own
        seen = Landings(w, c, () => Cast(w, c, wand, NwRules.MetaEmpower));
        Assert.Equal(NwRules.MetaExtend | NwRules.MetaEmpower, Assert.Single(seen).Local);
        Assert.Equal(NwRules.MetaExtend, c.Locals.Ints[ForkMetaMagic.PrcAdjustmentLocal]);
    }

    [DataFact]
    public void AWandTakesTwinAndHeightenFromItsTrigger()
    {
        var (w, c) = Make();
        var wand = Wand(w);
        var plain = Landings(w, c, () => Cast(w, c, wand, 0));
        Assert.Equal(2, Landings(w, c, () => Cast(w, c, wand, ForkMetaMagic.Twin)).Count);
        var raised = Landings(w, c, () => Cast(w, c, wand, ForkMetaMagic.HeightenMeta(2)));
        Assert.Equal(plain[0].Dc + 3, raised[0].Dc);       // level 3 to 5: 10 + 5 + 2 against 10 + 3 + 1
    }

    [DataFact]
    public void AHellfireInfusionGoesIntoTheNextWandAndWaitsThroughAPotion()
    {
        var (w, c) = Make();
        c.Locals.Ints[ForkHellfire.InfuseLocal] = 1;      // empowered
        var potion = Wand(w, 49);
        Landings(w, c, () => w.Inventory.UseItemProperty(c, potion, potion.Properties[0], c.Id, c.Location, false));
        Assert.True(c.Locals.Ints.ContainsKey(ForkHellfire.InfuseLocal));
        var wand = Wand(w);
        var seen = Landings(w, c, () => w.Inventory.UseItemProperty(c, wand, wand.Properties[0], c.Id, c.Location, false));
        Assert.Equal((NwRules.MetaEmpower, NwRules.MetaEmpower), (Assert.Single(seen).Local, seen[0].Meta));
        Assert.False(c.Locals.Ints.ContainsKey(ForkHellfire.InfuseLocal));
    }

    [DataTheory]
    [InlineData(false, 0)]
    [InlineData(true, 1)]
    public void ADelayedSpellKeepsTheEnlargedRange(bool enlarged, int expected)
    {
        var (w, c) = Make();
        var info = new SpellCastInfo { SpellId = Fireball, CasterLevel = 1, ClassType = Wizard, SpellLevel = 3 };
        float range = SpellTable.Range(w, Fireball, c, 1);
        var far = new Creature { MaxHitPoints = 60, CurrentHitPoints = 60 };
        CreatureRules.EnsureInit(w, far);
        w.Register(far);
        w.AddToArea(far, c.Area!, c.Position + new Vector3(range * 1.5f, 0, 0), 0, exact: true);
        info.Target = far.Id;
        info.TargetLocation = far.Location;
        info.MetaMagic = ForkMetaMagic.DelayMeta(1) | (enlarged ? ForkMetaMagic.Enlarge : 0);
        var seen = Landings(w, c, () => { w.System<SpellSystem>().RunImpact(c, info); Step(w, 7); });
        Assert.Equal(expected, seen.Count);
    }

    [DataFact]
    public void TheEnginesExtendReachesWhatADelayedCommandApplies()
    {
        var (w, c) = Make();
        Script(w, "mg_ext", "ApplyEffectToObject(DURATION_TYPE_TEMPORARY, EffectAttackIncrease(1), OBJECT_SELF, 20.0);"
            + "DelayCommand(1.0, ApplyEffectToObject(DURATION_TYPE_TEMPORARY, EffectACIncrease(1), OBJECT_SELF, 20.0));");
        var info = new SpellCastInfo { SpellId = Fireball, CasterLevel = 12, ClassType = Wizard, SpellLevel = 3, Target = c.Id, TargetLocation = c.Location,
            MetaMagic = NwRules.MetaExtend | NwRules.MetaMaximize };    // the script is shown Maximize: Extend is the engine's
        w.System<SpellSystem>().RunImpact(c, info, impactScript: "mg_ext");
        Step(w, 2);
        Assert.Equal([40f, 40f], c.Effects.Select(e => e.Duration).ToArray());       // the one applied at once and the delayed one
    }

    [DataFact]
    public void AnAreaThatComesBackKeepsTheCastsMetamagic()
    {
        var (w, c) = Make();
        var k = EffectConstants.Of(w);
        Script(w, "mg_cloud", "ApplyEffectAtLocation(DURATION_TYPE_TEMPORARY, EffectAreaOfEffect(AOE_PER_FOGACID), GetLocation(OBJECT_SELF), 60.0);");
        var info = new SpellCastInfo { SpellId = Fireball, CasterLevel = 12, ClassType = Wizard, SpellLevel = 3, Target = c.Id, TargetLocation = c.Location,
            MetaMagic = NwRules.MetaEmpower | NwRules.MetaMaximize | ForkMetaMagic.EnergyMeta(2) };
        w.System<SpellSystem>().RunImpact(c, info, impactScript: "mg_cloud", power: true);
        var first = c.Area!.Objects.OfType<AreaOfEffect>().First();

        // As a load does it: the effect from the save, no cast anywhere to copy.
        var saved = first.PlacedBy!.Copy(false);
        c.LastSpell = null;
        var again = w.System<EffectSystem>().CreateAreaOfEffect(saved, c.Area, first.Position, 0, null, w.RuleTime + 30)!;
        Assert.Equal(NwRules.MetaMaximize, again.LastSpell!.MetaMagic);
        Assert.Equal(first.LastSpell!.MetaMagicCast, again.LastSpell.MetaMagicCast);
        Assert.Equal((first.LastSpell.SaveDC, 12), (again.LastSpell.SaveDC, again.LastSpell.CasterLevel));
        Assert.Equal(first.SwapEnergy, again.SwapEnergy);
        Assert.NotEqual(0, again.SwapEnergy);
    }

    [Fact]
    public void TheAimingAreaIsWidenedAndSculpted()
    {
        const float ft = .3048f;
        Assert.Equal((0, 5f, 5f, false), ForkMetaMagic.AimArea(0, 0, 5, 5, false));
        Assert.Equal((0, 5f, 5f, false), ForkMetaMagic.AimArea(SpellSlots.MetaAny, 0, 5, 5, false));
        Assert.Equal((0, 10f, 10f, false), ForkMetaMagic.AimArea(ForkMetaMagic.Widen, 0, 5, 5, false));
        Assert.Equal((1, 40 * ft, 0f, false), ForkMetaMagic.AimArea(ForkMetaMagic.SculptMeta(2), 0, 5, 5, true));
        Assert.Equal((2, 240 * ft, 6f, false), ForkMetaMagic.AimArea(ForkMetaMagic.SculptMeta(5) | ForkMetaMagic.Widen, 0, 5, 5, false));
    }
}
