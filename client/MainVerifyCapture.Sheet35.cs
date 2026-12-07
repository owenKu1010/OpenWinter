using Godot;

namespace OpenWinter.Client;

public partial class Main
{
    /// <summary>
    /// --verify-sheet35: the character sheet's 3.5 numbers on fake answers (request 744's stat-breakdown and load-actions as J3 sends
    /// them, request 772's fields as C asked for them), over the real server's sheet. Shots 93_*.
    /// </summary>
    async Task VerifySheet35(string dir)
    {
        if (FindNode(GetTree().Root, n => n is UI.CharacterPanel) is not UI.CharacterPanel sheet) return;
        if (FindNode(GetTree().Root, n => n is UI.Hud) is UI.Hud hud) HidePopups(hud);
        uint me = _session.ControlledId;
        void Feed(string kind, string json) => _session.InjectNotify(new OpenWinter.Net.NotifyMessage { Kind = kind, Subject = me, Json = json });
        string last = "";
        void Grab(OpenWinter.Net.NotifyMessage m) { if (m.Kind == "character-sheet") last = m.Json; }
        _session.NotifyReceived += Grab;
        if (!sheet.Visible) sheet.Toggle();
        _session.Request("character");
        await Wait(2.0);
        _session.NotifyReceived -= Grab;
        if (last.Length == 0 || System.Text.Json.Nodes.JsonNode.Parse(last) is not System.Text.Json.Nodes.JsonObject root) { GD.Print("[verify] sheet35: no sheet"); return; }
        root["powerResistance"] = 15;
        root["grapple"] = 3;
        root["abilities"]![0]!["damage"] = 2;
        root["abilities"]![2]!["drain"] = 1;
        root["conditions"] = System.Text.Json.Nodes.JsonNode.Parse("""
            [{"key":"negativeLevel","name":"Negative levels","value":1,"seconds":-1,"source":"Enervation"},
             {"key":"shaken","name":"Shaken","value":0,"seconds":42,"source":"","spell":-1},
             {"key":"fatigued","name":"Fatigued","value":0,"seconds":-1,"source":"Rage"}]
            """);
        root["languages"] = System.Text.Json.Nodes.JsonNode.Parse("""
            [{"id":0,"name":"Common","source":"race","literate":true},{"id":3,"name":"Elven","source":"learned","literate":true},
             {"id":9,"name":"Draconic","source":"class","literate":false}]
            """);
        root["languagePicks"] = 1;
        root["casting"] = System.Text.Json.Nodes.JsonNode.Parse("""
            [{"class":10,"name":"法师","casterLevel":2,"ability":3,"dcBase":13,"spontaneous":false,
              "slots":[{"level":0,"max":4,"left":3},{"level":1,"max":3,"left":1}],"domains":[],"school":"Evocation","prohibited":["Enchantment","Illusion"]}]
            """);
        root["resources"] = System.Text.Json.Nodes.JsonNode.Parse("""
            [{"key":"bonded","name":"Summon familiar","icon":"","left":1,"max":1,"per":"day","class":"法师"},
             {"key":"turn","name":"Turn undead","icon":"","left":0,"max":3,"per":"day","class":"牧师"}]
            """);
        root["favoredClass"] = -1;
        root["xpPenalty"] = 20;
        root["levelAdjustment"] = 0;
        root["levels"] = System.Text.Json.Nodes.JsonNode.Parse("""
            [{"level":1,"class":"法师","hp":6,"feats":["召唤魔宠","法术专攻（塑能）"],"skillPoints":20,"ability":-1},
             {"level":2,"class":"法师","hp":4,"feats":[],"skillPoints":5,"ability":-1}]
            """);
        Feed("character-sheet", root.ToJsonString());
        await Wait(0.5);
        // what J3's 744 answers (shape from FORK_API 686)
        Feed("stat-breakdown", $$"""{"subject":{{me}},"stat":"ac","total":14,"pnp":true,"parts":[{"source":"Base","type":"","value":10,"counted":10,"overridden":false,"seconds":-1},{"source":"Dexterity","type":"dex","value":2,"counted":2},{"source":"Mage Armor","type":"armor","value":4,"counted":4,"seconds":3540,"spell":0},{"source":"Ring of Protection +1","type":"deflection","value":1,"counted":1},{"source":"Shield of Faith","type":"deflection","value":2,"counted":0,"overridden":true,"seconds":118}]}""");
        Feed("stat-breakdown", $$"""{"subject":{{me}},"stat":"touch","total":13,"pnp":true,"parts":[{"source":"Base","type":"","value":10,"counted":10},{"source":"Dexterity","type":"dex","value":2,"counted":2},{"source":"Ring of Protection +1","type":"deflection","value":1,"counted":1}]}""");
        Feed("stat-breakdown", $$"""{"subject":{{me}},"stat":"flatfooted","total":11,"pnp":true,"parts":[{"source":"Base","type":"","value":10,"counted":10},{"source":"Ring of Protection +1","type":"deflection","value":1,"counted":1}]}""");
        Feed("stat-breakdown", $$"""{"subject":{{me}},"stat":"initiative","total":6,"pnp":true,"parts":[{"source":"Dexterity","type":"dex","value":2,"counted":2},{"source":"Improved Initiative","type":"","value":4,"counted":4}]}""");
        Feed("stat-breakdown", $$"""{"subject":{{me}},"stat":"grapple","total":-1,"pnp":true,"parts":[{"source":"Base attack","type":"","value":1,"counted":1},{"source":"Strength","type":"ability","value":-2,"counted":-2}]}""");
        Feed("stat-breakdown", $$"""{"subject":{{me}},"stat":"will","total":6,"pnp":true,"parts":[{"source":"Base save","type":"","value":3,"counted":3},{"source":"Ability modifier","type":"ability","value":1,"counted":1},{"source":"Cloak of Resistance +2","type":"resistance","value":2,"counted":2}]}""");
        Feed("stat-breakdown", $$"""{"subject":{{me}},"stat":"ability:0","total":8,"pnp":true,"parts":[{"source":"Base","type":"","value":10,"counted":10},{"source":"Damage","type":"","value":-2,"counted":-2}]}""");
        Feed("load-actions", """{"carried":420,"light":330,"medium":660,"heavy":1000,"standard":1,"move":1,"swift":1,"aoo":1,"aooMax":1}""");
        await Wait(1.5);
        await Shot(dir, "93_sheet_combat");
        if (FindNode(sheet, n => n is ScrollContainer s && s.Name == "CombatScroll") is ScrollContainer combat)
        {
            combat.ScrollVertical = 100000;
            await Wait(0.6);
            await Shot(dir, "93_sheet_load");
        }
        sheet.VerifyShowTip("ac", "Armor Class");
        await Wait(0.6);
        await Shot(dir, "93_sheet_ac_tip");
        sheet.VerifyShowTip("ability:0", "Strength");
        await Wait(0.6);
        await Shot(dir, "93_sheet_str_tip");
        sheet.VerifyShowTip(null);
        sheet.ShowTab(2);
        await Wait(1.0);
        await Shot(dir, "93_sheet_details");
        if (FindNode(sheet, n => n is ScrollContainer s && s.Name == "Details") is ScrollContainer details)
        {
            details.ScrollVertical = 100000;
            await Wait(0.6);
            await Shot(dir, "93_sheet_details_end");
        }
        sheet.ShowTab(0);
        if (sheet.Visible) sheet.Toggle();
    }
}
