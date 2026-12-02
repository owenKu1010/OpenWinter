using System.Text.Json;
using Godot;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Combat;

namespace OpenWinter.Client;

public partial class Main
{
    /// <summary>
    /// --capture-class-panel dir: on the local game, gives the character a dragonkith's and an incantatrix's feats and some of
    /// the state their scripts keep, and shoots the class panel as the server would describe it (ClassPanels.Wire), under the
    /// tabletop rules and under the classic ones. The panel is fed directly: the notify that will carry it is not there yet.
    /// </summary>
    async Task CaptureClassPanel(string dir)
    {
        System.IO.Directory.CreateDirectory(dir);
        Settings.Current.Gameplay.PauseOnFocusLoss = false;
        await Wait(2.0);
        int code = 1;
        if (_server?.World.Get(_session.ControlledId) is Creature pc)
        {
            var w = _server.World;
            pc.Feats.AddRange([ClassPanels.FeatDragonMetallic, ClassPanels.FeatDragonMindLink, ForkCompanion.FeatShareSpells, ForkCompanion.FeatKnack,
                25, ForkIncantatrix.FeatInstant1, ForkIncantatrix.FeatMetamagicEffect, ForkIncantatrix.FeatSnatchSpell, 27440, 27441, ForkMetaMagic.FeatNonlethal]);
            pc.Locals.Ints[ForkCompanion.ColorLocal] = 4;
            pc.Locals.Ints["ZH_DK_TASK"] = 2; pc.Locals.Ints["ZH_DK_DEEDS"] = 1; pc.Locals.Ints["OW_UNTIL_REST_DKCHAT"] = 1;
            pc.Locals.Ints[ForkIncantatrix.InstantLocal] = 4; pc.Locals.Ints[ForkMetaMagic.SuddenLocal] = 4;
            void Feed() => ClassPanel.Receive(JsonDocument.Parse(JsonSerializer.Serialize(ClassPanels.Wire(w, pc))).RootElement);
            Settings.Current.Gameplay.HideClassPanelNotice = false;   // in memory only: the player's own file is not touched
            Feed();
            await Wait(1.0);
            await Shot(dir, "class_panel_notice");
            foreach (var n in ClassPanel.GetParent().GetChildren().OfType<UI.ClassPanelNotice>()) n.QueueFree();
            ClassPanel.Toggle();
            await Wait(1.0);
            await Shot(dir, "class_panel_pnp");
            bool classic = w.Module.Locals.Ints.GetValueOrDefault("OW_RULES_CLASSIC") != 0;
            w.Module.Locals.Ints["OW_RULES_CLASSIC"] = classic ? 0 : 1;
            Feed();
            await Wait(0.6);
            await Shot(dir, "class_panel_other_rules");
            // The later classes, a few at a time so each shot fits the window; each under both rule sets.
            var first = pc.Feats.ToList();
            async Task Stage(string name, int[] feats, Action setup)
            {
                pc.Feats.Clear(); pc.Feats.AddRange(first.Where(f => f is < 27000 and not 25)); pc.Feats.AddRange(feats);
                setup();
                foreach (int rules in new[] { 0, 1 })
                {
                    w.Module.Locals.Ints["OW_RULES_CLASSIC"] = rules;
                    Feed();
                    await Wait(0.6);
                    await Shot(dir, $"class_panel_{name}_{(rules == 0 ? "pnp" : "classic")}");
                }
            }
            var ints = pc.Locals.Ints;
            await Stage("songs_stunts", [27006, 27007, 27008, 27009, 27010, 27011, 27012, 27013, 27017, 27019, 27021, 27073, 27075, 27077], () =>
            {
                ints["WC19701ON"] = 1; ints["WC19701N"] = 4; ints["WC19705ON"] = 1; ints["WC19705N"] = 3; ints["WC19705BEST"] = 12; ints["OW_WC_RECK"] = 4;
                pc.ActionModes.Add(OpenWinter.Game.Combat.CombatK.ModeFlurry); ints[OpenWinter.Game.Combat.ForkClassRules.TripDropLocal] = 1;
            });
            await Stage("martial", [27025, 27026, 27027, 27028, 27030, 27032, 27033, 27034, 27071, 27072, 27290, 27291, 27294], () =>
            {
                pc.Effects.Add(new OpenWinter.Game.Scripting.Effect { SpellId = CreatureRules.BarbarianRageSpell, DurationType = 1, ExpiresAt = w.Time + 42 });
                pc.Effects.Add(new OpenWinter.Game.Scripting.Effect { Tag = "ZH_KS_SURGE", DurationType = 1, ExpiresAt = w.Time + 30 });
                ints["ZH_KS_SURGES"] = 1;
            });
            await Stage("divine", [27043, 27045, 27046, 27047, 27048, 27051, 27052, 27053, 27356, 27357, 27358, 27342, 27347, 27350], () =>
                pc.Effects.Add(new OpenWinter.Game.Scripting.Effect { Tag = "ZH_Wings", DurationType = 1, ExpiresAt = w.Time + 55 }));
            await Stage("spellthief", [27870, 27871, 27872, 27873, 27874, 27875, 27876, 27877, 27878, 27879], () =>
            {
                ints["OW_STH_MODE"] = 3; ints["OW_STH_ENERGY"] = 256; ints["OW_STH_N"] = 2;
                ints["OW_STH_0_ID"] = 1; ints["OW_STH_0_SPELL"] = 58; ints["OW_STH_0_LEVEL"] = 3; ints["OW_STH_0_CL"] = 7; pc.Locals.Floats["OW_STH_0_END"] = (float)w.Time + 3000;
                ints["OW_STH_1_ID"] = 2; ints["OW_STH_1_SPELL"] = 107; ints["OW_STH_1_LEVEL"] = 1; ints["OW_STH_1_CL"] = 5; ints["OW_STH_1_KIND"] = 1; pc.Locals.Floats["OW_STH_1_END"] = (float)w.Time + 40;
                ints["OW_STH_RES_TYPE"] = 32; ints["OW_STH_RES_AMOUNT"] = 20; pc.Locals.Floats["OW_STH_RES_END"] = (float)w.Time + 50;
            });
            // The spellbook's stolen spells page (the real "spellbook" notify: it needs no new channel).
            if (ClassPanel.Visible) ClassPanel.Toggle();
            _input.ToggleSpellbook?.Invoke();
            _session.Request("spellbook");
            await Wait(1.5);
            Spellbook.ShowStolen();
            foreach (var book in AllNodes(GetTree().Root).OfType<UI.Classic.Sheets.ClassicSpellbookWindow>()) book.ShowStolen();
            await Wait(0.8);
            await Shot(dir, "spellbook_stolen");
            GD.Print($"[class-panel] groups: {string.Join(", ", ClassPanel.Groups.Select(g => $"{g.Id}={g.Rows.Length}"))}");
            code = 0;
        }
        else GD.PrintErr("[class-panel] no local game or no controlled creature");
        GetTree().Quit(code);
    }

    static IEnumerable<Node> AllNodes(Node n)
    {
        yield return n;
        foreach (var c in n.GetChildren()) foreach (var d in AllNodes(c)) yield return d;
    }
}
