using System.Numerics;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Net;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>接口 260、262、263、264: zones of truth, zones of light, false senses for one observer, hidden life and a tag's end script.</summary>
public class ForkZoneSenseTests
{
    static (World W, OpenWinter.Game.Areas.Area Area) Fresh()
    {
        var w = new World(ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm")));
        w.Register(w.Module);
        var area = new OpenWinter.Game.Areas.AreaLoader(w).Load("m0q1b");
        w.Areas.Add(area);
        return (w, area);
    }

    static Creature Make(World w, OpenWinter.Game.Areas.Area area, float x, float y)
    {
        var c = new Creature { RulesInitialised = true, CurrentHitPoints = 40, MaxHitPoints = 40, Race = 6, Faction = 1, Name = new LocString("C") };
        w.AddToArea(c, area, new(x, y, 0), 0, exact: true, enterEvent: false);
        return c;
    }

    static AreaOfEffect Zone(World w, OpenWinter.Game.Areas.Area area, Effect e, float x, float y)
    {
        var k = EffectConstants.Of(w);
        Assert.NotNull(ForkAreaShapes.Shape(e, ForkAreaShapes.Circle, 6.096f, 0, ""));   // 20 ft
        w.System<EffectSystem>().ApplyAtLocation(e, k.Temporary, new Location(area.Id, new Vector3(x, y, 0), 0), 600);
        return area.Objects.OfType<AreaOfEffect>().Last();
    }

    static Effect AoeEffect(World w)
    {
        var k = EffectConstants.Of(w);
        var e = new Effect { Type = k.AreaOfEffect, SubType = k.Magical, Creator = w.Module.Id };
        e.Ints[0] = 0;   // AOE_PER_FOGACID
        return e;
    }

    static void Run(World w, double seconds) { for (int i = 0; i < (int)(seconds * 10); i++) w.Step(0.1f); }

    [DataFact]
    public void FalseSensoryInputAlsoCoversWhatIsHeardSmelledAndFeltAsAnswersForTheScripts()
    {
        var (w, area) = Fresh();
        var observer = Make(w, area, 30, 15);
        var thing = Make(w, area, 33, 15);
        Assert.Equal("", ForkSeenAs.Sense(w, observer.Id, thing.Id, ForkSeenAs.Hearing));
        Assert.True(ForkSeenAs.SetSense(w, observer, thing, ForkSeenAs.Hearing, "一队马蹄声"));
        Assert.True(ForkSeenAs.SetSense(w, observer, thing, ForkSeenAs.Smell, "腐肉味"));
        Assert.Equal("一队马蹄声", ForkSeenAs.Sense(w, observer.Id, thing.Id, ForkSeenAs.Hearing));
        Assert.Equal("腐肉味", ForkSeenAs.Sense(w, observer.Id, thing.Id, ForkSeenAs.Smell));
        Assert.Equal("", ForkSeenAs.Sense(w, observer.Id, thing.Id, ForkSeenAs.Touch));
        Assert.Equal("", ForkSeenAs.Sense(w, thing.Id, observer.Id, ForkSeenAs.Hearing));              // only for that observer
        Assert.False(ForkSeenAs.SetSense(w, observer, thing, 4, "x"));                                  // no such sense
        Assert.False(ForkSeenAs.SetSense(w, observer, observer, ForkSeenAs.Hearing, "x"));             // not itself
        Assert.True(ForkSeenAs.SetSense(w, observer, thing, ForkSeenAs.Smell, ""));                     // "" takes it away
        Assert.Equal("", ForkSeenAs.Sense(w, observer.Id, thing.Id, ForkSeenAs.Smell));
        ForkSeenAs.Clear(w, observer, null);                                                            // and clearing everything takes the rest
        Assert.Equal("", ForkSeenAs.Sense(w, observer.Id, thing.Id, ForkSeenAs.Hearing));
    }

    [DataFact]
    public void ASpellResistantCreatureIsNotHeldByAZoneOfTruthThatAllowsResistanceAndRollsNoSave()
    {
        var (w, area) = Fresh();
        var resistant = Make(w, area, 30, 15);
        var plain = Make(w, area, 31, 15);
        var saved = new List<uint>();
        var resisted = new List<(uint, int)>();
        ForkTruthZones.Check = (c, dc) => { saved.Add(c.Id); return false; };            // anyone who rolls the save fails it
        ForkTruthZones.Resists = (c, cl) => { resisted.Add((c.Id, cl)); return c == resistant; };
        try
        {
            var e = AoeEffect(w);
            ForkTruthZones.Truth(e, 15, 3, 0);
            Assert.NotNull(ForkTruthZones.Resistible(e, 9, -1));
            var zone = Zone(w, area, e, 30, 15);
            Assert.Equal((9, -1), (zone.TruthResistLevel, zone.TruthSpell));
            Run(w, 0.5);
            Assert.Contains((resistant.Id, 9), resisted);
            Assert.Contains((plain.Id, 9), resisted);
            Assert.DoesNotContain(resistant.Id, saved);                                  // resisted: no save
            Assert.Contains(plain.Id, saved);
            Assert.False(ForkTruthZones.CannotLie(w, resistant));
            Assert.True(ForkTruthZones.CannotLie(w, plain));
        }
        finally { ForkTruthZones.Check = null; ForkTruthZones.Resists = null; }
    }

    [DataFact]
    public void AZoneOfTruthHoldsThoseWhoFailItsSaveWhileTheyStayInside()
    {
        var (w, area) = Fresh();
        var liar = Make(w, area, 30, 15);
        var late = Make(w, area, 50, 15);
        var failing = new HashSet<uint> { liar.Id };
        var asked = new List<(uint, int)>();
        ForkTruthZones.Check = (c, dc) => { if (c == liar || c == late) asked.Add((c.Id, dc)); return !failing.Contains(c.Id); };
        try
        {
            var e = AoeEffect(w);
            Assert.Null(ForkTruthZones.Truth(e, 0, 3, 0));
            Assert.Null(ForkTruthZones.Truth(e, 15, 4, 0));
            Assert.NotNull(ForkTruthZones.Truth(e, 15, 3, 1));
            var zone = Zone(w, area, e, 30, 15);
            Assert.Equal((15, 3, 1), (zone.TruthDC, zone.TruthSave, zone.TruthSaveType));
            Run(w, 0.5);
            Assert.Contains(liar.Id, zone.Inside);
            Assert.Equal([(liar.Id, 15)], asked);                      // rolled once, those outside not at all
            Assert.True(ForkTruthZones.CannotLie(w, liar));
            Assert.False(ForkTruthZones.CannotLie(w, late));
            ForkLies.Dice = () => 20;
            Assert.False(ForkLies.Bluff(w, liar, late));               // can't tell the lie at all
            Assert.False(ForkLies.Lied(w, liar));
            Assert.False(ForkLies.Doubts(liar, late));

            late.Position = new(31, 15, 0);                            // comes in later: saves too, and makes it
            Run(w, 0.5);
            Assert.Contains((late.Id, 15), asked);
            Assert.Contains(late.Id, zone.TruthFree);
            Assert.False(ForkTruthZones.CannotLie(w, late));
            Run(w, 1);
            Assert.Equal(2, asked.Count);                              // nobody rolls twice while inside

            liar.Position = new(50, 15, 0);                            // leaving ends it
            Run(w, 0.5);
            Assert.DoesNotContain(liar.Id, zone.TruthHeld);
            Assert.False(ForkTruthZones.CannotLie(w, liar));
            Assert.True(ForkLies.Bluff(w, liar, late));
            Assert.True(ForkLies.Lied(w, liar));

            liar.Position = new(30, 15, 0);                            // and coming back rolls again
            Run(w, 0.5);
            Assert.Equal(3, asked.Count);
            Assert.True(ForkTruthZones.CannotLie(w, liar));

            // the plain mark: a local, or an effect's tag
            late.Locals.Ints[ForkTruthZones.NoLie] = 1;
            Assert.True(ForkTruthZones.CannotLie(w, late));
            Assert.False(ForkLies.Bluff(w, late, liar));
        }
        finally { ForkTruthZones.Check = null; ForkLies.Dice = () => Random.Shared.Next(1, 21); }
    }

    [DataFact]
    public void AZoneOfLightChangesHowFarWhatStandsInItIsSeenAndHowWellItHides()
    {
        var (w, area) = Fresh();
        var hider = Make(w, area, 30, 15);
        var watcher = Make(w, area, 45, 15);
        Assert.Equal(100, ForkAreaLight.At(w, hider));
        Assert.Equal(30f, ForkAreaLight.Sight(w, watcher, hider, 30f));

        var e = AoeEffect(w);
        Assert.Null(ForkAreaLight.Light(e, 301));
        Assert.NotNull(ForkAreaLight.Light(e, 300));
        Assert.Null(ForkAreaLight.Light(e, -1));
        Assert.NotNull(ForkAreaLight.Light(e, 0));
        var zone = Zone(w, area, e, 30, 15);
        Assert.Equal(0, zone.LightPercent);
        Assert.True(ForkAreaLight.Any(w, area));
        Assert.Equal(0, ForkAreaLight.At(w, hider));                   // pitch dark where the hider stands
        Assert.Equal(100, ForkAreaLight.At(w, watcher));
        Assert.Equal(0f, ForkAreaLight.Sight(w, watcher, hider, 30f));
        Assert.Equal(30f, ForkAreaLight.Sight(w, hider, watcher, 30f));   // looking out of the dark at one in the light
        Assert.Equal(4, ForkAreaLight.HideBonus(w, hider));
        Assert.Equal(0, ForkAreaLight.HideBonus(w, watcher));
        Assert.True(ForkAreaLight.Hides(w, watcher, hider));
        Assert.False(OpenWinter.Game.Combat.CombatVision.CanSee(w, watcher, hider));

        Assert.True(ForkAreaLight.Set(w, zone, 50));                   // the manifester turns it up
        Assert.Equal(15f, ForkAreaLight.Sight(w, watcher, hider, 30f));
        Assert.Equal(2, ForkAreaLight.HideBonus(w, hider));
        Assert.False(ForkAreaLight.Hides(w, watcher, hider));
        Assert.Contains(ForkAreaLight.Mark + "50", zone.PlacedBy!.Strings[3]);   // saved with the area's effect
        Assert.True(ForkAreaLight.Set(w, zone, 75));
        Assert.Equal(30f, ForkAreaLight.Sight(w, watcher, hider, 30f));          // under half taken away: range unchanged
        Assert.Equal(1, ForkAreaLight.HideBonus(w, hider));
        Assert.True(ForkAreaLight.Set(w, zone, 200));
        Assert.Equal(60f, ForkAreaLight.Sight(w, watcher, hider, 30f));
        Assert.Equal(0, ForkAreaLight.HideBonus(w, hider));
        Assert.True(ForkAreaLight.Set(w, zone, 300));                           // control light's triple bright (request 597)
        Assert.Equal(90f, ForkAreaLight.Sight(w, watcher, hider, 30f));
        Assert.False(ForkAreaLight.Set(w, zone, 305));
        Assert.True(ForkAreaLight.Set(w, zone, -1));
        Assert.Equal(100, ForkAreaLight.At(w, hider));
        Assert.False(ForkAreaLight.Any(w, area));
    }

    [DataFact]
    public void ATagsEndScriptRunsHoweverTheEffectGoesAndHiddenLifeGoesWithIt()
    {
        var (w, area) = Fresh();
        var c = Make(w, area, 30, 15);
        var k = EffectConstants.Of(w);
        var fx = w.System<EffectSystem>();
        var ended = new List<(string Script, bool Early)>();
        ForkLifeSigns.Ended = (o, script, early) => { if (o == c) ended.Add((script, early)); };
        try
        {
            Effect Trance() { var e = new Effect { Type = k.VisualEffect, SubType = k.Magical, Creator = c.Id, Tag = ForkLifeSigns.Name, CasterLevel = 5 }; e.Ints[0] = 0; return e; }
            Assert.False(ForkLifeSigns.Hidden(c));
            c.Locals.Strings[ForkLifeSigns.EndPrefix + ForkLifeSigns.Name] = "x_wake";

            var first = Trance();
            fx.Apply(first, k.Temporary, c, 600);
            Assert.True(ForkLifeSigns.Hidden(c));
            Assert.True(fx.Remove(c, c.Effects.First(x => x.Tag == ForkLifeSigns.Name)));   // a script took it off
            Run(w, 0.3);
            Assert.False(ForkLifeSigns.Hidden(c));
            Assert.Equal([("x_wake", true)], ended);
            Assert.Equal(1, c.Locals.Ints[ForkLifeSigns.EarlyLocal]);

            fx.Apply(Trance(), k.Temporary, c, 600);                   // dispel magic wakes it too
            var dispel = new Effect { Type = k.DispelAll, SubType = k.Magical, Creator = c.Id, CasterLevel = 40 };
            dispel.Ints[0] = 40;
            fx.Apply(dispel, k.Instant, c, 0);
            Run(w, 0.5);
            Assert.True(!ForkLifeSigns.Hidden(c), string.Join(";", c.Effects.Select(x => $"type {x.Type} sub {x.SubType}/{k.Magical} hidden {x.Hidden} cl {x.CasterLevel} link {x.LinkId} tag {x.Tag}")));
            Assert.Equal(2, ended.Count);
            Assert.True(ended[1].Early);

            fx.Apply(Trance(), k.Temporary, c, 1);                     // and running out: not early
            Run(w, 2);
            Assert.Equal(3, ended.Count);
            Assert.False(ended[2].Early);
            Assert.Equal(0, c.Locals.Ints[ForkLifeSigns.EarlyLocal]);

            c.Locals.Ints[ForkLifeSigns.Name] = 1;                     // the plain local
            Assert.True(ForkLifeSigns.Hidden(c));
        }
        finally { ForkLifeSigns.Ended = null; }
    }

    static int Call(World w, string function, params NwnxValue[] args)
    {
        var reg = w.System<NwnxRegistry>();
        foreach (var a in args) reg.Stack.Push(a);
        Assert.True(reg.Call("OpenWinter", function));
        return (int)reg.Stack.Pop()!.Value.Value!;
    }

    static List<SpawnMessage> Spawns(LoopbackConnection client, uint id) =>
        ModuleTransitionTests.Fixture.Drain(client).Select(x => new MessageReader(x)).Where(r => r.Type == MessageType.Spawn)
            .Select(SpawnMessage.Read).Where(m => m.ObjectId == id).ToList();

    [DataFact]
    public void OneObserverTakesAThingForSomethingElse()
    {
        using var f = new ModuleTransitionTests.Fixture(); var (s, client) = f.Join("Alice");
        var w = f.Server.World; var pc = s.Creature!;
        var npc = new Creature { RulesInitialised = true, CurrentHitPoints = 40, MaxHitPoints = 40, Race = 6, Faction = 1, Name = new LocString("Bob"), AppearanceType = 6 };
        w.AddToArea(npc, pc.Area!, pc.Position + new Vector3(1, 0, 0), 0, exact: true, enterEvent: false);
        for (int i = 0; i < 5; i++) f.Server.Tick(0.1f);
        ModuleTransitionTests.Fixture.Drain(client);
        Assert.Contains(npc.Id, s.Known);

        NwnxValue O(GameObject o) => NwnxValue.Object(o.Id);
        Assert.Equal(1, Call(w, "SeenAs", O(pc), O(npc), NwnxValue.Int(31), NwnxValue.String("一只狗"), NwnxValue.Int(150), NwnxValue.Int(-1)));
        var spawn = Assert.Single(Spawns(client, npc.Id));             // shown again at once
        Assert.Equal(31, spawn.Appearance.Type);
        Assert.Equal("一只狗", spawn.Name);
        Assert.Equal(1.5f, spawn.Appearance.Scale, 3);
        Assert.Equal(6, npc.AppearanceType);                           // the thing itself is unchanged
        Assert.Equal(31, Call(w, "SeenAsWhat", O(pc), O(npc), NwnxValue.Int(0)));
        Assert.Equal(150, Call(w, "SeenAsWhat", O(pc), O(npc), NwnxValue.Int(1)));
        Assert.Equal(-1, Call(w, "SeenAsWhat", O(npc), O(pc), NwnxValue.Int(0)));   // nobody else
        Assert.Equal("一只狗", OpenWinter.Game.Nwnx.Plugins.PlayerPlugin.ShownName(w, npc, pc, "Bob"));

        Assert.Equal(2, Call(w, "SeenAs", O(pc), O(npc), NwnxValue.Int(-1), NwnxValue.String(""), NwnxValue.Int(200), NwnxValue.Int(-1)));   // half again at most
        Assert.Equal(2, Call(w, "SeenAs", O(pc), O(pc), NwnxValue.Int(31), NwnxValue.String(""), NwnxValue.Int(0), NwnxValue.Int(-1)));     // not itself

        if (pc.Area!.Objects.OfType<Door>().FirstOrDefault(d => !d.IsOpen && s.Known.Contains(d.Id)) is { } door)
        {
            Assert.Equal(1, Call(w, "SeenAs", O(pc), O(door), NwnxValue.Int(-1), NwnxValue.String(""), NwnxValue.Int(0), NwnxValue.Int(1)));
            Assert.True(Assert.Single(Spawns(client, door.Id)).Flags.HasFlag(ObjectFlags.Open));   // a shut door taken for open
            Assert.False(door.IsOpen);
        }

        Assert.True(ForkSeenAs.Flags(new ForkSeenAs.Seen { Open = 1 }, ObjectFlags.Selectable).HasFlag(ObjectFlags.Open));
        Assert.Equal(ObjectFlags.Selectable, ForkSeenAs.Flags(new ForkSeenAs.Seen { Open = 0 }, ObjectFlags.Selectable | ObjectFlags.Open));
        Assert.True(Call(w, "SeenAsClear", O(pc), NwnxValue.Object(GameObject.InvalidId)) >= 1);
        spawn = Assert.Single(Spawns(client, npc.Id));
        Assert.Equal(6, spawn.Appearance.Type);
        Assert.Equal("Bob", spawn.Name);
        Assert.Equal("Bob", OpenWinter.Game.Nwnx.Plugins.PlayerPlugin.ShownName(w, npc, pc, "Bob"));
    }
}
