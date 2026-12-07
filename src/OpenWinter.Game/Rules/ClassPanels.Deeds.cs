using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;

namespace OpenWinter.Game.Rules;

public static partial class ClassPanels
{
    /// <summary>
    /// The deeds classes ask for and how far each has come. A class is listed when the player has none of its levels, one of
    /// its prerequisites is a deed, and either everything else is met (<see cref="QuestOpen"/>) or a deed of it is already
    /// part done. A deed a script grants is left to the quest list when fork_questrow has a quest for the class.
    /// </summary>
    public static PanelGroup? ClassDeeds(World w, Creature pc)
    {
        if (!pc.IsPC) return null;
        var classes = w.Resources.TwoDA("classes");
        var quests = w.Resources.TwoDA("fork_questrow");
        var quested = Enumerable.Range(0, quests.RowCount).Select(r => quests.GetInt(r, "Class", 0)).Where(c => c > 0).ToHashSet();
        var rows = new List<PanelRow>();
        for (int cls = 0; cls < classes.RowCount; cls++)
        {
            if (!ProgressionRules.IsPlayerClass(w, cls) || CreatureRules.ClassLevel(pc, cls) > 0 || !AsksDeeds(w, cls)) continue;
            var conditions = ProgressionRules.Prerequisites(w, pc, cls);
            var deeds = conditions.Where(p => p.Row >= 0 && DeedTypes.Contains(p.Type) && !p.Waived
                && !(quested.Contains(cls) && p.Type == "DEED" && ForkDeedTable.Find(w, p.Param1) is { } d && d.Event.Equals("Script", StringComparison.OrdinalIgnoreCase))).ToList();
            if (deeds.Count == 0 || !QuestOpen(conditions) && !deeds.Any(p => Started(w, pc, p))) continue;
            rows.Add(Text("Class", "{0}", deeds.All(p => p.Met) ? PanelSeverity.Good : PanelSeverity.Normal, ProgressionRules.ClassName(w, cls)));
            foreach (var p in deeds) DeedRows(w, pc, p, rows);
        }
        return rows.Count > 0 ? new("class:deeds", "Class Deeds", rows) : null;
    }

    static bool AsksDeeds(World w, int cls)
    {
        string name = ForkPnpClassTables.PreReqTable(w, cls);
        if (name.Length == 0 || name == "****") return false;
        var t = w.Resources.TwoDA(name);
        for (int r = 0; r < t.RowCount; r++)
            if (DeedTypes.Contains(t.Get(r, "ReqType").ToUpperInvariant())) return true;
        return false;
    }

    static bool Started(World w, Creature pc, ClassPrerequisite p) => p.Type switch
    {
        "DEED" => pc.Locals.Ints.GetValueOrDefault(ForkDeedTable.Local(p.Param1) + ForkDeedTable.CountSuffix) > 0,
        "UNDERGROUND" => ForkDeeds.OrdealProgress(w, pc).Experience > 0,
        _ => false,
    };

    static void DeedRows(World w, Creature pc, ClassPrerequisite p, List<PanelRow> rows)
    {
        var row = p.Type == "DEED" ? ForkDeedTable.Find(w, p.Param1) : null;
        // A table row with words of its own says them; the engine's own conditions have their sentences already.
        string needs = row is { Text.Length: 0 } ? PlainNeeds(row.Event) : p.Text;
        rows.Add(Text("Deed asked", needs));
        bool never = p.Type == "DEED" && p.Param1.TrimStart().StartsWith('!');
        if (never) rows.Add(Text("Deed progress", p.Met ? "Still holds" : "No longer possible", p.Met ? PanelSeverity.Good : PanelSeverity.Warning));
        else if (!p.Met && row is { Count: > 1 })
            rows.Add(Text("Deed progress", "{0} / {1}", PanelSeverity.Normal,
                $"{pc.Locals.Ints.GetValueOrDefault(ForkDeedTable.Local(row.Deed) + ForkDeedTable.CountSuffix)}", $"{row.Count}"));
        else rows.Add(Text("Deed progress", p.Met ? "Done" : "Not done yet", p.Met ? PanelSeverity.Good : PanelSeverity.Normal));
        if (p.Type != "UNDERGROUND" || p.Met) return;
        var (xp, need, days, accompanied) = ForkDeeds.OrdealProgress(w, pc);
        rows.Add(Text("Underground experience this week", "{0} / {1}", PanelSeverity.Normal, $"{xp}", $"{need}"));
        rows.Add(Text("Days without sunlight", "{0} / {1}", PanelSeverity.Normal, $"{days}", $"{ForkDeeds.SunlessDays}"));
        if (accompanied) rows.Add(Text("Underground", "With companions or summons about, the underground tally starts over.", PanelSeverity.Warning));
    }

    static string PlainNeeds(string kind) => kind.ToLowerInvariant() switch
    {
        "script" => "Pass the trial or win the approval the class asks for.",
        "killtype" => "Slay a creature of the kind the class asks for.",
        "killcr" => "Slay a foe strong enough for the class.",
        "fighttype" => "Fight a creature of the kind the class asks for.",
        "savefail" => "Fail a saving throw of the kind the class asks for.",
        "died" => "Die as the class asks.",
        "craft" => "Make the item the class asks for.",
        "hoardvalue" => "Carry the wealth the class asks for.",
        _ => "Do the deed the class asks for.",
    };
}
