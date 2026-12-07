using System.Numerics;
using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// Request 731: item 4, a destroyed soul comes back by no means (the aleax's victim until the ransom is paid); item 9, the dry
/// lich's canopic jars (one left is enough, 1d6 weeks) and the fast healing that stops when it is wet.
/// </summary>
public class ForkRequest731Tests
{
    static (World W, Area Area) Stage()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame();
        var w = new World(rm);
        w.Register(w.Module);
        var area = new Area { ResRef = "r731", Tag = "r731", Width = 4, Height = 4 };
        w.Register(area);
        w.Areas.Add(area);
        float s = 4 * Area.TileSize;
        area.Walkmesh.Add(new(0, 0, 0), new(s, 0, 0), new(s, s, 0), 4, true);
        area.Walkmesh.Add(new(0, 0, 0), new(s, s, 0), new(0, s, 0), 4, true);
        return (w, area);
    }

    static Creature Spawn(World w, Area area, string tag)
    {
        var c = w.Creatures.FromTemplate(new GffStruct());
        c.AppearanceType = 6;
        c.Tag = tag;
        c.MaxHitPoints = c.CurrentHitPoints = 20;
        w.Register(c);
        w.AddToArea(c, area, new Vector3(5, 5, 0), 0);
        return c;
    }

    static Placeable Jar(World w, Area area)
    {
        var jar = new Placeable { Tag = "DRY_canopic" };
        w.Register(jar);
        w.AddToArea(jar, area, new Vector3(30, 30, 0), 0);
        return jar;
    }

    static int Alive(World w, string tag) => w.AllObjects.OfType<Creature>().Count(c => c.Tag == tag && !c.IsDead);

    [Fact]
    public void OneCanopicJarLeftBringsTheDryLichBackAfterWeeks()
    {
        var (w, area) = Stage();
        var jars = Enumerable.Range(0, 5).Select(_ => Jar(w, area)).ToList();
        var lich = Spawn(w, area, "DRY");
        ForkRebirth.Bind(w, lich, "DRY_canopic", "1d6w");
        HitPoints.Die(w, lich, GameObject.InvalidId);
        int hours = ForkRebirth.Hours(w, lich);
        Assert.InRange(hours, 7 * 24, 6 * 7 * 24);
        Assert.Equal(0, hours % (7 * 24));
        foreach (var jar in jars.Take(4)) w.Destroy(jar);
        w.Clock.AddHours(hours + 1);
        w.System<ForkRebirth>().Step(2f);
        Assert.Equal(1, Alive(w, "DRY"));
    }

    [Fact]
    public void ADestroyedSoulIsNotRebornNorGivenANewBodyUntilItIsFreed()
    {
        var (w, area) = Stage();
        Jar(w, area);
        var lich = Spawn(w, area, "DRY");
        ForkRebirth.Bind(w, lich, "DRY_canopic", "1");
        HitPoints.Die(w, lich, GameObject.InvalidId);
        lich.Locals.Ints[ForkSoulBind.LocalDestroyed] = 1;
        w.Clock.AddHours(ForkRebirth.Hours(w, lich) + 1);
        w.System<ForkRebirth>().Step(2f);
        Assert.Equal(0, Alive(w, "DRY"));
        Assert.Equal(ForkReincarnate.NotApplicable, ForkReincarnate.Apply(w, lich, 1, 0, 0, 0));

        var k = EffectConstants.Of(w);
        void Raise() => w.System<EffectSystem>().Apply(new Effect { Type = k.Resurrection, Creator = GameObject.InvalidId }, k.Instant, lich, 0);
        Raise();
        Assert.True(lich.IsDead);
        lich.Locals.Ints.Remove(ForkSoulBind.LocalDestroyed);          // the ransom is paid
        Raise();
        Assert.False(lich.IsDead);
    }

    [DataFact]
    public void DampWaterSpellsAndWaterCloudsStopADryLichsFastHealing()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var source = new MemorySource("r731");
        void Table(string name, string text) => source.Set(ResKey.Of(name, ResType.TwoDA), Encoding.ASCII.GetBytes(("2DA V2.0\n\n" + text).Replace("\n", "\r\n")));
        Table(ForkTemplates.Table, "    Label\n0   dry\n");
        Table(ForkTemplateCond.Table, "   Template Cond  Kind  Param\n0  dry      !wet  regen 2\n");
        Table(ForkSpellDescriptors.Table, "   Spell Descriptor\n0  107   Wet\n");
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        var c = w.Creatures.FromBlueprint("nw_goblina")!;
        var pc = f.Join("Other").Item1.Creature!;
        w.AddToArea(c, pc.Area!, pc.Position, 0);
        CreatureRules.EnsureInit(w, c);
        ForkTemplates.ApplyStage(w, c, "dry");
        var cond = w.System<ForkTemplateCond>();
        bool Heals()
        {
            cond.Sync(c);
            return c.Effects.Any(e => e.Tag == ForkTemplateCond.TagPrefix + "DRY");
        }

        Assert.True(Heals());
        c.Area!.Locals.Ints[ForkTemplateCond.HumidLocal] = 1;
        Assert.False(Heals());
        c.Area.Locals.Ints.Remove(ForkTemplateCond.HumidLocal);
        Assert.True(Heals());

        var water = new Effect { Type = NwRules.EffectAbilityIncrease, SpellId = 107, Creator = GameObject.InvalidId };
        ForkTemplateCond.SpellLanded(w, c, water);
        Assert.False(Heals());
        c.Locals.Floats[ForkTemplateCond.WetUntilLocal] = (float)w.RuleTime - 1;      // the round is over
        Assert.True(Heals());
    }
}
