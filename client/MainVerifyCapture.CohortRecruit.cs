using Godot;

namespace OpenWinter.Client;

public partial class Main
{
    /// <summary>
    /// --verify-cohort-recruit: G6's recruiting window, the cohort window's item list and the runescar window's weapon stand, fed
    /// what the protocols say (G6 docs/COHORT.md, J4 746) before those engines are merged. Shots 92_cohort_*, 92_runescar_*.
    /// </summary>
    async Task VerifyCohortRecruit(string dir)
    {
        if (FindNode(GetTree().Root, n => n is UI.Hud) is UI.Hud hud) HidePopups(hud);
        if (Spellbook.Visible) Spellbook.Toggle();
        void Feed(string kind, string json) => _session.InjectNotify(new OpenWinter.Net.NotifyMessage { Kind = kind, Subject = _session.ControlledId, Json = json });
        const string recruit = """
            {"max":2,"cohorts":[{"id":901,"name":"托瓦尔","level":8}],"score":14,"level":9,"why":"","canCustom":true,
             "races":[{"id":6,"name":"人类","classes":[{"id":4,"genders":[0,1]},{"id":10,"genders":[0,1]},{"id":2,"genders":[0,1]}]},
                      {"id":1,"name":"精灵","classes":[{"id":4,"genders":[0,1]},{"id":10,"genders":[0,1]}]},
                      {"id":0,"name":"矮人","classes":[{"id":4,"genders":[0]},{"id":2,"genders":[0]}]}],
             "classes":[{"id":4,"name":"战士","alignments":[0,1,2,3,4,5,6,7,8]},{"id":10,"name":"法师","alignments":[0,1,2,3,4,5,6,7,8]},{"id":2,"name":"牧师","alignments":[0,1,3,4,6,7]}],
             "canStored":true,"stored":[{"id":3,"name":"艾琳·风语","race":1,"classes":["游侠","德鲁伊"],"order":50,"moral":85,"canJoin":true},
                                        {"id":7,"name":"格罗姆","race":0,"classes":["野蛮人"],"order":15,"moral":40,"canJoin":false}],
             "canRegister":true,"hathran":0,"done":"","error":""}
            """;
        if (UI.CohortRecruitWindow.Instance is { } rw)
        {
            UI.CohortRecruitWindow.OpenFor(_session, 7);
            Feed("cohort-recruit", recruit);
            await Wait(0.6);
            rw.VerifyPick(0, race: 6, gender: 1, cls: 2, alignment: 1);
            await Wait(1.5);
            await Shot(dir, "92_cohort_make");
            rw.VerifyPick(1, saved: 3);
            await Wait(1.5);
            await Shot(dir, "92_cohort_saved");
            rw.VerifyPick(2);
            await Wait(0.5);
            await Shot(dir, "92_cohort_register");
            rw.VerifyPick(3);
            Feed("cohort-recruit", recruit.Replace("\"done\":\"\"", "\"done\":\"hathran\""));
            await Wait(0.5);
            await Shot(dir, "92_cohort_hathran");
            rw.Visible = false;
        }
        Feed("cohort", """
            {"target":901,"name":"托瓦尔","level":8,"stealth":0,"defend":true,"unidentified":3,
             "items":[{"id":11,"resref":"nw_wswls001","name":"长剑","baseItem":1,"stack":1,"identified":false},
                      {"id":12,"resref":"nw_aarcl004","name":"链甲衫","baseItem":16,"stack":1,"identified":true},
                      {"id":13,"resref":"nw_it_torch001","name":"火把","baseItem":36,"stack":3,"identified":false}],
             "identified":["链甲衫"],"error":""}
            """);
        await Wait(2.0);
        await Shot(dir, "92_cohort_items");
        if (FindNode(GetTree().Root, n => n is UI.CohortWindow) is UI.CohortWindow cw) cw.Visible = false;
        Feed("runescar-state", """
            {"enabled":true,"level":6,"gold":5000,"xpSpare":2000,
             "places":[{"place":0,"name":"Right arm","spell":0,"spellName":"魔法飞弹","casterLevel":5,"forms":[],"weapon":true,"presetSpell":-1,"presetName":"","presetCasterLevel":0},
                       {"place":1,"name":"Left arm","spell":-1,"spellName":"","casterLevel":0,"forms":[],"weapon":false,"presetSpell":-1,"presetName":"","presetCasterLevel":0}],
             "tiers":[],
             "weapons":[{"item":21,"resref":"nw_wswls001","name":"长剑","equipped":true},{"item":22,"resref":"","name":"无名之刃","equipped":false}]}
            """);
        Feed("runescar-panel", "{}");
        await Wait(2.0);
        await Shot(dir, "92_runescar_weapon");
        if (UI.RunescarWindow.Instance is { } rs) rs.Visible = false;

        // J3 749 (W029): the damage breakdown, on the real server's sheet with the new fields put in
        if (FindNode(GetTree().Root, n => n is UI.CharacterPanel) is UI.CharacterPanel sheet)
        {
            string last = "";
            void Grab(OpenWinter.Net.NotifyMessage m) { if (m.Kind == "character-sheet") last = m.Json; }
            _session.NotifyReceived += Grab;
            if (!sheet.Visible) sheet.Toggle();
            _session.Request("character");
            await Wait(2.0);
            _session.NotifyReceived -= Grab;
            if (last.Length > 0 && System.Text.Json.Nodes.JsonNode.Parse(last) is System.Text.Json.Nodes.JsonObject root && root["weapons"] is System.Text.Json.Nodes.JsonObject weapons)
            {
                weapons["main"] = System.Text.Json.Nodes.JsonNode.Parse("""
                    {"name":"巨剑","attack":12,"min":9,"max":20,"diceMin":2,"diceMax":12,"flat":7,"dice":"2d6","threat":19,"mult":2,"primary":true,
                     "parts":[{"source":"strength","name":"力量（双手 ×1.5）","amount":4,"type":4},{"source":"enhancement","name":"+1 巨剑","amount":1,"type":4},
                              {"source":"feat","name":"武器专攻","amount":2,"type":4}],
                     "bonuses":[{"amount":"1d6","type":"Fire","source":"item","name":"+1 烈焰巨剑"},{"amount":"2d6","type":"Holy","vs":"Evil","source":"item","name":"+1 烈焰巨剑"}],
                     "conditional":[{"source":"precision","name":"偷袭","amount":"3d6","condition":"对方失去敏捷加值或被夹击时"},{"source":"class","name":"惩击邪恶","amount":6,"condition":"惩击邪恶生物时"}]}
                    """);
                weapons["naturals"] = System.Text.Json.Nodes.JsonNode.Parse("""
                    [{"name":"啃咬","attack":10,"min":2,"max":9,"diceMin":1,"diceMax":6,"flat":3,"dice":"1d6","threat":20,"mult":2,"primary":true,
                      "parts":[{"source":"strength","name":"力量","amount":3,"type":2}],"bonuses":[],"conditional":[]},
                     {"name":"爪击","attack":5,"min":1,"max":5,"diceMin":1,"diceMax":4,"flat":1,"dice":"1d4","threat":20,"mult":2,"primary":false,
                      "parts":[{"source":"strength","name":"力量（次要 ×0.5）","amount":1,"type":4}],"bonuses":[],"conditional":[]}]
                    """);
                Settings.Current.Interface.SheetMainDamage = true;   // the damage lines unfolded
                Feed("character-sheet", root.ToJsonString());
                await Wait(1.5);
                await Shot(dir, "92_damage_parts");
            }
            else GD.Print("[verify] damage parts: no sheet");
            if (sheet.Visible) sheet.Toggle();
        }
    }
}
