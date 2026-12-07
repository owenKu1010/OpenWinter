using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;

namespace OpenWinter.Game.Rules;

public static partial class ClassPanels
{
    public const string QuestLedgerTag = "ZH_QUEST_LEDGER";

    /// <summary>
    /// Class quests (request 551 / 570): one entry per row of fork_questrow. The ledger item (ZH_QUEST_LEDGER) keeps ZQ_&lt;quest&gt;
    /// (0 not taken, 1 under way, 2 done) and ZQS_&lt;quest&gt; (steps done). A row shows when its Class is 0, the character has
    /// levels of it, or it meets the class's other prerequisites; its button (the Feat column) is the quest's way in, and the
    /// Done feat marks it finished. Progress is one talk string cut at "|": not taken, under way, conditions met, done.
    /// </summary>
    public static PanelGroup? ClassQuests(World w, Creature pc)
    {
        var table = w.Resources.TwoDA("fork_questrow");
        if (table.RowCount == 0) return null;
        var ledger = w.System<InventorySystem>().FindByTag(pc, QuestLedgerTag);
        var rows = new List<PanelRow>();
        for (int i = 0; i < table.RowCount; i++)
        {
            int Cell(string column, int none) => int.TryParse(table.Get(i, column), out int v) ? v : none;   // "****" is none
            string quest = table.Get(i, "Quest").ToLowerInvariant();
            if (quest.Length == 0 || quest == "****") continue;
            int cls = Cell("Class", 0);
            if (cls > 0 && CreatureRules.ClassLevel(pc, cls) <= 0 && !MeetsOtherPrerequisites(w, pc, cls)) continue;
            int state = ledger?.Locals.Ints.GetValueOrDefault("ZQ_" + quest) ?? 0, steps = ledger?.Locals.Ints.GetValueOrDefault("ZQS_" + quest) ?? 0;
            int need = Cell("Steps", 0), doneFeat = Cell("Done", -1), button = Cell("Feat", -1), needFeat = Cell("NeedFeat", -1);
            bool done = state >= 2 || doneFeat >= 0 && Has(w, pc, doneFeat);
            int stage = done ? 3 : state == 1 && need > 0 && steps >= need ? 2 : state == 1 ? 1 : 0;
            var texts = Tlk(w, Cell("Progress", -1), "").Split('|');
            string progress = texts.Length > stage ? texts[stage].Trim() : "";
            rows.Add(Text("Quest", "{0}", done ? PanelSeverity.Good : PanelSeverity.Normal, Tlk(w, Cell("Title", -1), quest)));
            if (Tlk(w, Cell("Desc", -1), "") is { Length: > 0 } desc) rows.Add(Text("Quest goal", "{0}", PanelSeverity.Normal, desc));
            if (progress.Length > 0) rows.Add(Text("Quest progress", "{0}", stage == 2 ? PanelSeverity.Good : PanelSeverity.Normal, progress));
            if (!done && state == 1 && need > 1) rows.Add(Text("Quest steps", "{0} / {1}", PanelSeverity.Normal, $"{Math.Min(steps, need)}", $"{need}"));
            if (!done && button >= 0 && (needFeat < 0 || Has(w, pc, needFeat)))
                rows.Add(new(PanelRowKind.Action, "Go to the trial") { Feat = button, NoDrag = true });
        }
        return rows.Count > 0 ? new("class:quests", "Class Quests", rows) : null;
    }

    /// <summary>
    /// Whether the creature meets every prerequisite of the class except the rules of the class itself (level cap, class count...)
    /// and the deeds: a deed is what the quest is there to give, so one still missing must not hide the quest.
    /// </summary>
    static bool MeetsOtherPrerequisites(World w, Creature pc, int cls) => QuestOpen(ProgressionRules.Prerequisites(w, pc, cls));

    static readonly HashSet<string> DeedTypes = ["DEED", "BLADEDUEL", "ILLITHIDSLAIN", "UNDERGROUND", "UNLIFESCAR"];

    public static bool QuestOpen(IEnumerable<ClassPrerequisite> conditions) =>
        conditions.Where(p => (p.Row >= 0 || p.Source is "table" or "character") && !DeedTypes.Contains(p.Type)).All(p => p.Met || p.Waived || p.GroupMet);
}
