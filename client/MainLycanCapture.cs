using System.Text;
using System.Text.Json;
using Godot;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Combat;

namespace OpenWinter.Client;

public partial class Main
{
    /// <summary>
    /// --capture-lycan dir --lycan-data g12_forms: on the local game, lays G12's fork_form table and polymorph rows 170-174 over
    /// the game data (they are not in an installed hak yet), puts the character through the lycanthrope's forms with
    /// ForkForms.Shift and shoots each, with the strength, size and appearance it ends up with.
    /// </summary>
    async Task CaptureLycan(string dir)
    {
        System.IO.Directory.CreateDirectory(dir);
        Settings.Current.Gameplay.PauseOnFocusLoss = false;
        await Wait(2.0);
        string data = _args.GetValueOrDefault("lycan-data", "");
        if (_server?.World is not { } w || _server.World.Get(_session.ControlledId) is not Creature pc || data.Length == 0) { GD.Print("[lycan] no world or data"); GetTree().Quit(1); return; }
        var src = new OpenWinter.Game.Persistence.MemorySource("lycan");
        src.Set(ResKey.Of("fork_form", ResType.TwoDA), System.IO.File.ReadAllBytes(System.IO.Path.Combine(data, "fork_form.2da")));
        var lines = Encoding.Latin1.GetString(w.Resources.Read("polymorph", ResType.TwoDA)!).TrimEnd('\r', '\n').Split('\n').Select(l => l.TrimEnd('\r')).ToList();
        var head = lines.First(l => l.Trim().Length > 0 && !l.StartsWith("2DA")).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        int last = int.Parse(lines[^1].Split(' ', StringSplitOptions.RemoveEmptyEntries)[0]);
        for (int n = last + 1; n < 170; n++) lines.Add(string.Join("    ", new[] { n.ToString() }.Concat(head.Select(_ => "****"))));
        using var rows = JsonDocument.Parse(System.IO.File.ReadAllText(System.IO.Path.Combine(data, "polymorph_rows.json")));
        foreach (var r in rows.RootElement.EnumerateArray())
            lines.Add(string.Join("    ", new[] { r.GetProperty("row").ToString() }.Concat(head.Select(c =>
                r.TryGetProperty(c, out var v) && v.ValueKind != JsonValueKind.Null ? v.ToString() : "****"))));
        src.Set(ResKey.Of("polymorph", ResType.TwoDA), Encoding.Latin1.GetBytes(string.Join("\r\n", lines) + "\r\n"));
        w.Resources.AddFirst(src); w.Resources.ClearCaches();

        int str = CreatureRules.AbilityScore(w, pc, 0);
        async Task Form(string label, string shot)
        {
            var r = ForkForms.Shift(w, pc, label);
            await Wait(2.0);
            GD.Print($"[lycan] {label}: result {r} appearance {pc.AppearanceType} size {pc.Size} str {CreatureRules.AbilityScore(w, pc, 0)} (base {str}) form '{ForkForms.Current(pc)}' bite {pc.Equipment.GetValueOrDefault(EquipSlot.CreatureBite)?.ResRef}");
            await Shot(dir, shot);
        }
        await Form("", "lycan_0_human");
        foreach (var f in new[] { "NatWolfHybrid", "NatWolfAnimal", "NatBearHybrid", "NatBearAnimal", "NatBoarAnimal", "NatRatAnimal", "NatTigerAnimal" })
        {
            await Form(f, "lycan_" + f);
            await Form("", "lycan_back");
        }
        // Passive change (request 365 part 5): the real zh_lyc_shift script, run by the module on a full-moon night.
        var inc = System.IO.Path.GetFullPath(System.IO.Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", "tools", "nwscript"));
        string? Include(string n) => System.IO.File.Exists(System.IO.Path.Combine(inc, n + ".nss")) ? System.IO.File.ReadAllText(System.IO.Path.Combine(inc, n + ".nss"), Encoding.Latin1) : null;
        var code = OpenWinter.Game.Scripting.Compiler.NssCompiler.Compile(System.IO.File.ReadAllText(System.IO.Path.Combine(data, "zh_lyc_shift.nss")), "zh_lyc_shift", w.Scripts!.Definitions, Include, out var error);
        if (code == null) { GD.Print("[lycan] script: " + error); GetTree().Quit(1); return; }
        w.Scripts.Register("zh_lyc_shift", new OpenWinter.Game.Scripting.NcsProgram("zh_lyc_shift", code));
        w.Module.Locals.Strings[ForkMoonEvents.ScriptLocal] = "zh_lyc_shift";
        pc.Locals.Strings[ForkTemplates.ListLocal] = "LycanAcqWolf";
        int cycle = ForkMoon.Cycle(w);
        w.Module.Locals.Ints[ForkMoon.OffsetLocal] = (int)(((14 - w.Clock.DayNumber) % cycle + cycle) % cycle);   // a full-moon day today
        w.Clock.Hour = 12;
        await Wait(1.5);
        w.Clock.Hour = 20;
        await Wait(2.5);
        GD.Print($"[lycan] full-moon night: night {ForkMoon.IsFullNight(w)} form '{ForkForms.Current(pc)}' forced {pc.Locals.Ints.GetValueOrDefault("ZH_LYC_FORCED")} appearance {pc.AppearanceType}");
        await Shot(dir, "lycan_moon_night");
        w.Clock.Day += 1; w.Clock.Hour = 7;
        await Wait(2.5);
        GD.Print($"[lycan] dawn: night {ForkMoon.IsFullNight(w)} form '{ForkForms.Current(pc)}' forced {pc.Locals.Ints.GetValueOrDefault("ZH_LYC_FORCED")}");
        await Shot(dir, "lycan_dawn");
        GetTree().Quit(0);
    }

    /// <summary>--capture-lycan-panel dir: the lycanthrope's class panel (as the server describes it) in human, hybrid and animal form, on a full-moon day and not.</summary>
    async Task CaptureLycanPanel(string dir)
    {
        System.IO.Directory.CreateDirectory(dir);
        Settings.Current.Gameplay.PauseOnFocusLoss = false;
        Settings.Current.Gameplay.HideClassPanelNotice = true;
        await Wait(2.0);
        if (_server?.World is not { } w || w.Get(_session.ControlledId) is not Creature pc) { GetTree().Quit(1); return; }
        string data = _args.GetValueOrDefault("lycan-data", "");
        var src = new OpenWinter.Game.Persistence.MemorySource("lycanpanel");
        src.Set(ResKey.Of("fork_form", ResType.TwoDA), System.IO.File.ReadAllBytes(System.IO.Path.Combine(data, "fork_form.2da")));
        w.Resources.AddFirst(src); w.Resources.ClearCaches();
        pc.Feats.AddRange([ClassPanels.FeatLycanHybrid, ClassPanels.FeatLycanAnimal, ClassPanels.FeatLycanHuman]);
        int cycle = ForkMoon.Cycle(w);
        void Day(int d) => w.Module.Locals.Ints[ForkMoon.OffsetLocal] = (int)(((d - w.Clock.DayNumber) % cycle + cycle) % cycle);
        void Feed() => ClassPanel.Receive(System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(ClassPanels.Wire(w, pc))).RootElement);
        bool opened = false;
        async Task One(string template, string form, int day, string name)
        {
            pc.Locals.Strings[ForkTemplates.ListLocal] = template;
            if (pc.Locals.Strings.ContainsKey(ForkForms.FormLocal) || form.Length > 0) ForkForms.Shift(w, pc, form);
            Day(day);
            Feed();
            if (!opened) { ClassPanel.Toggle(); opened = true; }
            await Wait(1.2);
            Feed();
            await Wait(0.8);
            await Shot(dir, name);
        }
        await One("LycanAcqWolf", "", 14, "panel_acq_human_fullmoon");
        await One("LycanAcqWolf", "AcqWolfHybrid", 5, "panel_acq_hybrid");
        await One("LycanNatBear", "NatBearAnimal", 20, "panel_nat_animal");
        await One("LycanAcqTiger", "", 14, "panel_tiger_fullmoon");
        await One("LycanNatBoar", "NatBoarHybrid", 3, "panel_boar");
        await One("LycanAcqRat", "", 8, "panel_rat");
        GetTree().Quit(0);
    }

    /// <summary>
    /// --capture-lycan-real dir: with the real module (the rebuilt tester one: fork_form, polymorph 170-174, feats 28470-28472 and the
    /// zh_lyc_shift script all inside it), gives the character a lycanthrope template and presses the three form buttons as the panel does
    /// (use-feat), then reports the form, appearance, size and strength after each and shoots it.
    /// </summary>
    async Task CaptureLycanReal(string dir)
    {
        System.IO.Directory.CreateDirectory(dir);
        Settings.Current.Gameplay.PauseOnFocusLoss = false;
        Settings.Current.Gameplay.HideClassPanelNotice = true;
        await Wait(2.0);
        if (_server?.World is not { } w || w.Get(_session.ControlledId) is not Creature pc) { GD.Print("[lycan-real] no world"); GetTree().Quit(1); return; }
        string animal = _args.GetValueOrDefault("lycan-animal", "Wolf"), kind = _args.GetValueOrDefault("lycan-kind", "Acq");
        GD.Print($"[lycan-real] table rows {w.Resources.TwoDA("fork_form").RowCount}, feat 28470 {w.Resources.TwoDA("feat").Get(28470, "LABEL")}, script {(w.Resources.Read("zh_lyc_shift", ResType.Ncs) != null)}");
        pc.Locals.Strings[ForkTemplates.ListLocal] = "Lycan" + kind + animal;
        pc.Feats.AddRange([ClassPanels.FeatLycanHybrid, ClassPanels.FeatLycanAnimal, ClassPanels.FeatLycanHuman]);
        if (_args.ContainsKey("lycan-skill")) { try { pc.Skills[60] = 40; } catch (Exception e) { GD.Print("[lycan-real] skill: " + e.Message); } }   // Control Shape (skills.2da 60) high enough that every change succeeds
        if (_args.TryGetValue("lycan-body", out var body)) { pc.AppearanceType = int.Parse(body); await Wait(1.5); }   // hybrid heads exist only for some bodies (human 6, half-orc 5, elf 1 ...)
        var tf = w.Resources.TwoDA("feat"); var tsp = w.Resources.TwoDA("spells");
        GD.Print($"[lycan-real] classic {w.Module.Locals.Ints.GetValueOrDefault("OW_RULES_CLASSIC")} feat spell {tf.Get(28470, "SPELLID")} spells 21110 '{tsp.Get(21110, "Label")}' script '{tsp.Get(21110, "ImpactScript")}' templates '{pc.Locals.Strings.GetValueOrDefault(ForkTemplates.ListLocal)}'");
        int str = CreatureRules.AbilityScore(w, pc, 0);
        async Task Press(int feat, string name)
        {
            _session.Request("use-feat", new { feat });
            await Wait(2.5);
            GD.Print($"[lycan-real] {name}: form '{ForkForms.Current(pc)}' appearance {pc.AppearanceType} size {pc.Size} str {CreatureRules.AbilityScore(w, pc, 0)} (base {str}) hybridSkin '{pc.Locals.Strings.GetValueOrDefault("ZH_HYBRID")}' done '{pc.Locals.Strings.GetValueOrDefault("ZH_HYBRID_DONE")}' head {(pc.BodyParts.Length > 20 ? pc.BodyParts[20] : -1)} parts {pc.BodyParts.Length} head0 {pc.Locals.Ints.GetValueOrDefault("ZH_HEAD0")}");
            await Shot(dir, "real_" + name);
        }
        for (int round = 0; round < 3; round++)
        {
            await Press(ClassPanels.FeatLycanHybrid, "hybrid" + round);
            await Press(ClassPanels.FeatLycanAnimal, "animal" + round);
            await Press(ClassPanels.FeatLycanHuman, "human" + round);
        }
        GetTree().Quit(0);
    }
}
