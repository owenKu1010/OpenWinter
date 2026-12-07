using Godot;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Client;

public partial class Main
{
    /// <summary>Part of --verify-mcraft: with the module's real data, makes every thing the list offers, then the workshop token and PRC8's switches.</summary>
    async Task VerifyCraftInWorld(string dir, UI.MundaneCraftWindow win, OpenWinter.Game.World world, Creature maker)
    {
        static IEnumerable<Node> All(Node n) => n.GetChildren().SelectMany(c => All(c).Prepend(c));
        var locals = world.Module.Locals.Ints;
        locals[ItemCrafting.VarTime] = 0;
        int Total() => world.Inventory.AllItems(maker).Sum(i => Math.Max(1, i.StackSize));
        var rows = world.Resources.TwoDA("skills").RowCount;
        if (maker.Skills == null || maker.Skills.Length < rows) { var more = new int[rows]; maker.Skills?.CopyTo(more, 0); maker.Skills = more; }
        for (int i = 0; i < rows; i++) maker.Skills[i] = 90;

        // every option: start it for real (one check, at once) and see something arrive
        var failed = new List<string>();
        var noUse = new List<string>();
        int tried = 0, made = 0;
        foreach (var o in MundaneCraft.Options(world).ToList())
        {
            if (o.Part == MundaneCraft.Part.Dragon) continue;
            tried++;
            maker.Gold = 1000000;
            var had = world.Inventory.AllItems(maker).Select(i => i.Id).ToHashSet();
            int before = Total();
            var plan = MundaneCraft.Evaluate(world, maker, o.Key, "", false, false);
            bool began = plan.Problems.Count == 0 && MundaneCraft.Begin(world, maker, o.Key, "", false, false);
            if (!began || Total() <= before) { failed.Add($"{o.Key}({string.Join(";", plan.Problems)})"); continue; }
            made++;
            foreach (var item in world.Inventory.AllItems(maker).Where(i => !had.Contains(i.Id)).ToList())
            {
                if (o.Part is MundaneCraft.Part.Alchemical or MundaneCraft.Part.Poison && !item.Properties.Any()) noUse.Add(item.ResRef + "/" + item.Tag);
                world.Inventory.DestroyItem(item);
            }
            if (tried % 20 == 0) await Wait(0.05);
        }
        GD.Print($"[verify] craftworld made: {made} of {tried}");
        foreach (var f in failed) GD.Print($"[verify] craftworld failed: {f}");
        GD.Print($"[verify] craftworld made without any item property ({noUse.Count}): {string.Join(" ", noUse)}");

        // the workshop token, with the feat asked for
        locals[ItemCrafting.VarFeat] = 1;
        bool featBefore = ItemEnchanting.HasMakingFeat(world, maker, CraftKind.Wondrous);
        var keeper = new Creature();
        world.Register(keeper);
        world.AddToArea(keeper, maker.Area!, maker.Position + new System.Numerics.Vector3(2, 0, 0), 0, exact: false, enterEvent: false);
        var token = world.Items.FromBlueprint("nw_it_torch001");
        bool given = token != null && world.Inventory.CreateOn(token, keeper, 1, ForkCraftToken.Tag) != null;
        GD.Print($"[verify] craftworld token: given {given}, wondrous feat without {featBefore}, with {ItemEnchanting.HasMakingFeat(world, maker, CraftKind.Wondrous)}");
        world.Destroy(keeper);
        await Wait(0.5);
        GD.Print($"[verify] craftworld token gone: {ItemEnchanting.HasMakingFeat(world, maker, CraftKind.Wondrous)}");
        locals.Remove(ItemCrafting.VarFeat);

        // PRC8's switches, through the window's own requests
        int Swords() => world.Inventory.AllItems(maker).Count(i => i.BaseItem == 1);
        async Task Look(string shot)
        {
            foreach (var other in All(GetTree().Root).OfType<UI.EnchantWindow>()) other.Visible = false;   // left open by the item test above
            win.Visible = true;
            _session.Request("mcraft-open", new { });
            await Wait(1.0);
            All(win).OfType<Button>().First(b => b.Name.ToString() == "McraftMakeTab" && !b.IsQueuedForDeletion()).EmitSignal(BaseButton.SignalName.Pressed);
            await Wait(0.3);
            All(win).OfType<Button>().First(b => b.Name.ToString() == "McraftItemitem_1" && !b.IsQueuedForDeletion()).EmitSignal(BaseButton.SignalName.Pressed);
            await Wait(1.0);
            await Shot(dir, shot);
        }
        maker.Gold = 5000;
        foreach (var (name, set) in new (string, Action<bool>)[]
        {
            ("module", on => { if (on) locals[ForkCraftSwitches.Disable] = 1; else locals.Remove(ForkCraftSwitches.Disable); }),
            ("area", on => { if (on) maker.Area!.Locals.Ints[ForkCraftSwitches.AreaDisable] = 1; else maker.Area!.Locals.Ints.Remove(ForkCraftSwitches.AreaDisable); }),
        })
        {
            set(true);
            await Look("craftworld_off_" + name);
            int swords = Swords();
            _session.Request("mcraft-start", new { key = "item:1", material = "", masterwork = false, hurry = false, mighty = 0, dragon = "", dragonKind = "" });
            await Wait(1.0);
            win.Visible = false;
            bool took = ForkCraftTalk.Take(world, maker, new SpellCastInfo { SpellId = 2255, Target = maker.Id }, "prc_craft");
            await Wait(1.0);
            GD.Print($"[verify] craftworld off ({name}): swords {swords} -> {Swords()}, power taken {took}, window opened {win.Visible}");
            set(false);
        }
        int plainRaw = MundaneCraft.Evaluate(world, maker, "item:1", "", false, false).RawGp;
        locals[ForkCraftSwitches.Scale] = 200;
        await Look("craftworld_scale200");
        int gold = maker.Gold;
        _session.Request("mcraft-start", new { key = "item:1", material = "", masterwork = false, hurry = false, mighty = 0, dragon = "", dragonKind = "" });
        await Wait(1.0);
        GD.Print($"[verify] craftworld scale 200: raw {plainRaw} normally, paid {gold - maker.Gold}");
        locals.Remove(ForkCraftSwitches.Scale);
        win.Visible = false;
        if (System.Environment.GetEnvironmentVariable("OW_VERIFY_CRAFT_MORE") is { Length: > 0 }) await VerifyCraftMore(dir, world, maker);
        else await VerifyCraftUse(world, maker);
    }
}
