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
        foreach (var o in w.AllObjects.Where(o => o is Placeable or Creature { HasPlayer: false }).Where(o => o.Tag.StartsWith("BT_") || o.Tag.StartsWith("NPC_") || o.Tag.StartsWith("SH_") || o.Tag.StartsWith("ZH_GS_")))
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
        bool diedLogged = false;
        // Full hit points. A dying player has to be healed first: writing the number alone would leave it unable to take orders.
        void Restore(Creature who)
        {
            if (who.IsDying) HitPoints.Heal(server.World, who, 1 - who.CurrentHitPoints);
            who.CurrentHitPoints = CreatureRules.MaxHitPoints(server.World, who);
        }
        void Sim(float seconds)
        {
            for (int i = 0; i < (int)(seconds * GameServer.TickRate); i++)
            {
                server.Tick(1f / GameServer.TickRate);
                if (Pc() is { IsDead: false } pc2 && !pc2.Locals.Ints.ContainsKey("OW_PLANE_IMMUNE")) { pc2.Locals.Ints["OW_PLANE_IMMUNE"] = 1; pc2.Locals.Touch("OW_PLANE_IMMUNE"); } // the planes are tested for what they offer, not for what they do to the body
                if (Pc() is { IsDead: false, Area.ResRef: "ac_hall" or "ac_tutor" or "ac_dummy" or "ac_spell" or "ac_psi" or "ac_arena" or "ac_dark" or "ac_study" or "ac_move" or "ac_low" } pc3 && Nonlethal.Of(pc3) > 0) Nonlethal.Clear(server.World, pc3); // the weather of the open ground is not what these rooms test
                if (Pc()?.Area?.ResRef is string here) { int want = here is "ac_terr" or "ac_vac" or "ac_sys" ? 0 : (1 << (int)PnpRule.Environment) | (1 << (int)PnpRule.Survival) | (1 << (int)PnpRule.Aging); if (server.World.PnpOff != want) server.World.PnpOffChoice = want; } // weather and needs only where they are tested
                if (Pc() is { IsDead: true } dead0) { if (!diedLogged) { diedLogged = true; Console.WriteLine($"   note: the test character died in {dead0.Area?.ResRef} (rules and weather); it is raised again"); } HitPoints.Resurrect(server.World, dead0); dead0.CurrentHitPoints = CreatureRules.MaxHitPoints(server.World, dead0); }
                if (Pc() is { IsDead: false } pc1) { pc1.Locals.Floats.Remove("OW_DRY_HOURS"); pc1.Locals.Floats.Remove("OW_HUNGER_HOURS"); }
                if (Pc() is { IsDead: false, Area.ResRef: string ar } pc0 && ar.StartsWith("ac_pl_")) Restore(pc0); // the planes hurt; the walk is what is tested
                while (client.TryReceive(out var m))
                    if (m.Length > 0 && m[0] == (byte)MessageType.Dialog) dialogs.Add(DialogMessage.Read(new MessageReader(m)));
            }
        }
        Vector3 At(string tag) => server.World.ByTag(tag).First().Position;
        Creature Pc() => server.Sessions[0].Creature!;
        void Go(string tag, float seconds)
        {
            client.Send(new ActionRequestMessage { Action = ActionKind.MoveTo, Position = At(tag) }.Write());
            for (float t = 0; t < seconds; t += 1) { Whole(); Sim(Math.Min(1f, seconds - t)); if (Away(tag) < 0.5f) break; }
        }
        float Away(string tag) => Vector2.Distance(new(Pc().Position.X, Pc().Position.Y), new(At(tag).X, At(tag).Y));
        Sim(5);
        // ---- tutorial
        Ok(Pc().Area?.ResRef == "ac_tutor" && Away("WP_T_START") < 3, $"enters at the tutorial's gate ({Pc().Area?.ResRef}, {Away("WP_T_START"):0.0} m away)");
        bool Logged(string what) => log.Any(l => l.Contains("VISUAL|note|academy|tutor " + what));
        int LogCount(string what) => log.Count(l => l.Contains("VISUAL|note|academy|tutor " + what));
        // Waits for a conversation that opens by itself, and tells whether it is the one with these words.
        bool Meets(string words, float seconds = 12)
        {
            for (float t = 0; t < seconds && !(dialogs.LastOrDefault() is { Ended: false } d && d.Text.Contains(words)); t += 0.5f) Sim(0.5f);
            return dialogs.LastOrDefault() is { Ended: false } open && open.Text.Contains(words);
        }
        bool Offers(string words) => dialogs.LastOrDefault() is { Ended: false } open && open.Replies.Any(r => r.Text.Contains(words));
        void Ask(string tag, string words) { Use(tag); Meets(words, 40); }
        // Every page of a conversation is read, and no token is left in it.
        void Read(string tag, params string[] pages)
        {
            foreach (var page in pages)
            {
                if (!Choose(tag, page)) continue;
                var text = dialogs.Last().Text;
                Ok(dialogs.Last() is { Ended: false } && text.Length > 20 && !text.Contains("CUSTOM"), $"{tag}: {page} {text.Length} characters");
                Choose(tag, "回上一页");
            }
        }
        // The helper's page with both rule sets: the one in use is first.
        void Both(string tag, string page)
        {
            if (!Choose(tag, page)) return;
            var text = dialogs.Last().Text;
            int pnp = text.IndexOf("PnP（预设）：", StringComparison.Ordinal), old = text.IndexOf("经典：", StringComparison.Ordinal);
            Ok(pnp > 0 && old > 0 && (old < pnp) == classic, $"{tag}: {page} tells both, the rules in use first ({pnp}, {old})");
            Choose(tag, "回上一页");
        }

        Ok(Meets("你要怎么开始"), "the gate's helper speaks by itself");
        Console.WriteLine("       feats: " + string.Join(", ", new[] { "5尺快步", "击破" }.Select(f => f + " " + Pc().Feats.Count(i => ProgressionRules.FeatName(server.World, i).Contains(f)))));
        Choose("NPC_T_0", "第一次玩");
        Ok(dialogs.Last().Text.Contains("往北走") && Logged("first"), "a first-time player is sent north");
        Choose("NPC_T_0", "知道了");
        client.Send(new ActionRequestMessage { Action = ActionKind.Use, Target = server.World.ByTag("BT_T_RULES").First().Id }.Write());
        Ok(Meets(classic ? "经典规则：" : "PnP 规则（"), "the gate has the rules board");
        Choose("BT_T_RULES", "知道了");
        dialogs.Clear();
        Go("WP_T_1", 15);
        Ok(Meets("第一站"), "the first station's helper speaks when the player arrives");
        Read("NPC_T_1", "怎么走动", "怎么转镜头", "怎么查看东西", "多了哪些按键");
        Ok(Offers("跳过这一站") && !Offers("下一站"), "not passed yet: the station can be skipped");
        Choose("NPC_T_1", "再见");
        Go("WP_T_GOAL", 20);
        Sim(1);
        Ok(Logged("pass 1"), $"passes by walking to the light ({Away("WP_T_GOAL"):0.0} m away)");
        Ask("NPC_T_1", "第一站");
        Ok(Offers("下一站") && !Offers("跳过这一站"), "passed: the next station is offered");
        Choose("NPC_T_1", "下一站");
        Ok(Meets("第二站"), "the second station's helper speaks");
        Read("NPC_T_2", "规则在哪里选", "两套规则差在哪");
        Ok(Offers("看完了") && !Logged("pass 2"), "a station of reading: not passed before it is read");
        Choose("NPC_T_2", "看完了");
        Ok(Logged("pass 2"), "read: passed");
        Ok(Meets("战斗。"), $"and on to combat ({Away("WP_T_3"):0.0} m away)");
        Read("NPC_T_3", "怎么攻击");
        Both("NPC_T_3", "快步和击破");
        Choose("NPC_T_3", "再见");
        Pc().CurrentHitPoints = 3;
        Ask("NPC_T_3", "战斗。");
        Choose("NPC_T_3", "我受伤了");
        Ok(Pc().CurrentHitPoints == CreatureRules.MaxHitPoints(server.World, Pc()), "the helper heals");
        Nss("AssignCommand(OBJECT_SELF, ActionAttack(GetObjectByTag(\"TG_T_DUMMY\")));");
        for (int i = 0; i < 200 && !Logged("pass 3"); i++) { Whole(); Sim(0.1f); }
        Ok(Logged("pass 3"), "passes by striking the dummy");
        Nss("AssignCommand(OBJECT_SELF, ClearAllActions(TRUE));");
        Sim(8);
        Whole();
        {
            var half = SaveGameService.Save(server.World, "Academy0");
            SaveGameRequests.LoadInto(server, half.Folder);
            server.World.Scripts!.Log = log.Add;
            Sim(6);
            Ok(Pc().Area?.ResRef == "ac_tutor" && dialogs.LastOrDefault() is not { Ended: false }, "a game saved in the tutorial goes on there");
            Ask("NPC_T_3", "战斗。");
            Ok(Offers("下一站"), "and the station is still passed");
        }
        Choose("NPC_T_3", "下一站");
        Ok(Meets("施法。"), $"the next station: the casting helper speaks ({Away("WP_T_4"):0.0} m away)");
        Read("NPC_T_4", "怎么准备法术", "范围圈是什么");
        Both("NPC_T_4", "超魔怎么算");
        int foe = One("TG_T_FOE").CurrentHitPoints;
        Choose("NPC_T_4", "示范给我看");
        Ok(dialogs.Last().Text.Contains("看好") && Logged("pass 4"), "who cannot cast is shown a fireball and passes");
        Choose("NPC_T_4", "回上一页");
        Ok(Offers("下一站"), "the page it comes back to offers the next station");
        Choose("NPC_T_4", "再见");
        Sim(6);
        Ok(One("TG_T_FOE").CurrentHitPoints == foe && Pc().CurrentHitPoints > 0, "nothing is hurt by the demonstration");
        Ask("NPC_T_4", "施法。");
        Choose("NPC_T_4", "下一站");
        Ok(Meets("第五站"), "the station of the handbook and panels speaks");
        Read("NPC_T_5", "冒险者手册", "职业面板", "身上的效果与快捷施法");
        Choose("NPC_T_5", "看完了");
        Ok(Meets("第六站") && Logged("pass 5"), "read: the station of skills and movement speaks");
        Both("NPC_T_6", "两套规则下的种族");
        Read("NPC_T_6", "被缠住了怎么办", "绳技", "游泳", "夜视");
        Choose("NPC_T_6", "看完了");
        Ok(Meets("第七站") && Logged("pass 6"), "read: the station of growth speaks");
        Read("NPC_T_7", "怎么升级", "休息", "存档读档", "模版与语言", "我的种族有什么特别");
        Choose("NPC_T_7", "看完了");
        Ok(Meets("最后一站") && Logged("pass 7"), "read: the last station's helper speaks");
        Read("NPC_T_8", "怎么找新职业", "哪里有手册", "怎么回报");
        Ok(!Logged("over"), "(not over yet)");
        Choose("NPC_T_8", "毕业");
        Sim(3);
        Ok(Pc().Area?.ResRef == "ac_hall" && Away("WP_H_START") < 2 && Logged("over"), $"graduates to the hall ({Pc().Area?.ResRef})");
        Ok(Pc().Locals.Ints.GetValueOrDefault("NW_JOURNAL_ENTRYow_tutor") == 90, "the journal's quest is over");
        // Any station again, from the hall's helper.
        void Again(string choice, string words)
        {
            dialogs.Clear();
            Use("NPC_H_GUIDE");
            Meets("重看新手教学", 40);
            Choose("NPC_H_GUIDE", choice);
            Ok(Meets(words, 8) && Pc().Area?.ResRef == "ac_tutor", $"again: {choice}");
        }
        dialogs.Clear();
        Use("NPC_H_GUIDE");
        Meets("重看新手教学", 40);
        Choose("NPC_H_GUIDE", "设施怎么用");
        Ok(Meets("选一个看", 8), "the hall's guide tells about the facilities");
        foreach (var (pick, words) in new[] { ("庭院", "领金币"), ("木人场", "借机攻击"), ("竞技场", "重置"), ("暗室", "尺寸牌"), ("机动场", "蛛行"), ("地形场", "沙暴"), ("套装", "白骨魔杖"), ("位面", "水晶球算在施法材料包里") })
        {
            Choose("NPC_H_GUIDE", pick);
            Ok(Meets(words, 8), $"facilities: {pick}");
            Choose("NPC_H_GUIDE", "回上一页");
            Meets("选一个看", 8);
        }
        Choose("NPC_H_GUIDE", "再见");
        Again("施法", "施法。");
        Ok(Offers("跳过这一站"), "a station seen again is to be passed again");
        Choose("NPC_T_4", "再见");
        foreach (var (spell, tag) in new[] { ("SPELL_MAGIC_MISSILE", "TG_T_FOE"), ("SPELL_CURE_LIGHT_WOUNDS", "TG_T_FRIEND") })
        {
            int was = LogCount("pass 4");
            Nss("DeleteLocalInt(OBJECT_SELF, \"AC_T_PASS_4\");");
            Nss($"AssignCommand(OBJECT_SELF, ActionCastSpellAtObject({spell}, GetObjectByTag(\"{tag}\"), METAMAGIC_ANY, TRUE));");
            Sim(12);
            Ok(LogCount("pass 4") == was + 1, $"passes by casting {spell} at {tag}");
        }
        Ask("NPC_T_4", "施法。");
        Choose("NPC_T_4", "结束教学");
        Sim(3);
        Ok(Pc().Area?.ResRef == "ac_hall", "the tutorial can be left at any station");
        foreach (var (choice, words, tag) in new[] { ("操作", "第一站", "NPC_T_1"), ("战斗", "战斗。", "NPC_T_3"), ("毕业", "最后一站", "NPC_T_8"), ("成长", "第七站", "NPC_T_7"), ("从门口", "你要怎么开始", "NPC_T_0") })
        {
            Again(choice, words);
            if (tag != "NPC_T_0")
            {
                if (tag == "NPC_T_7") { Choose(tag, "结束教学"); }
                else if (tag != "NPC_T_8")
                {
                    Choose(tag, "跳过这一站");
                    Ok(Meets(tag == "NPC_T_1" ? "第二站" : "施法。"), $"{tag}: skipped");
                    Choose(tag, "结束教学");
                }
                else Choose(tag, "毕业");
                Sim(3);
                Ok(Pc().Area?.ResRef == "ac_hall", $"{tag}: back in the hall");
            }
        }
        dialogs.RemoveAll(d => !d.Text.Contains("你要怎么开始"));
        Choose("NPC_T_0", "只看新东西");
        Ok(Meets("快捷施法：默认 F"), "who knows the game sees the new keys at once");
        Choose("NPC_T_1", "下一站");
        Ok(Meets("第二站"), "and goes on to the rules");
        Choose("NPC_T_2", "结束教学");
        Sim(3);
        Ok(Pc().Area?.ResRef == "ac_hall" && Away("WP_H_START") < 2, "and to the hall");
        {
            // A new game with the same character starts in the hall; with another one, at the gate, where all can be skipped.
            foreach (bool known in new[] { true, false })
            {
                var w2 = new World(ResMan.ForModule(paths, mod)) { ClassicChoice = classic };
                w2.EnableScripts();
                var log2 = new List<string>();
                w2.Scripts!.Log = log2.Add;
                w2.LoadModule();
                var name = file;
                if (!known)
                {
                    var other = Fighter(w2);
                    other.FirstName = "Newcomer";
                    name = Path.GetFileNameWithoutExtension(CharacterFactory.SaveToLocalVault(w2, CharacterFactory.Build(w2, other).Bic!));
                }
                var server2 = new GameServer(w2, new ServerOptions { DefaultCharacter = name, SaveGames = true });
                var (client2, end2) = LoopbackConnection.CreatePair();
                server2.Accept(end2);
                client2.Send(new HelloMessage { PlayerName = "T" }.Write());
                DialogMessage? last = null;
                void Run(float seconds)
                {
                    for (int i = 0; i < (int)(seconds * GameServer.TickRate); i++)
                    {
                        server2.Tick(1f / GameServer.TickRate);
                        while (client2.TryReceive(out var m)) if (m.Length > 0 && m[0] == (byte)MessageType.Dialog) last = DialogMessage.Read(new MessageReader(m));
                    }
                }
                Run(12);
                var at = server2.Sessions[0].Creature!.Area?.ResRef;
                Ok(at == (known ? "ac_hall" : "ac_tutor"), $"a new game, {(known ? "the same" : "another")} character: in {at}");
                Ok(known ? last is not { Ended: false } : last is { Ended: false } && last.Text.Contains("你要怎么开始"), known ? "and nobody speaks" : "and the gate's helper speaks");
                if (known) continue;
                client2.Send(new DialogReplyMessage { Choice = last!.Replies.First(r => r.Text.Contains("直接去测试场")).Index }.Write());
                Run(4);
                Ok(server2.Sessions[0].Creature!.Area?.ResRef == "ac_hall" && log2.Any(l => l.Contains("tutor over")), "skips all of it from the gate");
            }
        }
        dialogs.Clear();
        // ---- end of the tutorial

        client.Send(new ActionRequestMessage { Action = ActionKind.Use, Target = server.World.ByTag("BT_H_RULES").First().Id }.Write());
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
        Ok(Away("WP_H_SHORE") < 1 && Pc().Area?.ResRef == "ac_hall", "loads where it was saved");
        Ok(server.World.ClassicRules == classic, "the loaded game keeps the rules");
        Ok(server.World.ByTag("BT_H_RULES").Any(), "the board is still there");
        Sim(2);

        // The helpers talk through their conversations: each choice is picked by its words.
        bool Choose(string tag, string choice)
        {
            var replies = dialogs.LastOrDefault() is { Ended: false } open ? open.Replies : [];
            int at = replies.FindIndex(r => r.Text.Contains(choice));
            if (at < 0) { Ok(false, $"{tag}: no choice \"{choice}\"; dialogs {dialogs.Count}, open {replies.Count}: {string.Join(" | ", replies.Select(r => r.Text))}; last ended {dialogs.LastOrDefault()?.Ended}; pc {Pc().Position} in {Pc().Area?.ResRef}, desk {server.World.ByTag(tag).FirstOrDefault()?.Position}, dead {Pc().IsDead}, trace {string.Join(",", dialogs.Select(d => d.Ended ? "E" : "S" + d.Replies.Count))}" + Held()); return false; }
            client.Send(new DialogReplyMessage { Choice = replies[at].Index }.Write());
            Sim(1);
            return true;
        }
        // Portals and merchants set by locals alone answer a plain click (request 266).
        void UseHere(string tag) { Whole(); Use(tag); Sim(25); }   // a click, as the player makes it: walk up and use
        // Why the server may be ignoring this player's clicks: told with every failure that comes from one.
        string Held() => $"; held: commandable {Pc().Commandable} dying {Pc().IsDying} loading {Pc().Player?.IsAreaLoading} dominated {OpenWinter.Game.Players.ForkDomination.Is(Pc())} paused {server.World.IsPaused} actions {string.Join(",", Pc().Actions.Select(a => a.GetType().Name))} client {server.World.ByTag("NPC_H_PORTAL").Any()} hp {Pc().CurrentHitPoints} fx {string.Join(",", Pc().Effects.Select(e => e.Type + "/" + e.SpellId))} locals {string.Join(" ", Pc().Locals.Ints.Where(v => v.Key.StartsWith("OW_") && v.Value != 0).Select(v => v.Key + "=" + v.Value))}";

        void Use(string tag)
        {
            dialogs.Clear();
            client.Send(new ActionRequestMessage { Action = ActionKind.Use, Target = server.World.ByTag(tag).OrderBy(o => o.Area == Pc().Area ? 0 : 1).First().Id }.Write());   // the one in sight first, as a player clicks it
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
            Talk("NPC_H_TRAINER", "领金币", words);
            Ok(Pc().Gold - gold == amount, $"the vault gives {words} ({Pc().Gold - gold})");
        }
        Pc().Gold = 2_000; server.World.System<OpenWinter.Game.Inventory.EncumbranceSystem>().Update(Pc()); // eleven million coins would weigh the player to a crawl under the tabletop rules
        // Kits stack and weigh: each is counted, and carried, on its own.
        void Empty() { foreach (var item in Pc().Inventory.ToList()) server.World.Destroy(item); Sim(1); }
        foreach (var kit in new[] { "战士", "神术", "奥术", "潜行", "异种武器", "超魔试验", "制作试验" })
        {
            Empty(); Whole();
            var had = new HashSet<Item>();
            Use("NPC_H_TRAINER");
            for (int k = 0; k < 250 && !Offers("领一套装备"); k++) { Whole(); Sim(0.1f); }
            Choose("NPC_H_TRAINER", "领一套装备");
            for (int k = 0; k < 250 && !(dialogs.LastOrDefault()?.Replies.Any(r => r.Text.Contains(kit)) ?? false); k++) { Whole(); Sim(0.1f); }
            if (!(dialogs.LastOrDefault()?.Replies.Any(r => r.Text.Contains(kit)) ?? false))
            {
                string seen = string.Join(" | ", dialogs.LastOrDefault()?.Replies.Select(r => r.Text) ?? new List<(int Index, string Text)>().Select(r => r.Text));
                string fx = string.Join(",", Pc().Effects.Select(e => e.Type + "/" + e.SubType + "/s" + e.SpellId));
                Ok(false, $"kit {kit}: no kit dialog; dialogs {dialogs.Count} last [{seen}] pc {Pc().Position} away {Away("NPC_H_TRAINER"):0.0} hp {Pc().CurrentHitPoints} dead {Pc().IsDead} area {Pc().Area?.ResRef} fx {fx}");
                continue;
            }
            var promised = dialogs.Last().Replies.First(r => r.Text.Contains(kit)).Text;
            Choose("NPC_H_TRAINER", kit);
            Choose("NPC_H_TRAINER", "够了");
            var got = Pc().Inventory.Where(o => !had.Contains(o)).Select(o => o.Name.Resolve(rm.Talk)).ToList();
            var lacking = promised.TrimEnd('。')[(promised.IndexOf('：') + 1)..].Split('、', '与').Select(x => x.Replace("卷轴", "")).Where(x => !got.Contains(x) && !got.Contains(x + "卷轴")).ToList();
            if (kit == "制作试验") Ok(new[] { 944, 945, 946 }.All(f => Pc().Feats.Contains(f)), "the crafting kit gives the three crafting feats");
            Ok(got.Count > 0 && lacking.Count == 0, $"kit {kit}: {string.Join(", ", got)}" + (lacking.Count > 0 ? "; promised but not given: " + string.Join(", ", lacking) : ""));
        }
        Ok(!log.Any(l => l.Contains("no such item")), "every kit item exists");
        Empty();
        for (int i = 1; i <= 10; i++)
        {
            Whole();
            server.World.Inventory.CloseStore(Pc());
            // One market counter for the ten shops (12-06 layout): its conversation names each shop.
            string shopName = server.World.ByTag($"ST_H_{i}").OfType<Store>().First().Name.Resolve(rm.Talk);
            Use("SH_H_DESK");
            for (int k = 0; k < 600 && dialogs.LastOrDefault() is not { Ended: false }; k++)
            {
                Whole(); Sim(0.1f);
                // The path finder sometimes leaves the player standing by a neighbour; a player would step round.
                if (k == 300) { Nss("AssignCommand(OBJECT_SELF, JumpToObject(GetObjectByTag(\"SH_H_DESK\")));"); Sim(1); Use("SH_H_DESK"); }
            }
            Choose("SH_H_DESK", shopName);
            for (int k = 0; k < 50 && server.World.Inventory.SessionOf(Pc())?.Store?.Tag != $"ST_H_{i}"; k++) { Whole(); Sim(0.1f); }
            var store = server.World.Inventory.SessionOf(Pc())?.Store;
            Ok(store?.Tag == $"ST_H_{i}" && store.Inventory.Count > 0, $"shop {i} is open from the market counter: {store?.Tag} {store?.Name.Resolve(rm.Talk)}, {store?.Inventory.Count} items" + (store?.Tag == $"ST_H_{i}" ? "" : $"; pc {Pc().Position} away {Away("SH_H_DESK"):0.0} hp {Pc().CurrentHitPoints} dead {Pc().IsDead}{Held()} gold {Pc().Gold} items {Pc().Inventory.Count}"));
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
            // The way from the shore may lead through the water, where a failed Swim check can end the walk: use it again.
            for (int i = 0; i < 160 && dialogs.LastOrDefault() is not { Ended: false }; i++) { if (i % 40 == 39) Use("NPC_H_PORTAL"); Sim(1); }
            Sim(1);
            Choose("NPC_H_PORTAL", Kind(word));
            Choose("NPC_H_PORTAL", word);
            if (classic && tag == "WP_H_POOL")   // under the classic rules deep water takes no one who cannot swim
                Ok(Away(tag) < 12 && !CreatureRules.IsSwimming(server.World, Pc()), $"the portal leaves who cannot swim on the bank ({Away(tag):0.0} m away)");
            else Ok(Away(tag) < 3, $"the portal goes to {tag} ({Away(tag):0.0} m away)");
        }
        // Someone who cannot swim must get out again.
        for (int i = 0; i < 5 && Away("WP_H_SHORE") >= 1; i++) Go("WP_H_SHORE", 40);
        Ok(Away("WP_H_SHORE") < 1, $"out of the pool without a swim speed ({Away("WP_H_SHORE"):0.0} m away)");
        Pc().Locals.Ints["OW_SWIM"] = 30;      // a swim speed, so the crossing doesn't hang on dice
        Go("WP_H_POOL", 20);
        Ok(CreatureRules.IsSwimming(server.World, Pc()), $"swims in the pool ({Away("WP_H_POOL"):0.0} m away)");
        Go("WP_H_START", 40);
        Ok(Away("WP_H_START") < 1, "and comes back on land");
        // The training ground and the casting ground.
        var deskWords = new List<string>();
        Creature One(string tag) => server.World.ByTag(tag).OfType<Creature>().First(c => !c.IsDead);
        int Race(string tag) => One(tag).Race;
        bool AtPlace(string tag) => Vector2.Distance(new(One(tag).Position.X, One(tag).Position.Y), new(At("SP_" + tag[3..]).X, At("SP_" + tag[3..]).Y)) < 0.5f;
        void Nss(string code)
        {
            var host = server.World.Scripts!;
            var ncs = OpenWinter.Game.Scripting.Compiler.NssCompiler.Compile("void main() { " + code + " }", "Check", host.Definitions, host.ScriptSource, out var error, mainOnly: true);
            if (ncs == null) { Ok(false, "script: " + error); return; }
            host.Run(new OpenWinter.Game.Scripting.NcsProgram("!Check", ncs), "!Check", Pc().Id);
        }
        int Hit(string tag, int amount, string type, string power = "DAMAGE_POWER_NORMAL")
        {
            var c = One(tag);
            int before = c.CurrentHitPoints;
            Nss($"ApplyEffectToObject(DURATION_TYPE_INSTANT, EffectDamage({amount}, {type}, {power}), GetObjectByTag(\"{tag}\"));");
            Sim(0.5f);
            return before - c.CurrentHitPoints;
        }
        // The portal asks for a kind first.
        static string Kind(string place) =>
            new[] { "入口", "岸边", "池中" }.Any(place.Contains) ? "庭院里。" :
            new[] { "木人场", "竞技场", "机动场", "低顶室", "地形场", "暗室" }.Any(place.Contains) ? "战斗试验。" :
            new[] { "施法场", "灵能场", "新系统", "专题厅", "传说地点" }.Any(place.Contains) ? "施法与系统。" : "制作与身体。";
        void Portal(string word, string resref)
        {
            Use("NPC_H_PORTAL");
            Sim(40);
            Choose("NPC_H_PORTAL", Kind(word));
            Choose("NPC_H_PORTAL", word);
            Sim(3);
            Ok(Pc().Area?.ResRef == resref, $"the portal goes to {resref} ({Pc().Area?.ResRef})");
        }
        // One choice of a desk; what it offers is kept, and the conversation closed if it is still open.
        string lastPage = "";   // the text of the page the last desk choice led to
        void Desk(string tag, string choice)
        {
            Whole();
            // The conversation breaks off at 10 m; stand by the desk as a player does.
            if (Vector2.Distance(new(Pc().Position.X, Pc().Position.Y), new(server.World.ByTag(tag).First().Position.X, server.World.ByTag(tag).First().Position.Y)) > 6)
            { Nss($"AssignCommand(OBJECT_SELF, JumpToObject(GetObjectByTag(\"{tag}\")));"); Sim(1); }
            Use(tag);
            for (int i = 0; i < 300 && dialogs.LastOrDefault() is not { Ended: false }; i++) { Whole(); Sim(0.5f); }
            if (dialogs.LastOrDefault() is { Ended: false } open) deskWords.AddRange(open.Replies.Select(r => r.Text));
            Choose(tag, choice);
            lastPage = dialogs.LastOrDefault() is { Ended: false } page ? page.Text : "";
            if (dialogs.LastOrDefault() is { Ended: false, Replies.Count: > 0 } still) Choose(tag, still.Replies[^1].Text);
        }
        void Targets(string resref)
        {
            foreach (var c in server.World.AllObjects.OfType<Creature>().Where(c => c.Area?.ResRef == resref && c.Tag.StartsWith("TG_")).ToList())
            {
                bool friend = c.Tag == "TG_S_FRIEND1";
                Ok(friend ? server.World.Factions.IsFriend(c, Pc()) : server.World.Factions.IsEnemy(c, Pc()), $"{c.Tag} is {(friend ? "a friend" : "an enemy")}, {c.CurrentHitPoints} hit points, level {c.TotalLevel}, size {c.Size}");
                Ok(AtPlace(c.Tag), $"{c.Tag} stands at its place" + (AtPlace(c.Tag) ? "" : $": at {One(c.Tag).Position} put {At("SP_" + c.Tag[3..])} fx {string.Join(",", c.Effects.Select(e => e.Type + "/" + e.SpellId))} actions {string.Join(",", c.Actions.Select(a => a.GetType().Name))}"));
                if (c.Tag.StartsWith("TG_D_AC")) Ok(CreatureRules.ArmorClass(server.World, c).Total == int.Parse(c.Tag[7..]), $"{c.Tag}: armour class {CreatureRules.ArmorClass(server.World, c).Total}");
            }
        }
        void Whole() { Restore(Pc()); Pc().LoadStage = 0; Pc().Effects.RemoveAll(e => e.Type == 49 && e.SpellId < 0); }
        var tests = JsonDocument.Parse(File.ReadAllText(Path.ChangeExtension(mod, ".tests.json"))).RootElement;
        void Walks(Func<string, bool>? only = null)
        {
            foreach (var t in tests.EnumerateArray().Where(t => t.GetProperty("area").GetString() == Pc().Area?.ResRef))
            {
                var id = t.GetProperty("id").GetString()!;
                if (only != null && !only(id)) { Ok(At("WP_" + id).X > 0, $"test {id}: its point is there"); continue; }
                Go("WP_" + id, 400);
                // A creature standing in the way (the damage-type targets in a column) stops the path finder; a player walks round it by hand.
                if (Away("WP_" + id) >= 1) { Nss($"AssignCommand(OBJECT_SELF, JumpToObject(GetWaypointByTag(\"WP_{id}\")));"); Sim(1); }
                Ok(Away("WP_" + id) < 1, $"test {id}: walks there ({Away("WP_" + id):0.0} m away)");
                foreach (var name in t.GetProperty("targets").EnumerateArray().Select(x => x.GetString()!).Where(x => !x.StartsWith("FO_")))
                    Ok(server.World.ByTag(name).OfType<Creature>().Any(c => c.Area == Pc().Area), $"test {id}: {name}");
            }
        }

        Portal("木人场", "ac_dummy");
        Targets("ac_dummy");
        foreach (var (tag, size) in new[] { ("TINY", 1), ("SMALL", 2), ("MEDIUM", 3), ("LARGE", 4), ("HUGE", 5) })
            Ok(One("TG_D_" + tag).Size == size, $"TG_D_{tag}: size {One("TG_D_" + tag).Size}");
        {
            Whole();
            int its = One("TG_D_AC10").CurrentHitPoints;
            // Bare hands draw an attack of opportunity a round; with the attacker gone it must not come after him.
            Nss("AssignCommand(OBJECT_SELF, ActionAttack(GetObjectByTag(\"TG_D_AC10\")));");
            for (int i = 0; i < 400; i++) { Whole(); Sim(0.1f); }
            Ok(One("TG_D_AC10").CurrentHitPoints < its, $"the dummy takes blows ({its - One("TG_D_AC10").CurrentHitPoints})");
            Go("WP_D6", 4);
            Whole();
            int own = Pc().CurrentHitPoints;
            Sim(20);
            Ok(Pc().CurrentHitPoints == own && AtPlace("TG_D_AC10"), "and does not go on fighting");
            Go("WP_D_START", 20);
            Desk("NPC_D_DESK", "恢复全部靶子");
            Sim(2);
            Ok(One("TG_D_AC10").CurrentHitPoints == its && server.World.ByTag("TG_D_AC10").Count() == 1, $"and is whole again ({One("TG_D_AC10").CurrentHitPoints})");
            int plain = Hit("TG_D_DR", 30, "DAMAGE_TYPE_SLASHING"), magic = Hit("TG_D_DR", 30, "DAMAGE_TYPE_SLASHING", "DAMAGE_POWER_PLUS_ONE");
            Ok(plain == 20 && magic == 30, $"damage reduction 10/+1: {plain} of 30 from a plain blow, {magic} from a +1 blow");
            Ok(Race("TG_D_UNDEAD") == 24, "the undead dummy is undead");
        }
        Walks();
        Go("WP_D_START", 60);
        foreach (var (word, tag, item, count) in new[] { ("拿盾的对手", "FO_D_SHIELD", "nw_wswls001", 1), ("拿巨剑", "FO_D_GREAT", "nw_wswgs001", 1), ("拿双头剑", "FO_D_DOUBLE", "nw_wdbsw001", 1), ("来三个", "FO_D_SHIELD", "nw_wswls001", 3) })
        {
            Go("WP_D_START", 15);
            Whole();
            Desk("NPC_D_DESK", word);
            var foes = server.World.ByTag(tag).OfType<Creature>().ToList();
            var held = foes.Select(f => f.Equipment.GetValueOrDefault(EquipSlot.RightHand)?.ResRef ?? "nothing").ToList();
            bool struck = false;
            for (int i = 0; i < 300 && !struck; i++)
            {
                Sim(0.1f);
                struck = Pc().CurrentHitPoints < CreatureRules.MaxHitPoints(server.World, Pc());
            }
            Ok(foes.Count == count && held.All(h => h.Equals(item, StringComparison.OrdinalIgnoreCase)), $"{foes.Count} {tag} holding {string.Join(", ", held)}");
            Ok(struck, $"{tag} strikes the player");
            // The desk in the middle of the fight.
            dialogs.Clear();
            for (int i = 0; i < 300 && dialogs.LastOrDefault() is not { Ended: false }; i++)
            {
                Whole();
                if (i % 60 == 0) client.Send(new ActionRequestMessage { Action = ActionKind.Use, Target = server.World.ByTag("NPC_D_DESK").First().Id }.Write());
                Sim(0.1f);
            }
            Whole();
            if (Choose("NPC_D_DESK", "清走对手")) Ok(!server.World.ByTag(tag).OfType<Creature>().Any(), $"{tag} sent away in the middle of the fight");
            Whole();
            Sim(8);
        }
        foreach (var t in tests.EnumerateArray().Where(t => t.GetProperty("button").GetString() != ""))
            Ok(deskWords.Any(x => x.Contains(t.GetProperty("button").GetString()!)), $"test {t.GetProperty("id")}: the desk has \"{t.GetProperty("button")}\"");
        Go("WP_D_START", 15);
        Desk("NPC_D_DESK", "回庭院");
        Sim(3);
        Ok(Pc().Area?.ResRef == "ac_hall", "the desk leads back to the hall");

        Portal("竞技场", "ac_arena");
        {
            List<Creature> Foes() => server.World.ByTag("FO_A").OfType<Creature>().Where(c => !c.IsDead).ToList();
            Go("WP_A_START", 15);
            void Fight(string word)
            {
                dialogs.Clear();
                for (int i = 0; i < 300 && dialogs.LastOrDefault() is not { Ended: false }; i++)
                {
                    Whole();
                    if (i > 0 && i % 60 == 0) Nss("AssignCommand(OBJECT_SELF, JumpToObject(GetWaypointByTag(\"WP_A_START\")));");   // foes may stand in the way to the desk
                    if (i % 60 == 0) client.Send(new ActionRequestMessage { Action = ActionKind.Use, Target = server.World.ByTag("NPC_A_DESK").First().Id }.Write());
                    Sim(0.1f);
                }
                Whole();
                Choose("NPC_A_DESK", word);
                if (dialogs.LastOrDefault() is { Ended: false, Replies.Count: > 0 } still) Choose("NPC_A_DESK", still.Replies[^1].Text);
            }
            Fight("强度加");
            Fight("数量加");
            Fight("数量加");
            Fight("叫出来");
            Sim(1);
            var foes = Foes();
            Ok(foes.Count == 3 && foes.All(f => f.TotalLevel == 4), $"strength 4, three of them: {foes.Count} foes of level {foes.FirstOrDefault()?.TotalLevel}");
            bool hit = false;
            for (int i = 0; i < 400 && !hit; i++) { Whole(); Sim(0.1f); hit = Pc().CurrentHitPoints < CreatureRules.MaxHitPoints(server.World, Pc()); }
            Ok(hit, "they come for the player");
            Fight("还剩几个");
            Ok(log.Any(l => l.Contains("academy|alive 3")), "the desk tells how many are left");
            Fight("清走对手");
            Ok(Foes().Count == 0, "sent away");
            for (int i = 0; i < 12; i++) Fight("强度减");
            Fight("叫出来");
            Sim(1);
            Ok(Foes().Count == 3 && Foes().All(f => f.TotalLevel == 1), "strength stays at the lowest rung");
            for (int i = 0; i < 12; i++) Fight("强度加");
            Fight("清走对手");
            Fight("叫出来");
            Sim(1);
            Ok(Foes().Count == 3 && Foes().All(f => f.TotalLevel == 13), $"and at the highest ({Foes().FirstOrDefault()?.TotalLevel})");
            Fight("重置");
            Sim(2);
            Ok(Foes().Count == 0 && Pc().Area?.ResRef == "ac_arena" && Away("WP_A_START") < 2, "reset: nobody is left, the player stands at the start");
            Fight("叫出来");
            Sim(1);
            Ok(Foes().Count == 1 && Foes().All(f => f.TotalLevel == 3), "and the numbers are back: strength 3, one foe");
            Ok(Pc().Area?.Are.GetInt("PlayerVsPlayer", 3) == 2, "the arena is open to fighting between players");
            Fight("回庭院");
            Sim(3);
            Ok(Pc().Area?.ResRef == "ac_hall", "the arena's desk leads back to the hall");
        }

        Portal("暗室", "ac_dark");
        {
            Go("WP_N_START", 15);
            Ok(Pc().Area?.ResRef == "ac_dark" && Away("WP_N_START") < 2, "the dark room: the player stands at its start");
            Walks();
            foreach (var ft in new[] { "60", "90", "120" }) Ok(server.World.ByTag("TG_N_" + ft).Count > 0 && server.World.ByTag("SG_N_" + ft).Count > 0, ft + " feet: a mark and a target");
            Desk("NPC_N_DESK", "叫出隐形");
            Sim(1);
            Ok(server.World.ByTag("FO_N").OfType<Creature>().Count(c => !c.IsDead) == 1, "an invisible foe is called");
            Desk("NPC_N_DESK", "清走对手");
            Ok(server.World.ByTag("FO_N").OfType<Creature>().Count(c => !c.IsDead) == 0, "and sent away");
            Desk("NPC_N_DESK", "回庭院");
            Sim(3);
            Ok(Pc().Area?.ResRef == "ac_hall", "the dark room's desk leads back to the hall");
        }

        Portal("机动场", "ac_move");
        {
            Go("WP_M_START", 15);
            Ok(Pc().Area?.ResRef == "ac_move" && Away("WP_M_START") < 2, "the mobility ground: the player stands at its start");
            Walks();
            Ok(server.World.ByTag("TG_M_DUMMY").Count > 0 && server.World.ByTag("SG_M_10").Count > 0 && server.World.ByTag("SG_M_30").Count > 0, "a runway with two marks and a target");
            Ok(Enumerable.Range(1, 4).All(n => server.World.ByTag("PL_M_C" + n).Count > 0), "four pieces of cover lie at the north end");
            Ok(server.World.ByTag("WP_M_FAR").Count > 0 && server.World.ByTag("WP_M_COVER").Count > 0, "the far bank and the cover field have their points");
            Desk("NPC_M_DESK", "飞行能力");
            Desk("NPC_M_DESK", "起飞");
            Sim(8);
            Ok(classic ? Pc().FlightAltitude == 0 : Pc().FlightAltitude > 0, classic ? "classic rules: the player stays on the ground" : $"PnP rules: the player flies ({Pc().FlightAltitude:0.0} m up)");
            Sim(8);
            Ok(classic || Pc().FlightAltitude > 0, "and stays up for a few rounds");
            Desk("NPC_M_DESK", "降落");
            Sim(8);
            Ok(Pc().FlightAltitude == 0, "and comes down again");
            Desk("NPC_M_DESK", "掘地能力");
            Sim(5);
            Ok(OpenWinter.Game.Rules.CreatureRules.IsBurrowing(Pc()), "the player digs in (both rule sets)");
            Desk("NPC_M_DESK", "浮出");
            Sim(5);
            Ok(!OpenWinter.Game.Rules.CreatureRules.IsBurrowing(Pc()), "and comes up again");
            Desk("NPC_M_DESK", "收回");
            // M2 batch 2 (12-06): the motion desk sets the motion set the client plays (both rules).
            foreach (var (word, n) in new[] { ("飞行动作", 1), ("游泳动作", 2), ("攀爬动作", 3), ("被擒抱的动作", 4), ("交回引擎", 0) })
            {
                Desk("NPC_M_MOTION", word);
                Ok(Pc().Locals.Ints.GetValueOrDefault("OW_MOTION") == n && log.Any(l => l.Contains("academy|motion " + n)), $"the motion desk: {word} sets OW_MOTION {n}");
            }
            Desk("NPC_M_MOTION", "擒抱怎么玩");
            Ok(lastPage.Contains("PRC8") && lastPage.Contains("引擎"), "and tells who runs the grapple under each rule set");
            Desk("NPC_M_DESK", "回庭院");
            Sim(3);
            Ok(Pc().Area?.ResRef == "ac_hall", "the mobility ground's desk leads back to the hall");
        }

        Portal("低顶室", "ac_low");
        {
            Go("WP_L_START", 15);
            Ok(Pc().Area?.ResRef == "ac_low" && Away("WP_L_START") < 2, "the low room: the player stands at its start");
            Walks();
            Ok(Pc().Area!.IsInterior && Pc().Area!.IsUnderground, "it is indoors and underground, so it has a ceiling");
            Desk("NPC_L_DESK", "回庭院");
            Sim(3);
            Ok(Pc().Area?.ResRef == "ac_hall", "the low room's desk leads back to the hall");
        }

        Portal("地形场", "ac_terr");
        {
            Go("WP_E_START", 15);
            Ok(Pc().Area?.ResRef == "ac_terr" && Away("WP_E_START") < 2, "the terrain ground: the player stands at its start");
            Walks(id => id is "E1" or "E2"); // the far ones are extreme cold, heat and dust: they put the walker down
            int Mark(string tag, string local) => server.World.ByTag(tag).OfType<Trigger>().Select(t => t.Locals.Ints.GetValueOrDefault(local)).FirstOrDefault();
            Ok(Mark("TR_E_D1", "OW_DIFFICULT") == 1 && Mark("TR_E_D2", "OW_DIFFICULT") == 2 && Mark("TR_E_PATH", "OW_DIFFICULT") == -1, "difficult land, very difficult land and a path through it");
            Ok(Mark("TR_E_C1", "OW_COLD") == 1 && Mark("TR_E_C2", "OW_COLD") == 2 && Mark("TR_E_C3", "OW_COLD") == 3 && Mark("TR_E_CS", "OW_COLD") == -1, "cold of three degrees and a shelter");
            Ok(Mark("TR_E_H1", "OW_HEAT") == 1 && Mark("TR_E_H2", "OW_HEAT") == 2 && Mark("TR_E_H3", "OW_HEAT") == 3 && Mark("TR_E_HS", "OW_HEAT") == -1, "heat of three degrees and a shelter");
            Ok(Mark("TR_E_DU", "OW_DUST") == 1 && Mark("TR_E_DS", "OW_DUST") == -1, "a dust storm and a shelter");
            // Cold and heat may leave the walker unable to act; this check is of the desk, so it is put back at the start.
            Whole();
            Nss("SetCommandable(TRUE, OBJECT_SELF); AssignCommand(OBJECT_SELF, ClearAllActions(TRUE)); AssignCommand(OBJECT_SELF, JumpToObject(GetObjectByTag(\"WP_E_START\")));");
            Sim(2);
            Desk("NPC_E_DESK", "回庭院");
            Sim(3);
            Ok(Pc().Area?.ResRef == "ac_hall", "the terrain ground's desk leads back to the hall");
        }

        // The planar portal: three planes, each with its own area and desk.
        foreach (var (word, plane, resref, desk) in new[] { ("火位面", "fire", "ac_pl_fire", "NPC_PF_DESK"), ("水位面", "water", "ac_pl_water", "NPC_PW_DESK"), ("以太位面", "ethereal", "ac_pl_ethereal", "NPC_PE_DESK") })
        {
            Use("NPC_H_PORTAL");
            Sim(40);
            Choose("NPC_H_PORTAL", "位面。"); Choose("NPC_H_PORTAL", word);
            Sim(3);
            Ok(Pc().Area?.ResRef == resref, $"the planar portal goes to {plane} ({Pc().Area?.ResRef})");
            Ok(log.Any(l => l.Contains("plane " + plane + " travel 1")), $"{plane}: the travel call says yes");
            Desk(desk, "位面特性");
            Sim(1);
            Ok(log.Any(l => l.Contains("plane info " + plane)), $"{plane}: the desk names the plane of this area");
            if (plane == "ethereal") { Desk(desk, "创世术试验材料"); Ok(Pc().Experience >= 200000, "the ether desk gives enough experience for the spell"); Ok(log.Any(l => l.Contains("genesis spell row 20218 ") && !l.Contains("row 20218 none")), "the genesis spell is in the spell table"); }
            Desk(desk, "回庭院");
            Sim(3);
            Ok(Pc().Area?.ResRef == "ac_hall", $"{plane}: the desk leads back to the hall");
        }

        // The psionics ground: targets, the manual tests' points and the desk's power point calls.
        Go("WP_H_START", 60);
        Portal("灵能场", "ac_psi");
        Targets("ac_psi");
        Walks();
        Go("WP_PS_START", 60);
        Desk("NPC_PS_DESK", "看我的灵能点");
        Ok(log.Any(l => l.Contains("psi points 0/0 level 0")), "the psionics desk tells the points of a character who does not manifest");
        Desk("NPC_PS_DESK", "临时灵能点");
        Ok(log.Any(l => l.Contains(classic ? "psi temp 0" : "psi temp 20")), "temporary power points (tabletop rules only keep their own count)");
        Desk("NPC_PS_DESK", "用掉 5 点");
        Ok(log.Any(l => l.Contains(classic ? "psi spend " : "psi spend 1 temp 15")), "five points are spent, the temporary ones first");
        Desk("NPC_PS_DESK", "取得灵能专注");
        Ok(log.Any(l => l.Contains("psi focus 1")), "psionic focus is gained");
        Desk("NPC_PS_DESK", "消耗灵能专注");
        Ok(log.Any(l => l.Contains("psi focus 0")), "and expended");
        // M2 batch 2 (12-06): the desk of the newer psionic items, pages only.
        foreach (var (word, must) in new[] { ("学异能", "PRC8"), ("心力回馈", "属性"), ("主要与次要灵域", "8、15 级"), ("灵能抗力", "法术抗力") })
        {
            Desk("NPC_PS_NEW", word);
            Ok(lastPage.Contains(must), $"the new psionics desk: {word}");
        }
        Desk("NPC_PS_DESK", "回庭院");
        Sim(3);
        Ok(Pc().Area?.ResRef == "ac_hall", "the psionics desk leads back to the hall");

        // Every plane has a door home, set by locals alone: clicked, it takes the player to the hall.
        foreach (var code in new[] { "PF", "PW", "PE", "PB", "PL", "PP", "PH", "PO" })
        {
            Nss($"AssignCommand(OBJECT_SELF, JumpToObject(GetWaypointByTag(\"WP_{code}_START\")));");
            Sim(3);
            var from = Pc().Area?.ResRef;
            UseHere(code + "_BACK");
            Sim(3);
            Ok(from?.StartsWith("ac_pl_") == true && Pc().Area?.ResRef == "ac_hall" && Away("WP_H_START") < 3, $"the door home in {from} leads back to the hall ({Pc().Area?.ResRef}, {Away("WP_H_START"):0.0} m away)");
        }

        // The planar gate: doors, a merchant and a key by locals alone, and five more planes with their traits.
        Use("NPC_H_PORTAL");
        Sim(40);
        Choose("NPC_H_PORTAL", "位面。"); Choose("NPC_H_PORTAL", "位面门廊");
        Sim(3);
        Ok(Pc().Area?.ResRef == "ac_pl_gate", $"the planar portal's gate page leads to the gate ({Pc().Area?.ResRef})");
        {
            var store = server.World.ByTag("ST_PG").OfType<Store>().FirstOrDefault();
            Ok(store != null && store.Locals.Strings.GetValueOrDefault("OW_PLANE_STOCK") == "zh_g8_forkb", "the gate's merchant carries its stock list");
            UseHere("PG_STORE");
            Sim(2);
            Ok(store != null && store.Locals.Ints.GetValueOrDefault("OW_PLANE_STOCKED") != 0, "the merchant is stocked once the door is used");
            server.World.Inventory.CloseStore(Pc());
            Sim(1);
            UseHere("PG_KEYED");
            Sim(12);
            Ok(Pc().Area?.ResRef == "ac_pl_gate", "the keyed door stays shut without its key");
            Desk("NPC_PG_DESK", "门钥");
            Ok(log.Any(l => l.Contains("portal key yes")), "the desk hands out the key");
            // Step back from the desk: setting off from right against its keeper, the walk can catch on them.
            Nss("AssignCommand(OBJECT_SELF, JumpToObject(GetWaypointByTag(\"WP_PG_START\")));");
            Sim(3);
            UseHere("PG_KEYED");
            Sim(12);
            Ok(Pc().Area?.ResRef == "ac_pl_pande", $"and the keyed door opens with it ({Pc().Area?.ResRef}); pc {Pc().Position} away {Away("PG_KEYED"):0.0} key {Pc().Inventory.Count(o => o.Tag == "AC_PORTAL_KEY")} items {string.Join(",", Pc().Inventory.Select(o => o.Tag))} anchored {Pc().Locals.Ints.Where(k => k.Key.StartsWith("OW_PLANE")).Select(k => k.Key + "=" + k.Value).FirstOrDefault()} dead {Pc().IsDead}, talking {dialogs.LastOrDefault() is { Ended: false }} after click {dialogs.Count}" + Held());
            Desk("NPC_PP_DESK", "回庭院");
            Sim(3);
            Use("NPC_H_PORTAL");
            Sim(40);
            Choose("NPC_H_PORTAL", "位面。"); Choose("NPC_H_PORTAL", "位面门廊");
            Sim(3);
            UseHere("PG_FIRE");
            Sim(12);
            Ok(Pc().Area?.ResRef == "ac_pl_fire", $"the open door goes to fire ({Pc().Area?.ResRef})");
            Desk("NPC_PF_DESK", "回庭院");
            Sim(3);
            Use("NPC_H_PORTAL");
            Sim(40);
            Choose("NPC_H_PORTAL", "位面。"); Choose("NPC_H_PORTAL", "位面门廊");
            Sim(3);
        }
        foreach (var (word, plane, resref, desk) in new[] { ("巴托", "baator", "ac_pl_baator", "NPC_PB_DESK"), ("边狱", "limbo", "ac_pl_limbo", "NPC_PL_DESK"), ("喧闹界", "pandemonium", "ac_pl_pande", "NPC_PP_DESK"), ("哈迪斯", "hades", "ac_pl_hades", "NPC_PH_DESK"), ("外域", "outlands", "ac_pl_outl", "NPC_PO_DESK") })
        {
            Desk("NPC_PG_DESK", word);
            Sim(3);
            Ok(Pc().Area?.ResRef == resref, $"the gate's desk sends to {plane} ({Pc().Area?.ResRef})");
            Ok(log.Any(l => l.Contains("plane " + plane + " travel 1")), $"{plane}: the travel call says yes");
            Desk(desk, "位面特性");
            Sim(1);
            Ok(log.Any(l => l.Contains("plane info " + plane)), $"{plane}: the desk names the plane of this area");
            if (!classic && plane == "baator") Ok(log.Any(l => l.Contains("layer cania")), "baator: the layer shows its name: " + log.LastOrDefault(l => l.Contains("plane info baator")));
            if (!classic && plane == "limbo") Ok(log.Any(l => l.Contains("plane info limbo element 6")), "limbo: elements are scattered");
            if (plane == "outlands") Ok(log.Any(l => l.Contains("spire 450")), "the Outlands area says how far the Spire is");
            if (plane == "limbo") Ok(server.World.ByTag("TR_PL_STABLE").Any(), "limbo has its calm spot");
            Desk(desk, "回庭院");
            Sim(3);
            Ok(Pc().Area?.ResRef == "ac_hall", $"{plane}: the desk leads back to the hall");
            if (plane != "outlands")
            {
                Use("NPC_H_PORTAL");
                Sim(40);
                Choose("NPC_H_PORTAL", "位面。"); Choose("NPC_H_PORTAL", "位面门廊");
                Sim(3);
            }
        }
        // from the hall on to the gate through its own page

        // M2 (12-06): Sigil's door and eighteen more planes from the gate, each with a portal home set beside the player.
        void ToGate() { Use("NPC_H_PORTAL"); Sim(40); Choose("NPC_H_PORTAL", "位面。"); Choose("NPC_H_PORTAL", "位面门廊"); Sim(3); }
        void BackHome(string from)
        {
            var gate = Pc().Area?.Objects.OfType<Placeable>().FirstOrDefault(p => p.Tag == "AC_BACK");
            Ok(gate != null && gate.Name.Resolve(rm.Talk).Contains("回程"), $"{from}: a portal home stands by the player ({Pc().Area?.ResRef})");
            if (gate == null) { Nss("AssignCommand(OBJECT_SELF, JumpToObject(GetWaypointByTag(\"WP_H_START\")));"); Sim(3); return; }
            UseHere("AC_BACK");
            Sim(3);
            Ok(Pc().Area?.ResRef == "ac_hall", $"{from}: the portal home leads to the hall ({Pc().Area?.ResRef}; {Away("AC_BACK"):0.0} m from it, gate at {gate.Position}, pc at {Pc().Position}, usable {gate.Useable}; " + string.Join(" | ", log.TakeLast(6)) + ")");
            if (Pc().Area?.ResRef != "ac_hall") { Nss("AssignCommand(OBJECT_SELF, JumpToObject(GetWaypointByTag(\"WP_H_START\")));"); Sim(3); }
            Restore(Pc());
        }
        ToGate();
        UseHere("PG_SIGIL");
        Sim(6);
        Ok(Pc().Area?.Locals.Ints.GetValueOrDefault("OW_SIGIL") == 1, $"the Sigil door goes to Sigil ({Pc().Area?.ResRef}, made from owp_sigil)");
        BackHome("sigil");
        foreach (var (plane, word) in new[] { ("shadow", "幽影界"), ("astral", "星界"), ("air", "气元素"), ("earth", "土元素"), ("positive", "正能量"), ("negative", "负能量"), ("ysgard", "约瑟园"), ("abyss", "无底深渊"), ("carceri", "卡瑟利"), ("gehenna", "焦炎地狱"), ("acheron", "修罗场"), ("mechanus", "机械境"), ("arcadia", "世外桃源"), ("celestia", "天堂山"), ("bytopia", "双生天堂"), ("elysium", "极乐境"), ("beastlands", "万兽园"), ("arborea", "奔放之野") })
        {
            ToGate();
            Desk("NPC_PG_MORE", "去" + word);
            Sim(5);
            Ok(log.Any(l => l.Contains("academy|plane visit " + plane + " 1")) && ForkPlanes.Of(server.World, Pc()) == plane, $"{plane}: the desk sends there ({Pc().Area?.ResRef}, plane {ForkPlanes.Of(server.World, Pc())})");
            BackHome(plane);
        }

        // The new-systems ground: age, fatigue, status strip, ground patches, bounds, orders, domination, no air.
        Portal("新系统", "ac_sys");
        {
            bool L(string s) => log.Any(l => l.Contains("VISUAL|note|academy|" + s));
            string yes(int pnpResult, int classicResult) => (classic ? classicResult : pnpResult).ToString();
            Ok(Pc().Area?.ResRef == "ac_sys", "the new-systems ground is reached");
            Desk("NPC_Y_DESKA", "老二十岁");
            Ok(L("age years 18 to 38"), $"ageing by twenty years: the years go from 18 to 38 (category -1 means age rules are off here): " + string.Join(" / ", log.Where(l => l.Contains("academy|age")).Select(l => l[(l.IndexOf("academy|") + 8)..])));
            Desk("NPC_Y_DESKA", "年轻二十岁");
            Desk("NPC_Y_DESKA", "让我疲劳");
            Ok(L("fatigue " + yes(1, -1)), $"fatigue: tired: {yes(1, -1)}");
            Desk("NPC_Y_DESKA", "让我力竭");
            Ok(L("fatigue " + yes(2, -1)), $"fatigue: exhausted: {yes(2, -1)}");
            Desk("NPC_Y_DESKA", "消除疲劳");
            Ok(L("fatigue " + yes(0, -1)), $"fatigue: cured: {yes(0, -1)}");
            Desk("NPC_Y_DESKA", "状态栏试一行字");
            Ok(L("status 1"), "the status strip takes a line");
            Desk("NPC_Y_DESKA", "收回状态栏");
            Desk("NPC_Y_DESKA", "看我现在的数值");
            Ok(L("show fatigue " + yes(0, -1)) && deskWords.Count > 0, "the desk tells age, fatigue and campaign hours");
            Desk("NPC_Y_DESKB", "铺一块困难地块");
            Ok(log.Any(l => System.Text.RegularExpressions.Regex.IsMatch(l, classic ? @"academy\|patch -?\d+" : @"academy\|patch [1-9]")), "a difficult patch is laid");
            Desk("NPC_Y_DESKB", "铺一块极难地块");
            Desk("NPC_Y_DESKB", "铺一条小路");
            Desk("NPC_Y_DESKB", "清除所有地块");
            Ok(log.Any(l => System.Text.RegularExpressions.Regex.IsMatch(l, @"academy\|patch remove -?\d+")), "the patches are taken away");
            Desk("NPC_Y_DESKB", "收紧可走边界");
            Ok(L("bounds 1"), "the walkable edge is tightened");
            Desk("NPC_Y_DESKB", "放开可走边界");
            Desk("NPC_Y_DESKB", "给我阶级");
            Desk("NPC_Y_DESKB", "看骑士欠不欠我援助");
            Ok(L("order owes " + yes(1, 2)), $"orders: the knight owes aid: {yes(1, 2)}");
            Desk("NPC_Y_DESKB", "让领主支配我");
            Ok(L("dominate " + yes(1, 2)), $"domination: {yes(1, 2)}");
            Sim(25);
            Ok(L("dominate ended"), "and it ends again after its time");
            Desk("NPC_Y_DESKB", "去无空气室");
            Sim(3);
            Ok(Pc().Area?.ResRef == "ac_vac", "the room without air is reached");
            Desk("NPC_V_DESK", "出去");
            Sim(3);
            Ok(Pc().Area?.ResRef == "ac_sys", "the desk of the room without air leads out again");
            Desk("NPC_Y_DESKB", "去无空气室");
            Sim(3);
            Sim(10);
            Ok(Pc().Area!.Locals.Ints.GetValueOrDefault("OW_NO_AIR") != 0, "the room's area is marked as having no air");
            Sim(30);
            Ok(Pc().Locals.Ints.GetValueOrDefault("OW_AIR_COUNT") > 0 && Pc().CurrentHitPoints == CreatureRules.MaxHitPoints(server.World, Pc()), $"the breath is being held ({Pc().Locals.Ints.GetValueOrDefault("OW_AIR_COUNT")} rounds, no harm yet)");
            Desk("NPC_V_DESK", "出去");
            Sim(3);
            Ok(Pc().Area?.ResRef == "ac_sys", "and the desk leads out in time");

            // M2 (12-06): homes, the curio bazaar, songs and incarnum, each with its desk. Both rules.
            Desk("NPC_Y_HOME", "给我一件家具");
            var chair = Pc().Inventory.FirstOrDefault(o => o.Tag == "OW_FURN_AC_CHAIR");
            Ok(chair != null && chair.Locals.Strings.GetValueOrDefault("OW_FURN_PLACE") == "plc_chair" && chair.Name.Resolve(rm.Talk).Contains("椅子"), $"the home desk gives a chair to set down ({chair?.Name.Resolve(rm.Talk)})");
            Desk("NPC_Y_HOME", "给我一个家园");
            Sim(5);
            Ok(L("home claim 1 enter OW_HOME_") && Pc().Area?.Tag.StartsWith("OW_HOME_") == true, $"a home is claimed and entered ({Pc().Area?.ResRef} {Pc().Area?.Tag}): " + log.LastOrDefault(l => l.Contains("academy|home claim")));
            Nss("NWNXPushObject(OBJECT_SELF); NWNXPushObject(GetItemPossessedBy(OBJECT_SELF, \"OW_FURN_AC_CHAIR\")); NWNXCall(\"NWNX_OpenWinter\", \"GiveFurniture\"); SetLocalInt(OBJECT_SELF, \"AC_T\", NWNXPopInt());");
            Sim(1);
            Ok(Pc().Locals.Ints.GetValueOrDefault("AC_T") == 1 && Pc().Area!.Objects.OfType<Placeable>().Any(p => p.ResRef == "plc_chair"), $"the chair is set down in the home ({Pc().Locals.Ints.GetValueOrDefault("AC_T")})");
            Nss("NWNXPushObject(OBJECT_SELF); NWNXCall(\"NWNX_OpenWinter\", \"LeaveHome\"); SetLocalInt(OBJECT_SELF, \"AC_T\", NWNXPopInt());");
            Sim(5);
            Ok(Pc().Area?.ResRef == "ac_sys", $"leaving the home comes back to the ground ({Pc().Area?.ResRef})");
            Desk("NPC_Y_HOME", "我有没有家园");
            Ok(L("home has 1"), "and the home is still there to come back to");

            Desk("NPC_Y_BAZAAR", "5000");
            Ok(L("gold "), "the bazaar desk gives gold");
            Ok(server.World.Resources.TwoDA("fork_bazaar").RowCount > 100, $"the bazaar's table is there ({server.World.Resources.TwoDA("fork_bazaar").RowCount} rows)");

            Desk("NPC_Y_SONG", "请学院歌者");
            Ok(L("singer sings 1"), "the academy singer sings Inspire Courage: " + log.LastOrDefault(l => l.Contains("academy|singer")));
            Ok(One("TG_Y_SINGER").Master == Pc().Id, "and follows the player as a henchman");
            Desk("NPC_Y_SONG", "看我现在");
            Ok(L("song show level 0") && log.Any(l => l.Contains("academy|song show") && l.Contains("hears 1")), "a fighter has no song level, and hears the singer: " + log.LastOrDefault(l => l.Contains("academy|song show")));
            Desk("NPC_Y_SONG", "我自己唱");
            Ok(L("I sing -2"), "a fighter can't sing it himself (no song level): " + log.LastOrDefault(l => l.Contains("academy|I sing")));
            Desk("NPC_Y_SONG", "停下");
            Ok(L("songs stopped 1"), "the songs stop");
            Sim(2);
            Ok(One("TG_Y_SINGER").Master != Pc().Id, "and the singer is let go");

            Desk("NPC_Y_INC", "看这一局");
            bool incOn = ForkSystems.On(server.World, ForkSystems.Incarnum);
            Ok(L($"incarnum on {(incOn ? 1 : 0)} classic {(classic ? 1 : 0)} levels 0") && (!classic || !incOn), $"the incarnum desk tells the game's choice (new incarnum {incOn})");

            Desk("NPC_Y_DESKB", "回庭院");
            Sim(3);
            Ok(Pc().Area?.ResRef == "ac_hall", "the new-systems ground leads back to the hall");
        }

        // M2 batch 2 (12-06): the craft workshop. Both rules; the caster level, mithral and time are the tabletop rules' own.
        Portal("制作工坊", "ac_craft");
        {
            var sw = server.World;
            Go("WP_C_START", 15);
            Ok(server.World.ByTag("TG_C_GOLEM").OfType<Creature>().Any(g => sw.Factions.IsFriend(g, Pc())), "the workshop's stone golem stands as a friend");
            Desk("NPC_C_DESK", "全部制作专长");
            Ok(new[] { 944, 945, 946, 2920, 2925, 2926, 2927, 2928, 2929 }.All(f => Pc().Feats.Contains(f)) && log.Any(l => l.Contains("academy|craft feats 4")), "the craft desk gives the nine crafting feats");
            Ok(lastPage.Contains("施法者等级"), "and says the tabletop rules also want the character's own caster level");
            var flesh = ConstructMaking.Evaluate(sw, Pc(), ConstructMaking.Find("flesh")!);
            Ok(!flesh.Problems.Any(p => p.Contains("Craft Construct") || p.Contains("feat")) && flesh.Problems.Any(p => p.Contains("caster level")) == !classic,
                $"a flesh golem: {flesh.Gold} gold, {flesh.Xp} XP, {flesh.Days} days; {string.Join(" / ", flesh.Problems)}");
            Desk("NPC_C_DESK", "长剑");
            var sword = Pc().Inventory.LastOrDefault(i => i.ResRef == "nw_wswls001");
            Ok(sword != null && ItemEnchanting.KindOf(sw, sword) != null, $"a longsword to enchant ({(sword == null ? "none" : ItemEnchanting.KindOf(sw, sword)?.ToString())})");
            Desk("NPC_C_DESK", "链甲衫");
            var shirt = Pc().Inventory.LastOrDefault(i => i.ResRef == "nw_aarcl012");
            if (shirt == null) Ok(false, "the craft desk gives a chain shirt");
            else if (classic) Ok(ItemMithral.Reason(sw, shirt) == "Tabletop rules only", "classic rules: no mithral");
            else
            {
                int gold = Pc().Gold;
                bool made = ItemMithral.Make(sw, Pc(), shirt);
                Ok(made && ForkMithral.Is(sw, shirt) && Pc().Gold < gold, $"PnP: the chain shirt is remade of mithral for {gold - Pc().Gold} gold");
            }
            foreach (var (word, must) in new[] { ("法杖怎么做", "12"), ("构装怎么做", "护符"), ("权杖呢", "施法者等级 9 以上") })
            {
                Desk("NPC_C_DESK", word);
                Ok(lastPage.Contains(must), $"the craft desk: {word}");
            }
            Ok(RodMaking.All(sw).Count > 0, $"the rods page has rods to make: {RodMaking.All(sw).Count}");
            Pc().Gold = 2_000; sw.System<OpenWinter.Game.Inventory.EncumbranceSystem>().Update(Pc());   // the coins would weigh the player down under the tabletop rules
            Desk("NPC_C_DESK", "回庭院");
            Sim(3);
            Ok(Pc().Area?.ResRef == "ac_hall", "the workshop's desk leads back to the hall");
        }

        // M2 batch 3 (12-06): the race hall: the rites (tabletop rules) and class variants.
        Portal("种族厅", "ac_race");
        {
            var sw = server.World;
            Go("WP_RC_START", 15);
            Desk("NPC_RC_RITE", "龙鳞");
            bool scale = Pc().Inventory.Any(i => i.ResRef == ForkDragonRite.ScaleResRef);
            Ok(Pc().Feats.Contains(ForkDragonRite.EntryFeat) && scale, $"the rites desk gives the rite's feat and a dragon scale ({log.LastOrDefault(l => l.Contains("academy|rite scale"))})");
            var checks = ForkDragonRite.Checks(sw, Pc());
            string riteSaid = string.Join(" ", checks.Select(k => k.Code + (k.Ok ? "+" : "-")));
            if (classic) Ok(checks.Any(k => k.Code == "pnp" && !k.Ok), "classic rules: no rite of rebirth: " + riteSaid);
            else Ok(checks.Where(k => k.Code is "pnp" or "humanoid" or "int" or "scale" or "gold" or "once").All(k => k.Ok), "PnP: what the desk can give for the rite of rebirth is there: " + riteSaid);
            foreach (var (word, must) in new[] { ("龙裔重生仪式是什么", "48 个游戏小时"), ("狗头人龙行仪式", "DC 10"), ("密语侏儒", "还没进") })
            {
                Desk("NPC_RC_RITE", word);
                Ok(lastPage.Contains(must), $"the rites desk: {word}: [{lastPage}] trace {string.Join(",", dialogs.Select(d => d.Ended ? "E" : "S" + d.Replies.Count + ":" + d.Text[..Math.Min(8, d.Text.Length)]))}");
            }
            Desk("NPC_RC_VAR", "暴徒");
            string thug = log.LastOrDefault(l => l.Contains("academy|variant thug")) ?? "";
            Ok(classic ? thug.EndsWith("thug -7") : thug.Length > 0 && !thug.EndsWith("thug -7"), $"the variants desk tries the fighter's Thug: {thug[(thug.IndexOf("academy|") + 8)..]}");
            Ok(lastPage.Contains("结果代码") && !lastPage.Contains("CUSTOM"), "and shows the answer");
            Desk("NPC_RC_VAR", "看我选了");
            Ok(log.Any(l => l.Contains("academy|variants [")) && !lastPage.Contains("CUSTOM"), $"the variants desk tells the player's variants: {log.LastOrDefault(l => l.Contains("academy|variants ["))}");
            Desk("NPC_RC_VAR", "替换等级");
            Ok(lastPage.Contains("升级画面"), "the variants desk tells the replacement levels");
        // M2 batch 4 (12-07): the info desk in the race hall, pages only.
        foreach (var (word, must) in new[] { ("模版建角。", "先天模版"), ("语言系统。", "通用语"), ("冒险者手册。", "模板一览"), ("回合制与队友。", "操作队友"), ("兽化人变身。", "标准动作") })
        {
            Desk("NPC_RC_INFO", word);
            Ok(lastPage.Contains(must), $"the info desk: {word}");
        }
            Desk("NPC_RC_RITE", "回庭院");
            Sim(3);
            Ok(Pc().Area?.ResRef == "ac_hall", "the race hall's desk leads back to the hall");
        }

        // M2 (12-06): the graft workshop: the ten grafters of the shared hak (1204q) and the desk.
        Portal("移植工坊", "ac_graft");
        {
            var sw = server.World;
            Go("WP_G_START", 15);
            var grafters = sw.AllObjects.OfType<Creature>().Where(c => c.Area?.ResRef == "ac_graft" && c.Tag.StartsWith("ZH_GS_")).ToList();
            Ok(grafters.Count == 10 && grafters.All(g => g.Locals.Strings.GetValueOrDefault("OW_GRAFT_SHOP", "").Length > 0 && g.Conversation == "zh_gs_talk"),
                $"ten grafters stand in the workshop, each a shop with its talk: {string.Join(" ", grafters.Select(g => g.Tag))}");
            // What a grafter says: the conversation as a player clicks it, closed again.
            string Hear(string tag)
            {
                Whole();
                Nss($"AssignCommand(OBJECT_SELF, JumpToObject(GetObjectByTag(\"{tag}\")));");
                Sim(1);
                Use(tag);
                for (int i = 0; i < 300 && dialogs.Count == 0; i++) { Whole(); Sim(0.5f); }
                string heard = dialogs.LastOrDefault()?.Text ?? "";
                if (dialogs.LastOrDefault() is { Ended: false, Replies.Count: > 0 } open) Choose(tag, open.Replies[^1].Text);
                Sim(1);
                return heard;
            }
            string greet = Hear("ZH_GS_CONSTRUCT");
            Ok(greet.Contains("血肉"), $"the construct grafter greets the player: {greet}");
            Desk("NPC_G_DESK", "我自己来做");
            Ok(Pc().Feats.Contains(29141), $"the desk gives Graft Flesh (construct) ({log.LastOrDefault(l => l.Contains("academy|graft feat"))})");
            Ok(lastPage.Contains("8 小时"), "and tells how long the making takes");
            int arms = ForkGraft.Find(sw, "MIGHTY_ARMS");
            Ok(arms >= 0 && ForkGraft.Knows(sw, Pc(), ForkGraft.Kind(sw, arms)) == 1, $"with it the player knows the construct grafts (mighty arms row {arms})");
            Desk("NPC_G_DESK", "打开我的移植面板");
            Ok(log.Any(l => l.Contains("academy|graft panel 1")), "the desk opens the player's own graft panel");
            var builder = grafters.Single(g => g.Tag == "ZH_GS_CONSTRUCT");
            Nss("AssignCommand(OBJECT_SELF, JumpToObject(GetObjectByTag(\"ZH_GS_CONSTRUCT\")));");
            Sim(1);
            var offer = ForkGraftShop.Entry(sw, builder, arms);
            int price = ForkGraftShop.Price(sw, builder, arms), before = Pc().Gold;
            int hired = ForkGraftShop.Commission(sw, Pc(), builder, Pc(), arms);
            Ok(offer.Offered && hired == ForkGraft.Ok && before - Pc().Gold == price && price == 1000, $"the construct grafter takes 1,000 gold for mighty arms: offered {offer.Offered}, code {hired}, paid {before - Pc().Gold}");
            bool grown = ForkGraft.Skip(sw, builder);
            Ok(grown && ForkGraft.Has(Pc(), arms), $"after its hours the arms are in ({grown})");
            ForkGraft.Remove(sw, Pc(), arms);
            Desk("NPC_G_DESK", "改成善良");
            Ok(lastPage.Contains("善良") && !lastPage.Contains("CUSTOM"), $"the desk makes the player good ({log.LastOrDefault(l => l.Contains("academy|graft align"))})");
            string refused = Hear("ZH_GS_ILLITHID");
            // Its refusal has no replies, so it is spoken over its head as the original does, with no window to trade in.
            Ok(!refused.Contains("血肉") && !dialogs.Any(d => d.Replies.Any(r => r.Text.Contains("我想做移植"))), $"the illithid grafter offers a good player no trade: [{refused}]");
            string welcome = Hear("ZH_GS_CONSTRUCT");
            Ok(welcome.Contains("血肉"), "the construct grafter still talks to a good player");
            Desk("NPC_G_DESK", "改回中立");
            Ok(log.LastOrDefault(l => l.Contains("academy|graft align"))?.EndsWith("align 50") == true && lastPage.Contains("中立"), $"and back to neutral ({log.LastOrDefault(l => l.Contains("academy|graft align"))})");
            Ok(Hear("ZH_GS_ILLITHID").Contains("血肉"), "the illithid grafter talks to a neutral player");
            foreach (var (word, must) in new[] { ("移植是什么", "生命值"), ("找移植师", "一次付清"), ("邪恶的移植师", "灵吸怪") })
            {
                Desk("NPC_G_DESK", word);
                Ok(lastPage.Contains(must), $"the graft desk: {word}");
            }
            Pc().Gold = 2_000; sw.System<OpenWinter.Game.Inventory.EncumbranceSystem>().Update(Pc());
            Desk("NPC_G_DESK", "回庭院");
            Sim(3);
            Ok(Pc().Area?.ResRef == "ac_hall", "the graft workshop's desk leads back to the hall");
        }

        // M2 (12-06): the desks and helpers are people with a model, not signs.
        {
            var people = server.World.AllObjects.OfType<Creature>().Where(c => c.Tag.StartsWith("NPC_")).ToList();
            var signs = server.World.AllObjects.OfType<Placeable>().Where(p => p.Tag.StartsWith("NPC_")).Select(p => p.Tag).OrderBy(t => t).ToList();
            Ok(people.Count >= 46 && people.All(c => c.Locals.Strings.GetValueOrDefault("DIALOG", "").Length > 0) && string.Join(",", signs) == "",
                $"{people.Count} desks and helpers are people; left as things: {string.Join(",", signs)}");
        }

        Portal("专题厅", "ac_study");
        {
            Go("WP_R_START", 15);
            foreach (var (word, count) in new[] { ("兽人", 4), ("夺心魔", 2), ("邪恶", 2), ("不死", 4), ("龙", 1) })
            {
                Desk("NPC_R_DESK", word);
                Sim(1);
                var foes = server.World.ByTag("FO_R").OfType<Creature>().Where(c => !c.IsDead).ToList();
                Ok(foes.Count == count, $"the study: {word}: {foes.Count} of {count} come");
            }
            Ok(server.World.ByTag("TG_R_DISG1").Count > 0 && server.World.ByTag("TG_R_DISG2").Count > 0, "two friendly humanoids stand to be imitated");
            Ok(server.World.ByTag("PL_R_CHEST").OfType<Placeable>().Any(ch => ch.Locked && ch.OpenLockDC == 20), "the chest is locked, check 20");
            Ok(Enumerable.Range(1, 3).All(n => server.World.ByTag("TP_R_" + n).Count > 0), "three traps lie in the path");
            Desk("NPC_R_DESK", "陌生文字");
            Ok(log.Any(l => l.Contains("academy|docs given")), "a text in a strange tongue and a document are handed out");
            Desk("NPC_R_DESK", "清走对手");
            Ok(server.World.ByTag("FO_R").OfType<Creature>().Count(c => !c.IsDead) == 0, "the study's foes are sent away");
            Desk("NPC_R_DESK", "回庭院");
            Sim(3);
            Ok(Pc().Area?.ResRef == "ac_hall", "the study's desk leads back to the hall");
        }

        // 12-07 (asked by K): the nine legendary locations, a desk in each.
        Portal("传说地点", "ac_legend");
        foreach (var (tag, id) in new[] { ("NPC_LG_BUSSENGEIST", "bussengeist"), ("NPC_LG_CHAMPIONS", "champions_crown"), ("NPC_LG_COURT", "court_of_thieves"), ("NPC_LG_FROG", "frog_gods_fane"), ("NPC_LG_HEWARD", "heward_hall"), ("NPC_LG_HIGHEST", "highest_spire"), ("NPC_LG_IRON", "iron_wyrm"), ("NPC_LG_OLIDAMMARA", "olidammara_shell"), ("NPC_LG_OTYUGH", "otyugh_hole") })
        {
            Nss($"AssignCommand(OBJECT_SELF, JumpToObject(GetObjectByTag(\"{tag}\")));");
            Sim(2);
            var here = OpenWinter.Game.Rules.ForkLegendLoc.Here(server.World, Pc());
            Ok(here == id, $"legendary location {id}: standing by the desk is standing in it ({here})");
        }
        Desk("NPC_LG_FROG", "蛙神寺怎么试");
        Ok(lastPage.Contains("难度 15"), "the fane's desk tells how");
        Desk("NPC_LG_BUSSENGEIST", "诅咒");
        Ok(log.Any(l => l.Contains("academy|legend cursed")) && lastPage.Contains("冥想"), "a curse for the haunted valley");
        foreach (var (tag, word, id) in new[] { ("NPC_LG_CHAMPIONS", "爬上冠军台", "champions_crown"), ("NPC_LG_COURT", "小饰品", "court_of_thieves"), ("NPC_LG_HIGHEST", "爬尖塔", "highest_spire"), ("NPC_LG_IRON", "撬开宝库", "iron_wyrm") })
        {
            Desk(tag, word);
            Ok(lastPage.Length > 5 && !lastPage.Contains("CUSTOM"), $"{id}: the desk answers: {lastPage}");
        }
        Ok(Pc().Inventory.Any(i => i.Tag == "ow_thieftoken"), "the trinket of the court is carried");
        Desk("NPC_LG_OLIDAMMARA", "幸运");
        Ok(log.Any(l => l.Contains("academy|legend lucky 1")), "the lucky feat for the shell");
        Desk("NPC_LG_OLIDAMMARA", "触摸外壳");
        Ok(lastPage.Length > 5 && !lastPage.Contains("CUSTOM"), $"the shell answers: {lastPage}");
        Desk("NPC_LG_HEWARD", "表演");
        Ok(log.Any(l => l.Contains("academy|legend perform 10")), "ten ranks of Perform for the hall");
        {
            long before = server.World.Clock.TotalMs;
            Desk("NPC_LG_OTYUGH", "快转一周");
            Ok(server.World.Clock.TotalMs - before >= 168L * server.World.Clock.HourMs, "a week passes at the hole");
        }
        Desk("NPC_LG_FROG", "回庭院");
        Sim(3);
        Portal("施法场", "ac_spell");
        Targets("ac_spell");
        foreach (var (tag, type) in new[] { ("ACID", "DAMAGE_TYPE_ACID"), ("COLD", "DAMAGE_TYPE_COLD"), ("ELEC", "DAMAGE_TYPE_ELECTRICAL"), ("FIRE", "DAMAGE_TYPE_FIRE"), ("SONIC", "DAMAGE_TYPE_SONIC") })
        {
            int own = Hit("TG_S_" + tag, 30, type), other = Hit("TG_S_" + tag, 30, tag == "FIRE" ? "DAMAGE_TYPE_COLD" : "DAMAGE_TYPE_FIRE");
            Ok(own == 10 && other == 30, $"TG_S_{tag}: {own} of 30 of its own kind, {other} of another");
        }
        {
            int fire = Hit("TG_S_FIREIM", 30, "DAMAGE_TYPE_FIRE"), cold = Hit("TG_S_FIREIM", 30, "DAMAGE_TYPE_COLD");
            Ok(fire == 0 && cold == 30, $"TG_S_FIREIM: fire {fire}, cold {cold}");
            Nss("SetLocalInt(OBJECT_SELF, \"AC_T\", GetSpellResistance(GetObjectByTag(\"TG_S_SR\")));");
            Ok(Pc().Locals.Ints.GetValueOrDefault("AC_T") == 25, $"TG_S_SR: spell resistance {Pc().Locals.Ints.GetValueOrDefault("AC_T")}");
            Ok(Race("TG_S_UNDEAD") == 24, "the undead target is undead");
            // M2 batch 2 (12-06): the components desk hands out a pouch and a holy symbol; with them the fireball (unpriced
            // material components) is cast under PnP as a player casts it, nobody let off.
            string before = ForkPreCast.Check(server.World, Pc(), 58, -1, 3, 0, GameObject.InvalidId) ?? "none";
            Desk("NPC_S_COMP", "材料包");
            Ok(Pc().Inventory.Any(o => o.Tag == ForkPreCast.PouchTag) && Pc().Inventory.Any(o => o.Tag == ForkPreCast.HolySymbolTag) && log.Any(l => l.Contains("academy|components given 1")), "the components desk gives a spell component pouch and a holy symbol");
            string after = ForkPreCast.Check(server.World, Pc(), 58, -1, 3, 0, GameObject.InvalidId) ?? "none";
            Ok(after == "none" && before == (classic ? "none" : "pouch"), $"the fireball's pre-cast answer: {before} without the pouch, {after} with it");
            Desk("NPC_S_COMP", "领域位");
            Ok(lastPage.Contains("领域位") && lastPage.Contains("金边"), "the components desk tells the domain slot");
            {
                // The gold-edged domain slot: a cleric of level 5 (made for this check, then taken away) keeps the last slot of level 1 for domain spells.
                var sw = server.World;
                var cl = new Creature { Tag = "AC_CLERIC", Name = new OpenWinter.Aurora.Formats.LocString("cl") };
                sw.AddToArea(cl, Pc().Area!, new Vector3(4, 4, 0), 0);
                CreatureRules.EnsureInit(sw, cl);
                cl.Abilities[4] = 18;
                int dom = -1;
                for (int dd = 0; dd < 40 && dom < 0; dd++) if (OpenWinter.Game.Spells.ForkDomainSpells.Spell(sw, dd, 1) >= 0) dom = dd;
                cl.Classes.Add(new CreatureClass { Class = 2, Level = 5, Domain1 = dom, Domain2 = dom });
                CreatureRules.EnsureInit(sw, cl);
                var held = SpellbookRequests.ReservedSlots(sw, cl, 0, 1);
                int slots = CreatureRules.SpellSlots(sw, cl, 2, 1);
                bool on = sw.Pnp(PnpRule.DomainSlot);
                Ok(dom >= 0 && (on ? held.SequenceEqual(new[] { slots - 1 }) : held.Count == 0) && (!classic || !on), $"the domain slot (rule {(on ? "on" : "off")}): a cleric 5 with {slots} first-level slots keeps [{string.Join(",", held)}] for domain {dom}");
                sw.Destroy(cl);
            }
            Desk("NPC_S_DESK", "不用了");
            Go("WP_B6", 10);
            var near = Enumerable.Range(1, 9).Select(i => "TG_S_C" + i).ToList();
            var was = near.Concat(["TG_S_W1", "TG_S_W2", "TG_S_FRIEND1"]).ToDictionary(t => t, t => One(t).CurrentHitPoints);
            // Since G10 (12-04) a player pays the spell's components under PnP: the pouch from the components desk above covers the fireball.
            Nss("AssignCommand(OBJECT_SELF, ActionCastSpellAtLocation(SPELL_FIREBALL, GetLocation(GetObjectByTag(\"TG_S_C5\")), METAMAGIC_ANY, TRUE));");
            Sim(8);
            Ok(near.All(t => One(t).CurrentHitPoints < was[t]), "a fireball takes in all nine: " + string.Join(" ", near.Select(t => was[t] - One(t).CurrentHitPoints)) + $" (the friend: {was["TG_S_FRIEND1"] - One("TG_S_FRIEND1").CurrentHitPoints})");
            Ok(new[] { "TG_S_W1", "TG_S_W2" }.All(t => One(t).CurrentHitPoints == was[t]), "and neither of the two outside");
            Ok(near.All(AtPlace), "and nobody moves");
        }
        Walks();
        {
            var again = SaveGameService.Save(server.World, "Academy2");
            SaveGameRequests.LoadInto(server, again.Folder);
            server.World.Scripts!.Log = log.Add;
            Sim(2);
            int fire = Hit("TG_S_FIRE", 30, "DAMAGE_TYPE_FIRE");
            Ok(Pc().Area?.ResRef == "ac_spell" && fire == 10, $"loaded in {Pc().Area?.ResRef}, the target still resists ({fire} of 30)");
            Ok(server.World.ByTag("TG_S_C1").Count() == 1, "and stands there once");
            Go("WP_S_START", 40);
            Desk("NPC_S_DESK", "恢复全部靶子");
            Sim(2);
            Ok(One("TG_S_C5").CurrentHitPoints == 1000 && One("TG_S_FIRE").CurrentHitPoints == 1000, "all targets are whole again");
            fire = Hit("TG_S_FIRE", 30, "DAMAGE_TYPE_FIRE");
            Ok(fire == 10, $"and resist again ({fire} of 30)");
            var weak = One("TG_S_WEAK1");
            Hit("TG_S_WEAK1", 50, "DAMAGE_TYPE_FIRE");
            Ok(weak.IsDead, "a weak target dies");
            Sim(9);
            var back = server.World.ByTag("TG_S_WEAK1").OfType<Creature>().ToList();
            Ok(back.Count == 1 && !back[0].IsDead && back[0].CurrentHitPoints == 5, $"and comes back ({back.Count}, {back.FirstOrDefault()?.CurrentHitPoints} hit points)");
        }
        Desk("NPC_S_DESK", "回庭院");
        Sim(3);
        Ok(Pc().Area?.ResRef == "ac_hall", "the desk leads back to the hall");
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
