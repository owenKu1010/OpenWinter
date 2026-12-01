using System.Numerics;
using System.Text.Json;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Rules;
using OpenWinter.Game.SaveGames;
using OpenWinter.Net;

static class Check
{
    static int _bad;
    static void Ok(bool ok, string what) { if (!ok) _bad++; Console.WriteLine($"{(ok ? "  ok   " : "  FAIL ")}{what}"); }

    public static int Run(GamePaths paths, string mod, string folder)
    {
        foreach (bool classic in new[] { false, true })
        {
            Console.WriteLine(classic ? "== classic" : "== PnP");
            One(paths, mod, Path.Combine(folder, classic ? "classic" : "pnp"), classic);
        }
        Console.WriteLine(_bad == 0 ? "all passed" : $"{_bad} failed");
        return _bad == 0 ? 0 : 1;
    }

    static void One(GamePaths paths, string mod, string folder, bool classic)
    {
        if (Directory.Exists(folder)) throw new IOException($"{folder} exists: give a new folder");
        PersistenceSystem.SandboxRoot = Path.Combine(folder, "userdata");
        var rm = ResMan.ForModule(paths, mod);
        Ok(!rm.MissingHaks.Any(), "haks present " + string.Join(", ", rm.MissingHaks));
        var w = new World(rm) { ClassicChoice = classic };
        w.EnableScripts();
        var log = new List<string>();
        w.Scripts!.Log = log.Add;
        w.LoadModule();
        Ok(!w.RulesFixedByModule && w.ClassicRules == classic, "the rules are the host's choice");

        // Placeables stand on the ground (waypoints are checked below).
        foreach (var o in w.AllObjects.OfType<Placeable>().Where(o => o.Tag.StartsWith("BT_") || o.Tag.StartsWith("NPC_") || o.Tag.StartsWith("SH_")))
            Ok(o.Area!.Walkmesh.GroundHeight(o.Position.X, o.Position.Y, o.Position.Z, 0.2f, noPlaceables: true) != null, $"{o.Tag} stands on the ground");
        // Every point stands on the ground it asks for.
        using (var points = JsonDocument.Parse(File.ReadAllText(Path.ChangeExtension(mod, ".points.json"))))
            foreach (var p in points.RootElement.EnumerateArray().Where(p => p.GetProperty("kind").GetString() == "waypoint"))
            {
                var area = w.Areas.Single(a => a.ResRef == p.GetProperty("area").GetString());
                float x = p.GetProperty("x").GetSingle(), y = p.GetProperty("y").GetSingle();
                bool walk = area.Walkmesh.GroundHeight(x, y, 0, 10f) != null, swim = area.Walkmesh.Swimming.GroundHeight(x, y, 0, 10f) != null;
                bool wet = p.GetProperty("ground").GetString() == "swim";
                Ok(wet ? !walk && swim : walk, $"{p.GetProperty("tag").GetString()}: walk {walk}, swim {swim}, ground at {area.Walkmesh.Swimming.GroundHeight(x, y, 0, 10f):0.00}");
            }

        var built = CharacterFactory.Build(w, Fighter(w));
        Ok(built.Ok, "character " + string.Join("; ", built.Errors));
        if (!built.Ok) return;
        var file = Path.GetFileNameWithoutExtension(CharacterFactory.SaveToLocalVault(w, built.Bic!));
        var server = new GameServer(w, new ServerOptions { DefaultCharacter = file, SaveGames = true });
        var (client, end) = LoopbackConnection.CreatePair();
        server.Accept(end);
        client.Send(new HelloMessage { PlayerName = "T" }.Write());
        var dialogs = new List<DialogMessage>();
        void Sim(float seconds)
        {
            for (int i = 0; i < (int)(seconds * GameServer.TickRate); i++)
            {
                server.Tick(1f / GameServer.TickRate);
                while (client.TryReceive(out var m))
                    if (m.Length > 0 && m[0] == (byte)MessageType.Dialog) dialogs.Add(DialogMessage.Read(new MessageReader(m)));
            }
        }
        Vector3 At(string tag) => server.World.ByTag(tag).First().Position;
        Creature Pc() => server.Sessions[0].Creature!;
        void Go(string tag, float seconds)
        {
            client.Send(new ActionRequestMessage { Action = ActionKind.MoveTo, Position = At(tag) }.Write());
            Sim(seconds);
        }
        float Away(string tag) => Vector2.Distance(new(Pc().Position.X, Pc().Position.Y), new(At(tag).X, At(tag).Y));
        Sim(5);
        Ok(Pc().Area?.ResRef == "ac_hall" && Away("WP_H_START") < 2, $"enters at the start ({Pc().Area?.ResRef}, {Away("WP_H_START"):0.0} m away)");

        client.Send(new ActionRequestMessage { Action = ActionKind.Use, Target = w.ByTag("BT_H_RULES").First().Id }.Write());
        Sim(8);
        var said = dialogs.LastOrDefault(d => !d.Ended)?.Text ?? "";
        Console.WriteLine("       " + said.ReplaceLineEndings(" "));
        Ok(said.Contains(classic ? "经典规则：" : "PnP 规则（") && said.Contains("选角画面") && !said.Contains("CUSTOM"), "the board tells the rules in use");
        Ok(log.Any(l => l.Contains(classic ? "VISUAL|note|rules|classic" : "VISUAL|note|rules|pnp")), "and logs them for automatic checks");
        client.Send(new DialogReplyMessage { Choice = 0 }.Write());
        Sim(1);

        Go("WP_H_SHORE", 20);
        Ok(Away("WP_H_SHORE") < 1, $"walks to the shore ({Away("WP_H_SHORE"):0.0} m away)");

        var info = SaveGameService.Save(server.World, "Academy");
        var loaded = SaveGameRequests.LoadInto(server, info.Folder);
        server.World.Scripts!.Log = log.Add;
        foreach (var warning in loaded.Restored.Warnings.Take(5)) Console.WriteLine("       " + warning);
        Ok(!ReferenceEquals(w, server.World) && Away("WP_H_SHORE") < 1 && Pc().Area?.ResRef == "ac_hall", "loads where it was saved");
        Ok(server.World.ClassicRules == classic, "the loaded game keeps the rules");
        Ok(server.World.ByTag("BT_H_RULES").Any(), "the board is still there");
        Sim(2);


        // The helpers talk through their conversations: each choice is picked by its words.
        void Talk(string tag, params string[] choices)
        {
            dialogs.Clear();
            client.Send(new ActionRequestMessage { Action = ActionKind.Use, Target = w.ByTag(tag).First().Id }.Write());
            Sim(15);
            foreach (var choice in choices)
            {
                var reply = dialogs.LastOrDefault(d => !d.Ended)?.Replies.FirstOrDefault(r => r.Text.Contains(choice));
                if (reply is not { } hit) { Ok(false, $"{tag}: no choice \"{choice}\""); break; }
                client.Send(new DialogReplyMessage { Choice = hit.Index }.Write());
                Sim(2);
            }
            if (dialogs.LastOrDefault() is { Ended: false }) { var bye = dialogs.Last().Replies.FirstOrDefault(r => r.Text.Contains("再见") || r.Text.Contains("够了") || r.Text.Contains("不用了")); if (bye is { } leave) { client.Send(new DialogReplyMessage { Choice = leave.Index }.Write()); Sim(1); } }
        }
        Talk("NPC_H_TRAINER", "给我经验", "10 级");
        Ok(Pc().Experience >= 45000, $"the trainer gives experience ({Pc().Experience})");
        int gold = Pc().Gold;
        Talk("NPC_H_VAULT", "10 万");
        Ok(Pc().Gold - gold == 100000, $"the vault gives gold ({Pc().Gold - gold})");
        int items = Pc().Inventory.Count;
        Talk("NPC_H_KITS", "战士");
        Ok(Pc().Inventory.Count - items >= 5, $"the rack gives a kit ({Pc().Inventory.Count - items} items)");
        Talk("NPC_H_TRAINER", "治疗");
        Talk("NPC_H_TRAINER", "休息");
        Talk("NPC_H_TRAINER", "清除");
        Talk("NPC_H_TRAINER", "调整我的阵营", "守序");
        Ok(!log.Any(l => l.Contains("no such item")), "every kit item exists");
        for (int i = 1; i <= 10; i++)
        {
            Talk($"SH_H_{i}");
            Sim(20);
            Ok(log.Any(l => l.Contains($"shop ST_H_{i}")), $"shop {i} opens a store");
        }

        Talk("NPC_H_PORTAL", "岸边");
        Ok(Away("WP_H_SHORE") < 2, $"the portal moves to the shore ({Away("WP_H_SHORE"):0.0} m)");
        Pc().Locals.Ints["OW_SWIM"] = 30;      // a swim speed, so the crossing doesn't hang on dice
        Go("WP_H_POOL", 20);
        Ok(CreatureRules.IsSwimming(server.World, Pc()), $"swims in the pool ({Away("WP_H_POOL"):0.0} m away)");
        Go("WP_H_START", 40);
        Ok(Away("WP_H_START") < 1, "and comes back on land");
        foreach (var line in log.Where(l => l.Contains("[script error]")).Distinct().Take(10)) Console.WriteLine("       " + line);
        Ok(!log.Any(l => l.Contains("[script error]")), "no script errors");
    }

    static NewCharacter Fighter(World w)
    {
        var n = new NewCharacter { FirstName = "Academy", LastName = "T", Race = 6, Gender = 0, Level = new LevelChoice { Class = 4 }, Portrait = "po_hu_m_01_" };
        int budget = ProgressionRules.PointBuyBudget(w, n.Race);
        var abilities = Enumerable.Repeat(ProgressionRules.AbilityMin(w), 6).ToArray();
        for (bool raised = true; raised;)
        {
            raised = false;
            for (int a = 0; a < 6; a++)
            {
                var next = abilities.Select((v, i) => i == a ? v + 1 : v).ToArray();
                if (next[a] > 18 || ProgressionRules.PointBuyTotal(w, next) > budget) continue;
                abilities = next;
                raised = true;
            }
        }
        n.Abilities = abilities;
        n.LawChaos = n.GoodEvil = 50;
        n.Level = PackageBuilder.Complete(w, ChargenRequests.Blank(w, n), n.Level);
        return n;
    }
}
