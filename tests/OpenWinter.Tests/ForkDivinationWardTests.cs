using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Scripting.Compiler;
using OpenWinter.Game.Skills;
using OpenWinter.Game.Spells;
using System.Numerics;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 432 items 2-4: the divination ward, stripping an item's magic, an area of effect of any radius.</summary>
[Collection("ForkDivination")]
public class ForkDivinationWardTests
{
    static (World W, OpenWinter.Game.Areas.Area Area, Creature A, Creature B) Make()
    {
        var w = new World(ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm")));
        w.Register(w.Module);
        w.EnableScripts();
        var area = new OpenWinter.Game.Areas.AreaLoader(w).Load("m0q1b");
        w.Areas.Add(area);
        Creature At(float x)
        {
            var c = new Creature { RulesInitialised = true, CurrentHitPoints = 10, MaxHitPoints = 10 };
            for (int i = 0; i < 6; i++) c.Abilities[i] = 10;
            c.Classes.Add(new CreatureClass { Class = 10, Level = 5 });
            w.AddToArea(c, area, new(x, 15, 0), 0, exact: true, enterEvent: false);
            return c;
        }
        return (w, area, At(45), At(47));
    }

    static void Script(World w, string name, string source)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "OpenWinter.slnx"))) dir = dir.Parent;
        string include = File.ReadAllText(Path.Combine(dir!.FullName, "tools", "nwscript", "ow_inc.nss"));
        var code = NssCompiler.Compile("#include \"ow_inc\"\n" + source, name, w.Scripts!.Definitions, n => n == "ow_inc" ? include : null, out var error);
        Assert.True(code != null, error);
        w.Scripts.Register(name, new NcsProgram(name, code!));
    }

    [DataFact]
    public void AWardStopsADivinationOutrightForItsTimeAndTheWardedAreaWardsWhatStandsInIt()
    {
        var (w, area, diviner, target) = Make();
        ForkNondetection.Dice = () => 20;
        try
        {
            Assert.False(ForkDivinationWard.IsWarded(w, target));
            Assert.False(ForkNondetection.StopsSpell(w, target, diviner, SpellTable.SchoolDivination, 10));
            Script(w, "t_ward", "void main(){ object m = GetModule(); object t = GetLocalObject(m, \"t\");"
                + " SetLocalInt(m, \"set\", OW_SetDivinationWard(t, 60)); SetLocalInt(m, \"is\", OW_IsDivinationWarded(t));"
                + " SetLocalInt(m, \"can\", OW_CanDivine(GetLocalObject(m, \"v\"), t, 30)); }");
            w.Module.Locals.Objects["t"] = target.Id; w.Module.Locals.Objects["v"] = diviner.Id;
            w.Scripts!.Run("t_ward", w.Module.Id);
            Assert.Equal((1, 1, 0), (w.Module.Locals.Ints["set"], w.Module.Locals.Ints["is"], w.Module.Locals.Ints["can"]));
            Assert.True(ForkNondetection.StopsSpell(w, target, diviner, SpellTable.SchoolDivination, 30));      // a natural 20 and level 30 do not help
            Assert.False(ForkNondetection.StopsSpell(w, target, diviner, SpellTable.SchoolEvocation, 30));
            Assert.False(ForkNondetection.StopsSpell(w, target, target, SpellTable.SchoolDivination, 30));      // its own
            Assert.True(ForkDivination.CanDivine(w, target, target, 1));

            ForkDivinationWard.Set(w, target, 0);
            Assert.False(ForkDivinationWard.IsWarded(w, target));
            ForkDivinationWard.Set(w, target, 6);
            w.SkipTime(7);
            Assert.False(ForkDivinationWard.IsWarded(w, target));                                            // ran out

            ForkDivinationWard.Set(w, area, -1);                                                              // Private Sanctum
            Assert.True(ForkDivinationWard.IsWarded(w, target));
            Assert.False(ForkDivinationWard.Own(w, target));
            Assert.True(ForkNondetection.StopsSpell(w, target, diviner, SpellTable.SchoolDivination, 30));

            w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
            Assert.False(ForkDivinationWard.IsWarded(w, target));
        }
        finally { ForkNondetection.Dice = null; }
    }

    [DataFact]
    public void StrippingTakesEveryPropertyOffAndCountsThem()
    {
        var (w, _, _, _) = Make();
        var item = new Item { BaseItem = 0 };
        item.Properties.Add(new ItemProperty { Type = 0 });
        item.Properties.Add(new ItemProperty { Type = 12 });
        Script(w, "t_strip", "void main(){ object m = GetModule(); SetLocalInt(m, \"n\", OW_StripItemMagic(GetLocalObject(m, \"i\"))); }");
        w.Register(item);
        w.Module.Locals.Objects["i"] = item.Id;
        w.Scripts!.Run("t_strip", w.Module.Id);
        Assert.Equal(2, w.Module.Locals.Ints["n"]);
        Assert.Empty(item.Properties);
        Assert.Equal(0, ForkItemMagic.Strip(w, item));
    }

    [DataFact]
    public void AStormCloudOf360FeetBlocksRangedAttacksAcrossIt()
    {
        var (w, area, shooter, target) = Make();
        Script(w, "t_storm", "void main(){ object m = GetModule(); object t = GetLocalObject(m, \"t\");"
            + " effect e = OW_AreaOfEffectRadius(EffectAreaOfEffect(AOE_PER_FOGACID), 109.728);"
            + " ApplyEffectAtLocation(DURATION_TYPE_TEMPORARY, e, GetLocation(t), 60.0); }");
        w.Module.Locals.Objects["t"] = target.Id;
        w.Scripts!.Run("t_storm", w.Module.Id);
        var cloud = area.Objects.OfType<AreaOfEffect>().Last();
        Assert.Equal(109.728f, cloud.Radius, 2);
        Assert.Equal(0, OpenWinter.Game.Combat.ForkRangedWind.Of(shooter, target));
        cloud.Locals.Ints[OpenWinter.Game.Combat.ForkRangedWind.ZoneLocal] = -1;
        Assert.Equal(OpenWinter.Game.Combat.ForkRangedWind.Impossible, OpenWinter.Game.Combat.ForkRangedWind.Of(shooter, target));
    }

    [DataFact]
    public void UnderACloudWithACastDcASpellNeedsAConcentrationCheck()
    {
        var (w, area, caster, other) = Make();
        var k = EffectConstants.Of(w);
        var e = new Effect { Type = k.AreaOfEffect, SubType = k.Magical };
        e.Ints[0] = 0;
        Assert.NotNull(ForkAreaShapes.Shape(e, ForkAreaShapes.Circle, 3, 0, ""));
        w.System<EffectSystem>().ApplyAtLocation(e, k.Temporary, new Location(area.Id, caster.Position, 0), 60);
        var cloud = area.Objects.OfType<AreaOfEffect>().Last();
        Assert.Equal(0, ForkPreCast.CloudDc(caster));
        cloud.Locals.Ints[ForkPreCast.CastDcLocal] = 100;
        Assert.Equal(100, ForkPreCast.CloudDc(caster));
        Assert.Equal("grappled", ForkPreCast.Check(w, caster, 0, 10, 3, 0, GameObject.InvalidId));      // no roll reaches 103
        cloud.Locals.Ints[ForkPreCast.CastDcLocal] = 1;
        Assert.Null(ForkPreCast.Check(w, caster, 0, 10, 0, 0, GameObject.InvalidId));                   // DC 1 + 0
        cloud.Locals.Ints[ForkPreCast.CastDcLocal] = 100;
        caster.Position = new System.Numerics.Vector3(caster.Position.X + 20, caster.Position.Y, caster.Position.Z);
        Assert.Equal(0, ForkPreCast.CloudDc(caster));                                                    // outside it
        Assert.Null(ForkPreCast.Check(w, caster, 0, 10, 3, 0, GameObject.InvalidId));
    }
}
