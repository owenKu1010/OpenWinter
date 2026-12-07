using System.Diagnostics;
using Godot;
using OpenWinter.Client.UI;
using OpenWinter.Net;

namespace OpenWinter.Client;

public partial class Main
{
    /// <summary>The first node under <paramref name="n"/> (itself included) that <paramref name="what"/> picks.</summary>
    static Node? FindNode(Node n, Func<Node, bool> what) => what(n) ? n : n.GetChildren().Select(c => FindNode(c, what)).FirstOrDefault(x => x != null);
    static List<Node> FindNodes(Node n, Func<Node, bool> what) => [.. (what(n) ? [n] : Array.Empty<Node>()), .. n.GetChildren().SelectMany(c => FindNodes(c, what))];

    /// <summary>
    /// --capture-verify dir [--verify-race N] [--verify-class N] [--verify-xp N]: makes a character of that race (default
    /// human) and class (default fighter) with the recommended choices on the local game, a shot at each step, enters
    /// the module, opens the sheet, and with --verify-xp takes one level in the same class. Unlike --capture-chargen it
    /// waits for the creation data (a module with hundreds of classes needs more than a fixed pause), and a fault ends
    /// the run with exit code 1 instead of leaving the client open.
    /// </summary>
    async void CaptureVerify(string dir, CharacterSelectPanel select, UI.CharGen.CharGenWindow gen, UI.CharGen.LevelUpWindow lvl)
    {
        try { GetTree().Quit(await RunVerify(dir, select, gen, lvl)); }
        catch (Exception e)
        {
            GD.PrintErr($"[verify] FAILED {e}");
            await Shot(dir, "zz_failed");
            GetTree().Quit(1);
        }
    }

    async Task<int> RunVerify(string dir, CharacterSelectPanel select, UI.CharGen.CharGenWindow gen, UI.CharGen.LevelUpWindow lvl)
    {
        System.IO.Directory.CreateDirectory(dir);
        // A background window has no focus, and a single-player world would stop and answer nothing.
        Settings.Current.Gameplay.PauseOnFocusLoss = false;
        int Arg(string name, int fallback) => int.TryParse(_args.GetValueOrDefault(name), out var v) ? v : fallback;
        int race = Arg("verify-race", 6), cls = Arg("verify-class", 4), xp = Arg("verify-xp", 0);
        // --verify-variants <folder>: that folder's fork_variant.2da and fork_vslot.2da stand in for the game's, in memory only
        // (request 417: G11's merged tables with the Restore column, before they are built into the hak).
        if (_args.TryGetValue("verify-variants", out var variantDir) && _server?.World is { } vw)
        {
            var src = new OpenWinter.Game.Persistence.MemorySource("verify-variants");
            foreach (var t in new[] { "fork_variant", "fork_vslot" })
                if (System.IO.File.Exists(System.IO.Path.Combine(variantDir, t + ".2da")))
                    src.Set(OpenWinter.Aurora.Resources.ResKey.Of(t, OpenWinter.Aurora.Resources.ResType.TwoDA), System.IO.File.ReadAllBytes(System.IO.Path.Combine(variantDir, t + ".2da")));
            vw.Resources.AddFirst(src); vw.Resources.ClearCaches();
            GD.Print($"[verify] variants: tables from {variantDir}");
        }
        async Task<bool> Until(Func<bool> ready, double seconds, string what)
        {
            var sw = Stopwatch.StartNew();
            while (!ready() && sw.Elapsed.TotalSeconds < seconds) await Wait(0.1);
            GD.Print($"[verify] {what}: {(ready() ? "ok" : "TIMEOUT")} after {sw.Elapsed.TotalSeconds:0.0} s");
            return ready();
        }
        await Wait(2.5);
        await Shot(dir, "00_select");
        if (_args.GetValueOrDefault("verify-rules") is { } rules)
        {
            // The notice that offers the choice: close it with its OK button, then pick the rules the way the drop-down would.
            var ok = GetTree().Root.FindChildren("*", "Button", true, false).OfType<Button>().FirstOrDefault(b => b.IsVisibleInTree() && b.Text is "确定" or "OK");
            if (ok != null) { ok.EmitSignal(BaseButton.SignalName.Pressed); await Wait(0.8); }
            else GD.PrintErr("[verify] no rules notice to close");
            await Shot(dir, "00b_after_notice");
            if (select.Rules == null) { GD.PrintErr("[verify] the select screen has no rules chooser"); return 7; }
            // Through the drop-down itself, so what the player sees is what is tested.
            var drop = select.FindChildren("*", "OptionButton", true, false).OfType<OptionButton>().FirstOrDefault(o => o.ItemCount == 2);
            if (drop != null && !drop.Disabled) { drop.Select(rules == "classic" ? 1 : 0); drop.EmitSignal(OptionButton.SignalName.ItemSelected, rules == "classic" ? 1L : 0L); }
            else { GD.PrintErr("[verify] no usable rules drop-down, choosing directly"); select.Rules.Choose(rules == "classic"); }
            await Wait(0.5);
            GD.Print($"[verify] drop-down shows: {drop?.GetItemText(drop.Selected)}");
            GD.Print($"[verify] rules chosen {rules}: server says classic={select.Rules.Classic()}");
            select.Reopen();
            await Wait(1);
            await Shot(dir, "00c_rules_" + rules);
        }
        select.Visible = false;
        gen.Open();
        if (!await Until(() => gen.Model != null, 90, "creation data")) { await Shot(dir, "01_nodata"); return 2; }
        await Wait(1);
        var m = gen.Model!;
        WriteLists(dir, m);
        if (_args.ContainsKey("verify-list")) return 0;
        int[] Ids(string name) => _args.GetValueOrDefault(name, "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToArray();
        if (Ids("verify-races") is { Length: > 0 } races)
        {
            gen.SetGender(0);
            gen.GoTo(UI.CharGen.CharGenWindow.Step.Race);
            foreach (int id in races)
            {
                if (!m.Races.TryGetValue(id, out var entry)) { GD.PrintErr($"[verify] no race {id}"); continue; }
                gen.SetRace(id);
                await Wait(1.5);
                await Shot(dir, $"race_{id:000}");
            }
        }
        if (Ids("verify-classes") is { Length: > 0 } classes)
        {
            gen.SetRace(6);
            gen.GoTo(UI.CharGen.CharGenWindow.Step.Class);
            foreach (int id in classes)
            {
                if (!m.Classes.TryGetValue(id, out var entry)) { GD.PrintErr($"[verify] no class {id}"); continue; }
                gen.SetClass(id);
                await Wait(1.2);
                await Shot(dir, $"class_{id:000}");
            }
        }
        if (_args.ContainsKey("verify-races") || _args.ContainsKey("verify-classes")) return 0;
        int resultLevel = 0; // the level the server reports after the last level-up request
        _session.NotifyReceived += n =>
        {
            if (n.Kind == "levelup-result")
            {
                try { resultLevel = System.Text.Json.JsonDocument.Parse(n.Json).RootElement.GetProperty("level").GetInt32(); } catch { resultLevel = -1; }
            }
            if (n.Kind is "levelup-result" or "chargen-result" || n.Kind is "levelup-plan" or "chargen-plan" && n.Json.Contains("\"message\""))
                GD.Print($"[verify] {n.Kind} {n.Json[..Math.Min(n.Json.Length, 700)]}");
        };
        if (!m.Races.ContainsKey(race) || !m.Classes.ContainsKey(cls)) { GD.PrintErr($"[verify] race {race} or class {cls} is not offered ({m.Races.Count} races, {m.Classes.Count} classes)"); return 3; }
        GD.Print($"[verify] {m.Races.Count} races, {m.Classes.Count} classes; race {race}, class {cls}");
        gen.SetGender(Arg("verify-gender", 0));
        gen.GoTo(UI.CharGen.CharGenWindow.Step.Race);
        gen.SetRace(race);
        await Wait(0.8);
        await Shot(dir, "01_race");
        if (_args.ContainsKey("verify-template"))
        {
            await Wait(1.0);
            gen.GoTo(UI.CharGen.CharGenWindow.Step.Template);
            await Wait(0.8);
            await Shot(dir, "01a_template");
            GD.Print($"[verify] chargen size {gen.Size} min {gen.GetCombinedMinimumSize()} viewport {gen.GetViewport().GetVisibleRect().Size} scale {GetTree().Root.ContentScaleFactor} window {GetTree().Root.Size}");
            var pickArg = _args["verify-template"];
            if (pickArg != "none") gen.ToggleTemplate(pickArg.StartsWith("pick:") ? pickArg[5..] : "HalfFiend");
            await Wait(0.6);
            await Shot(dir, "01b_template_picked");
        }
        gen.GoTo(UI.CharGen.CharGenWindow.Step.Portrait);
        await Until(() => gen.Portraits.Count > 0, 10, "portraits");
        if (gen.Portraits.Count > 0) gen.SetPortrait(gen.Portraits[0].Id);
        await Wait(0.6);
        await Shot(dir, "02_portrait");
        gen.GoTo(UI.CharGen.CharGenWindow.Step.Class);
        if (_args.ContainsKey("verify-classtabs")) await VerifyClassTabs(dir, gen);
        gen.SetClass(cls);
        await Wait(1);
        await Shot(dir, "03_class");
        gen.GoTo(UI.CharGen.CharGenWindow.Step.Alignment); // SetClass has picked a legal one
        await Wait(0.6);
        await Shot(dir, "04_alignment");
        gen.GoTo(UI.CharGen.CharGenWindow.Step.Abilities);
        gen.RecommendAbilities();
        if (_args.TryGetValue("verify-abil", out var abil)) gen.SetAbilities(abil.Split(',').Select(int.Parse).ToArray());
        await Wait(1);
        await Shot(dir, "05_abilities");
        gen.GoTo(UI.CharGen.CharGenWindow.Step.Package);
        gen.Recommend("all");
        await Wait(2);
        await Shot(dir, "06_package");
        int i = 7;
        foreach (var step in new[] { UI.CharGen.CharGenWindow.Step.Options, UI.CharGen.CharGenWindow.Step.Skills, UI.CharGen.CharGenWindow.Step.Feats, UI.CharGen.CharGenWindow.Step.Spells, UI.CharGen.CharGenWindow.Step.Appearance })
        {
            gen.GoTo(step);
            await Wait(1.2);
            await Shot(dir, $"{i++:00}_{step.ToString().ToLowerInvariant()}");
            if (step == UI.CharGen.CharGenWindow.Step.Options && _args.ContainsKey("verify-variants")) await VerifyVariantCards(dir, gen);
            if (step == UI.CharGen.CharGenWindow.Step.Skills && _args.ContainsKey("verify-langs")) await VerifyLanguages(dir, gen);
        }
        gen.GoTo(UI.CharGen.CharGenWindow.Step.Details);
        gen.SetName("Verify", $"R{race}C{cls}");
        await Wait(0.5);
        gen.GoTo(UI.CharGen.CharGenWindow.Step.Finish);
        await Wait(1.5);
        await Shot(dir, "12_finish");
        gen.Finish();
        bool entered = await Until(() => _session.Controlled != null, 90, "entered the module");
        await Wait(6);
        await Shot(dir, "13_entered");
        // Invocations and the like still owed at the first level: the level-up's step opens on entering (SpellRelearnWindow).
        if (GetTree().Root.FindChildren("*", "", true, false).OfType<UI.CharGen.SpellRelearnWindow>().FirstOrDefault() is { } relearn)
        {
            for (int t = 0; t < 24 && !relearn.Visible; t++) await Wait(0.25);
            if (relearn.Visible)
            {
                await Wait(2);
                await Shot(dir, "15_relearn");
                if (relearn.FindChildren("*", "", true, false).OfType<UI.CharGen.KnownRing>().FirstOrDefault(r => r.IsVisibleInTree()) is { } ring)
                    await HoverAt(ring.GetGlobalRect().GetCenter());
                await Wait(2);
                await Shot(dir, "15_relearn_hover");
                relearn.PressRecommend();
                await Wait(3);
                await Shot(dir, "15_relearn_picked");
                // "--verify-learn 18060": that one is learnt from the book later, so nothing is taken here.
                if (_args.TryGetValue("verify-learn", out var named) && named.Any(char.IsDigit)) relearn.Close();
                else relearn.PressLearn();
                await Wait(3);
                GD.Print($"[verify] relearn window closed after learning: {!relearn.Visible}");
            }
        }
        if (_args.ContainsKey("verify-clearwin")) { Nui.CloseAll(); await Wait(1.5); await Shot(dir, "13b_clear"); }
        if (!entered) return 4;
        GD.Print("[verify] script windows after entering: " + (Nui.Windows.Count == 0 ? "none" : string.Join(" | ", Nui.Windows.Values.Select(w => w.WindowId))));
        if (_args.TryGetValue("verify-vfx", out var vfxRows)) { await VerifyVfx(dir, vfxRows); return 0; }
        if (_args.TryGetValue("verify-cast", out var castRows)) { await VerifyVfx(dir, castRows, true); return 0; }
        if (_args.TryGetValue("verify-equip", out var equipList)) await VerifyEquip(dir, equipList);
        if (_args.ContainsKey("verify-walk") && !await VerifyWalk(dir)) return 8;
        if (_args.ContainsKey("verify-relief")) await VerifyRelief(dir);
        if (_args.ContainsKey("verify-hench") && !await VerifyHench(dir, lvl)) return 9;
        if (_args.ContainsKey("verify-step") && !await VerifyStep(dir)) return 10;
        if (_args.ContainsKey("verify-dragon") && !await VerifyDragon(dir)) return 11;
        if (_args.ContainsKey("verify-template"))
            _session.NotifyReceived += n => { if (n.Kind == "character-sheet" && n.Subject == _session.ControlledId) System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "sheet.json"), n.Json); };
        Character.Toggle();
        await Wait(1.5);
        await Shot(dir, "14_sheet");
        if (_args.ContainsKey("verify-template"))
        {
            Character.ShowTab(1);
            await Wait(1.0);
            await Shot(dir, "14b_sheet_feats");
            Character.ShowTab(2);
            await Wait(1.0);
            await Shot(dir, "14c_sheet_details");
            Character.ShowTab(0);
        }
        if (xp > 0)
        {
            _session.Send(new ChatSendMessage { Text = $"/xp {xp}" }.Write());
            await Wait(1.5);
            int levels = Arg("verify-levels", 1);
            int[] seq = _args.TryGetValue("verify-seq", out var seqText) ? seqText.Split(',').Select(int.Parse).ToArray() : null;
            if (seq != null) levels = seq.Length;
            for (int n = 1; n <= levels; n++)
            {
                lvl.Open();
                await Wait(n == 1 ? 6 : 2.5);
                lvl.SetClass(seq != null ? seq[n - 1] : cls);
                await Wait(1.5);
                if (n == 1 || seq != null) await Shot(dir, $"20_levelup_class_{n + 1}");
                lvl.Recommend("all");
                await Wait(2.5);
                if (n == levels && _args.TryGetValue("verify-advance", out var adv)) { lvl.Choice.CastAdvance = int.Parse(adv); await Wait(2); lvl.Recommend("spells"); await Wait(3); lvl.Recommend("feats"); await Wait(3); lvl.Recommend("spells"); await Wait(3); FillSpells(lvl, 263); await Wait(3); }
                if (_args.TryGetValue("verify-skill", out var skillText)) { PutSkills(lvl, skillText.Split(',')); await Wait(2); }
                if (n == levels && _args.ContainsKey("verify-steps"))
                    foreach (var st in Enum.GetValues<UI.CharGen.LevelUpWindow.Step>()) { lvl.GoTo(st); await Wait(1); await Shot(dir, $"24_step_{lvl.Current}"); }
                lvl.GoTo(UI.CharGen.LevelUpWindow.Step.Confirm);
                await Wait(1);
                await Shot(dir, $"21_level{n + 1}_confirm");
                if (n == levels) GD.Print("[verify] caster levels before: " + CasterLevels());
                resultLevel = 0;
                lvl.Apply();
                await Until(() => !lvl.Visible, 20, $"level {n + 1} window closed");
                await Until(() => resultLevel != 0, 5, "level-up result");
                // The window also closes when the server refuses (racial hit dice, too little experience): trust the reported level.
                bool leveled = resultLevel >= n + 1;
                GD.Print($"[verify] level {n + 1} taken: {(leveled ? "ok" : "REFUSED")} (server level {resultLevel})");
                if (!leveled) { await Shot(dir, $"22_level{n + 1}_refused"); return 5; }
                await Wait(1.5);
            }
            await Wait(2);
            await Shot(dir, "22_after_levelup");
            GD.Print("[verify] caster levels after: " + CasterLevels());
            if (_args.TryGetValue("verify-equip2", out var equipList2)) await VerifyEquip(dir, equipList2);
            if (!Character.Visible) Character.Toggle();
            Character.ShowTab(1);
            await Wait(1.5);
            await Shot(dir, "23_sheet_feats");
        }
        if (_args.ContainsKey("verify-save") && !await VerifySaveLoad(dir)) return 6;
        if (_args.ContainsKey("verify-feats") || _args.ContainsKey("verify-spells")) VerifyGrant(cls);
        if (_args.TryGetValue("verify-apply", out var tmplList)) { await VerifyTemplates(dir, tmplList); return 0; }
        if (_args.TryGetValue("verify-chat", out var chatList))
            foreach (var line in chatList.Split(';', StringSplitOptions.RemoveEmptyEntries)) { _session.Send(new ChatSendMessage { Text = line.Trim().Replace('~', ' ') }.Write()); GD.Print($"[verify] chat {line}"); await Wait(2.5); }
        if (_args.ContainsKey("verify-meta")) { await VerifyMetamagic(dir, cls); return 0; }
        if (_args.ContainsKey("verify-nui")) { await VerifyNui(dir); return 0; }
        Character.Close();
        Spellbook.Toggle();
        await Wait(1.5);
        await Shot(dir, "30_spellbook");
        if (_args.ContainsKey("verify-cast")) await VerifyCast(dir, cls);
        if (_args.ContainsKey("verify-known")) await VerifyKnown(dir, cls);
        if (_args.ContainsKey("verify-float")) await VerifyFloat(dir);
        if (_args.ContainsKey("verify-home")) await VerifyHome(dir);
        if (_args.ContainsKey("verify-fate")) await VerifyFate(dir);
        if (_args.ContainsKey("verify-rays")) await VerifyRays(dir);
        if (_args.ContainsKey("verify-speech")) await VerifySpeech(dir);
        if (_args.ContainsKey("verify-eyes")) await VerifyEyes(dir);
        if (_args.ContainsKey("verify-prcopt") || _args.ContainsKey("verify-handbook")) await VerifyHandbook(dir);
        if (_args.ContainsKey("verify-handbook")) await VerifyHandbookPages(dir);
        if (_args.ContainsKey("verify-templates")) await VerifyTemplatePages(dir);
        if (_args.ContainsKey("verify-cohorts")) await VerifyCohortPages(dir);
        if (_args.ContainsKey("verify-epic")) await VerifyEpicPages(dir);
        if (_args.ContainsKey("verify-shapes")) await VerifyShapePages(dir);
        if (_args.ContainsKey("verify-legacy")) await VerifyLegacyPages(dir);
        if (_args.ContainsKey("verify-switches")) await VerifySwitchPages(dir);
        if (_args.ContainsKey("verify-components")) await VerifyComponentCard(dir);
        if (_args.ContainsKey("verify-craft")) await VerifyCraft(dir);
        if (_args.ContainsKey("verify-look")) await VerifyLook(dir);
        if (_args.ContainsKey("verify-mount")) await VerifyMount(dir);
        if (_args.ContainsKey("verify-prompt")) await VerifyPrompt(dir);
        if (_args.ContainsKey("verify-psi-amount")) await VerifyPsiAmount(dir);
        if (_args.ContainsKey("verify-variant-pick")) await VerifyVariantPick(dir);
        if (_args.ContainsKey("verify-hench-window")) await VerifyHenchWindow(dir);
        if (_args.ContainsKey("verify-real-api")) await VerifyRealApi(dir);
        if (_args.ContainsKey("verify-cheat")) await VerifyCheat(dir);
        if (_args.ContainsKey("verify-cheat2")) await VerifyCheat2(dir);
        if (_args.ContainsKey("verify-marks")) await VerifyMarks(dir);
        if (_args.ContainsKey("verify-race-pick")) await VerifyRacePick(dir);
        if (_args.ContainsKey("verify-rod-stand")) await VerifyRodStand(dir);
        if (_args.ContainsKey("verify-obj-alpha")) await VerifyObjAlpha(dir);
        if (_args.ContainsKey("verify-extra-rings")) await VerifyExtraRings(dir);
        if (_args.ContainsKey("verify-natural")) await VerifyNatural(dir);
        if (_args.ContainsKey("verify-trapcraft")) await VerifyTrapCraft(dir);
        if (_args.ContainsKey("verify-mcraft")) await VerifyMundaneCraft(dir);
        if (_args.ContainsKey("verify-natpick")) await VerifyNatPick(dir);
        if (_args.ContainsKey("verify-417")) await VerifySpells417(dir);
        if (_args.ContainsKey("verify-zones")) await VerifyZones(dir);
        if (_args.ContainsKey("verify-bazaar")) await VerifyBazaar(dir);
        if (_args.ContainsKey("verify-dragonrite")) await VerifyDragonRite(dir);
        if (_args.ContainsKey("verify-runescar")) await VerifyRunescar(dir);
        if (_args.ContainsKey("verify-binder")) await VerifyBinder(dir);
        if (_args.ContainsKey("verify-incarnum")) await VerifyIncarnum(dir);
        if (_args.ContainsKey("verify-chatprompt")) await VerifyChatPrompt(dir);
        if (_args.ContainsKey("verify-native")) await VerifyNativeWindows(dir);
        if (_args.ContainsKey("verify-choice")) await VerifyChoice(dir);
        if (_args.ContainsKey("verify-thematic")) await VerifyThematic(dir);
        if (_args.ContainsKey("verify-mounts")) await VerifyMounts(dir);
        if (_args.ContainsKey("verify-epicdesign")) await VerifyEpicDesign(dir);
        if (_args.ContainsKey("verify-mounts-live")) await VerifyMountsLive(dir);
        if (_args.ContainsKey("verify-epic-live")) await VerifyEpicLive(dir);
        if (_args.ContainsKey("verify-epic-live2")) await VerifyEpicLive2(dir);
        if (_args.ContainsKey("verify-cohort-recruit")) await VerifyCohortRecruit(dir);
        if (_args.ContainsKey("verify-sheet35")) await VerifySheet35(dir);
        if (_args.ContainsKey("verify-sheet-live")) await VerifySheetLive(dir);
        if (_args.ContainsKey("verify-thematic-live")) await VerifyThematicLive(dir);
        GD.Print("[verify] done");
        return 0;
    }

    /// <summary>
    /// --verify-incarnum: the soulmeld window fed the sample state (IncarnumState.Sample; no server incarnum needed): as it
    /// opens, with a shaped soulmeld picked, filtered to one chakra, and as the day's shaping is spent (kept soulmelds).
    /// </summary>
    async Task VerifyIncarnum(string dir)
    {
        if (FindNode(GetTree().Root, n => n is UI.Hud) is UI.Hud popupsOf) HidePopups(popupsOf);
        foreach (var nui in Nui.Windows.Values) nui.Visible = false;
        if (Spellbook.Visible) Spellbook.Toggle();
        if (Character.Visible) Character.Toggle();
        if (FindNode(GetTree().Root, n => n is UI.IncarnumWindow) is not UI.IncarnumWindow w) { GD.Print("[verify] no incarnum window"); return; }
        w.ShowSample(OpenWinter.Client.UI.Nui.Model.IncarnumState.Sample);
        await Wait(0.8f);
        await Shot(dir, "47_incarnum_open");
        w.Select(1);
        await Wait(0.4f);
        await Shot(dir, "47_incarnum_selected");
        w.Select(-1);
        w.FilterTo("Brow");
        await Wait(0.4f);
        await Shot(dir, "47_incarnum_brow");
        w.ShowSample(OpenWinter.Client.UI.Nui.Model.IncarnumState.Sample.Replace("\"canShape\":true", "\"canShape\":false").Replace("\"rapidLeft\":0", "\"rapidLeft\":1"));
        w.FilterTo("Brow");
        await Wait(0.4f);
        await Shot(dir, "47_incarnum_kept");
        w.Visible = false;
    }

    /// <summary>
    /// --verify-cast: casts each spell the book lists for the class twice at the character itself, as a click in the book
    /// with the character as the target would (by PRC8's feat where the book says so); the log shows the requests and what
    /// the server and the spell scripts answered.
    /// </summary>
    /// <summary>
    /// --verify-known: the book on the class's page (an invoker's, truenamer's or shadowcaster's cards), scrolled down once;
    /// --verify-rite SCRIPT then runs a PRC8 script that opens one of their conversations (e.g. shd_smith_sdcrft) and shoots it.
    /// </summary>
    /// <summary>The pointer moved onto a point, as the player's mouse would (hover effects and descriptions).</summary>
    async Task HoverAt(Vector2 at)
    {
        GetViewport().WarpMouse(at);
        Input.ParseInputEvent(new InputEventMouseMotion { Position = at, GlobalPosition = at });
        await Wait(0.3);
        Input.ParseInputEvent(new InputEventMouseMotion { Position = at + Vector2.One, GlobalPosition = at + Vector2.One });
    }

    async Task VerifyKnown(string dir, int cls)
    {
        // --verify-use-feats a,b: those feats used on the character first (a dragon shaman's aura, a switch), so the page shows them lit.
        if (_args.TryGetValue("verify-use-feats", out var useFeats))
            foreach (var f in useFeats.Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                GD.Print($"[verify] use feat {f}");
                _session.Request("use-feat", new { feat = int.Parse(f), sub = 0, target = (long)_session.ControlledId });
                await Wait(7);
            }
        Spellbook.ShowClass(cls);
        await Wait(3);
        await Shot(dir, "40_known_book");
        if (Spellbook.FindChildren("*", "ScrollContainer", true, false).OfType<ScrollContainer>().FirstOrDefault(sc => sc.IsVisibleInTree()) is { } scroll)
        {
            scroll.ScrollVertical += 400;
            await Wait(1);
            await Shot(dir, "41_known_book_down");
        }
        // --verify-learn: the pointer on the first tile owed (its description on the right), then learns the first choice the book
        // still owes (prc-known learn) and shoots the page. "--verify-learn 18060,18058" learns those real spells instead, then
        // casts each newly known one on the character (an essence goes into its socket, a shape is used) and shoots the page.
        if (_args.TryGetValue("verify-learn", out var learnArg))
        {
            async Task<System.Text.Json.JsonElement?> Book()
            {
                string? got = null;
                void On(NotifyMessage n) { if (n.Kind == "spellbook") got = n.Json; }
                _session.NotifyReceived += On;
                _session.Request("spellbook", new { });
                for (int i = 0; i < 40 && got == null; i++) await Wait(0.25);
                _session.NotifyReceived -= On;
                if (got == null) return null;
                foreach (var c in System.Text.Json.JsonDocument.Parse(got).RootElement.GetProperty("classes").EnumerateArray())
                    if (c.GetProperty("class").GetInt32() == cls) return c.Clone();
                return null;
            }
            static HashSet<int> KnownOf(System.Text.Json.JsonElement? c) => c is { } k
                ? k.GetProperty("levels").EnumerateArray().SelectMany(l => l.GetProperty("spells").EnumerateArray()).Select(s => s.GetProperty("spell").GetInt32()).ToHashSet() : [];
            var before = await Book();
            if (Spellbook.FindChildren("*", "", true, false).OfType<SpellbookPanel.SpellTileControl>().FirstOrDefault(t => t.IsVisibleInTree()) is { } first)
            {
                if (Spellbook.FindChildren("*", "ScrollContainer", true, false).OfType<ScrollContainer>().FirstOrDefault(sc => sc.IsVisibleInTree()) is { } up) up.ScrollVertical = 0;
                await Wait(0.5);
                await HoverAt(first.GetGlobalRect().GetCenter());
                await Wait(1.5);
                await Shot(dir, "40_known_hover");
            }
            var reals = learnArg.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(x => int.TryParse(x, out int v) ? v : 0).Where(v => v > 0).ToList();
            if (reals.Count == 0)
            {
                int spell = before is { } b && b.TryGetProperty("knownLearn", out var l) && l.ValueKind == System.Text.Json.JsonValueKind.Object
                    ? l.GetProperty("choices")[0].GetProperty("spell").GetInt32() : 0;
                GD.Print($"[verify] learn: {spell}");
                if (spell > 0) _session.Request("prc-known", new { action = "learn", @class = cls, spell });
            }
            else foreach (int real in reals)
            {
                GD.Print($"[verify] learn real {real}");
                _session.Request("prc-known", new { action = "learn", @class = cls, real });
                await Wait(1);
            }
            await Wait(2);
            var after = await Book();
            var learnt = KnownOf(after).Except(KnownOf(before)).ToList();
            GD.Print($"[verify] learnt: {string.Join(",", learnt)}");
            if (reals.Count > 0)
                foreach (int spell in learnt)
                {
                    _session.Request("cast-spell", new { spell, @class = cls, meta = 255, spontaneous = false, target = (long)_session.ControlledId });
                    await Wait(7);
                }
            if (!Spellbook.Visible) Spellbook.Toggle();
            Spellbook.ShowClass(cls);
            await Wait(2);
            if (Spellbook.FindChildren("*", "ScrollContainer", true, false).OfType<ScrollContainer>().FirstOrDefault(sc => sc.IsVisibleInTree()) is { } top) top.ScrollVertical = 0;
            await Wait(1);
            await Shot(dir, "40_known_learnt");
        }
        if (Spellbook.Visible) Spellbook.Toggle();
        // --verify-prcwin a,b,...: each PRC8 window script run (/script) and shot as 45_<script>.png; ours stand in for
        // prc_nui_dsc_view, prc_playerinfo and prc_nui_res_view (PrcNativeWindows).
        if (_args.TryGetValue("verify-prcwin", out var prcWindows))
            foreach (var win in prcWindows.Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                _session.Send(new ChatSendMessage { Text = "/script " + win }.Write());
                await Wait(4);
                if (FindNode(GetTree().Root, n => n is UI.Hud) is UI.Hud popupsOf) HidePopups(popupsOf);
                await Wait(0.5f);
                await Shot(dir, "45_" + win);
                foreach (var w in FindNodes(GetTree().Root, n => n is UI.PrcNativeWindows.SpellCard or UI.PrcNativeWindows.ResourceWindow)) ((UI.UiTheme.Window)w).Close();
                if (Character.Visible) Character.Toggle();
                await Wait(1);
            }
        // --verify-entries: the buttons that replace PRC8's chat commands (/res from the spellbook, /relevel and /resetSpells
        // from the character panel, /pa from the Power Attack chip).
        if (_args.ContainsKey("verify-entries"))
        {
            if (FindNode(GetTree().Root, n => n is UI.Hud) is UI.Hud popupsOf) HidePopups(popupsOf);
            foreach (var nui in Nui.Windows.Values) nui.Visible = false;
            if (!Spellbook.Visible) Spellbook.Toggle();
            await Wait(1.5f);
            await Shot(dir, "46_spellbook_header");
            if (FindNode(Spellbook, n => n.Name == "ResourcesButton") is UI.PrcNativeWindows.ResourceStrip strip)
            {
                GD.Print("[verify] resources strip: " + strip.Visible + " " + strip.TooltipText.Replace('\n', '|'));
                strip.Hold = true;
                // A sample of every kind at once (a psion-sorcerer with epic spells, partly spent), then the character's own again.
                strip.Show(new OpenWinter.Client.UI.Nui.Model.ResourceSummary(new(7, 20, true),
                    [new(9, "术士", true, [new(0, 6, 6), new(1, 3, 5), new(2, 0, 4), new(3, 2, 3)]), new(57, "宠眷之魂", false, [new(1, 4, 4)])],
                    new(1, 2)));
                await Wait(0.5f);
                await Shot(dir, "46_resources_strip_sample");
                strip.Show(new OpenWinter.Client.UI.Nui.Model.ResourceSummary(new(0, 20, false), [], new(0, 2)));
                await Wait(0.5f);
                await Shot(dir, "46_resources_strip_spent");
                strip.Hold = false;
                _session.Request("abilities");
                await Wait(1);
            }
            if (FindNode(Spellbook, n => n.Name == "ResourcesButton") is Button res) res.EmitSignal(BaseButton.SignalName.Pressed);
            await Wait(4);
            await Shot(dir, "46_resources_from_button");
            foreach (var w in FindNodes(GetTree().Root, n => n is UI.PrcNativeWindows.ResourceWindow)) ((UI.UiTheme.Window)w).Close();
            if (Spellbook.Visible) Spellbook.Toggle();
            if (!Character.Visible) Character.Toggle();
            await Wait(2);
            if (FindNode(Character, n => n.Name == "StartOver") is MenuButton redo) { redo.ShowPopup(); }
            await Wait(0.8f);
            await Shot(dir, "46_character_rebuild");
            if (FindNode(Character, n => n.Name == "StartOver") is MenuButton redo2) redo2.GetPopup().Hide();
            if (Character.Visible) Character.Toggle();
            await Wait(1);
            GD.Print("[verify] pa chip: " + string.Join(" ", FindNodes(GetTree().Root, n => n is UI.PowerAttackChip).Select(n => $"{((UI.PowerAttackChip)n).Kind}:{((Control)n).Visible}")));
            await Shot(dir, "46_hud_pa_chip");
        }
        if (_args.TryGetValue("verify-rite", out var script))
        {
            _session.Send(new ChatSendMessage { Text = "/script " + script }.Write());
            await Wait(4);
            await Shot(dir, "42_rite");
        }
        // --verify-rites a,b,...: each of PRC8's dynamic conversations opened directly (/dynconv) and shot. "a:2:0" also picks the
        // rite's choices by place (the 3rd, then the 1st of the next step), each step shot as 44_a_1, 44_a_2...
        if (_args.TryGetValue("verify-rites", out var rites))
            foreach (var spec in rites.Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = spec.Split(':');
                string rite = parts[0];
                _session.Send(new ChatSendMessage { Text = "/dynconv " + rite }.Write());
                await Wait(3);
                // The windows that come up on entering (the handbook's notice, a module's NUI such as learn a language) would cover the rite.
                if (FindNode(GetTree().Root, n => n is UI.Hud) is UI.Hud popupsOf) HidePopups(popupsOf);
                foreach (var nui in Nui.Windows.Values) nui.Visible = false;
                await Wait(0.3f);
                await Shot(dir, "43_" + rite);
                for (int k = 1; k < parts.Length; k++)
                {
                    _session.Send(new DialogReplyMessage { Choice = 10000 + int.Parse(parts[k]) }.Write());   // PrcRites.AllChoices + place
                    await Wait(3);
                    await Shot(dir, $"44_{rite}_{k}");
                }
            }
    }

    /// <summary>
    /// --verify-float: the shadowcaster's floating lines as PRC8 sends them (shd_inc_myst, English in its script), through the
    /// server's FloatingTextStringOnCreature, a shot each: each should show in Chinese over the head and in the chat.
    /// </summary>
    /// <summary>--verify-home: the home door among the HUD's buttons (bottom right; the classic party bar with --ui classic).</summary>
    async Task VerifyHome(string dir)
    {
        await Wait(1.5);
        string name = Settings.Current.Interface.Style == "classic" ? "45_home_classic" : "45_home";
        await Shot(dir, name);
        static Node? Find(Node n) => n is UI.Hud ? n : n.GetChildren().Select(Find).FirstOrDefault(x => x != null);
        if (Find(GetTree().Root) is { } hud)
        {
            UI.HomeIntroNotice.Show(_session, hud, new UI.HomeStatus(false, false, false, false, 0, "", []));
            await Wait(1.0);
            await Shot(dir, name + "_notice");
            hud.GetNodeOrNull("HomeIntroNotice")?.Free();
            // The guide alone: the entering notices (pack, handbook, rules) and the spellbook would sit on top of it.
            foreach (var other in new[] { "PackMissingNotice", "HandbookNotice", "RulesNotice" })
                GetTree().Root.FindChild(other, true, false)?.QueueFree();
            if (Spellbook.Visible) Spellbook.Toggle();
            UI.HomeGuideNotice.Show(hud);
            await Wait(1.0);
            await Shot(dir, name + "_guide");
            hud.GetNodeOrNull("HomeGuideNotice")?.Free();
        }
    }

    /// <summary>--verify-fate: the Fate's Proof card (request 100) as a fate-ask shows it, then with half its time gone.</summary>
    async Task VerifyFate(string dir)
    {
        static Node? Find(Node n) => n is UI.Hud ? n : n.GetChildren().Select(Find).FirstOrDefault(x => x != null);
        if (Find(GetTree().Root) is not { } hud) return;
        UI.FatePrompt.Show(_session, hud, "食人魔", 23, 6);
        await Wait(0.6);
        await Shot(dir, "46_fate");
        await Wait(2.6);
        await Shot(dir, "46_fate_half");
        hud.GetNodeOrNull("FatePrompt")?.Free();

        // The round trip through the local server: its fate-ask brings the card (FatePrompt.Watch), "Reroll it" answers
        // use; a second ask left alone runs out and counts as no.
        if (_server?.World.Get<OpenWinter.Game.Objects.Creature>(_session.ControlledId) is not { } pc) { GD.PrintErr("[verify] fate: no creature"); return; }
        var asks = _server.World.System<OpenWinter.Game.Rules.ForkFateAsk>();
        string first = "none", second = "none";
        asks.Ask(pc, pc, 17, use => first = use ? "use" : "no");
        await Wait(1.0);
        await Shot(dir, "46_fate_live");
        if (hud.GetNodeOrNull("FatePrompt") is not { } card) GD.PrintErr("[verify] fate: no card from the server's ask");
        else if (card.FindChild("Reroll", true, false) is Button reroll) reroll.EmitSignal(BaseButton.SignalName.Pressed);
        await Wait(1.0);
        GD.Print($"[verify] fate: answered {first} (want use)");
        asks.Ask(pc, pc, 9, use => second = use ? "use" : "no");
        await Wait(7.0);
        GD.Print($"[verify] fate: silent {second} (want no), card left {hud.GetNodeOrNull("FatePrompt") == null}");
    }

    /// <summary>
    /// --verify-rays: scorching ray's rays handed out (request 129). At caster level 11 the spell fires three, so after the first
    /// target two more are picked: the hint, a click on a creature, then a right click sends the last at the first.
    /// </summary>
    async Task VerifyRays(string dir)
    {
        const int Scorching = 3056;
        Casting.ClassCasterLevels[10] = 11;
        int extra = Casting.ExtraRays(Scorching, 10);
        GD.Print($"[verify] rays: scorching ray at caster level 11 has {extra} more (want 2; 0 = no fork_rays.2da or classic turn rules)");
        var others = _session.Objects.Values.OfType<Views.CreatureView>().Where(v => v.ObjectId != _session.ControlledId).Take(2).ToList();
        if (extra <= 0 || others.Count == 0) return;
        uint[]? sent = null;
        Casting.PickRays(Scorching, 10, others[0].ObjectId, more => sent = more);
        await Wait(0.8);
        await Shot(dir, "48_rays");
        _interaction.Targeting?.Invoke(others[^1], null);
        await Wait(0.5);
        await Shot(dir, "48_rays_one");
        _interaction.Targeting?.Invoke(null, null);
        await Wait(0.5);
        GD.Print($"[verify] rays: sent [{string.Join(",", sent ?? [])}] (want [{others[^1].ObjectId}]), still aiming {_interaction.Targeting != null}");
    }

    /// <summary>
    /// --verify-speech: the chat bar's language picker and lie toggle (requests 135, 405). The local server sends the speech
    /// notify as request 405 asks (the character's own languages, plus Draconic so there is a choice), then a line goes out
    /// in the second language and as a lie.
    /// </summary>
    async Task VerifySpeech(string dir)
    {
        if (_server?.World is not { } w || w.Get<OpenWinter.Game.Objects.Creature>(_session.ControlledId) is not { } pc) return;
        var rows = OpenWinter.Game.Progression.ForkLanguages.KnownRows(w, pc).ToList();
        int usual = OpenWinter.Game.Progression.ForkLanguages.Speaking(w, pc);
        w.Output?.Notify("speech", pc, new
        {
            on = true, usual, lie = true,
            languages = rows.Select(r => new { row = r, name = OpenWinter.Game.Progression.ForkLanguages.Name(w, r) }).ToList(),
        }, pc);
        GD.Print($"[verify] speech: sent {rows.Count} languages ({string.Join(",", rows)}), usual {usual}");
        await Wait(1.0);
        static Node? Find(Node n) => n is UI.DM.ChatInput ? n : n.GetChildren().Select(Find).FirstOrDefault(x => x != null);
        if (Find(GetTree().Root) is not UI.DM.ChatInput input) { GD.PrintErr("[verify] speech: no chat input"); return; }
        var pickers = input.GetChildren().OfType<OptionButton>().ToList();
        var lie = input.GetChildren().OfType<Button>().FirstOrDefault(b => b.ToggleMode && b is not OptionButton);
        GD.Print($"[verify] speech: picker shown {pickers.Count > 1 && pickers[1].Visible} ({(pickers.Count > 1 ? pickers[1].ItemCount : 0)} items), lie shown {lie?.Visible}");
        await Shot(dir, "49_speech");
        if (pickers.Count > 1 && pickers[1].ItemCount > 1) pickers[1].Select(pickers[1].Selected == 0 ? 1 : 0);
        if (lie != null) lie.ButtonPressed = true;
        await Shot(dir, "49_speech_lie");
        input.Send("我们明早出发。");
        await Wait(1.0);
        GD.Print($"[verify] speech: lie toggle off after sending {lie?.ButtonPressed == false}");
        await Shot(dir, "49_speech_sent");
    }

    /// <summary>
    /// --verify-eyes: a beholder's eye-ray row (requests 183, 406). The local server sends the eye-rays notify as request 406
    /// asks (MM 3.5's ten rays; one a stalk, one spent, two toward the front), then the row, an eye's tooltip, and one fired.
    /// </summary>
    async Task VerifyEyes(string dir)
    {
        if (_server?.World is not { } w || w.Get<OpenWinter.Game.Objects.Creature>(_session.ControlledId) is not { } pc) return;
        (int Spell, string Name, int State)[] rays =
        [
            (15, "魅惑怪物", 1), (16, "魅惑人类", 1), (3111, "解离术", 1), (54, "恐惧术", -2), (56, "死亡一指", 1),
            (-1, "石化术", 1), (433, "中度致伤术", 1), (165, "睡眠术", -1), (166, "缓慢术", 1), (-1, "心灵遥控", 1),
        ];
        w.Output?.Notify("eye-rays", pc, new
        {
            rays = rays.Select((r, i) => new { ray = i, spell = r.Spell, name = r.Name, state = r.State, feet = 150 }).ToList(),
            arcs = new[] { 2, 0, 0, 1 },
        }, pc);
        await Wait(1.0);
        if (Spellbook != null) Spellbook.Visible = false;   // an earlier step leaves it open over the quickbar
        static Node? Find(Node n) => n is UI.EyeRayBar ? n : n.GetChildren().Select(Find).FirstOrDefault(x => x != null);
        if (Find(GetTree().Root) is not UI.EyeRayBar bar) { GD.PrintErr("[verify] eyes: no bar"); return; }
        GD.Print($"[verify] eyes: shown {bar.Visible}, {bar.Eyes.Count} eyes, ready {bar.Eyes.Count(e => e.State == 1)}");
        await Shot(dir, "50_eyes");
        await HoverAt(bar.GetGlobalRect().Position + new Vector2(2 * 44 + 20, 20));
        await Wait(1.2);
        await Shot(dir, "50_eyes_tip");
        var other = _session.Objects.Values.OfType<Views.CreatureView>().FirstOrDefault(v => v.ObjectId != _session.ControlledId);
        bar.Aim(2);
        await Wait(0.3);
        if (other != null) _interaction.Targeting?.Invoke(other, null);
        GD.Print($"[verify] eyes: fired at {other?.ObjectId}, still aiming {_interaction.Targeting != null}");
    }

    /// <summary>--verify-handbook (or the old --verify-prcopt): PRC8's options as the handbook (the HUD button's prc-options request), then the entry notice.</summary>
    async Task VerifyHandbook(string dir)
    {
        if (Spellbook != null) Spellbook.Visible = false;
        static Node? Find(Node n, Func<Node, bool> what) => what(n) ? n : n.GetChildren().Select(c => Find(c, what)).FirstOrDefault(x => x != null);
        if (Find(GetTree().Root, n => n is UI.Hud) is not { } hud) return;
        hud.GetNodeOrNull("HandbookNotice")?.QueueFree();
        SendRulesInfo(classic: false);
        await Wait(0.5);
        _session.Request("prc-options");
        await Wait(2.5);
        await Shot(dir, "51_prcopt");
        if (Find(GetTree().Root, n => n is ScrollContainer sc && sc.GetParent() is VBoxContainer && sc.CustomMinimumSize.Y == 470) is ScrollContainer pages)
        {
            pages.ScrollVertical = 100000;
            await Wait(0.5);
            await Shot(dir, "51_prcopt_rules");
            pages.ScrollVertical = 0;
        }
        // C 12-07: the switch card opens our rules page (the options' Rules) instead of PRC8's switch pages.
        string rulesCard = UI.Kit.UiLanguage.T("Game rules");
        if (Find(GetTree().Root, n => n is Label l && l.IsVisibleInTree() && l.Text == rulesCard) is Label rl)
        {
            Node? b = rl;
            while (b != null && b is not Godot.Button) b = b.GetParent();
            if (b is Godot.Button card)
            {
                card.EmitSignal(BaseButton.SignalName.Pressed);
                await Wait(1.2);
                await Shot(dir, "51_prcopt_gamerules");
                GD.Print($"[verify] prcopt: game rules card opened options {(_options?.Visible == true)}");
                if (_options != null) _options.Visible = false;
                await Wait(0.3);
            }
        }
        else GD.Print("[verify] prcopt: no game rules card");
        GD.Print($"[verify] prcopt: rules-info {(UI.RulesInfo.Current is { } ri ? $"classic {ri.Classic}, {ri.Systems.Count} systems, {ri.Templates.Count} templates, LA {ri.La}" : "none")}");
        var cards = Find(GetTree().Root, n => n is UI.OptionEmblem) != null;
        GD.Print($"[verify] prcopt: handbook cards shown {cards}");
        // F8: the template card under the tabletop rules switches the next new game's templates.
        string press = UI.Kit.UiLanguage.T(" Press to switch.");
        if (Find(GetTree().Root, n => n is Label l && l.IsVisibleInTree() && l.Text.Contains(press)) is Label said
            && said.GetParent()?.GetParent()?.GetParent() is Button templateCard)
        {
            string before = Settings.Current.Gameplay.Systems;
            templateCard.EmitSignal(BaseButton.SignalName.Pressed);
            await Wait(0.6);
            GD.Print($"[verify] prcopt: template switch systems '{before}' -> '{Settings.Current.Gameplay.Systems}'");
            await Shot(dir, "51_prcopt_template_switched");
        }
        else GD.Print("[verify] prcopt: no template switch card");
        // F8-81: the template list beside it.
        if (Find(GetTree().Root, n => n is Label l && l.IsVisibleInTree() && l.Text == UI.Kit.UiLanguage.T("Templates at a glance")) is Label glance
            && glance.GetParent()?.GetParent()?.GetParent() is Button glanceCard)
        {
            glanceCard.EmitSignal(BaseButton.SignalName.Pressed);
            await Wait(0.8);
            GD.Print($"[verify] prcopt: template list rows {UI.RulesInfo.Current?.Catalog.Count ?? 0}");
            await Shot(dir, "51_prcopt_template_list");
            if (Find(GetTree().Root, n => n is ScrollContainer sc && sc.GetParent()?.GetParent() is UI.TemplateGuideNotice) is ScrollContainer tl)
            {
                tl.ScrollVertical = 100000;
                await Wait(0.4);
                await Shot(dir, "51_prcopt_template_list_end");
            }
            if (Find(GetTree().Root, n => n is UI.TemplateGuideNotice) is Node list) list.QueueFree();
            await Wait(0.3);
        }
        else GD.Print("[verify] prcopt: no template list card");
        await HoverAt(new Vector2(640, 420));
        await Wait(0.6);
        await Shot(dir, "51_prcopt_hover");
        // A window a handbook card opens comes up above the handbook (the user, 12-06 "彈窗應該要在最上面").
        if (Find(GetTree().Root, n => n is UI.DialogPanel) is UI.DialogPanel book && book.OpenLook != null)
        {
            book.OpenLook();
            await Wait(1.2);
            GD.Print($"[verify] prcopt: dialog layer {(book.GetParent() as CanvasLayer)?.Layer}");
            await Shot(dir, "51_prcopt_look_on_top");
            if (Find(GetTree().Root, n => n is UI.LookWindow) is Control lw) lw.Visible = false;
            await Wait(0.3);
        }
        SendRulesInfo(classic: true);
        await Wait(0.5);
        _session.Request("prc-options");
        await Wait(2.5);
        await Shot(dir, "51_prcopt_classic");
        if (Find(GetTree().Root, n => n is UI.DialogPanel) is UI.DialogPanel open) open.Visible = false;   // the notice shows on entering, before any dialog
        await Wait(1.0);
        SendRulesInfo(classic: true);   // after the handbook's own rules-info (prc-options sends the real one)
        await Wait(0.5);
        UI.HandbookNotice.Show(_session, hud);
        await Wait(1.0);
        await Shot(dir, "51_prcopt_notice");
        SendRulesInfo(classic: false);
        UI.HandbookNotice.Show(_session, hud);
        await Wait(1.0);
        await Shot(dir, "51_prcopt_notice_pnp");
    }

    /// <summary>--verify-handbook: the handbook's own pages for PRC8's small steps (grip, natural weapon, encounter areas,
    /// Shadowlords, level adjustment), each opened from the handbook against the local server's real prc_switchesc.</summary>
    async Task VerifyHandbookPages(string dir)
    {
        if (Spellbook != null) Spellbook.Visible = false;
        static Node? Find(Node n, Func<Node, bool> what) => what(n) ? n : n.GetChildren().Select(c => Find(c, what)).FirstOrDefault(x => x != null);
        if (Find(GetTree().Root, n => n is UI.Hud) is not { } hud) return;
        hud.GetNodeOrNull("HandbookNotice")?.QueueFree();
        SendRulesInfo(classic: false);
        foreach (var (entry, name, then) in new (int, string, int)[] { (52, "52_grip", 1), (8, "53_natural", 0), (42, "54_encounter", 10), (5, "55_shadowlord", 0), (41, "56_buyoff", 0) })
        {
            _session.Request("prc-options");
            await Wait(2.5);
            if (Find(GetTree().Root, n => n is UI.DialogPanel) is not UI.DialogPanel panel) { GD.Print("[verify] handbook: no dialog"); return; }
            if (!panel.ChooseValue(entry)) { GD.Print($"[verify] handbook: {entry} not offered (offered {string.Join(",", panel.RiteStep.Values)})"); continue; }
            await Wait(2.0);
            var step = panel.RiteStep;
            bool page = Find(panel, n => n.Name == "HandbookConfirm") != null || Find(panel, n => n is UI.OptionEmblem) != null;
            GD.Print($"[verify] handbook: {entry} → stage {step.Stage}, values {string.Join(",", step.Values)}, page {page}");
            await Shot(dir, name);
            if (then != 0 && panel.ChooseValue(then))
            {
                await Wait(2.0);
                GD.Print($"[verify] handbook: {entry} then {then} → stage {panel.RiteStep.Stage}");
                await Shot(dir, name + "_next");
            }
        }
    }

    /// <summary>--verify-cohorts: the handbook's cohort pages (PRC_BONUS_COHORTS gives the character room for one): the menu,
    /// the making of a custom cohort step by step (race, gender, class, alignment, confirm), registering, the Hathran's.</summary>
    async Task VerifyCohortPages(string dir)
    {
        if (Spellbook != null) Spellbook.Visible = false;
        static Node? Find(Node n, Func<Node, bool> what) => what(n) ? n : n.GetChildren().Select(c => Find(c, what)).FirstOrDefault(x => x != null);
        if (Find(GetTree().Root, n => n is UI.Hud) is not { } hud) return;
        hud.GetNodeOrNull("HandbookNotice")?.QueueFree();
        if (_server?.World is { } w) w.Module.Locals.Ints["PRC_BONUS_COHORTS"] = 1;
        SendRulesInfo(classic: true);
        async Task<UI.DialogPanel?> Open()
        {
            _session.Request("prc-options");
            await Wait(2.5);
            return Find(GetTree().Root, n => n is UI.DialogPanel) as UI.DialogPanel;
        }
        async Task Step(UI.DialogPanel panel, int value, string shot)
        {
            if (!panel.ChooseValue(value)) { GD.Print($"[verify] cohorts: {value} not offered at stage {panel.RiteStep.Stage} ({string.Join(",", panel.RiteStep.Values)})"); return; }
            await Wait(2.0);
            GD.Print($"[verify] cohorts: {value} → stage {panel.RiteStep.Stage}, {panel.RiteStep.Values.Length} values");
            await Shot(dir, shot);
        }
        if (await Open() is not { } p) return;
        await Step(p, 7, "60_cohorts");
        await Step(p, 4, "61_cohort_race");
        await Step(p, 6, "62_cohort_gender");      // racialtypes 6, human
        await Step(p, 0, "63_cohort_class");       // male
        await Step(p, 4, "64_cohort_align");       // classes 4, fighter
        await Step(p, 4, "65_cohort_confirm");     // true neutral
        if (await Open() is { } p2) await Step(p2, 6, "66_register");
        if (await Open() is { } p3) await Step(p3, 56, "67_hathran");
    }

    /// <summary>--verify-epic: the handbook's epic spell pages (stages 3–6) drawn from sample choices, as PRC8 would send
    /// them: a test character can't be an epic spellcaster (21 hit dice), so this checks the look only.</summary>
    async Task VerifyEpicPages(string dir)
    {
        if (Spellbook != null) Spellbook.Visible = false;
        static Node? Find(Node n, Func<Node, bool> what) => what(n) ? n : n.GetChildren().Select(c => Find(c, what)).FirstOrDefault(x => x != null);
        if (Find(GetTree().Root, n => n is UI.Hud) is not { } hud) return;
        hud.GetNodeOrNull("HandbookNotice")?.QueueFree();
        SendRulesInfo(classic: true);
        _session.Request("prc-options");
        await Wait(2.5);
        if (Find(GetTree().Root, n => n is UI.DialogPanel) is not UI.DialogPanel panel) return;
        const int Back = -268435457;
        // Spell names as PRC8 gives them: the spell feat's name.
        var names = new List<(string, int)>();
        if (_session.Content is { } content)
        {
            var epic = content.Resources.TwoDA("epicspells");
            var feat = content.Resources.TwoDA("feat");
            for (int row = 0; row < Math.Min(epic.RowCount, 9); row++)
            {
                int f = epic.GetInt(row, "SpellFeatID", -1);
                string name = f >= 0 && uint.TryParse(feat.Get(f, "FEAT"), out var str) ? content.Resources.TlkString(str) : epic.Get(row, "LABEL");
                names.Add((name.Length > 0 ? name : epic.Get(row, "LABEL"), row));
            }
        }
        panel.PreviewStep(3, "请选择。", ("返回", Back), ("从径向菜单移除传奇法术。", 1), ("把传奇法术加入径向菜单。", 2), ("管理生效中的传奇法术：意外复活。", 3),
            ("研究传奇法术。", 4), ("列出已掌握的传奇法术。", 5), ("列出已掌握的传奇法术种子。", 6));
        await Wait(1.5);
        await Shot(dir, "70_epic");
        panel.PreviewStep(4, "选择要添加的法术。", [.. names, ("返回", Back)]);
        await Wait(1.5);
        await Shot(dir, "71_epic_add");
        panel.PreviewStep(5, "选择要移除的法术。", ("返回", Back));
        await Wait(1.5);
        await Shot(dir, "72_epic_remove_none");
        panel.PreviewStep(6, "选择要解除的预设法术。", ("解除所有预设复活。", 1), ("返回", Back));
        await Wait(1.5);
        await Shot(dir, "73_epic_conting");
        GD.Print($"[verify] epic: {names.Count} sample spells");
    }

    /// <summary>--verify-switches: the old version's code switches: the list (1), searched, and one switch's value (2) stepped once.</summary>
    async Task VerifySwitchPages(string dir)
    {
        if (Spellbook != null) Spellbook.Visible = false;
        static Node? Find(Node n, Func<Node, bool> what) => what(n) ? n : n.GetChildren().Select(c => Find(c, what)).FirstOrDefault(x => x != null);
        if (Find(GetTree().Root, n => n is UI.Hud) is not { } hud) return;
        hud.GetNodeOrNull("HandbookNotice")?.QueueFree();
        SendRulesInfo(classic: true);
        _session.Request("prc-options");
        await Wait(2.5);
        if (Find(GetTree().Root, n => n is UI.DialogPanel) is not UI.DialogPanel panel) return;
        async Task Step(int value, string shot)
        {
            if (!panel.ChooseValue(value)) { GD.Print($"[verify] switches: {value} not offered at stage {panel.RiteStep.Stage} ({panel.RiteStep.Values.Length} values)"); return; }
            await Wait(2.0);
            GD.Print($"[verify] switches: {value} → stage {panel.RiteStep.Stage}, {panel.RiteStep.Values.Length} values");
            await Shot(dir, shot);
        }
        await Step(1, "80_switches");
        if (Find(panel, n => n is LineEdit l && l.Name == "SwitchSearch") is LineEdit search)
        {
            search.Text = "COHORT";
            search.EmitSignal(LineEdit.SignalName.TextChanged, search.Text);
            await Wait(1.0);
            await Shot(dir, "81_switches_search");
        }
        await Step(0, "82_switch_value");
        await Step(1, "83_switch_plus1");
    }

    /// <summary>--verify-components: the missing-components card (request 444) from sample notifies: the pouch and holy
    /// symbol to buy, then the book's components short in gold.</summary>
    async Task VerifyComponentCard(string dir)
    {
        static Node? Find(Node n, Func<Node, bool> what) => what(n) ? n : n.GetChildren().Select(c => Find(c, what)).FirstOrDefault(x => x != null);
        if (Find(GetTree().Root, n => n is UI.Hud) is not { } hud) return;
        hud.GetNodeOrNull("HandbookNotice")?.QueueFree();
        UI.ComponentLackNotice.Show(_session, hud, "魔法飞弹",
            [new("pouch", "法术材料包", 5, true), new("symbol", "圣徽", 1, true)], 0, "book", ["V", "S", "M"], 12);
        await Wait(1.5);
        await Shot(dir, "90_component_pouch");
        UI.ComponentLackNotice.Show(_session, hud, "石肤术",
            [], 250, "book", ["V", "S", "M"], 40);
        await Wait(1.5);
        await Shot(dir, "91_component_short");
        hud.GetNodeOrNull("ComponentLackNotice")?.QueueFree();
        GD.Print("[verify] components: shown");
        await Wait(1);
        // The real server: its own offer for a spell the character can't cast (no pouch; stoneskin's diamond dust short),
        // then the card's buttons: buy the pouch, "Don't remind me again", and the offer again (no card now).
        if (_server?.World is not { } w || w.Get<OpenWinter.Game.Objects.Creature>(_session.ControlledId) is not { } pc) return;
        string? got = null;
        void On(NotifyMessage n) { if (n.Kind == "component-lack") got = n.Json; }
        _session.NotifyReceived += On;
        w.Inventory.ChangeGold(pc, 300 - pc.Gold);
        // No pouch, so the card offers one to buy.
        while (w.Inventory.FindByTag(pc, OpenWinter.Game.Rules.ForkPreCast.PouchTag) is { } pouch) w.Destroy(pouch);
        GD.Print($"[verify] components: pouch rule {w.Pnp(OpenWinter.Game.PnpRule.ComponentPouch)}, classic {w.ClassicChoice}");
        foreach (int spell in new[] { 25, 69, 172 })
        {
            got = null;
            OpenWinter.Game.Rules.ForkMaterialShop.Offer(w, pc, spell, 10);
            await Wait(2);
            GD.Print($"[verify] components: server offer for spell {spell}: {got ?? "none"}");
            if (got != null) { await Shot(dir, $"92_component_server_{spell}"); break; }
        }
        if (hud.GetNodeOrNull("ComponentLackNotice") is { } card)
        {
            static Node? FindIn(Node n, string name) => n.Name == name ? n : n.GetChildren().Select(c => FindIn(c, name)).FirstOrDefault(x => x != null);
            if (FindIn(card, "Buy_pouch") is Button buy && !buy.Disabled)
            {
                buy.EmitSignal(BaseButton.SignalName.Pressed);
                await Wait(2);
                GD.Print($"[verify] components: bought pouch: {w.Inventory.FindByTag(pc, OpenWinter.Game.Rules.ForkPreCast.PouchTag) != null}, gold {pc.Gold}");
            }
        }
        // "Don't remind me again" on a fresh card, then the server's offer once more.
        UI.ComponentLackNotice.Show(_session, hud, "测试", [], 10, "book", [], 0);
        await Wait(1);
        static Node? FindNever(Node n) => n is CheckBox { Name: var nm } && nm == "NeverAgain" ? n : n.GetChildren().Select(FindNever).FirstOrDefault(x => x != null);
        if (hud.GetNodeOrNull("ComponentLackNotice") is { } c2 && FindNever(c2) is CheckBox never)
        {
            never.ButtonPressed = true;
            await Wait(2);
            GD.Print($"[verify] components: no-remind local {pc.Locals.Ints.GetValueOrDefault(OpenWinter.Game.Rules.ForkMaterialShop.NoRemindLocal)}");
            c2.QueueFree();
        }
        got = null;
        OpenWinter.Game.Rules.ForkMaterialShop.Offer(w, pc, 172, 10);
        await Wait(2);
        GD.Print($"[verify] components: offer after no-remind: {got ?? "none"}");
        _session.Request("component-remind", new { off = false });
        await Wait(2);
        GD.Print($"[verify] components: remind back on, local {pc.Locals.Ints.GetValueOrDefault(OpenWinter.Game.Rules.ForkMaterialShop.NoRemindLocal)}");
        _session.NotifyReceived -= On;
    }

    /// <summary>--verify-legacy: the handbook's Weapons of Legacy pages: buy or study (38), the study list (39) and a
    /// weapon's page (40) for real; the buy list (35), its confirmation (36) and the rituals (37) from sample choices,
    /// since a test character holds too little gold.</summary>
    async Task VerifyLegacyPages(string dir)
    {
        if (Spellbook != null) Spellbook.Visible = false;
        static Node? Find(Node n, Func<Node, bool> what) => what(n) ? n : n.GetChildren().Select(c => Find(c, what)).FirstOrDefault(x => x != null);
        if (Find(GetTree().Root, n => n is UI.Hud) is not { } hud) return;
        hud.GetNodeOrNull("HandbookNotice")?.QueueFree();
        SendRulesInfo(classic: true);
        _session.Request("prc-options");
        await Wait(2.5);
        if (Find(GetTree().Root, n => n is UI.DialogPanel) is not UI.DialogPanel panel) return;
        async Task Step(int value, string shot)
        {
            if (!panel.ChooseValue(value)) { GD.Print($"[verify] legacy: {value} not offered at stage {panel.RiteStep.Stage} ({string.Join(",", panel.RiteStep.Values)})"); return; }
            await Wait(2.0);
            GD.Print($"[verify] legacy: {value} → stage {panel.RiteStep.Stage}, {panel.RiteStep.Values.Length} values");
            await Shot(dir, shot);
        }
        await Step(35, "74_legacy");
        await Step(2, "75_legacy_study");
        int first = panel.RiteStep.Values.Where(v => v > 0).DefaultIfEmpty(-1).Min();
        if (first > 0) await Step(first, "76_legacy_page");
        panel.PreviewStep(35, "选择要购买的传古武器。", ("黑弓手之弓", 2), ("璀璨晚星", 3), ("霸凌者拳套", 4), ("骸骨残余", 5));
        await Wait(1.5);
        await Shot(dir, "77_legacy_buy");
        panel.PreviewStep(36, "你已选择：璀璨晚星\n一把闪耀着暮光的晨星锤，传说由一位圣武士在最长的夜里锻造。\n\n确定要这把传古武器吗？", ("是", 1), ("否", 0));
        await Wait(1.5);
        await Shot(dir, "78_legacy_confirm");
        panel.PreviewStep(37, "选择要举行的传古仪式", ("购买次级传古，花费 璀璨晚星，需 13500 金币", 13500));
        await Wait(1.5);
        await Shot(dir, "79_legacy_ritual");
    }

    /// <summary>--verify-templates: the handbook's template pages: the list, an acquired template's page, the half-dragon's
    /// bloodlines and its confirmation (a 1st-level character, so the inherited ones are open).</summary>
    async Task VerifyTemplatePages(string dir)
    {
        if (Spellbook != null) Spellbook.Visible = false;
        static Node? Find(Node n, Func<Node, bool> what) => what(n) ? n : n.GetChildren().Select(c => Find(c, what)).FirstOrDefault(x => x != null);
        if (Find(GetTree().Root, n => n is UI.Hud) is not { } hud) return;
        hud.GetNodeOrNull("HandbookNotice")?.QueueFree();
        SendRulesInfo(classic: true);
        foreach (var (pick, name, then) in new (int, string, int)[] { (25, "57_template_dark", 0), (4, "58_halfdragon", 1) })
        {
            _session.Request("prc-options");
            await Wait(2.5);
            if (Find(GetTree().Root, n => n is UI.DialogPanel) is not UI.DialogPanel panel) return;
            if (!panel.ChooseValue(9)) { GD.Print($"[verify] templates: entry not offered ({string.Join(",", panel.RiteStep.Values)})"); return; }
            await Wait(2.0);
            GD.Print($"[verify] templates: list stage {panel.RiteStep.Stage}, {panel.RiteStep.Values.Length} values");
            if (pick == 25) await Shot(dir, "57_templates");
            if (!panel.ChooseValue(pick)) { GD.Print($"[verify] templates: {pick} not offered"); continue; }
            await Wait(2.0);
            GD.Print($"[verify] templates: {pick} → stage {panel.RiteStep.Stage}, values {string.Join(",", panel.RiteStep.Values)}");
            await Shot(dir, name);
            if (then != 0 && panel.ChooseValue(then))
            {
                await Wait(2.0);
                GD.Print($"[verify] templates: then {then} → stage {panel.RiteStep.Stage}");
                await Shot(dir, name + "_next");
            }
        }
    }

    /// <summary>
    /// --verify-417: J's notifies for P's spells, sent by the local server as zh-api will (docs/NOTIFY.md): control water
    /// (water-level), a silent image and a ghost sound (illusion), ventriloquism (speech-at, then the line), and a prying
    /// eye's second view (viewpoint) on another creature.
    /// </summary>
    async Task VerifySpells417(string dir)
    {
        if (_server?.World is not { } w || w.Get<OpenWinter.Game.Objects.Creature>(_session.ControlledId) is not { } pc) return;
        if (Spellbook != null) Spellbook.Visible = false;
        static IEnumerable<Node> Every(Node n) => n.GetChildren().SelectMany(c => Every(c).Prepend(c));
        if (Every(GetTree().Root).OfType<UI.Hud>().FirstOrDefault() is { } hud417) HidePopups(hud417);
        var p = pc.Position;
        w.Output?.Notify("water-level", pc, new
        {
            patches = new object[]
            {
                new { id = 1, round = true, x0 = p.X + 2.5f, y0 = p.Y + 1, x1 = 1.6f, y1 = 0f, feet = 3 },
                new { id = 2, round = false, x0 = p.X - 4.5f, y0 = p.Y - 1.5f, x1 = p.X - 2, y1 = p.Y + 1.5f, feet = -4 },
            },
            depth = 10,
        }, pc);
        w.Output?.Notify("illusion", pc, new { id = 7, caster = pc.Id, kind = "image", x = p.X + 1.5f, y = p.Y + 2.5f, z = p.Z, text = "88", radius = 0, seconds = 0 }, pc);
        w.Output?.Notify("illusion", pc, new { id = 8, caster = pc.Id, kind = "sound", x = p.X - 2, y = p.Y + 2, z = p.Z, text = "门后好像有人在走动……", radius = 6, seconds = 0 }, pc);
        await Wait(1.0);
        w.Output?.Notify("speech-at", pc, new { speaker = pc.Id, x = p.X + 2, y = p.Y - 2, z = p.Z, text = "快跑！它们来了！", volume = 0 }, pc);
        w.Output?.Notify("float-text", pc, new { text = "快跑！它们来了！" }, pc);
        await Wait(1.5);
        static IEnumerable<Node> All(Node n) => n.GetChildren().SelectMany(c => All(c).Prepend(c));
        var water = _session.WaterLevels;
        var ill = All(GetTree().Root).OfType<Views.IllusionView>().FirstOrDefault();
        GD.Print($"[verify] 417: water patches {water?.Patches.Count} meshes {water?.GetChildCount()}, illusions {ill?.Shown.Count}");
        await Shot(dir, "70_spells417");
        var other = _session.Objects.Values.OfType<Views.CreatureView>().FirstOrDefault(v => v.ObjectId != _session.ControlledId);
        if (other != null && w.Get<OpenWinter.Game.Objects.Creature>(other.ObjectId) is { } eye)
        {
            w.Output?.Notify("viewpoint", pc, new { eye = eye.Id, x = eye.Position.X, y = eye.Position.Y, z = eye.Position.Z, facing = 200f }, pc);
            await Wait(1.5);
            var sight = All(GetTree().Root).OfType<UI.HudParts.SecondSight>().FirstOrDefault();
            GD.Print($"[verify] 417: second sight eye {sight?.Eye} shown {sight?.Visible}");
            await Shot(dir, "71_viewpoint");
            w.Output?.Notify("viewpoint", pc, new { eye = 0 }, pc);
            await Wait(0.5);
            GD.Print($"[verify] 417: after eye 0 shown {sight?.Visible}");
        }
        else GD.Print("[verify] 417: no other creature for the eye");
    }

    /// <summary>--verify-bazaar: the Curio Bazaar (request 435). A store of the module stocked with real wares, sent as J's
    /// server will send it (store-open with bazaar, shelf, source); then a shelf, a ware's bill, a search.</summary>
    async Task VerifyBazaar(string dir)
    {
        if (_server?.World is not { } w || w.Get<OpenWinter.Game.Objects.Creature>(_session.ControlledId) is not { } pc) return;
        if (Spellbook != null) Spellbook.Visible = false;
        static IEnumerable<Node> All(Node n) => n.GetChildren().SelectMany(c => All(c).Prepend(c));
        if (All(GetTree().Root).OfType<UI.Hud>().FirstOrDefault() is { } hud) HidePopups(hud);
        var store = w.AllObjects.OfType<OpenWinter.Game.Objects.Store>().FirstOrDefault();
        if (store == null) { GD.Print("[verify] bazaar: no store in the module"); return; }
        var stock = new (string ResRef, string Shelf, string Source)[]
        {
            ("zh_it_mdscale", "SYSTEM", "龙裔重生"), ("zh_g8_forkb", "SYSTEM", "位面旅行"), ("zh_g8_cube", "SYSTEM", "位面旅行"), ("zh_g8_flask", "SYSTEM", "位面旅行"),
            ("zh_wpn_hookhmr", "WEAPON", "3.5 异种武器"), ("zh_wpn_urgrosh", "WEAPON", "3.5 异种武器"), ("zh_wpn_spkchn", "WEAPON", "3.5 异种武器"), ("zh_wpn_hndxbw", "WEAPON", "3.5 异种武器"),
            ("zh_g8_m_celest", "WEAPON", "位面材料"), ("zh_g8_m_fire", "WEAPON", "位面材料"), ("zh_g8_m_cania", "WEAPON", "位面材料"),
            ("nw_aarcl004", "ARMOR", "测试"), ("nw_ashlw001", "ARMOR", "测试"),
            ("x2_it_cfm_pbottl", "MATERIAL", "打造"), ("x2_it_cfm_bscrl", "MATERIAL", "打造"), ("x2_it_cfm_wand", "MATERIAL", "打造"), ("craft_staff", "MATERIAL", "打造"),
            ("prc_scr_fireball", "SCROLL", "法术卷轴"), ("nw_it_sparscr003", "SCROLL", "法术卷轴"), ("nw_it_sparscr002", "SCROLL", "法术卷轴"),
            ("nw_it_gem005", "COMPONENT", "法术成分"), ("nw_it_gem007", "COMPONENT", "法术成分"), ("nw_it_gem013", "COMPONENT", "法术成分"),
        };
        var shelfOf = new Dictionary<uint, (string Shelf, string Source, string Origin)>();
        foreach (var it in store.Inventory.ToList()) w.Inventory.DestroyItem(it);
        foreach (var (res, shelf, source) in stock)
            if (w.Inventory.CreateOn(res, store, 1, "") is { } made) { made.Infinite = true; shelfOf[made.Id] = (shelf, source, res.StartsWith("prc_") ? "prc8" : res.EndsWith("002") ? "ow" : "nwn"); }
        GD.Print($"[verify] bazaar: stocked {shelfOf.Count} of {stock.Length}");
        pc.Gold = 2500;
        string matmode = "book";
        bool canSet = true;
        void Send()
        {
            var view = System.Text.Json.Nodes.JsonNode.Parse(System.Text.Json.JsonSerializer.Serialize(w.Inventory.StoreView(store, pc)))!.AsObject();
            view["bazaar"] = true;
            view["matmode"] = matmode;
            view["canSetMatmode"] = canSet;
            // request 482 (ApiLevel 129): the shelf switches, as J4's server sends them
            if (!view.ContainsKey("switches")) view["switches"] = System.Text.Json.Nodes.JsonNode.Parse("""[{"name":"OW_BAZAAR_TECH","label":"出售现代与未来科技武器","on":false,"canSet":true},{"name":"OW_BAZAAR_TEST","label":"（测试）只有主持人能改","on":true,"canSet":false}]""");
            foreach (var item in view["items"]!.AsArray())
                if (shelfOf.TryGetValue(item!["id"]!.GetValue<uint>(), out var s))
                {
                    item["shelf"] = s.Shelf; item["source"] = s.Source;
                    // request 501 (made up here): where a scroll's spell comes from
                    if (s.Shelf == "SCROLL") item["spellOrigin"] = s.Origin;
                }
            w.Output?.Notify("store-open", store, view, pc);
        }
        Send();
        await Wait(1.5);
        var bazaar = All(GetTree().Root).OfType<UI.BazaarWindow>().FirstOrDefault();
        GD.Print($"[verify] bazaar: shown {bazaar?.Visible} wares {bazaar?.Wares.Count} shelf {bazaar?.Shelf}");
        await Shot(dir, "a0_bazaar");
        if (bazaar != null && All(bazaar).OfType<Button>().FirstOrDefault(b => b.Name == "ShelfWEAPON") is { } weapons) { weapons.EmitSignal(BaseButton.SignalName.Pressed); await Wait(0.6); }
        if (bazaar != null && All(bazaar).OfType<Button>().Where(b => b.Name.ToString().StartsWith("Ware")).Skip(4).FirstOrDefault() is { } ware) { ware.EmitSignal(BaseButton.SignalName.Pressed); await Wait(1.5); }
        GD.Print($"[verify] bazaar: shelf {bazaar?.Shelf} chosen {bazaar?.Chosen}");
        await Shot(dir, "a1_bazaar_weapon");
        // Every ware in 3D (the user, 12-07): armour is worn by a plain body; the shelf opens with its first ware chosen.
        if (bazaar != null && All(bazaar).OfType<Button>().FirstOrDefault(b => b.Name == "ShelfARMOR") is { } armour) { armour.EmitSignal(BaseButton.SignalName.Pressed); await Wait(1.5); }
        GD.Print($"[verify] bazaar: armour shelf chosen {bazaar?.Chosen}");
        await Shot(dir, "a1b_bazaar_armour");
        if (bazaar != null && All(bazaar).OfType<Button>().FirstOrDefault(b => b.Name == "ShelfSYSTEM") is { } sys) { sys.EmitSignal(BaseButton.SignalName.Pressed); await Wait(0.4); }
        if (bazaar != null && All(bazaar).OfType<Button>().Where(b => b.Name.ToString().StartsWith("Ware")).LastOrDefault() is { } dear) { dear.EmitSignal(BaseButton.SignalName.Pressed); await Wait(1.2); }
        await Shot(dir, "a2_bazaar_dear");
        if (bazaar != null && All(bazaar).OfType<LineEdit>().FirstOrDefault(l => l.Name == "BazaarSearch") is { } search) { search.Text = "打造"; search.EmitSignal(LineEdit.SignalName.TextChanged, "打造"); await Wait(0.6); }
        await Shot(dir, "a3_bazaar_search");
        if (bazaar != null && All(bazaar).OfType<LineEdit>().FirstOrDefault(l => l.Name == "BazaarSearch") is { } clear) { clear.Text = ""; clear.EmitSignal(LineEdit.SignalName.TextChanged, ""); await Wait(0.4); }
        if (bazaar != null && All(bazaar).OfType<Button>().FirstOrDefault(b => b.Name == "ShelfCOMPONENT") is { } comps) { comps.EmitSignal(BaseButton.SignalName.Pressed); await Wait(0.6); }
        if (bazaar != null && All(bazaar).OfType<Button>().FirstOrDefault(b => b.Name == "ShelfSCROLL") is { } scrolls) { scrolls.EmitSignal(BaseButton.SignalName.Pressed); await Wait(0.6); }
        GD.Print($"[verify] bazaar: scroll origins bar {(bazaar == null ? "?" : All(bazaar).Any(n => n.Name == "ScrollOrigins" && n is Control { Visible: true }))}, chips {(bazaar == null ? 0 : All(bazaar).Count(n => n.Name.ToString().StartsWith("Origin")))}");
        await Shot(dir, "a3b_bazaar_scrolls");
        if (bazaar != null && All(bazaar).OfType<Button>().FirstOrDefault(b => b.Name == "Originprc8") is { } old) { old.EmitSignal(BaseButton.SignalName.Pressed); await Wait(0.6); }
        GD.Print($"[verify] bazaar: old-version scrolls shown {(bazaar == null ? 0 : All(bazaar).Count(n => n.Name.ToString().StartsWith("Ware") && n is Control { Visible: true }))}");
        await Shot(dir, "a3c_bazaar_scrolls_old");
        if (bazaar != null && All(bazaar).OfType<Button>().FirstOrDefault(b => b.Name == "ShelfCOMPONENT") is { } comps2) { comps2.EmitSignal(BaseButton.SignalName.Pressed); await Wait(0.6); }
        GD.Print($"[verify] bazaar: components shelf, matmode {bazaar?.Matmode}, bar {(bazaar == null ? "?" : All(bazaar).Any(n => n.Name == "MatmodeBar" && n is Control { Visible: true }))}");
        await Shot(dir, "a4_bazaar_matmode");
        matmode = "gold"; canSet = false;
        Send();
        await Wait(1.0);
        GD.Print($"[verify] bazaar: after resend matmode {bazaar?.Matmode}");
        await Shot(dir, "a5_bazaar_matmode_locked");
    }

    /// <summary>--verify-zones: zone walls (request 430) from <c>zones</c> notifies sent the way J's server does: a mist wall,
    /// a void wall growing fast, then the mist one opened.</summary>
    async Task VerifyZones(string dir)
    {
        if (_server?.World is not { } w || w.Get<OpenWinter.Game.Objects.Creature>(_session.ControlledId) is not { } pc) return;
        if (Spellbook != null) Spellbook.Visible = false;
        static IEnumerable<Node> All(Node n) => n.GetChildren().SelectMany(c => All(c).Prepend(c));
        if (All(GetTree().Root).OfType<UI.Hud>().FirstOrDefault() is { } hud) HidePopups(hud);
        var p = pc.Position;
        object Zone(int id, float x, float y, float r, bool open, float rate, float cap, string edge) => new
        {
            id, tag = "verify", x, y, radius = r, open, rate, cap,
            ints = new Dictionary<string, int>(), floats = new Dictionary<string, float>(),
            strings = edge.Length > 0 ? new Dictionary<string, string> { ["OW_ZONE_EDGE"] = edge } : new Dictionary<string, string>(),
        };
        w.Output?.Notify("zones", pc, new { zones = new[] { Zone(1, p.X - 4.5f, p.Y - 0.5f, 2, false, 0, 0, ""), Zone(2, p.X - 7, p.Y + 6, 2, false, 900, 4, "void") } }, pc);
        await Wait(1.5);
        var z = _session.ZoneEdges;
        GD.Print($"[verify] zones: drawn {z?.Zones.Count()} r1 {z?.RadiusOf(1):0.00} r2 {z?.RadiusOf(2):0.00}");
        await Shot(dir, "90_zones");
        await Wait(3);
        GD.Print($"[verify] zones: after 3 s r2 {z?.RadiusOf(2):0.00}");
        await Shot(dir, "91_zones_grown");
        w.Output?.Notify("zones", pc, new { zones = new[] { Zone(1, p.X - 4.5f, p.Y - 0.5f, 2, true, 0, 0, ""), Zone(2, p.X - 7, p.Y + 6, 4, false, 0, 4, "void") } }, pc);
        await Wait(1.5);
        GD.Print($"[verify] zones: after open drawn {z?.Zones.Count()} walls {z?.GetChildCount()}");
        await Shot(dir, "92_zones_open");
    }

    /// <summary>--verify-dragonrite: the rebirth rite's screens (request 425), from notifies sent the way J's server will.</summary>
    async Task VerifyDragonRite(string dir)
    {
        if (_server?.World is not { } w || w.Get<OpenWinter.Game.Objects.Creature>(_session.ControlledId) is not { } pc) return;
        if (Spellbook != null) Spellbook.Visible = false;
        static IEnumerable<Node> All(Node n) => n.GetChildren().SelectMany(c => All(c).Prepend(c));
        if (All(GetTree().Root).OfType<UI.Hud>().FirstOrDefault() is { } hud) HidePopups(hud);
        var rite = All(GetTree().Root).OfType<UI.DragonRiteWindow>().FirstOrDefault();
        object Checks(bool met) => new[]
        {
            new { code = "pnp", ok = true, need = "" }, new { code = "humanoid", ok = true, need = "" }, new { code = "alignment", ok = true, need = "" },
            new { code = "int", ok = true, need = "" }, new { code = "scale", ok = met, need = met ? "" : "Missing: 1 scale" },
            new { code = "gold", ok = true, need = "" }, new { code = "gear", ok = met, need = met ? "" : "Take off everything you wear" }, new { code = "once", ok = true, need = "" },
        };
        w.Output?.Notify("dragon-rite", pc, new { stage = "check", checks = Checks(false), gold = 100, scales = 1, hours = 48 }, pc);
        await Wait(1.0);
        await Shot(dir, "80_rite_check");
        w.Output?.Notify("dragon-rite", pc, new { stage = "check", checks = Checks(true), gold = 100, scales = 1, hours = 48 }, pc);
        await Wait(0.8);
        if (All(rite!).OfType<Button>().FirstOrDefault(b => b.Name == "RiteStart") is { } start) { start.EmitSignal(BaseButton.SignalName.Pressed); await Wait(0.6); }
        await Shot(dir, "80_rite_confirm");
        w.Output?.Notify("dragon-rite", pc, new { stage = "running", running = new { fast = 18, sleep = 0 } }, pc);
        await Wait(0.8);
        await Shot(dir, "81_rite_running");
        var choose = new
        {
            featDebt = 1, skillDebt = 2,
            feats = new[] { new { feat = 1, name = "警觉" }, new { feat = 2, name = "坚韧" }, new { feat = 3, name = "闪避" } },
            skills = new[] { new { skill = 1, name = "交涉", ranks = 4 }, new { skill = 2, name = "察觉", ranks = 2 } },
            aspects = new[]
            {
                new { id = 0, name = "红龙之相", desc = "火焰抗力 5；吐息武器为火焰锥" }, new { id = 1, name = "蓝龙之相", desc = "电击抗力 5；吐息武器为闪电线" },
                new { id = 2, name = "绿龙之相", desc = "强酸抗力 5；吐息武器为酸液锥" }, new { id = 3, name = "金龙之相", desc = "火焰抗力 5；吐息武器为火焰锥" },
            },
            swapFrom = new[] { new { feat = 1, name = "警觉" }, new { feat = 2, name = "坚韧" } },
            swapTo = new[] { new { feat = 40, name = "龙之血统" }, new { feat = 41, name = "龙之吐息" } },
        };
        w.Output?.Notify("dragon-rite", pc, new { stage = "choose", choose }, pc);
        await Wait(0.8);
        await Shot(dir, "82_rite_debt");
        var boxes = All(rite!).OfType<CheckBox>().ToList();
        if (boxes.Count > 0) { boxes[0].ButtonPressed = true; await Wait(0.3); }
        foreach (var plus in All(rite!).OfType<Button>().Where(b => b.Text == "+").Take(1).ToList()) { plus.EmitSignal(BaseButton.SignalName.Pressed); await Wait(0.2); }
        if (All(rite!).OfType<Button>().Where(b => b.Text == "+").FirstOrDefault() is { } again) { again.EmitSignal(BaseButton.SignalName.Pressed); await Wait(0.3); }
        await Shot(dir, "82_rite_debt_done");
        if (All(rite!).OfType<Button>().FirstOrDefault(b => b.Name == "RiteNext") is { Disabled: false } next) { next.EmitSignal(BaseButton.SignalName.Pressed); await Wait(0.5); }
        if (All(rite!).OfType<Button>().FirstOrDefault(b => b.Name == "RiteAspect") is { } aspect) { aspect.EmitSignal(BaseButton.SignalName.Pressed); await Wait(0.4); }
        await Shot(dir, "83_rite_aspect");
        if (All(rite!).OfType<Button>().FirstOrDefault(b => b.Name == "RiteNext") is { Disabled: false } next2) { next2.EmitSignal(BaseButton.SignalName.Pressed); await Wait(0.5); }
        if (All(rite!).OfType<CheckBox>().FirstOrDefault() is { } trade) { trade.ButtonPressed = true; await Wait(0.4); }
        await Shot(dir, "84_rite_swap");
        // J's server refuses a finish with the stage and a code: shown in words at the top.
        w.Output?.Notify("dragon-rite", pc, new { stage = "choose", choose, error = "BadSkills" }, pc);
        await Wait(0.8);
        GD.Print($"[verify] rite: error line {All(rite!).OfType<Label>().Any(l => l.Name == "RiteError")}");
        await Shot(dir, "85_rite_error");
        GD.Print($"[verify] rite: shown {rite?.Visible}");
    }

    /// <summary>Windows that pop up on entering (the PRC options notice, learn a language) and would sit over the shots.</summary>
    void HidePopups(UI.Hud hud)
    {
        static IEnumerable<Node> All(Node n) => n.GetChildren().SelectMany(c => All(c).Prepend(c));
        hud.GetNodeOrNull("HandbookNotice")?.QueueFree();
        // The class panel's reminder on entering (A8, 12-07) covers the middle of the screen too.
        foreach (var notice in All(GetTree().Root).OfType<UI.ClassPanelNotice>().ToList()) notice.QueueFree();
        foreach (var label in All(GetTree().Root).OfType<Label>().Where(l => l.IsVisibleInTree() && l.Text == "学习语言").ToList())
        {
            Control top = label;
            for (Node? n = label.GetParent(); n is Control c && !ReferenceEquals(c, hud); n = c.GetParent()) top = c;
            if (!ReferenceEquals(top, hud)) top.Visible = false;
        }
    }

    /// <summary>--verify-craft: the workshop (the HUD's Crafting button), each recipe page with its first line picked, then the quote slip.</summary>
    async Task VerifyCraft(string dir)
    {
        if (Spellbook != null) Spellbook.Visible = false;
        static IEnumerable<Node> All(Node n) => n.GetChildren().SelectMany(c => All(c).Prepend(c));
        if (All(GetTree().Root).OfType<UI.Hud>().FirstOrDefault() is not { } hud || All(GetTree().Root).OfType<UI.EnchantWindow>().FirstOrDefault() is not { } bench) { GD.Print("[verify] craft: no window"); return; }
        HidePopups(hud);
        hud.OpenCraft?.Invoke();
        await Wait(1.5);
        GD.Print($"[verify] craft: workshop open {bench.Visible}");
        await Shot(dir, "60_craft_hub");
        // The user, 12-06: the trap recipe did nothing, and the workshop was hard to close. A real mouse click on each.
        async Task Click(Control c)
        {
            var at = c.GetGlobalRect().GetCenter();
            Input.ParseInputEvent(new InputEventMouseMotion { Position = at, GlobalPosition = at });
            await Wait(0.1);
            Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = at, GlobalPosition = at });
            await Wait(0.05);
            Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = at, GlobalPosition = at });
            await Wait(0.6);
        }
        if (All(bench).OfType<Button>().FirstOrDefault(b => b.IsVisibleInTree() && b.Name.ToString() == "CraftTrapHub") is { } trap)
        {
            GD.Print($"[verify] craft: trap hub disabled {trap.Disabled}, tip \"{trap.TooltipText}\"");
            await Click(trap);
            await Wait(1.5);
            bool talking = All(GetTree().Root).OfType<UI.DialogPanel>().Any(d => d.IsVisibleInTree());
            GD.Print($"[verify] craft: after the trap hub, workshop {bench.Visible}, dialog {talking}");
            await Shot(dir, "60b_craft_trap");
            if (_args.TryGetValue("verify-trap-path", out var trapPath))   // e.g. 3,0: replies to walk into the trap list
            {
                int n = 0;
                if (Nui != null) Nui.Visible = false;   // the "learn a language" window a new character gets
                foreach (var pick in trapPath.Split(',', StringSplitOptions.RemoveEmptyEntries))
                {
                    foreach (var d in All(GetTree().Root).OfType<UI.DialogPanel>().Where(d => d.IsVisibleInTree())) d.Reply?.Invoke(int.Parse(pick));
                    await Wait(1.2);
                    await Shot(dir, $"60b_craft_trap_{++n}");
                }
            }
            foreach (var d in All(GetTree().Root).OfType<UI.DialogPanel>().Where(d => d.IsVisibleInTree())) d.Reply?.Invoke(-1);
            await Wait(0.8);
        }
        else GD.Print("[verify] craft: no trap hub button");
        hud.OpenCraft?.Invoke();
        await Wait(1.2);
        if (All(bench).OfType<Button>().FirstOrDefault(b => b.IsVisibleInTree() && b.Name.ToString() == "CraftClose") is { } close)
        {
            await Click(close);
            GD.Print($"[verify] craft: after clicking close, workshop {bench.Visible}");
        }
        else GD.Print("[verify] craft: no close button");
        hud.OpenCraft?.Invoke();
        await Wait(1.2);
        Input.ParseInputEvent(new InputEventKey { Keycode = Key.Escape, PhysicalKeycode = Key.Escape, Pressed = true });
        await Wait(0.1);
        Input.ParseInputEvent(new InputEventKey { Keycode = Key.Escape, PhysicalKeycode = Key.Escape, Pressed = false });
        await Wait(0.6);
        GD.Print($"[verify] craft: after Esc, workshop {bench.Visible}");
        await Shot(dir, "60c_craft_after_esc");
        // The handbook closes on Esc (PRC8's conversation opened again when aborted).
        _session.Request("prc-options");
        await Wait(1.5);
        bool bookOpen = All(GetTree().Root).OfType<UI.DialogPanel>().Any(d => d.IsVisibleInTree());
        Input.ParseInputEvent(new InputEventKey { Keycode = Key.Escape, PhysicalKeycode = Key.Escape, Pressed = true });
        await Wait(0.1);
        Input.ParseInputEvent(new InputEventKey { Keycode = Key.Escape, PhysicalKeycode = Key.Escape, Pressed = false });
        await Wait(1.5);
        GD.Print($"[verify] craft: handbook open {bookOpen}, after Esc {All(GetTree().Root).OfType<UI.DialogPanel>().Any(d => d.IsVisibleInTree())}");
        await Shot(dir, "60d_handbook_after_esc");
        if (!bench.Visible) { hud.OpenCraft?.Invoke(); await Wait(1.2); }
        async Task Page(string request, string shot, Func<Button, bool> pick)
        {
            _session.Request(request);
            await Wait(1.5);
            await Shot(dir, shot);
            if (All(bench).OfType<Button>().FirstOrDefault(b => b.IsVisibleInTree() && pick(b)) is { } line)
            {
                string text = line.Text;
                line.EmitSignal(BaseButton.SignalName.Pressed);
                await Wait(1.5);
                var seal = All(bench).OfType<UI.ParchmentSlip>().FirstOrDefault()?.Current;
                GD.Print($"[verify] craft: {request} picked \"{text}\", seal {seal}");
                await Shot(dir, shot + "_pick");
            }
            else GD.Print($"[verify] craft: {request} has nothing to pick");
        }
        await Page("charm-open", "61_craft_charm", b => b.Text.Contains('环') || b.Text.Contains("Circle"));
        await Page("staff-open", "62_craft_staff", b => b.Text.Contains('环') || b.Text.Contains("Circle"));
        await Page("construct-open", "63_craft_construct", b => b.Text.StartsWith('◆') || b.Text.StartsWith('◇'));
        _session.Request("enchant-pick");
        await Wait(1.2);
        if (All(bench).OfType<Button>().FirstOrDefault(b => b.IsVisibleInTree() && b.Name.ToString().StartsWith("CraftItem")) is { } item)
        {
            item.EmitSignal(BaseButton.SignalName.Pressed);
            await Wait(1.5);
            await Shot(dir, "64_craft_item");
        }
        bench.Visible = false;
        if (_server?.World is { } w && w.Get<OpenWinter.Game.Objects.Creature>(_session.ControlledId) is { } pc)
        {
            w.Output?.Notify("craft-quote", pc, new { kind = "Wand", name = "魔法飞弹", level = 1, casterLevel = 1, market = 750, gold = 375, xp = 30, days = 1, made = false,
                problems = new[] { "You need a blank item of that kind.", "Your caster level is too low." } }, pc);
            await Wait(1.2);
            await Shot(dir, "65_craft_quote");
            w.Output?.Notify("craft-quote", pc, new { kind = "Scroll", name = "魔法飞弹", level = 1, casterLevel = 1, market = 25, gold = 12, xp = 1, days = 0, made = true, problems = Array.Empty<string>() }, pc);
            await Wait(1.2);
            await Shot(dir, "65_craft_quote_made");
        }
    }

    /// <summary>Request 417: the variant cards' grades and groups, then "only fully played".</summary>
    async Task VerifyVariantCards(string dir, Node gen)
    {
        static IEnumerable<Node> All(Node n) => n.GetChildren().SelectMany(c => All(c).Prepend(c));
        var chips = All(gen).OfType<Label>().Select(l => l.Text).Where(t => t is "完整还原" or "部分还原" or "仅标记").GroupBy(t => t).Select(g => $"{g.Key} {g.Count()}");
        GD.Print($"[verify] variants: cards {All(gen).OfType<UI.Kit.SelectCard>().Count(c => c.IsVisibleInTree())}, tags {string.Join(", ", chips)}");
        if (All(gen).OfType<Button>().FirstOrDefault(b => b.Name == "VariantsFullTab") is not { } full
            || All(gen).OfType<Button>().FirstOrDefault(b => b.Name == "VariantsAllTab") is not { } every) { GD.Print("[verify] variants: no tabs"); return; }
        full.ButtonPressed = true; full.EmitSignal(BaseButton.SignalName.Pressed);
        await Wait(0.8);
        GD.Print($"[verify] variants: after the filter {All(gen).OfType<UI.Kit.SelectCard>().Count(c => c.IsVisibleInTree())} cards");
        await Shot(dir, "07_options_full");
        every.ButtonPressed = true; every.EmitSignal(BaseButton.SignalName.Pressed);
        await Wait(0.5);
        int Shown() => All(gen).OfType<UI.Kit.SelectCard>().Count(c => c.IsVisibleInTree());
        if (All(gen).OfType<LineEdit>().FirstOrDefault(e => e.Name == "VariantsSearch") is { } search)
        {
            search.Text = "Fire"; search.EmitSignal(LineEdit.SignalName.TextChanged, "Fire");
            await Wait(0.6);
            GD.Print($"[verify] variants: search \"Fire\" leaves {Shown()} cards");
            await Shot(dir, "07_options_search");
            search.Text = ""; search.EmitSignal(LineEdit.SignalName.TextChanged, "");
            await Wait(0.3);
        }
        GD.Print($"[verify] variants: groups {string.Join(" | ", All(gen).OfType<Button>().Where(b => b.Name == "VariantsGroup" && b.IsVisibleInTree()).Select(b => b.Text))}");
        if (All(gen).OfType<Button>().FirstOrDefault(b => b.Name == "VariantsGroup") is { } first)
        {
            first.EmitSignal(BaseButton.SignalName.Pressed);
            await Wait(0.6);
            await Shot(dir, "07_options_folded");
            first.EmitSignal(BaseButton.SignalName.Pressed);
            await Wait(0.3);
        }
        if (All(gen).OfType<Button>().FirstOrDefault(b => b.Name == "VariantsNoneTab") is { } noneTab)
        {
            noneTab.ButtonPressed = true; noneTab.EmitSignal(BaseButton.SignalName.Pressed);
            await Wait(0.6);
            GD.Print($"[verify] variants: \"no variant\" leaves {Shown()} cards");
            await Shot(dir, "07_options_none");
            every.ButtonPressed = true; every.EmitSignal(BaseButton.SignalName.Pressed);
            await Wait(0.4);
        }
        if (All(gen).OfType<OptionButton>().FirstOrDefault(o => o.Name == "VariantsGroupBy") is { } groupBy)
            foreach (int mode in new[] { 1, 2, 0 })
            {
                groupBy.Select(mode); groupBy.EmitSignal(OptionButton.SignalName.ItemSelected, mode);
                await Wait(0.8);
                if (mode == 0) break;
                GD.Print($"[verify] variants: grouped {mode}: {string.Join(" | ", All(gen).OfType<Button>().Where(b => b.Name == "VariantsGroup" && b.IsVisibleInTree()).Select(b => b.Text))}");
                await Shot(dir, $"07_options_group{mode}");
            }
    }

    /// <summary>The rules-info notify request 414 asks for, from the local server's own ForkSystems (one side or the other for the shot).</summary>
    void SendRulesInfo(bool classic)
    {
        if (_server?.World is not { } w || w.Get<OpenWinter.Game.Objects.Creature>(_session.ControlledId) is not { } pc) return;
        var templates = pc.Locals.Strings.GetValueOrDefault(OpenWinter.Game.Rules.ForkTemplates.ListLocal, "")
            .Split(';', StringSplitOptions.RemoveEmptyEntries).Select(l => new { label = l, name = l, la = 0 }).ToList();
        if (templates.Count == 0) templates.Add(new { label = "HalfCelestial", name = "半天界生物", la = 1 });   // so the card has one to list
        w.Output?.Notify("rules-info", pc, new
        {
            classic,
            systems = OpenWinter.Game.Rules.ForkSystems.All(w).Select(s => new
            {
                code = s.Code, name = s.Name, desc = s.Description, on = !classic && w.SystemWanted(s.Code),
                locked = w.SystemsLocked || w.SystemFixedByModule(s.Code), record = OpenWinter.Game.Rules.ForkSystems.Record(pc, s.Code),
            }).ToList(),
            templates,
            catalog = classic ? [] : OpenWinter.Game.Rules.ForkTemplates.Catalog(w, pc),
            la = new { total = OpenWinter.Game.Rules.ForkLevelAdjustment.Of(w, pc), pnp = !classic },
        }, pc);
    }

    async Task VerifyFloat(string dir)
    {
        if (_server?.World.Get<OpenWinter.Game.Objects.Creature>(_session.ControlledId) is not { } pc) { GD.PrintErr("[verify] float: no creature"); return; }
        string mystery = OpenWinter.Game.Progression.ProgressionRules.SpellName(_server.World, 18430);
        string[] lines =
        [
            "You have 1 bonus uses of level 1 remaining",
            "You have 2 uses of " + mystery + " remaining",
            "You have used " + mystery + " the maximum amount of times today.",
            "Your Intelligence score is too low to shadowcast this mystery",
            "Warped Spell used",
            "Innate Counterspell used",
        ];
        int i = 0;
        foreach (var line in lines)
        {
            GD.Print($"[verify] float: {line}");
            _server.FloatingText(pc, line, false);
            await Wait(1.2);
            await Shot(dir, $"50_float_{++i}");
        }
    }

    async Task VerifyCast(string dir, int cls)
    {
        string? book = null;
        _session.NotifyReceived += n => { if (n.Kind == "spellbook") book = n.Json; };
        _session.Request("spellbook", new { });
        for (int i = 0; i < 40 && book == null; i++) await Wait(0.25);
        if (book == null) { GD.PrintErr("[verify] cast: no spellbook"); return; }
        using var doc = System.Text.Json.JsonDocument.Parse(book);
        var spells = new List<(int Spell, int Feat, int Sub)>();
        foreach (var c in doc.RootElement.GetProperty("classes").EnumerateArray())
            if (c.GetProperty("class").GetInt32() == cls)
                foreach (var l in c.GetProperty("levels").EnumerateArray())
                    foreach (var s in l.GetProperty("spells").EnumerateArray())
                        spells.Add((s.GetProperty("spell").GetInt32(), s.TryGetProperty("psiFeat", out var f) ? f.GetInt32() : 0, s.TryGetProperty("psiSub", out var u) ? u.GetInt32() : 0));
        GD.Print($"[verify] cast: {spells.Count} spell(s) of class {cls}: " + string.Join(", ", spells.Select(x => $"{x.Spell}{(x.Feat > 0 ? $" by feat {x.Feat}" : " at will")}")));
        long self = (long)_session.ControlledId;
        int n = 0;
        foreach (var (spell, feat, sub) in spells.Take(4))
            for (int k = 1; k <= 2; k++)
            {
                GD.Print($"[verify] cast {spell} #{k}");
                if (feat > 0) _session.Request("use-feat", new { feat, sub, target = self });
                else _session.Request("cast-spell", new { spell, @class = cls, meta = 255, spontaneous = false, target = self });
                await Wait(7);
                await Shot(dir, $"31_cast_{++n}");
                if (n == 1)
                {
                    // Right after the first: the book, where an utterance still in effect is held (Law of Sequence).
                    if (!Spellbook.Visible) Spellbook.Toggle();
                    Spellbook.ShowClass(cls);
                    await Wait(4);   // the script lands a moment after the cast; the book follows the next refresh
                    await Shot(dir, "32_cast_book");
                    // A truenamer's utterance can fail its check (nothing held then): what PRC8 marked, and if nothing, the mark
                    // PRC8 sets on success (PRC_LawOfSequence + the normal form's real spell), so the book's marker is seen.
                    if (OpenWinter.Game.Rules.PrcKnownLearning.SystemOf(cls) == OpenWinter.Game.Rules.PrcKnownSystem.Utterance
                        && _server?.World.Get<OpenWinter.Game.Objects.Creature>(_session.ControlledId) is { } pc)
                    {
                        var marks = pc.Locals.Ints.Where(x => x.Key.StartsWith(OpenWinter.Game.Rules.PrcKnownControls.SequenceLocal) && x.Value != 0).Select(x => x.Key).ToList();
                        GD.Print($"[verify] law of sequence after the cast: {(marks.Count > 0 ? string.Join(",", marks) : "none (the utterance failed its check)")}");
                        if (marks.Count == 0)
                        {
                            var world = _server.World;
                            var table = world.Resources.TwoDA("spells");
                            int real = OpenWinter.Game.Rules.PrcKnownLearning.RealSpell(world, cls, spell);
                            int normal = table.GetInt(real, "Master", -1) is > 0 and var m ? m : real;
                            pc.Locals.Ints[OpenWinter.Game.Rules.PrcKnownControls.SequenceLocal + normal] = 1;
                            GD.Print($"[verify] law of sequence set as PRC8 does: {OpenWinter.Game.Rules.PrcKnownControls.SequenceLocal}{normal}");
                            await Wait(4);
                            await Shot(dir, "32_cast_book_seq");
                            pc.Locals.Ints.Remove(OpenWinter.Game.Rules.PrcKnownControls.SequenceLocal + normal);
                        }
                    }
                    Spellbook.Toggle();
                }
            }
    }

    /// <summary>
    /// --verify-save: the sheet before, a save, a walk, a load of that save, the sheet after. The sheet JSON must match
    /// apart from what the clock moves; differing top-level keys are printed and fail the run.
    /// </summary>
    async Task<bool> VerifySaveLoad(string dir)
    {
        async Task<System.Text.Json.JsonElement?> Sheet()
        {
            System.Text.Json.JsonElement? got = null;
            void On(NotifyMessage n)
            {
                if (n.Kind == "character-sheet" && n.Subject == _session.ControlledId) got = System.Text.Json.JsonDocument.Parse(n.Json).RootElement.Clone();
            }
            _session.NotifyReceived += On;
            _session.Request("character");
            for (int i = 0; i < 100 && got == null; i++) await Wait(0.1);
            _session.NotifyReceived -= On;
            return got;
        }
        if (_server != null) GD.Print($"[verify] rules before the save: classic={_server.World.ClassicRules}");
        var before = await Sheet();
        if (before == null) { GD.PrintErr("[verify] no sheet before the save"); return false; }
        System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "sheet_before.json"), before.Value.GetRawText());
        _saves!.SaveAs("verify-save");
        await Wait(3);
        await Shot(dir, "40_saved");
        var start = _session.Controlled?.Position;
        _session.Send(new MoveInputMessage { Direction = new System.Numerics.Vector3(0, 1, 0) }.Write());
        await Wait(2.5);
        _session.Send(new MoveInputMessage { Direction = System.Numerics.Vector3.Zero }.Write());
        await Wait(0.5);
        GD.Print($"[verify] walked {start} -> {_session.Controlled?.Position}");
        _saves.Open(SaveLoadPanel.Mode.Load);
        await Wait(2);
        await Shot(dir, "41_load_window");
        if (!_saves.LoadNamed("verify-save")) { GD.PrintErr("[verify] the save is not in the load list"); await Shot(dir, "42_no_save"); return false; }
        await Wait(10);
        await Shot(dir, "43_loaded");
        GD.Print($"[verify] after load at {_session.Controlled?.Position}");
        if (_server != null) GD.Print($"[verify] rules after the load: classic={_server.World.ClassicRules}");
        var after = await Sheet();
        if (after == null) { GD.PrintErr("[verify] no sheet after the load"); return false; }
        System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "sheet_after.json"), after.Value.GetRawText());
        var diff = new List<string>();
        foreach (var p in before.Value.EnumerateObject())
            if (!after.Value.TryGetProperty(p.Name, out var q) || q.GetRawText() != p.Value.GetRawText()) diff.Add(p.Name);
        foreach (var p in after.Value.EnumerateObject()) if (!before.Value.TryGetProperty(p.Name, out _)) diff.Add(p.Name);
        GD.Print($"[verify] sheet before/after save-load: {(diff.Count == 0 ? "identical" : "DIFFERENT keys " + string.Join(',', diff))}");
        if (!Character.Visible) Character.Toggle();
        await Wait(1.5);
        await Shot(dir, "44_sheet_after_load");
        Character.Close();
        Spellbook.Toggle();
        await Wait(1.5);
        await Shot(dir, "45_spellbook_after_load");
        Spellbook.Toggle();
        return diff.Count == 0;
    }

    /// <summary>Every race and class offered: id, name, whether the icon is there, the description's length and the description.</summary>
    void WriteLists(string dir, UI.CharGen.ChargenModel m)
    {
        void Write(string file, IEnumerable<UI.CharGen.ChargenEntry> rows, bool icons) => System.IO.File.WriteAllLines(System.IO.Path.Combine(dir, file),
            rows.OrderBy(e => e.Id).Select(e => string.Join('	', e.Id, e.Name, !icons ? "-" : UI.CharGen.ChargenModel.Icon(_session.Content, e.Icon) != null ? "icon" : $"NOICON:{e.Icon}",
                e.Description.Length, e.Description.ReplaceLineEndings("¶"), string.Join(',', e.Raw.EnumerateObject().Where(x => x.Name != "description").Select(x => x.Name + "=" + x.Value.GetRawText()).Select(x => x.Length > 60 ? x[..60] : x)))));
        Write("races.tsv", m.Races.Values, false);
        Write("classes.tsv", m.Classes.Values, true);
        Write("feats.tsv", m.Feats.Values, true);
    }
}
