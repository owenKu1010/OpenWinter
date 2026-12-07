using Godot;

namespace OpenWinter.Client;

public partial class Main
{
    /// <summary>
    /// --verify-mcraft: the Craft window for ordinary items (U line). Feeds the notifications the server sends (made up here in the
    /// server's format) and shoots: the list with an item picked and its quote, then the plain Craft window with an alchemical item,
    /// then the copy tab.
    /// </summary>
    async Task VerifyMundaneCraft(string dir)
    {
        static IEnumerable<Node> All(Node n) => n.GetChildren().SelectMany(c => All(c).Prepend(c));
        if (All(GetTree().Root).OfType<UI.Hud>().FirstOrDefault() is not { } hud) return;
        HidePopups(hud);
        if (Nui != null) Nui.Visible = false;
        if (Spellbook != null) Spellbook.Visible = false;
        UI.MundaneCraftWindow.Show(hud, _session);
        var win = UI.MundaneCraftWindow.Instance!;
        await Wait(2.0);   // let the server's own answer come first
        // The real thing first: a skilled, rich player makes a long sword through the window's own buttons, and a poison and an acid flask.
        if (_server?.World.Get<OpenWinter.Game.Objects.Creature>(_session.ControlledId) is { } pc)
        {
            var w = _server.World;
            pc.Skills ??= new int[40];
            pc.Skills[OpenWinter.Game.Rules.MundaneCraft.SkillWeapon] = 20;
            pc.Gold = 5000;
            w.Module.Locals.Ints[OpenWinter.Game.Rules.ItemCrafting.VarTime] = 0;   // one check, at once
            int Longswords() => w.Inventory.AllItems(pc).Count(i => i.BaseItem == 1);
            int before = Longswords(), goldBefore = pc.Gold;
            _session.Request("mcraft-open", new { });
            await Wait(1.0);
            All(win).OfType<Button>().First(b => b.Name.ToString() == "McraftItemitem_1").EmitSignal(BaseButton.SignalName.Pressed);
            await Wait(1.0);
            await Shot(dir, "mcraft_0_real_quote");
            All(win).OfType<Button>().First(b => b.Name.ToString() == "McraftStart").EmitSignal(BaseButton.SignalName.Pressed);
            await Wait(1.5);
            GD.Print($"[verify] mcraft real: longswords {before} -> {Longswords()}, gold {goldBefore} -> {pc.Gold}");
            await Shot(dir, "mcraft_0_real_made");
        }
        win.TakeList(new OpenWinter.Net.NotifyMessage { Kind = UI.MundaneCraftWindow.Kind, Json = """
            {"gold":1850,"takesTime":true,"classic":false,"items":[
             {"key":"item:1","baseItem":1,"model":"nw_wswls001","name":"长剑","part":"weapon","price":15,"dc":15,"skill":26,"skillName":"Craft Weapon","rank":8,"takesMighty":false},
             {"key":"item:8","baseItem":8,"model":"nw_wbwln001","name":"长弓","part":"weapon","price":75,"dc":12,"skill":26,"skillName":"Craft Weapon","rank":8,"takesMighty":true},
             {"key":"item:16","baseItem":16,"model":"nw_aarcl012","name":"全身板甲","part":"armor","price":1500,"dc":18,"skill":25,"skillName":"Craft Armor","rank":3,"takesMighty":false},
             {"key":"ammo:20","baseItem":20,"model":"nw_wamar001","name":"箭 ×20","part":"ammo","price":20,"dc":12,"skill":26,"skillName":"Craft Weapon","rank":8,"takesMighty":false},
             {"key":"alch:x1_wmgrenade001","baseItem":-1,"model":"x1_wmgrenade001","name":"强酸（扁瓶装）","part":"alchemical","price":10,"dc":15,"skill":34,"skillName":"Craft (alchemy)","rank":6,"takesMighty":false}],
             "materials":[{"key":"mithral","name":"Mithral","armor":true,"weapon":true,"note":""},{"key":"adamantine","name":"Adamantine","armor":true,"weapon":true,"note":""},{"key":"coldiron","name":"Cold iron","armor":false,"weapon":true,"note":""},{"key":"byeshk","name":"拜拾克金","armor":true,"weapon":true,"note":"高手艺 DC：武器 +5，护甲 +8"}],
             "jobs":[{"name":"长剑","progress":120,"price":150,"component":0,"hurry":false,"weeksDone":1}]}
            """ });
        await Wait(0.5);
        win.Select("item:16");
        win.TakeQuote(new OpenWinter.Net.NotifyMessage { Kind = UI.MundaneCraftWindow.QuoteKind, Json = """
            {"key":"item:16","material":"","masterwork":false,"hurry":false,"price":1500,"rawGold":500,"dc":18,"masterworkGold":0,"masterworkDc":0,"rank":3,"weeks":120,"instant":false,"problems":["Your Craft skill can't meet the DC; the work would never advance."],"mighty":0}
            """ });
        await Wait(0.8);
        await Shot(dir, "mcraft_1_armor_blocked");
        win.Select("item:1");
        win.TakeQuote(new OpenWinter.Net.NotifyMessage { Kind = UI.MundaneCraftWindow.QuoteKind, Json = """
            {"key":"item:1","material":"","masterwork":false,"hurry":false,"price":15,"rawGold":5,"dc":15,"masterworkGold":0,"masterworkDc":0,"rank":8,"weeks":1,"instant":false,"problems":[],"mighty":0}
            """ });
        await Wait(0.8);
        await Shot(dir, "mcraft_2_sword_ok");
        win.TakeClone(new OpenWinter.Net.NotifyMessage { Kind = UI.MundaneCraftWindow.CloneKind, Json = """
            {"gold":1850,"items":[{"id":1,"model":"nw_wswls001","name":"+1 长剑","gold":2315,"xp":16,"days":2,"have":["附魔加值 +1"],"problems":["You need 2315 gold."]},{"id":2,"model":"nw_it_mring021","name":"防护戒指 +1","gold":2000,"xp":16,"days":2,"have":["AC +1"],"problems":[]}]}
            """ });
        win.Select("", 2);
        await Wait(0.8);
        await Shot(dir, "mcraft_3_copy");
        GD.Print($"[verify] mcraft: start button {(All(win).OfType<Button>().Any(b => b.Name.ToString() == "McraftStart") ? "present" : "absent")}, copy buttons {All(win).OfType<Button>().Count(b => b.Name.ToString().StartsWith("McraftClone"))}");
    }
}
