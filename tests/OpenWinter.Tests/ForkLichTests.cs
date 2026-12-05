using System.Numerics;
using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Players;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Requests 352 and 353: class levels that count as turning levels; classes and variables that keep a creature's form.</summary>
public class ForkLichTests
{
    static byte[] Table(string text) => Encoding.ASCII.GetBytes(text.Replace("|", "\r\n"));

    static (World, Creature) Make(string name, string rows, string extra = "")
    {
        var w = new World(ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm")));
        w.Register(w.Module);
        var source = new MemorySource("fork lich");
        source.Set(ResKey.Of(name, ResType.TwoDA), Table("2DA V2.0||   Class Offset Divisor Petrify Book" + extra + "|" + rows));
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        var c = w.Creatures.FromTemplate(new OpenWinter.Aurora.Formats.GffStruct());
        w.Register(c);
        c.Race = 6;
        c.Classes.Clear();
        c.Classes.Add(new CreatureClass { Class = 519, Level = 10 });
        CreatureRules.EnsureInit(w, c);
        return (w, c);
    }

    [DataFact]
    public void TurnLevelTableCountsClassLevelsWithOffsetAndDivisor()
    {
        var (w, c) = Make("fork_turnlevel", "0 519 **** **** **** ****|1 4 3 2 **** ****|");
        using var _ = w.Resources;
        Assert.Equal(10, ForkTurning.TableLevel(w, c));
        c.Classes.Add(new CreatureClass { Class = 4, Level = 9 });
        Assert.Equal(10 + 3, ForkTurning.TableLevel(w, c));        // 9 levels, 3 don't count, 2 to a point: (9 - 3) / 2
    }

    [DataFact]
    public void AllHdCountsAllTheHitDiceOfAClassMember()
    {
        var (w, c) = Make("fork_turnlevel", "0 519 **** **** **** **** 1|", " AllHd");
        using var _ = w.Resources;
        c.Classes.Add(new CreatureClass { Class = 4, Level = 3 });
        Assert.Equal(13, ForkTurning.TableLevel(w, c));            // request 456, 16: all 13 hit dice, not the 10 levels of the class
    }

    [DataFact]
    public void ARevertRowLetsAnothersPolymorphLandAndTakesItBackARoundLater()
    {
        var (w, c) = Make("fork_keepform", "0 519 **** **** **** **** 1|", " Revert");
        using var _ = w.Resources;
        var k = EffectConstants.Of(w);
        Assert.False(ForkDragons.KeepsItsForm(w, c, petrify: false));
        Assert.True(ForkDragons.RevertsForm(w, c));
        w.System<EffectSystem>().Apply(new Effect { Type = k["EFFECT_TYPE_POLYMORPH"], Creator = GameObject.InvalidId }, k.Permanent, c, 0);
        Assert.Contains(c.Effects, e => e.Type == k["EFFECT_TYPE_POLYMORPH"]);
        for (int i = 0; i < 80; i++) w.Step(0.1f);
        Assert.DoesNotContain(c.Effects, e => e.Type == k["EFFECT_TYPE_POLYMORPH"]);
    }

    [DataFact]
    public void ASpellRowRevertsOnlyWhileTheSpellIsOnItAndPetrificationLiftsToo()
    {
        var (w, c) = Make("fork_keepform", "0 **** **** **** 1 **** 1 19026|", " Revert Spell");
        using var _ = w.Resources;
        var k = EffectConstants.Of(w);
        var fx = w.System<EffectSystem>();
        Assert.False(ForkDragons.RevertsForm(w, c, petrify: true));                                  // the vestige isn't on it
        fx.Apply(new Effect { Type = k["EFFECT_TYPE_ABILITY_INCREASE"], SpellId = 19026, Creator = c.Id, Ints = { [0] = 0, [1] = 1 } }, k.Permanent, c, 0);
        Assert.True(ForkDragons.RevertsForm(w, c, petrify: true));
        fx.Apply(new Effect { Type = NwRules.EffectPetrify, Creator = GameObject.InvalidId }, k.Permanent, c, 0);
        Assert.Contains(c.Effects, e => e.Type == NwRules.EffectPetrify);
        for (int i = 0; i < 80; i++) w.Step(0.1f);
        Assert.DoesNotContain(c.Effects, e => e.Type == NwRules.EffectPetrify);
    }

    [DataFact]
    public void ABookRowKeepsTheFormFromOthersButNotFromItself()
    {
        var (w, c) = Make("fork_keepform", "0 519 **** **** **** ****|");
        using var _ = w.Resources;
        var k = EffectConstants.Of(w);
        var fx = w.System<EffectSystem>();
        Assert.True(ForkDragons.KeepsItsForm(w, c, petrify: false));
        Assert.False(ForkDragons.KeepsItsForm(w, c, petrify: true));            // Petrify column empty
        fx.Apply(new Effect { Type = k["EFFECT_TYPE_POLYMORPH"], Creator = GameObject.InvalidId }, k.Permanent, c, 0);
        Assert.DoesNotContain(c.Effects, e => e.Type == k["EFFECT_TYPE_POLYMORPH"]);
        fx.Apply(new Effect { Type = NwRules.EffectPetrify, Creator = GameObject.InvalidId }, k.Permanent, c, 0);
        Assert.Contains(c.Effects, e => e.Type == NwRules.EffectPetrify);        // only polymorph is kept off
        c.Locals.Ints[ForkDragons.KeepFormLocal] = 2;
        Assert.True(ForkDragons.KeepsItsForm(w, c, petrify: true));
    }

    static (World W, Area Area) Stage()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame();
        var w = new World(rm);
        w.Register(w.Module);
        var area = new Area { ResRef = "lich", Tag = "lich", Width = 4, Height = 4 };
        w.Register(area);
        w.Areas.Add(area);
        float s = 4 * Area.TileSize;
        area.Walkmesh.Add(new(0, 0, 0), new(s, 0, 0), new(s, s, 0), 4, true);
        area.Walkmesh.Add(new(0, 0, 0), new(s, s, 0), new(0, s, 0), 4, true);
        return (w, area);
    }

    static Creature Spawn(World w, Area area, Vector3 at)
    {
        var c = w.Creatures.FromTemplate(new GffStruct());
        c.AppearanceType = 6;
        w.Register(c);
        w.AddToArea(c, area, at, 0);
        return c;
    }

    [Fact]
    public void ABoundLichRisesInANewBodyByItsPhylacteryAndLeavesItsThingsBehind()
    {
        var (w, area) = Stage();
        var phylactery = new Placeable { Tag = "PHYL_ONE" };
        w.Register(phylactery);
        w.AddToArea(phylactery, area, new(30, 30, 0), 0);
        var lich = Spawn(w, area, new(5, 5, 0));
        lich.Tag = "LICH_ONE";
        lich.MaxHitPoints = lich.CurrentHitPoints = 50;
        Assert.Equal(ForkRebirth.Done, ForkRebirth.Bind(w, lich, "PHYL_ONE", "3"));
        lich.Locals.Ints["Marked"] = 7;
        var ring = w.Items.FromTemplate(new GffStruct());
        w.Register(ring);
        w.Inventory.MoveTo(ring, lich, merge: false);

        HitPoints.Die(w, lich, GameObject.InvalidId);
        Assert.True(lich.IsDead);
        Assert.False(lich.IsDestroyable);                                  // the corpse stays
        Assert.Equal(3 * 24, ForkRebirth.Hours(w, lich));
        var rule = w.System<ForkRebirth>();
        rule.Step(2f);
        Assert.Equal(1, w.AllObjects.OfType<Creature>().Count(c => c.Tag == "LICH_ONE"));

        w.Clock.AddHours(3 * 24 - 1);
        rule.Step(2f);
        Assert.Equal(1, w.AllObjects.OfType<Creature>().Count(c => c.Tag == "LICH_ONE"));   // not yet
        w.Clock.AddHours(2);
        rule.Step(2f);
        var bodies = w.AllObjects.OfType<Creature>().Where(c => c.Tag == "LICH_ONE" && !c.IsDead).ToList();
        var fresh = Assert.Single(bodies);
        Assert.Equal(50, fresh.CurrentHitPoints);
        Assert.Empty(fresh.Inventory);                                      // nothing carried
        Assert.Contains(ring, lich.Inventory);                              // the things stayed with the corpse
        Assert.Equal(7, fresh.Locals.Ints["Marked"]);
        Assert.Equal("PHYL_ONE", fresh.Locals.Strings[ForkRebirth.AnchorLocal]);   // still bound
        Assert.False(lich.Locals.Strings.ContainsKey(ForkRebirth.AnchorLocal));
        Assert.Same(area, fresh.Area);
        Assert.True(Vector3.Distance(fresh.Position, phylactery.Position) < 3f);
        Assert.Equal(0, ForkRebirth.Hours(w, lich));
    }

    [Fact]
    public void ADestroyedPhylacteryOrARaisedCorpseMeansNoRebirth()
    {
        var (w, area) = Stage();
        var phylactery = new Placeable { Tag = "PHYL_TWO" };
        w.Register(phylactery);
        w.AddToArea(phylactery, area, new(30, 30, 0), 0);
        var a = Spawn(w, area, new(5, 5, 0)); a.Tag = "LICH_A";
        var b = Spawn(w, area, new(8, 8, 0)); b.Tag = "LICH_B";
        ForkRebirth.Bind(w, a, "PHYL_TWO", "1");
        ForkRebirth.Bind(w, b, "PHYL_TWO", "1");
        HitPoints.Die(w, a, GameObject.InvalidId);
        HitPoints.Die(w, b, GameObject.InvalidId);
        HitPoints.Resurrect(w, b);                                          // raised in the meantime
        w.Destroy(phylactery);
        w.Clock.AddHours(30);
        w.System<ForkRebirth>().Step(2f);
        Assert.Equal(1, w.AllObjects.OfType<Creature>().Count(c => c.Tag == "LICH_A"));   // only the corpse
        Assert.False(a.Locals.Strings.ContainsKey(ForkRebirth.AtLocal));
        Assert.Equal(1, w.AllObjects.OfType<Creature>().Count(c => c.Tag == "LICH_B"));

        // No phylactery at death: an ordinary death.
        var c2 = Spawn(w, area, new(10, 10, 0));
        ForkRebirth.Bind(w, c2, "PHYL_TWO", "1");
        HitPoints.Die(w, c2, GameObject.InvalidId);
        Assert.False(c2.Locals.Strings.ContainsKey(ForkRebirth.AtLocal));
        // The book rules off: bound, nothing waits.
        var c3 = Spawn(w, area, new(12, 12, 0));
        w.Module.Locals.Ints[OpenWinter.Game.Skills.SkillSystem.ClassicRulesVariable] = 1;
        Assert.Equal(ForkRebirth.Classic, ForkRebirth.Bind(w, c3, "PHYL_TWO", "1"));
    }

    [Fact]
    public void ASpiritLeavesTheBodyActsAloneAndComesHome()
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Lich");
        var w = f.Server.World;
        var body = session.Creature!;
        var rule = w.System<ForkProjection>();
        var inventoryBefore = body.Inventory.Count + body.Equipment.Count;
        var spirit = rule.Start(body, 2f);
        Assert.NotNull(spirit);
        Assert.Equal(ForkProjection.SpiritTag, spirit!.Tag);
        Assert.Same(body, rule.BodyOf(spirit));
        Assert.Same(spirit, rule.SpiritOf(body));
        Assert.NotNull(body.FamiliarController);                                  // the player drives the spirit
        Assert.Contains(body.Effects, e => e.Tag == ForkProjection.BodyTag);      // the body lies helpless
        Assert.Empty(spirit.Inventory);
        Assert.Equal(inventoryBefore, body.Inventory.Count + body.Equipment.Count);   // nothing left it
        Assert.Null(rule.Start(body, 2f));                                          // one at a time

        for (int i = 0; i < 10 && rule.SpiritOf(body) != null; i++) f.Server.Tick(.6f);
        Assert.Null(rule.SpiritOf(body));                                           // time's up
        Assert.True(spirit.IsDestroyed);
        Assert.DoesNotContain(body.Effects, e => e.Tag == ForkProjection.BodyTag);

        var again = rule.Start(body, 0f);
        Assert.NotNull(again);
        Assert.True(rule.End(body));
        Assert.True(again!.IsDestroyed);
        Assert.False(rule.End(body));
    }
}
