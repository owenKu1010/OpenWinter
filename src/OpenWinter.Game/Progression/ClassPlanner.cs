using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Progression;

/// <summary>
/// A class plan: where it starts (an existing character or a new one) and the levels the player lays out after it,
/// with the classes the player is aiming for. Saved as JSON in the user folder, never in a character or a saved game.
/// </summary>
public sealed class ClassPlanFile
{
    public const int CurrentVersion = 1;
    public int Version = CurrentVersion;
    public string Name = "";
    /// <summary>The module the plan was made in (its class tables decide what the rows mean).</summary>
    public string Module = "";
    /// <summary>The start is a character that already exists (its name, for the player); null when <see cref="NewStart"/> is used.</summary>
    public string? ExistingName;
    /// <summary>The character level the existing character had when the plan was made.</summary>
    public int ExistingLevel;
    /// <summary>A character not created yet: identity and starting abilities (its Level is ignored; <see cref="Levels"/>[0] is level 1).</summary>
    public NewCharacter? NewStart;
    public List<LevelChoice> Levels = new();
    public List<ClassRef> Targets = new();

    public JsonObject ToJson()
    {
        var o = new JsonObject
        {
            ["version"] = Version, ["name"] = Name, ["module"] = Module,
            ["levels"] = new JsonArray(Levels.Select(l => (JsonNode?)JsonSerializer.SerializeToNode(l.ToJson())).ToArray()),
            ["targets"] = new JsonArray(Targets.Select(t => (JsonNode?)new JsonObject { ["row"] = t.Row, ["label"] = t.Label }).ToArray()),
        };
        if (NewStart != null) o["newCharacter"] = JsonSerializer.SerializeToNode(NewStart.ToJson());
        else o["existing"] = new JsonObject { ["name"] = ExistingName ?? "", ["level"] = ExistingLevel };
        return o;
    }

    public static ClassPlanFile FromJson(JsonElement e)
    {
        var p = new ClassPlanFile();
        if (e.ValueKind != JsonValueKind.Object) return p;
        p.Version = LevelChoice.Int(e, "version", 0);
        p.Name = LevelChoice.Str(e, "name");
        p.Module = LevelChoice.Str(e, "module");
        if (e.TryGetProperty("newCharacter", out var n) && n.ValueKind == JsonValueKind.Object) p.NewStart = NewCharacter.FromJson(n);
        else if (e.TryGetProperty("existing", out var x))
        {
            p.ExistingName = LevelChoice.Str(x, "name");
            p.ExistingLevel = LevelChoice.Int(x, "level", 0);
        }
        if (e.TryGetProperty("levels", out var levels) && levels.ValueKind == JsonValueKind.Array)
            foreach (var l in levels.EnumerateArray().Take(ClassPlanner.MaxLevels)) p.Levels.Add(LevelChoice.FromJson(l));
        if (e.TryGetProperty("targets", out var targets) && targets.ValueKind == JsonValueKind.Array)
            foreach (var t in targets.EnumerateArray().Take(32)) p.Targets.Add(new(LevelChoice.Int(t, "row", -1), LevelChoice.Str(t, "label")));
        return p;
    }
}

/// <summary>A classes.2da row as a plan keeps it: the row and its Label, so a changed class table can be noticed.</summary>
public readonly record struct ClassRef(int Row, string Label);

/// <summary>One planned level after it was worked out.</summary>
public sealed class PlannedLevel
{
    /// <summary>Index into the plan's levels.</summary>
    public int Index;
    public int CharacterLevel, Class, ClassLevel;
    public readonly List<RuleError> Errors = new();
    public bool Ok => Errors.Count == 0;
    /// <summary>An earlier level is broken, so this one is worked out on top of a level the game wouldn't allow.</summary>
    public bool AfterBrokenLevel;
    public int SkillPointsLeft;
    /// <summary>The full options; kept only for the selected level (40 levels of option lists are too much to send).</summary>
    public LevelPlan? Plan;
    /// <summary>The state this level is taken from (not part of the world); kept only for the selected level.</summary>
    public Creature? Before;
}

/// <summary>Where a target class stands along the plan.</summary>
public sealed class TargetStatus
{
    public int Class;
    public string Label = "";
    /// <summary>The class row's Label no longer matches the one saved (the module's class table changed); nothing guessed.</summary>
    public bool LabelMismatch;
    /// <summary>The character level at which the class can first be taken (-1: not within the plan).</summary>
    public int EarliestLevel = -1;
    /// <summary>What is still missing at the end of the plan (the engine's checks, script variables left out).</summary>
    public readonly List<RuleError> MissingAtEnd = new();
    /// <summary>Script-variable (VAR) conditions the class has that fail with the start's variables: the player must check them.</summary>
    public readonly List<RuleError> ScriptConditions = new();
    /// <summary>The class's conditions at the end of the plan, with the figures where there are any.</summary>
    public readonly List<RequirementStatus> Requirements = new();
    /// <summary>
    /// A lower bound on the character level the class can be taken at, from single conditions alone (skill ranks at
    /// level + 3, base attack +1 a level, spell level L at caster level 2L - 1); skill points and feat slots not counted.
    /// </summary>
    public int MinimumLevel = 1;
}

/// <summary>
/// One condition of a class (<see cref="ProgressionRules.Prerequisites"/>) at a state: <see cref="Have"/> the figure the
/// state has where the condition is a number (skill ranks, base attack, base save, spell level, a group's count),
/// <see cref="Met"/> null when the planner can't tell (script variables; things only a player has done or learnt that the
/// copy doesn't show).
/// </summary>
public readonly record struct RequirementStatus(string Kind, string Key, int Need, int? Have, bool? Met, string Text);

public sealed class ClassPlanResult
{
    public readonly List<PlannedLevel> Levels = new();
    public readonly List<TargetStatus> Targets = new();
    /// <summary>The state after the last level (not part of the world).</summary>
    public Creature End = new();
    /// <summary>Errors about the start itself (unknown race, existing character over the plan's limit...).</summary>
    public readonly List<RuleError> StartErrors = new();
}

/// <summary>
/// Works out a class plan level by level on detached copies (<see cref="ProgressionRules.Plan"/> chained on its own
/// <see cref="LevelPlan.After"/>), never touching the world. PlannerFeasibilityTests checks that the chain lands where
/// the real level-up does (职业规划器规格.md §5).
/// </summary>
public static partial class ClassPlanner
{
    public const int MaxLevels = 60;

    /// <summary>The start of a plan for an existing character: a detached copy and its unspent skill points.</summary>
    public static (Creature Start, int SkillPoints) FromExisting(Creature c) =>
        (ProgressionRules.Snapshot(c), (int)c.Template.GetInt("SkillPoints"));

    /// <summary>The start of a plan for a character not created yet (level 0; the plan's first level is level 1).</summary>
    public static (Creature Start, int SkillPoints) FromNew(World w, NewCharacter n) => (ChargenRequests.Blank(w, n), 0);

    /// <summary>
    /// Works out every level. Broken levels are kept as the player laid them out, reported, and the later levels are
    /// worked out on top of them. Script variables (VAR prerequisites) are not checked while planning; targets list them
    /// separately.
    /// </summary>
    /// <param name="selected">The level whose full options are kept (-1: none).</param>
    public static ClassPlanResult Run(World w, Creature start, int skillPoints, IReadOnlyList<LevelChoice> levels,
        IReadOnlyList<ClassRef> targets, int selected = -1, bool player = true)
    {
        var result = new ClassPlanResult();
        var classes = w.Resources.TwoDA("classes");
        var states = new List<Creature> { start };
        var cur = start;
        int left = skillPoints;
        bool broken = false;
        for (int i = 0; i < levels.Count && i < MaxLevels; i++)
        {
            var p = ProgressionRules.Plan(w, cur, levels[i], player, carriedSkillPoints: left, checkVariables: false);
            var row = new PlannedLevel
            {
                Index = i, Class = levels[i].Class, AfterBrokenLevel = broken,
                CharacterLevel = cur.TotalLevel + 1, ClassLevel = p.NewClassLevel,
                Plan = i == selected ? p : null,
                Before = i == selected ? cur : null,
            };
            row.Errors.AddRange(p.Errors);
            result.Levels.Add(row);
            if (p.Errors.Count > 0 && p.Errors.All(e => e.Code == "class" && e.Message == "Choose a class."))
            {
                // No class chosen: nothing to build the next level on.
                broken = true;
                row.SkillPointsLeft = left;
                states.Add(cur);
                continue;
            }
            broken |= !p.Ok;
            cur = p.After;
            left = p.SkillPointsLeft;
            row.SkillPointsLeft = Math.Max(0, left);
            states.Add(cur);
        }
        result.End = cur;

        foreach (var t in targets)
        {
            var s = new TargetStatus { Class = t.Row, Label = t.Label };
            string label = t.Row >= 0 && t.Row < classes.RowCount ? classes.Get(t.Row, "Label") : "";
            s.LabelMismatch = !string.Equals(label, t.Label, StringComparison.OrdinalIgnoreCase);
            result.Targets.Add(s);
            if (s.LabelMismatch) continue;
            for (int k = 0; k < states.Count; k++)
            {
                // A state reached over a broken level doesn't count: the game wouldn't get there.
                if (k > 0 && (result.Levels[k - 1].AfterBrokenLevel || !result.Levels[k - 1].Ok)) break;
                if (ProgressionRules.ClassErrors(w, states[k], t.Row, player, checkVariables: false).Count == 0)
                {
                    s.EarliestLevel = states[k].TotalLevel + 1;
                    break;
                }
            }
            s.MissingAtEnd.AddRange(ProgressionRules.ClassErrors(w, cur, t.Row, player, checkVariables: false));
            s.Requirements.AddRange(Requirements(w, cur, t.Row, player));
            s.MinimumLevel = MinimumLevel(w, t.Row);
            // Script variables that keep the class away now (the start's variables; a new character has none).
            s.ScriptConditions.AddRange(ProgressionRules.Prerequisites(w, start, t.Row, player, checkVariables: true)
                .Where(p => p.Check == PrerequisiteCheck.Script && p.Blocks)
                .Select(p => new RuleError(p.Code, p.Text)));
        }
        return result;
    }

    /// <summary>
    /// The class's conditions at a state, as the engine's check measures them: every row of its prerequisite table (a
    /// group as one line), and the rules of the class itself only while they keep the level away.
    /// </summary>
    public static List<RequirementStatus> Requirements(World w, Creature c, int cls, bool player = true)
    {
        var list = new List<RequirementStatus>();
        foreach (var p in ProgressionRules.Prerequisites(w, c, cls, player, checkVariables: false))
        {
            RequirementStatus status;
            if (p.Row < 0)
            {
                if (!p.Blocks) continue;
                status = new(p.Type.ToLowerInvariant(), "", p.Need, null, false, p.Text);
            }
            else if (p.Check == PrerequisiteCheck.None) continue;
            else if (p.Type == "VAR")
            {
                if (ScriptRow(w, c, p) is not { } v) continue;
                status = v;
            }
            else if (p.Group.Length > 0)
                status = new("group", p.Group, p.GroupNeed, p.GroupNeed > 1 ? p.GroupHave : null, p.GroupMet, p.Text);
            else
            {
                bool? met = p.Met;
                // A copy is not a player, so what is only asked of players is waived on it: met if the copy shows it, else unknown.
                if (p.Waived && p.Check == PrerequisiteCheck.Engine)
                {
                    if (!player || !PlayersOnly.Contains(p.Type)) continue;
                    if (!p.Met) met = null;
                }
                string kind = p.Type switch { "ARCSPELL" => "arcane", "DIVSPELL" => "divine", _ => p.Type.ToLowerInvariant() };
                status = new(kind, p.Param1, p.Need, Counted.Contains(p.Type) ? p.Have : null, met, p.Text);
            }
            if (!list.Any(x => x.Text == status.Text)) list.Add(status);
        }
        return list;
    }

    /// <summary>The ReqTypes whose figures are worth showing as "have / need".</summary>
    static readonly HashSet<string> Counted = new()
        { "SKILL", "BAB", "SAVE", "ARCSPELL", "SPELL", "DIVSPELL", "SPELLDESC", "SCHOOLSPELLS", "PSILEVEL", "ABILITY", "DR", "LANGPICK" };

    static readonly HashSet<string> PlayersOnly = new() { "LANG", "LANGPICK", "UNLIFESCAR", "BLADEDUEL", "ILLITHIDSLAIN", "UNDERGROUND" };

    /// <summary>
    /// A VAR row on a copy, where no script runs. PRC's spell-level variables are worked out from the copy; its power and
    /// sneak attack ones and a class's own scripted conditions are left to the player; other variables get no line here
    /// (<see cref="TargetStatus.ScriptConditions"/> reports the ones in the way).
    /// </summary>
    static RequirementStatus? ScriptRow(World w, Creature c, ClassPrerequisite p)
    {
        if (!p.Param1.StartsWith("PRC_", StringComparison.OrdinalIgnoreCase) || p.Param1.StartsWith("PRC_Allow", StringComparison.OrdinalIgnoreCase))
            return null;
        var m = PrcVariable().Match(p.Param1);
        if (!m.Success) return new("script", p.Param1, 0, null, null, "Has more conditions of its own: see the class's description.");
        int level = int.Parse(m.Groups[2].Value);
        RequirementStatus Spell(string kind, bool arcane, bool divine, string text)
        {
            int have = ProgressionRules.HighestSpellLevel(w, c, arcane, divine);
            return new(kind, "", level, have, have >= level, text);
        }
        return m.Groups[1].Value.ToUpperInvariant() switch
        {
            "ARCSPELL" => Spell("arcane", true, false, $"Requires the ability to cast level {level} arcane spells."),
            "DIVSPELL" => Spell("divine", false, true, $"Requires the ability to cast level {level} divine spells."),
            "ALLSPELL" => Spell("spell", false, false, $"Requires the ability to cast level {level} spells."),
            "PSIPOWER" => new("power", "", level, null, null, $"Requires the ability to manifest level {level} powers."),
            _ => new("sneak", "", level, null, null, $"Requires sneak attack +{level}d6."),
        };
    }

    [GeneratedRegex(@"^PRC_(ArcSpell|DivSpell|AllSpell|PsiPower|SneakLevel)(\d)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PrcVariable();

    /// <summary>See <see cref="TargetStatus.MinimumLevel"/>. Saves aren't counted (feats raise them by any amount).</summary>
    public static int MinimumLevel(World w, int cls)
    {
        // Levels the character must have before it, then the class's own level.
        int before = ProgressionRules.IsPrestige(w, cls) ? 1 : 0;
        foreach (var r in ProgressionRules.Requirements(w, cls))
            before = Math.Max(before, r.Kind switch
            {
                "skill" => r.Value - 3,
                "bab" => r.Value,
                "arcane" or "spell" or "divine" when r.Value > 0 => 2 * r.Value - 1,
                _ => 0,
            });
        return before + 1;
    }

    /// <summary>Runs a saved plan from its own start (a new character), or from an existing character.</summary>
    public static ClassPlanResult Run(World w, ClassPlanFile plan, Creature? existing = null, int selected = -1, bool player = true)
    {
        Creature start; int points;
        if (plan.NewStart != null) (start, points) = FromNew(w, plan.NewStart);
        else if (existing != null) (start, points) = FromExisting(existing);
        else
        {
            var r = new ClassPlanResult();
            r.StartErrors.Add(new("start", "This plan starts from an existing character; choose the character."));
            return r;
        }
        return Run(w, start, points, plan.Levels, plan.Targets, selected, player);
    }

    // ---- Saving ----------------------------------------------------------------------------

    /// <summary>Where plans live: classplans/ in the user folder (the sandbox in development runs).</summary>
    public static string Folder(World w) => Path.Combine(w.System<PersistenceSystem>().UserRoot, "classplans");

    /// <summary>A file name for a plan name: letters, digits, CJK and a few marks kept, the rest replaced.</summary>
    public static string FileName(string name)
    {
        var chars = name.Trim().Select(ch => char.IsLetterOrDigit(ch) || ch is '-' or '_' or ' ' ? ch : '_').ToArray();
        var s = new string(chars).Trim();
        if (s.Length == 0) s = "plan";
        if (s.Length > 60) s = s[..60];
        return s + ".json";
    }

    public static string Save(string folder, ClassPlanFile plan)
    {
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, FileName(plan.Name));
        string tmp = path + ".tmp";
        File.WriteAllText(tmp, plan.ToJson().ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        File.Move(tmp, path, overwrite: true);
        return path;
    }

    /// <summary>Reads a plan; null when the file is missing or not a plan.</summary>
    public static ClassPlanFile? Load(string path)
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            var p = ClassPlanFile.FromJson(doc.RootElement);
            return p.Version is >= 1 and <= ClassPlanFile.CurrentVersion ? p : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }

    /// <summary>The saved plans (file paths), newest first.</summary>
    public static IEnumerable<string> List(string folder) =>
        Directory.Exists(folder)
            ? Directory.EnumerateFiles(folder, "*.json").OrderByDescending(File.GetLastWriteTimeUtc)
            : Enumerable.Empty<string>();
}
