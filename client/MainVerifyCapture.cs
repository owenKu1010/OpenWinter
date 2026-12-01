using System.Diagnostics;
using Godot;
using OpenWinter.Client.UI;
using OpenWinter.Net;

namespace OpenWinter.Client;

public partial class Main
{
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
        async Task<bool> Until(Func<bool> ready, double seconds, string what)
        {
            var sw = Stopwatch.StartNew();
            while (!ready() && sw.Elapsed.TotalSeconds < seconds) await Wait(0.1);
            GD.Print($"[verify] {what}: {(ready() ? "ok" : "TIMEOUT")} after {sw.Elapsed.TotalSeconds:0.0} s");
            return ready();
        }
        await Wait(2.5);
        await Shot(dir, "00_select");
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
        gen.SetGender(0);
        gen.GoTo(UI.CharGen.CharGenWindow.Step.Race);
        gen.SetRace(race);
        await Wait(0.8);
        await Shot(dir, "01_race");
        gen.GoTo(UI.CharGen.CharGenWindow.Step.Portrait);
        await Until(() => gen.Portraits.Count > 0, 10, "portraits");
        if (gen.Portraits.Count > 0) gen.SetPortrait(gen.Portraits[0].Id);
        await Wait(0.6);
        await Shot(dir, "02_portrait");
        gen.GoTo(UI.CharGen.CharGenWindow.Step.Class);
        gen.SetClass(cls);
        await Wait(1);
        await Shot(dir, "03_class");
        gen.GoTo(UI.CharGen.CharGenWindow.Step.Alignment); // SetClass has picked a legal one
        await Wait(0.6);
        await Shot(dir, "04_alignment");
        gen.GoTo(UI.CharGen.CharGenWindow.Step.Abilities);
        gen.RecommendAbilities();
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
        if (!entered) return 4;
        Character.Toggle();
        await Wait(1.5);
        await Shot(dir, "14_sheet");
        if (xp > 0)
        {
            _session.Send(new ChatSendMessage { Text = $"/xp {xp}" }.Write());
            await Wait(1.5);
            int levels = Arg("verify-levels", 1);
            for (int n = 1; n <= levels; n++)
            {
                lvl.Open();
                await Wait(n == 1 ? 6 : 2.5);
                lvl.SetClass(cls);
                await Wait(1.5);
                if (n == 1) await Shot(dir, "20_levelup_class");
                lvl.Recommend("all");
                await Wait(2.5);
                lvl.GoTo(UI.CharGen.LevelUpWindow.Step.Confirm);
                await Wait(1);
                await Shot(dir, $"21_level{n + 1}_confirm");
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
            if (!Character.Visible) Character.Toggle();
            Character.ShowTab(1);
            await Wait(1.5);
            await Shot(dir, "23_sheet_feats");
        }
        Character.Close();
        Spellbook.Toggle();
        await Wait(1.5);
        await Shot(dir, "30_spellbook");
        GD.Print("[verify] done");
        return 0;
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
