using Godot;
using OpenWinter.Game.Objects;
using OpenWinter.Game;
using OpenWinter.Game.Rules;

namespace OpenWinter.Client;

public partial class Main
{
    /// <summary>
    /// Part of --capture-class-panel: checks the panels against the game's real data (the test fixtures only have the base game's):
    /// every feat a panel names is a row of feat.2da, a feat that is used casts a spell that has a script, every class the reminder
    /// lists is a row of classes.2da, and with every fork feat given each panel shows up and none throws. Writes class_panel_wiring.txt.
    /// The character's feats are put back afterwards.
    /// </summary>
    void CheckClassPanelWiring(World w, Creature pc, string dir)
    {
        var feats = w.Resources.TwoDA("feat");
        var spells = w.Resources.TwoDA("spells");
        var classes = w.Resources.TwoDA("classes");
        var lines = new List<string>();
        bool FeatRow(int f) => f >= 0 && f < feats.RowCount && feats.Get(f, "LABEL") is { Length: > 0 } l && l != "****";

        // Feats the panels name.
        var owners = new[] { typeof(ClassPanels), typeof(OpenWinter.Game.Combat.ForkClassRules), typeof(OpenWinter.Game.Combat.ForkPsiClassRules),
            typeof(OpenWinter.Game.Combat.ForkRogueClassRules), typeof(OpenWinter.Game.Combat.ForkStack), typeof(OpenWinter.Game.Combat.KensaiRules),
            typeof(OpenWinter.Game.Combat.OccultSlayerRules), typeof(OpenWinter.Game.Combat.SoulbowRules), typeof(ForkDragons), typeof(ForkSpellthief),
            typeof(OpenWinter.Game.Combat.ForkCompanion), typeof(ForkIncantatrix), typeof(ForkMetaMagic) };
        lines.Add("== feats the panels name that feat.2da lacks");
        int named = 0, missing = 0;
        foreach (var t in owners)
            foreach (var fi in t.GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static))
            {
                if (!fi.IsLiteral || fi.FieldType != typeof(int) || !fi.Name.StartsWith("Feat")) continue;
                int f = (int)fi.GetRawConstantValue()!;
                if (f < 0) continue;
                named++;
                if (!FeatRow(f)) { missing++; lines.Add($"  {t.Name}.{fi.Name} = {f}"); }
            }
        lines.Add($"  ({named} named, {missing} missing)");

        // Every fork feat at once: each panel shows up, none throws, and each row's feat is real and, if used, casts a scripted spell.
        var before = pc.Feats.ToList();
        var all = Enumerable.Range(0, feats.RowCount).Where(f => f >= 19000 && FeatRow(f)).ToList();
        pc.Feats.AddRange(all.Where(f => !pc.Feats.Contains(f)));
        lines.Add($"== panels with all {all.Count} fork feats");
        foreach (var source in ClassPanels.Sources)
        {
            string name = source.Method.Name;
            try
            {
                if (source(w, pc) is not { } g) { lines.Add($"  {name}: nothing"); continue; }
                var bad = new List<string>();
                foreach (var r in g.Rows)
                {
                    if (r.Feat < 0) continue;
                    if (!FeatRow(r.Feat)) { bad.Add($"'{r.Label}' feat {r.Feat} not in feat.2da"); continue; }
                    if (r.Kind is PanelRowKind.Action or PanelRowKind.Toggle && feats.GetInt(r.Feat, "SPELLID", -1) is var sp)
                    {
                        if (sp < 0) bad.Add($"'{r.Label}' feat {r.Feat} has no SPELLID (fine for an attack feat)");
                        else if (spells.Get(sp, "ImpactScript") is not { Length: > 0 } s || s == "****") bad.Add($"'{r.Label}' spell {sp} has no script");
                    }
                }
                string emblem = ClassPanels.Emblem(w, g);
                bool drawn = UI.CharGen.ChargenModel.Icon(_session.Content, emblem) != null;
                lines.Add($"  {name}: {g.Id} {g.Rows.Count} rows, emblem '{emblem}'{(emblem.Length > 0 && !drawn ? " (texture missing)" : "")}" + (bad.Count > 0 ? "\n    " + string.Join("\n    ", bad) : ""));
            }
            catch (Exception e) { lines.Add($"  {name}: THREW {e.GetType().Name}: {e.Message}"); }
        }
        // Every class once, with every fork feat: a class still locked then has a panel that shows nothing even with all its feats (or its name does not match its group).
        {
            var all1 = new List<OpenWinter.Game.Objects.CreatureClass>();
            for (int i = 0; i < classes.RowCount; i++) if (!pc.Classes.Any(c => c.Class == i)) { var c = new OpenWinter.Game.Objects.CreatureClass { Class = i, Level = 1 }; pc.Classes.Add(c); all1.Add(c); }
            var groups = ClassPanels.Describe(w, pc);
            lines.Add("== classes still locked with every class and every fork feat (a name that matches no group, or a class whose panel is only switches)");
            foreach (var g in groups.Where(g => g.Id.StartsWith(ClassPanels.LockedPrefix))) lines.Add($"  {g.Title}");
            lines.Add($"  ({groups.Count(g => g.Id.StartsWith(ClassPanels.LockedPrefix))} locked of {groups.Count} groups)");
            foreach (var c in all1) pc.Classes.Remove(c);
        }
        pc.Feats.Clear(); pc.Feats.AddRange(before);

        // The classes the reminder lists.
        static string Key(string s) => new([.. s.ToLowerInvariant().Where(char.IsLetterOrDigit)]);
        var labels = Enumerable.Range(0, classes.RowCount).Select(i => Key(classes.Get(i, "Label"))).ToHashSet();
        var englishNames = Enumerable.Range(0, classes.RowCount).Select(i => classes.GetInt(i, "Name", -1))
            .Where(s => s >= 0).Select(s => Key(w.Resources.TlkString(unchecked((uint)s)))).ToHashSet();
        lines.Add("== listed classes not found in this module's classes.2da (new classes appear after the module is rebuilt; Lycanthropy and True Dragon are not class rows)");
        foreach (var c in ClassPanels.CoveredClasses)
            if (c is not ("Lycanthropy" or "True Dragon") && !labels.Contains(Key(c)) && !englishNames.Contains(Key(c))) lines.Add($"  {c}");

        // The spells whose running effect a panel looks for.
        lines.Add("== spells the prc35 panel watches");
        foreach (int sp in new[] { 19990, 20125, 20132 })
            lines.Add($"  {sp}: {spells.Get(sp, "Label")} script={spells.Get(sp, "ImpactScript")}");

        System.IO.File.WriteAllLines(System.IO.Path.Combine(dir, "class_panel_wiring.txt"), lines);
        GD.Print($"[class-panel] wiring: {missing} missing feats; see class_panel_wiring.txt");
    }

    /// <summary>
    /// One shot per class panel, as a player of only that class would see it: the character keeps the base game's feats and gets just the
    /// feats the group's rows use (found by giving every fork feat once and reading each group). Shots go to dir/per_class.
    /// </summary>
    async Task ShootEachClassAlone(World w, Creature pc, string dir)
    {
        string sub = System.IO.Path.Combine(dir, "per_class");
        System.IO.Directory.CreateDirectory(sub);
        var feats = w.Resources.TwoDA("feat");
        var before = pc.Feats.ToList();
        var baseFeats = before.Where(f => f < 19000).ToList();
        pc.Feats.AddRange(Enumerable.Range(19000, Math.Max(0, feats.RowCount - 19000)).Where(f => !pc.Feats.Contains(f)));
        var mine = new Dictionary<string, int[]>();
        foreach (var g in ClassPanels.Describe(w, pc)) mine[g.Id] = [.. g.Rows.Where(r => r.Feat >= 0).Select(r => r.Feat).Distinct()];
        foreach (var (id, rowFeats) in mine)
        {
            if (id is "class:switches" or "class:stack") continue;
            pc.Feats.Clear(); pc.Feats.AddRange(baseFeats); pc.Feats.AddRange(rowFeats);
            if (ClassPanels.Describe(w, pc).FirstOrDefault(g => g.Id == id) is not { } alone) { GD.Print($"[class-panel] {id}: not shown with only its own feats"); continue; }
            ClassPanel.Receive(System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(ClassPanels.Wire(w, pc))).RootElement);
            if (!ClassPanel.Visible) ClassPanel.Toggle();
            await Wait(0.5);
            await Shot(sub, id.Replace(':', '_'));
        }
        pc.Feats.Clear(); pc.Feats.AddRange(before);
    }
}
