using System.Text;
using System.Text.Json;
using Godot;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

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
        GetTree().Quit(0);
    }
}
