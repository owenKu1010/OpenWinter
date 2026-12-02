using System.Text.Json;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Progression;

/// <summary>
/// The class planner's request (职业规划器规格.md §4.2): "classplan" with { plan: <see cref="ClassPlanFile"/> JSON,
/// selected: level index, auto: fill the selected level from the class package } answers "classplan-result": a short
/// line per level, the targets, the end state, and the full options only for the selected level. Works on copies, never
/// on the world. Plans are saved by the client in its own user folder (<see cref="ClassPlanner.Save"/>), not here: on a
/// server that isn't the player's machine the files would land on the server.
/// </summary>
public static class ClassPlanRequests
{
    [ClientRequest("classplan")]
    static void Plan(Request r) => r.World.Output?.Notify("classplan-result", r.Player, Answer(r.World, r.Player, r.Data), r.Player);

    /// <summary>
    /// The "classplan-result" payload. <paramref name="player"/> is the existing character a plan without a new
    /// character starts from (null on the character creation screen). <c>selected</c> may be the plan's level count:
    /// the level after the last one, for the class list when a level is added.
    /// </summary>
    public static object Answer(World w, Creature? player, JsonElement data)
    {
        var plan = data.ValueKind == JsonValueKind.Object && data.TryGetProperty("plan", out var p) ? ClassPlanFile.FromJson(p) : new ClassPlanFile();
        int selected = data.ValueKind == JsonValueKind.Object && data.TryGetProperty("selected", out var s) && s.TryGetInt32(out int sel) ? sel : -1;
        if (selected < -1 || selected > plan.Levels.Count) selected = -1;
        bool auto = data.ValueKind == JsonValueKind.Object && data.TryGetProperty("auto", out var a) && a.ValueKind == JsonValueKind.True;
        if (plan.NewStart is { } n && (n.Race < 0 || n.Race >= w.Resources.TwoDA("racialtypes").RowCount))
            return new { startErrors = new[] { new { code = "race", message = "Choose a race." } } };

        var result = ClassPlanner.Run(w, plan, player, selected);
        LevelChoice? filled = null;
        if (auto && selected >= 0 && selected < result.Levels.Count && result.Levels[selected].Before is { } before
            && ProgressionRules.ClassExists(w, plan.Levels[selected].Class))
        {
            filled = PackageBuilder.Complete(w, before, plan.Levels[selected], player: true);
            plan.Levels[selected] = filled;
            result = ClassPlanner.Run(w, plan, player, selected);
        }
        var row = selected >= 0 && selected < result.Levels.Count ? result.Levels[selected] : null;
        // The state the selected level is taken from: its own, or the end for the level after the last.
        var from = row?.Before ?? (selected == plan.Levels.Count && result.StartErrors.Count == 0 ? result.End : null);
        return new
        {
            startErrors = Errors(result.StartErrors),
            start = player != null && plan.NewStart == null ? new { level = player.TotalLevel, planLevel = plan.ExistingLevel } : null,
            levels = result.Levels.Select(l => new
            {
                index = l.Index,
                level = l.CharacterLevel,
                @class = l.Class,
                classLevel = l.ClassLevel,
                ok = l.Ok,
                errors = Errors(l.Errors),
                afterBroken = l.AfterBrokenLevel,
                skillPointsLeft = l.SkillPointsLeft,
            }).ToArray(),
            targets = result.Targets.Select(t => new
            {
                @class = t.Class,
                label = t.Label,
                labelMismatch = t.LabelMismatch,
                earliestLevel = t.EarliestLevel,
                missing = Errors(t.MissingAtEnd),
                script = Errors(t.ScriptConditions),
                minimumLevel = t.MinimumLevel,
                requirements = t.Requirements.Select(q => new { kind = q.Kind, key = q.Key, need = q.Need, have = q.Have, met = q.Met, text = q.Text }).ToArray(),
            }).ToArray(),
            end = result.StartErrors.Count == 0 ? Stats(w, result.End) : null,
            selected,
            plan = row?.Plan is { } lp ? ChargenData.Plan(w, lp, filled) : null,
            classes = from != null ? Classes(w, from) : null,
        };
    }

    static object[] Errors(IEnumerable<RuleError> errors) => errors.Select(e => (object)new { code = e.Code, message = e.Message }).ToArray();

    static object Stats(World w, Creature c) => new
    {
        level = c.TotalLevel,
        classes = c.Classes.Select(k => new { id = k.Class, level = k.Level }).ToArray(),
        abilities = Enumerable.Range(0, 6).Select(i => CreatureRules.AbilityScore(w, c, i, baseOnly: true)).ToArray(),
        bab = CreatureRules.BaseAttackBonus(w, c),
        fortitude = CreatureRules.BaseSave(w, c, 1),
        reflex = CreatureRules.BaseSave(w, c, 2),
        will = CreatureRules.BaseSave(w, c, 3),
        feats = c.Feats.ToArray(),
        ranks = c.Skills.ToArray(),
    };

    /// <summary>Every player class (and every class the state has) with whether it can be taken from this state; script variables not checked.</summary>
    static object[] Classes(World w, Creature c)
    {
        var table = w.Resources.TwoDA("classes");
        return Enumerable.Range(0, table.RowCount).Where(cls => ProgressionRules.IsPlayerClass(w, cls) || CreatureRules.ClassLevel(c, cls) > 0)
            .Select(cls =>
            {
                var errors = ProgressionRules.ClassErrors(w, c, cls, true, checkVariables: false);
                return (object)new { id = cls, level = CreatureRules.ClassLevel(c, cls), available = errors.Count == 0, reasons = errors.Select(e => e.Message).ToArray() };
            }).ToArray();
    }
}
