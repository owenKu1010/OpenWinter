using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Progression;

/// <summary>
/// What a class variant does beyond the feats it takes and gives (request 367; tabletop rules with the Variants system on,
/// see <see cref="ForkVariants"/>). Three kinds of slot (fork_vslot Kind) get an effect, once a taken variant replaces one:
/// <list type="bullet">
/// <item>SKILL: the class's skill table (cls_skill_*) changes. fork_variant optional columns: SkillTable (a table with
/// SkillIndex and ClassSkill like cls_skill_*, which takes the place of the class's whole table), SkillAdd (";" skill rows
/// that become class skills), SkillDrop (";" skill rows that stop being class skills; still bought at the cross-class price
/// when the table lists them). The creation and level-up screens ask <see cref="ProgressionRules.IsClassSkill(World, Creature, int, int)"/>.</item>
/// <item>CASTING: the spell progression changes. GainTable and KnownTable (columns; a table in the format of the class's
/// SpellGainTable and SpellKnownTable) replace those for the class: slots a day, the highest spell level, spells known.</item>
/// <item>SCRIPT: when the variant is taken, the script named by the module string OW_ON_VARIANT_ plus the variant's label (upper
/// case) runs with the creature as OBJECT_SELF, once, as the level that takes it is applied (<see cref="Taken"/>).</item>
/// </list>
/// Variants that do not replace such a slot change nothing here, and nothing happens off the tabletop rules or with the system off.
/// </summary>
public static class ForkVariantEffects
{
    public const string ScriptPrefix = "OW_ON_VARIANT_";

    /// <summary>The taken variants of the class that replace a slot of the kind (SKILL, CASTING, SCRIPT), with their fork_variant row.</summary>
    static List<(ClassVariant Variant, int Row)> Of(World w, Creature c, int cls, string kind)
    {
        var list = new List<(ClassVariant, int)>();
        if (!c.Locals.Strings.ContainsKey(ForkVariants.Local + cls)) return list;
        var replaced = ForkVariants.ReplacedSlots(w, c, cls);
        if (replaced.Count == 0) return list;
        var kinds = ForkVariants.Slots(w, cls).Where(s => s.Kind == kind).Select(s => s.Slot).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (kinds.Count == 0) return list;
        var t = w.Resources.TwoDA(ForkVariants.VariantTable);
        foreach (var label in ForkVariants.Taken(c, cls))
            if (ForkVariants.Find(w, label) is { } v && v.Replaces.Any(kinds.Contains))
                for (int r = 0; r < t.RowCount; r++)
                    if (t.Get(r, "Label").Trim().Equals(v.Label, StringComparison.OrdinalIgnoreCase)) { list.Add((v, r)); break; }
        return list;
    }

    static List<int> Skills(TwoDA t, int row, string column) =>
        t.Get(row, column).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => int.TryParse(s, out int v) ? v : -1).Where(v => v >= 0).ToList();

    /// <summary>Whether the variants make a skill a class skill (true), take that away (false), or say nothing (null).</summary>
    public static bool? ClassSkill(World w, Creature c, int cls, int skill)
    {
        var taken = Of(w, c, cls, "SKILL");
        if (taken.Count == 0) return null;
        var t = w.Resources.TwoDA(ForkVariants.VariantTable);
        bool? answer = null;
        foreach (var (_, row) in taken)
            if (t.Get(row, "SkillTable").Trim() is { Length: > 0 } name && name != "****")
            {
                var table = w.Resources.TwoDA(name.ToLowerInvariant());
                answer = false;
                for (int r = 0; r < table.RowCount; r++)
                    if (table.GetInt(r, "SkillIndex", -1) == skill && table.GetInt(r, "ClassSkill") == 1) answer = true;
            }
        foreach (var (_, row) in taken)
        {
            if (Skills(t, row, "SkillAdd").Contains(skill)) answer = true;
            if (Skills(t, row, "SkillDrop").Contains(skill)) answer = false;
        }
        return answer;
    }

    /// <summary>
    /// Whether ranks can be bought in the skill, when the variants' own skill table decides (null: the class's table does):
    /// the replacement table lists it (class or cross-class), or a variant adds it, or any class can use it.
    /// </summary>
    public static bool? Buyable(World w, Creature c, int cls, int skill)
    {
        var taken = Of(w, c, cls, "SKILL");
        var t = w.Resources.TwoDA(ForkVariants.VariantTable);
        bool? answer = null;
        foreach (var (_, row) in taken)
            if (t.Get(row, "SkillTable").Trim() is { Length: > 0 } name && name != "****")
            {
                var table = w.Resources.TwoDA(name.ToLowerInvariant());
                answer = false;
                for (int r = 0; r < table.RowCount; r++)
                    if (table.GetInt(r, "SkillIndex", -1) == skill) answer = true;
            }
        return answer;
    }

    /// <summary>
    /// The class's SpellGainTable or SpellKnownTable for this creature: a taken variant that replaces a CASTING slot and gives
    /// GainTable or KnownTable takes its place; otherwise the class's own.
    /// </summary>
    public static TwoDA CastTable(World w, Creature? c, int cls, string classColumn)
    {
        if (c != null)
        {
            string column = classColumn == "SpellKnownTable" ? "KnownTable" : "GainTable";
            var t = w.Resources.TwoDA(ForkVariants.VariantTable);
            foreach (var (_, row) in Of(w, c, cls, "CASTING"))
                if (t.Get(row, column).Trim() is { Length: > 0 } name && name != "****")
                    return w.Resources.TwoDA(name.ToLowerInvariant());
        }
        return Rules.CreatureRules.ClassTable(w, cls, classColumn);
    }

    /// <summary>Runs the variants' scripts for the labels a level took (see the class summary).</summary>
    public static void Taken(World w, Creature c, int cls, IEnumerable<string> labels)
    {
        if (w.Scripts == null) return;
        foreach (var label in labels)
            if (!c.IsDestroyed && w.Module.Locals.Strings.GetValueOrDefault(ScriptPrefix + label.Trim().ToUpperInvariant()) is { Length: > 0 } script
                && ForkVariants.Taken(c, cls).Contains(label, StringComparer.OrdinalIgnoreCase))
                w.Scripts.Run(script, c.Id);
    }
}
