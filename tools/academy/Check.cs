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
        bool Choose(string tag, string choice)
        {
            var replies = dialogs.LastOrDefault() is { Ended: false } open ? open.Replies : [];
            int at = replies.FindIndex(r => r.Text.Contains(choice));
            if (at < 0) { Ok(false, $"{tag}: no choice \"{choice}\""); return false; }
            client.Send(new DialogReplyMessage { Choice = replies[at].Index }.Write());
            Sim(1);
            return true;
        }
        void Use(string tag)
        {
            dialogs.Clear();
            client.Send(new ActionRequestMessage { Action = ActionKind.Use, Target = server.World.ByTag(tag).First().Id }.Write());
        }
        void Talk(string tag, params string[] choices)
        {
            Use(tag);
            Sim(25);
            if (choices.All(c => Choose(tag, c)) && dialogs.LastOrDefault() is { Ended: false } left)
            {
                if (left.Replies.All(r => !r.Text.Contains("再见"))) Choose(tag, left.Replies.Any(r => r.Text.Contains("回上一页")) ? "回上一页" : "够了");
                if (dialogs.Last() is { Ended: false }) Choose(tag, "再见");
            }
        }
        foreach (var (level, xp) in new[] { (3, 3000), (5, 10000), (6, 15000), (10, 45000), (12, 66000), (15, 105000), (20, 190000), (3, 190000) })
        {
            Talk("NPC_H_TRAINER", "给我经验", $"{level} 级");
            Ok(Pc().Experience == xp, $"the trainer gives experience for level {level} ({Pc().Experience})");
        }
        Ok(Pc().TotalLevel == 1, "and leaves levelling up to the player");
        int full = CreatureRules.MaxHitPoints(server.World, Pc());
        Pc().CurrentHitPoints = 1;
        Talk("NPC_H_TRAINER", "治疗");
        Ok(Pc().CurrentHitPoints == full, $"heals ({Pc().CurrentHitPoints} of {full})");
        Pc().CurrentHitPoints = 1;
        Talk("NPC_H_TRAINER", "让我休息");
        Ok(Pc().CurrentHitPoints == full, $"rests ({Pc().CurrentHitPoints} of {full})");
        bool Slowed() => Pc().Effects.Any(e => e.Type == NwRules.EffectAcDecrease);
        server.World.System<EffectSystem>().Apply(new OpenWinter.Game.Scripting.Effect { Type = NwRules.EffectAcDecrease, SubType = 8, Ints = { [0] = 1 } }, 1, Pc(), 600);
        Ok(Slowed(), "(an effect to clear)");
        Talk("NPC_H_TRAINER", "清除");
        Ok(!Slowed(), "clears effects");
        foreach (var (word, right) in new (string, Func<bool>)[] { ("守序", () => Pc().LawfulChaotic == 100), ("混乱", () => Pc().LawfulChaotic == 0), ("善良", () => Pc().GoodEvil == 100), ("邪恶", () => Pc().GoodEvil == 0) })
        {
            Talk("NPC_H_TRAINER", "调整我的阵营", word);
            Ok(right(), $"alignment {word}: law {Pc().LawfulChaotic}, good {Pc().GoodEvil}");
        }
        foreach (var (word, ability) in new[] { ("力量", 0), ("敏捷", 1), ("体质", 2), ("智力", 3), ("感知", 4), ("魅力", 5) })
        {
            int was = Pc().Abilities[ability];
            Use("NPC_H_TRAINER");
            Sim(25);
            Choose("NPC_H_TRAINER", "六项属性");
            Choose("NPC_H_TRAINER", word);
            bool ok = true;
            foreach (var (step, by) in new[] { ("加 5", 5), ("加 1", 1), ("减 1", -1), ("减 5", -5), ("加 5", 5) })
            {
                int before = Pc().Abilities[ability];
                Choose("NPC_H_TRAINER", step);
                ok &= Pc().Abilities[ability] == before + by && dialogs.Last().Text.Contains($"现在是 {CreatureRules.AbilityScore(server.World, Pc(), ability, true)}");
            }
            Ok(ok && Pc().Abilities[ability] == was + 5, $"{word} moves from {was} to {Pc().Abilities[ability]}; \"{dialogs.Last().Text}\"");
            if (ability == 5) { for (int i = 0; i < 8; i++) Choose("NPC_H_TRAINER", "减 5"); Ok(Pc().Abilities[5] == 3, $"and not below 3 ({Pc().Abilities[5]})"); }
            Choose("NPC_H_TRAINER", "回上一页");
            Choose("NPC_H_TRAINER", "再见");
        }
        Ok(CreatureRules.MaxHitPoints(server.World, Pc()) > full, "more constitution, more hit points");
        foreach (var (words, amount) in new[] { ("1 千", 1000), ("1 万", 10_000), ("10 万", 100_000), ("100 万", 1_000_000), ("1000 万", 10_000_000) })
        {
            int gold = Pc().Gold;
            Talk("NPC_H_VAULT", words);
            Ok(Pc().Gold - gold == amount, $"the vault gives {words} ({Pc().Gold - gold})");
        }
        // Kits stack and weigh: each is counted, and carried, on its own.
        void Empty() { foreach (var item in Pc().Inventory.ToList()) server.World.Destroy(item); Sim(1); }
        foreach (var kit in new[] { "战士", "神术", "奥术", "潜行" })
        {
            Empty();
            var had = new HashSet<Item>();
            Use("NPC_H_KITS");
            Sim(25);
            var promised = dialogs.Last().Replies.First(r => r.Text.Contains(kit)).Text;
            Choose("NPC_H_KITS", kit);
            Choose("NPC_H_KITS", "够了");
            var got = Pc().Inventory.Where(o => !had.Contains(o)).Select(o => o.Name.Resolve(rm.Talk)).ToList();
            var lacking = promised.TrimEnd('。')[(promised.IndexOf('：') + 1)..].Split('、', '与').Select(x => x.Replace("卷轴", "")).Where(x => !got.Contains(x)).ToList();
            Ok(got.Count > 0 && lacking.Count == 0, $"kit {kit}: {string.Join(", ", got)}" + (lacking.Count > 0 ? "; promised but not given: " + string.Join(", ", lacking) : ""));
        }
        Ok(!log.Any(l => l.Contains("no such item")), "every kit item exists");
        Empty();
        for (int i = 1; i <= 10; i++)
        {
            Use($"SH_H_{i}");
            Sim(40);
            var store = server.World.Inventory.SessionOf(Pc())?.Store;
            Ok(store?.Tag == $"ST_H_{i}" && store.Inventory.Count > 0, $"shop {i} is open: {store?.Tag} {store?.Name.Resolve(rm.Talk)}, {store?.Inventory.Count} items");
        }
        {
            var store = server.World.ByTag("ST_H_10").OfType<Store>().First();
            var item = store.Inventory[0];
            int gold = Pc().Gold, count = Pc().Inventory.Count;
            Ok(server.World.Inventory.Buy(Pc(), store, item) && Pc().Gold < gold && Pc().Inventory.Count == count + 1, $"buys {item.Name.Resolve(rm.Talk)} for {gold - Pc().Gold}");
        }

        foreach (var (word, tag) in new[] { ("入口", "WP_H_START"), ("岸边", "WP_H_SHORE"), ("池中", "WP_H_POOL") })
        {
            Use("NPC_H_PORTAL");
            Sim(40);
            Choose("NPC_H_PORTAL", word);
            if (classic && tag == "WP_H_POOL")   // under the classic rules deep water takes no one who cannot swim
                Ok(Away(tag) < 12 && !CreatureRules.IsSwimming(server.World, Pc()), $"the portal leaves who cannot swim on the bank ({Away(tag):0.0} m away)");
            else Ok(Away(tag) < 3, $"the portal goes to {tag} ({Away(tag):0.0} m away)");
        }
        // Someone who cannot swim must get out again.
        Go("WP_H_SHORE", 40);
        Ok(Away("WP_H_SHORE") < 1, $"out of the pool without a swim speed ({Away("WP_H_SHORE"):0.0} m away)");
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
