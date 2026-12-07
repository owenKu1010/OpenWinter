using System.Numerics;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Inventory;
using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>ForkTraces (requests 253, 254, 255): the record of who did what, where and when, for areas, creatures and items.</summary>
public class ForkTracesTests
{
    static (World W, Area A, Area B, Creature C) Make()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame();
        var w = new World(rm);
        w.Register(w.Module);
        Area NewArea(string tag)
        {
            var area = new Area { ResRef = tag, Tag = tag };
            w.Register(area);
            w.Areas.Add(area);
            return area;
        }
        var a = NewArea("trace_a");
        var b = NewArea("trace_b");
        var c = Creature(w, a, new Vector3(10, 10, 0));
        return (w, a, b, c);
    }

    static Creature Creature(World w, Area area, Vector3 at)
    {
        var c = w.Creatures.FromTemplate(new GffStruct());
        c.Classes.Add(new CreatureClass { Class = 4, Level = 5 });
        c.Race = 6;
        c.Gender = 1;
        c.MaxHitPoints = c.CurrentHitPoints = 30;
        w.Register(c);
        CreatureRules.EnsureInit(w, c);
        w.AddToArea(c, area, at, 0);
        return c;
    }

    [DataFact]
    public void AnItemKeepsWhoEquippedIt()
    {
        var (w, _, _, c) = Make();
        var item = w.Items.FromTemplate(new GffStruct());
        w.Register(item);
        ForkTraces.Equipped(w, c, item);
        Assert.Equal(c.Id, Assert.Single(ForkTraces.Of(w, item, ForkTraceKind.Equip)).Actor);
        Assert.Empty(ForkTraces.Of(w, c, ForkTraceKind.Equip));
    }

    [DataFact]
    public void ATeleportIsKeptByBothAreasAndTheOneMovedButAWalkIsNot()
    {
        var (w, a, b, c) = Make();
        w.Jump(c, new Location(b.Id, new Vector3(5, 5, 0), 90));
        var there = Assert.Single(ForkTraces.RecentTeleports(w, b, 60));
        Assert.Equal((c.Id, a.Id, b.Id), (there.Actor, there.From.Area, there.To.Area));
        Assert.Equal(new Vector3(10, 10, 0), there.From.Position);
        Assert.Equal((6, 1), (there.Race, there.Gender));
        Assert.Single(ForkTraces.RecentTeleports(w, a, 60));
        Assert.Single(ForkTraces.Of(w, c, ForkTraceKind.Teleport));
        // Coming and going are kept too: left a, entered b.
        Assert.Equal(ForkTraceKind.Leave, ForkTraces.Of(w, a, ForkTraceKind.Leave | ForkTraceKind.Enter)[0].Kind);
        Assert.Equal(ForkTraceKind.Enter, ForkTraces.Of(w, b, ForkTraceKind.Leave | ForkTraceKind.Enter)[0].Kind);

        // A walk through a transition and a hop of a few feet are not teleports.
        w.Jump(c, new Location(a.Id, new Vector3(10, 10, 0), 0), teleport: false);
        w.Jump(c, new Location(a.Id, new Vector3(11, 10, 0), 0));
        Assert.Single(ForkTraces.RecentTeleports(w, a, 60));
        // Time passes: one round (6 s) later it is not within 5 seconds, still within 10.
        w.Clock.AddSeconds(6);
        Assert.Empty(ForkTraces.RecentTeleports(w, b, 5));
        Assert.Single(ForkTraces.RecentTeleports(w, b, 10));
        Assert.InRange(ForkTraces.AgeSeconds(w, there), 6, 6.01);
    }

    [DataFact]
    public void AnItemRemembersWhoHadItAndCarriesItAlong()
    {
        var (w, a, _, c) = Make();
        var d = Creature(w, a, new Vector3(12, 10, 0));
        d.Gender = 0;
        var inv = w.System<InventorySystem>();
        var item = w.Items.FromTemplate(new GffStruct().SetInt("BaseItem", 1));
        w.Register(item);
        Assert.Empty(ForkTraces.Of(w, item));
        Assert.NotNull(inv.MoveTo(item, c, force: true));
        w.Clock.AddSeconds(30);
        Assert.NotNull(inv.MoveTo(item, d, actor: c, source: c, force: true));
        // Newest first: d got it from c, c lost it, c got it from nowhere.
        var held = ForkTraces.Of(w, item);
        Assert.Equal(new[] { ForkTraceKind.Acquire, ForkTraceKind.Lose, ForkTraceKind.Acquire }, held.Select(t => t.Kind));
        Assert.Equal((d.Id, 0, c.Id), (held[0].Actor, held[0].Gender, held[0].Other));
        Assert.Equal((c.Id, 1), (held[2].Actor, held[2].Gender));
        Assert.Equal(GameObject.InvalidId, held[2].Other);
        // The record is the item's own local: a copy of the item has it.
        Assert.Equal(3, ForkTraces.Parse(item.Locals.Strings[ForkTraces.Local]).Count);
        // The creatures keep it with the item as the other one.
        Assert.Equal(item.Id, ForkTraces.Of(w, d, ForkTraceKind.Acquire).Single().Other);
        Assert.Equal(item.Id, ForkTraces.Of(w, c, ForkTraceKind.Lose).Single().Other);
    }

    [DataFact]
    public void BeingMadeCopiedOrLoadedWithAnItemIsNotAHandOver()
    {
        var (w, a, _, c) = Make();
        var inv = w.System<InventorySystem>();
        var item = w.Items.FromTemplate(new GffStruct().SetInt("BaseItem", 1));
        w.Register(item);
        c.Inventory.Add(item);
        item.Possessor = c.Id;
        inv.FireSpawnAcquires(c);
        inv.FireLoginAcquires(c);
        inv.Acquired(c, item);
        Assert.Empty(ForkTraces.Of(w, item));
        Assert.Empty(ForkTraces.Of(w, c, ForkTraceKind.Acquire));
        Assert.False(item.Locals.Strings.ContainsKey(ForkTraces.Local));
        // Put into its first area (made or loaded): nothing either, on it or on the area.
        Assert.False(c.Locals.Strings.ContainsKey(ForkTraces.Local));
        Assert.Empty(ForkTraces.Of(w, a));
    }

    [DataFact]
    public void FightsSpellsAndAScriptsOwnAreKeptWithinTheLimits()
    {
        var (w, a, _, c) = Make();
        var d = Creature(w, a, new Vector3(12, 10, 0));
        ForkTraces.Attacked(w, c, d);
        ForkTraces.Attacked(w, c, d);                              // the same fight
        Assert.Single(ForkTraces.Of(w, c, ForkTraceKind.Attack));
        Assert.Equal(c.Id, ForkTraces.Of(w, d, ForkTraceKind.Attack).Single().Actor);
        Assert.Single(ForkTraces.Of(w, a, ForkTraceKind.Attack));
        w.Clock.AddSeconds(40);
        ForkTraces.Attacked(w, c, d);                              // a new one
        Assert.Equal(2, ForkTraces.Of(w, c, ForkTraceKind.Attack).Count);

        ForkTraces.SpellUsed(w, c, 100, d);
        var spell = ForkTraces.Of(w, a, ForkTraceKind.Spell).Single();
        Assert.Equal((100, d.Id), (spell.Value, spell.Other));
        Assert.True(ForkTraces.Add(w, c, 7, "说了\t谎", d));
        var mine = ForkTraces.Of(w, d, ForkTraceKind.Custom).Single();
        Assert.Equal((7, "说了 谎"), (mine.Value, mine.Text));

        // At most OW_TRACE_MAX per object, the oldest go first; none older than OW_TRACE_HOURS game hours.
        w.Module.Locals.Ints[ForkTraces.MaxLocal] = 3;
        for (int i = 0; i < 5; i++) ForkTraces.Add(w, c, i, "", null);
        Assert.Equal(new[] { 4, 3, 2 }, ForkTraces.Of(w, c).Select(t => t.Value));
        w.Module.Locals.Ints.Remove(ForkTraces.MaxLocal);
        w.Clock.AddHours(ForkTraces.DefaultHours + 1);
        ForkTraces.Add(w, c, 9, "", null);
        Assert.Equal(9, ForkTraces.Of(w, c).Single().Value);

        // Switched off: nothing.
        w.Module.Locals.Ints[ForkTraces.OffLocal] = 1;
        Assert.False(ForkTraces.Add(w, c, 10, "", null));
        Assert.Single(ForkTraces.Of(w, c));
    }

    [DataFact]
    public void ScriptsCountAndReadTheEntries()
    {
        var (w, a, b, c) = Make();
        w.Jump(c, new Location(b.Id, new Vector3(5, 5, 0), 90));
        var reg = w.System<NwnxRegistry>();
        object? P() => reg.Stack.Pop()?.Value;
        foreach (var v in new[] { NwnxValue.Object(b.Id), NwnxValue.Int((int)ForkTraceKind.Teleport), NwnxValue.Float(60) }) reg.Stack.Push(v);
        Assert.True(reg.Call("OpenWinter", "TraceCount"));
        Assert.Equal(1, P());
        foreach (var v in new[] { NwnxValue.Object(b.Id), NwnxValue.Int(0), NwnxValue.Int((int)ForkTraceKind.Teleport), NwnxValue.Float(60) }) reg.Stack.Push(v);
        Assert.True(reg.Call("OpenWinter", "Trace"));
        Assert.Equal((int)ForkTraceKind.Teleport, P());   // kind
        reg.Stack.Pop();                                                     // age
        Assert.Equal(c.Id, P());                          // actor
        for (int i = 0; i < 7; i++) reg.Stack.Pop();                         // name, race, gender, years, other, other's name, value
        Assert.Equal(a.Id, ((Location)P()!).Area);        // from
        Assert.Equal(b.Id, ((Location)P()!).Area);        // to

        foreach (var v in new[] { NwnxValue.Object(c.Id), NwnxValue.Int(3), NwnxValue.String("见了国王"), NwnxValue.Object(GameObject.InvalidId) }) reg.Stack.Push(v);
        Assert.True(reg.Call("OpenWinter", "AddTrace"));
        Assert.Equal(1, P());
        Assert.Equal("见了国王", ForkTraces.Of(w, b, ForkTraceKind.Custom).Single().Text);
    }
}
