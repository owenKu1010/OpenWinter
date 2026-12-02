using System.Numerics;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Inventory;
using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Players;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.WorldObjects;
using OpenWinter.Net;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// Request 190, furniture: a placeable's footprint follows it while the game runs, a pick of a place runs the asking
/// script's own handler, and an item can name the script its Unique Power runs.
/// </summary>
public class ForkFurnishTests
{
    static string ScriptsDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "tests", "scripts"))) dir = dir.Parent;
        return Path.Combine(dir!.FullName, "tests", "scripts");
    }

    sealed class Room
    {
        public required World World;
        public required Area Area;
        public required Creature Pc;
        public LocalVariables M => World.Module.Locals;
        public NwnxRegistry Registry => World.System<NwnxRegistry>();

        public NwnxStack Call(string plugin, string function, params NwnxValue[] args)
        {
            for (int i = args.Length - 1; i >= 0; i--) Registry.Stack.Push(args[i]);
            Assert.True(Registry.Call(plugin, function));
            return Registry.Stack;
        }
    }

    static Room Make()
    {
        var rm = new ResMan(TestData.Paths);
        rm.Add(new DirectorySource(ScriptsDir()));
        rm.AddBaseGame();
        var world = new World(rm);
        world.EnableScripts();
        world.Register(world.Module);
        var area = new Area { ResRef = "fur_test", Tag = "fur_test", Width = 4, Height = 4 };
        world.Register(area);
        world.Areas.Add(area);
        area.Walkmesh.Add(new(0, 0, 0), new(40, 0, 0), new(40, 40, 0), 4, true);
        area.Walkmesh.Add(new(0, 0, 0), new(40, 40, 0), new(0, 40, 0), 4, true);
        var pc = new Creature { Tag = "pc" };
        pc.Player = new PlayerSession { Connection = LoopbackConnection.CreatePair().Server, Creature = pc };
        world.AddToArea(pc, area, new Vector3(10, 10, 0), 0);
        return new Room { World = world, Area = area, Pc = pc };
    }

    static NwnxValue O(GameObject? o) => NwnxValue.Object(o?.Id ?? GameObject.InvalidId);
    static NwnxValue I(int v) => NwnxValue.Int(v);
    static NwnxValue F(float v) => NwnxValue.Float(v);
    static NwnxValue S(string v) => NwnxValue.String(v);

    /// <summary>A placeables.2da row whose model has a walkmesh of its own.</summary>
    static int Solid(World w)
    {
        var table = w.Resources.TwoDA("placeables");
        for (int row = 0; row < table.RowCount; row++)
            if (w.Models.GetWalkmesh(table.Get(row, "ModelName"), ResType.Pwk) != null) return row;
        throw new InvalidOperationException("no placeable with a walkmesh");
    }

    static (float X, float Y)? Middle(Area area, GameObject o)
    {
        var mine = area.Walkmesh.Triangles.Where(t => t.Owner == (int)o.Id).ToList();
        if (mine.Count == 0) return null;
        return (mine.Average(t => (t.A.X + t.B.X + t.C.X) / 3), mine.Average(t => (t.A.Y + t.B.Y + t.C.Y) / 3));
    }

    [DataFact]
    public void APlaceablesFootprintFollowsItAndLeavesWithIt()
    {
        var f = Make();
        var w = f.World;
        int ground = f.Area.Walkmesh.Triangles.Count;
        var chair = new Placeable { Tag = "chair", Appearance = Solid(w) };
        w.AddToArea(chair, f.Area, new Vector3(20, 20, 0), 0);
        WalkmeshBuilder.Refresh(w, chair);
        var first = Middle(f.Area, chair);
        Assert.NotNull(first);
        Assert.InRange(first!.Value.X, 17, 23);
        int with = f.Area.Walkmesh.Triangles.Count;
        Assert.True(with > ground);

        // Asking again does not pile a second footprint on the first.
        WalkmeshBuilder.Refresh(w, chair);
        Assert.Equal(with, f.Area.Walkmesh.Triangles.Count);

        // Moved by a script: the footprint goes along, and nothing stays behind.
        f.Call("Object", "SetPosition", O(chair), F(0), F(8), F(30), I(1)); // popped z, y, x
        var moved = Middle(f.Area, chair);
        Assert.InRange(moved!.Value.X, 27, 33);
        Assert.InRange(moved.Value.Y, 5, 11);
        Assert.Equal(with, f.Area.Walkmesh.Triangles.Count);

        // A second piece keeps its own footprint when the first is taken away.
        var table = new Placeable { Tag = "table", Appearance = chair.Appearance };
        w.AddToArea(table, f.Area, new Vector3(8, 30, 0), 0);
        WalkmeshBuilder.Refresh(w, table);
        w.Destroy(chair);
        Assert.Null(Middle(f.Area, chair));
        Assert.NotNull(Middle(f.Area, table));
        Assert.Equal(with, f.Area.Walkmesh.Triangles.Count);

        // An appearance with no walkmesh of its own leaves the ground alone.
        var ghost = new Placeable { Tag = "ghost", Appearance = -1 };
        w.AddToArea(ghost, f.Area, new Vector3(5, 5, 0), 0);
        WalkmeshBuilder.Refresh(w, ghost);
        Assert.Null(Middle(f.Area, ghost));
        Assert.Equal(with, f.Area.Walkmesh.Triangles.Count);
    }

    [DataFact]
    public void APreviewCopyStaysOutOfTheWay()
    {
        var f = Make();
        var w = f.World;
        int ground = f.Area.Walkmesh.Triangles.Count;
        var copy = new Placeable { Tag = "copy", Appearance = Solid(w) };
        w.AddToArea(copy, f.Area, new Vector3(20, 20, 0), 0);
        WalkmeshBuilder.Refresh(w, copy);
        Assert.NotNull(Middle(f.Area, copy));

        Assert.Equal(1, (int)f.Call("OpenWinter", "PlaceableBlocks", I(0), O(copy)).Pop()!.Value.Value!);
        Assert.Null(Middle(f.Area, copy));
        Assert.Equal(ground, f.Area.Walkmesh.Triangles.Count);
        Assert.Equal(1, copy.Locals.Ints[WalkmeshBuilder.NoWalkmesh]);
        // Moved, or the whole area built again: still out.
        f.Call("Object", "SetPosition", O(copy), F(0), F(8), F(30), I(1));
        Assert.Null(Middle(f.Area, copy));
        WalkmeshBuilder.Refresh(w, copy);
        Assert.Null(Middle(f.Area, copy));

        Assert.Equal(1, (int)f.Call("OpenWinter", "PlaceableBlocks", I(1), O(copy)).Pop()!.Value.Value!);
        Assert.InRange(Middle(f.Area, copy)!.Value.X, 27, 33);
        Assert.False(copy.Locals.Ints.ContainsKey(WalkmeshBuilder.NoWalkmesh));
        Assert.Equal(2, (int)f.Call("OpenWinter", "PlaceableBlocks", I(0), O(f.Pc)).Pop()!.Value.Value!);
    }

    [DataFact]
    public void TakingOneOwnerOutKeepsTheOthers()
    {
        var wm = new Walkmesh();
        wm.Add(new(0, 0, 0), new(10, 0, 0), new(10, 10, 0), 4, true);
        wm.SetPlaceableOwner(7); wm.Add(new(1, 1, 0), new(2, 1, 0), new(2, 2, 0), 0, false, 7);
        wm.SetPlaceableOwner(8); wm.Add(new(5, 5, 0), new(6, 5, 0), new(6, 6, 0), 0, false, 8);
        Assert.True(wm.RemoveOwner(7));
        Assert.False(wm.RemoveOwner(7));
        Assert.False(wm.RemoveOwner(0));
        Assert.Equal(2, wm.Triangles.Count);
        Assert.Contains(wm.Triangles, t => t.Owner == 8);
        Assert.DoesNotContain(wm.Triangles, t => t.Owner == 7);
    }

    [DataFact]
    public void APickRunsTheAskingScriptAndNotTheModules()
    {
        var f = Make();
        var w = f.World;
        w.Module.Scripts["Mod_OnPlrTarget"] = "items_acq";
        var npc = new Creature { Tag = "npc" };
        Assert.Equal(2, (int)f.Call("OpenWinter", "PickLocation", F(0), I(-1), S("items_act"), O(npc)).Pop()!.Value.Value!);
        Assert.Equal(2, (int)f.Call("OpenWinter", "PickLocation", F(0), I(-1), S(""), O(f.Pc)).Pop()!.Value.Value!);
        Assert.False(f.Pc.AwaitingTarget);

        Assert.Equal(1, (int)f.Call("OpenWinter", "PickLocation", F(5), I(3), S("items_act"), O(f.Pc)).Pop()!.Value.Value!);
        Assert.True(f.Pc.AwaitingTarget);
        ClientRequests.Handle(w, f.Pc, "target", $"{{\"object\":{f.Area.Id},\"position\":[12,10,0],\"facing\":90}}");
        Assert.Equal(1, f.M.Ints["act"]);
        Assert.False(f.M.Ints.ContainsKey("acq"));
        Assert.Equal(f.Area.Id, w.LastTarget?.Target);
        Assert.Equal(90f, (float)f.Call("OpenWinter", "PickFacing").Pop()!.Value.Value!);
        Assert.False(f.Pc.AwaitingTarget);
        Assert.Equal("", f.Pc.PickScript);

        // Farther than the range: the script still runs, and reads a cancelled pick.
        f.Call("OpenWinter", "PickLocation", F(5), I(3), S("items_act"), O(f.Pc)).Pop();
        ClientRequests.Handle(w, f.Pc, "target", $"{{\"object\":{f.Area.Id},\"position\":[30,10,0]}}");
        Assert.Equal(2, f.M.Ints["act"]);
        Assert.Equal(GameObject.InvalidId, w.LastTarget?.Target);
        Assert.Equal(f.Pc.FacingDegrees, w.LastPickFacing);

        // The next plain EnterTargetingMode pick goes to the module again.
        f.Pc.AwaitingTarget = true;
        ClientRequests.Handle(w, f.Pc, "target", $"{{\"object\":{f.Area.Id},\"position\":[11,10,0]}}");
        Assert.Equal(2, f.M.Ints["act"]);
        Assert.Equal(1, f.M.Ints["acq"]);
    }

    [DataFact]
    public void AnItemThatNamesItsOwnScriptSkipsTheModules()
    {
        var f = Make();
        var w = f.World;
        w.Module.Scripts["Mod_OnActvtItem"] = "items_acq";
        var inv = w.Inventory;
        var chair = inv.CreateOn("nw_wswls001", f.Pc, 1, "")!;
        var unique = new ItemProperty { Type = 15, SubType = 335, CostTable = 3, CostTableValue = 2, DurationType = 2 };
        chair.Properties.Add(unique);
        chair.Charges = 20;
        f.M.Ints.Remove("acq");

        chair.Locals.Strings[InventorySystem.ActivateLocal] = "items_act";
        Assert.True(inv.UseItemProperty(f.Pc, chair, unique, f.Pc.Id, Location.Invalid, true));
        Assert.Equal(1, f.M.Ints["act"]);
        Assert.Equal(chair.Id, f.M.Objects["act_item"]);
        Assert.Equal(f.Pc.Id, f.M.Objects["act_by"]);
        Assert.False(f.M.Ints.ContainsKey("acq"));
        Assert.Equal(15, chair.Charges);

        chair.Locals.Strings.Remove(InventorySystem.ActivateLocal);
        Assert.True(inv.UseItemProperty(f.Pc, chair, unique, f.Pc.Id, Location.Invalid, true));
        Assert.Equal(1, f.M.Ints["act"]);
        Assert.Equal(1, f.M.Ints["acq"]);
    }

    [DataFact]
    public void AWeightAndAWorthSetByScriptStayWithTheItem()
    {
        var f = Make();
        var w = f.World;
        var inv = w.Inventory;
        var chest = inv.CreateOn("nw_wswls001", f.Pc, 1, "")!;
        var plain = OpenWinter.Game.Persistence.ObjectSerializer.ItemGff(w, chest, 0);
        Assert.False(plain.Has(Item.WeightField));
        Assert.False(plain.Has(Item.BaseValueField));

        f.Call("Item", "SetWeight", O(chest), I(250));
        f.Call("Item", "SetBaseGoldPieceValue", O(chest), I(2));
        var copy = inv.Copy(chest, copyVars: false);
        Assert.Equal((250, 2), (copy.WeightOverride, copy.BaseValueOverride));

        var back = w.Items.FromTemplate(OpenWinter.Game.Persistence.ObjectSerializer.ItemGff(w, chest, 0));
        Assert.Equal((250, 2), (back.WeightOverride, back.BaseValueOverride));

        // A worth that was worked out again is not written.
        chest.Reprice();
        back = w.Items.FromTemplate(OpenWinter.Game.Persistence.ObjectSerializer.ItemGff(w, chest, 0));
        Assert.Equal((250, (int?)null), (back.WeightOverride, back.BaseValueOverride));
    }
}
