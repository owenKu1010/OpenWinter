using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using OpenWinter.Aurora.Formats;

namespace OpenWinter.Game.Progression;

/// <summary>What a build file gave: the choices, what only creation has, and what this module couldn't match.</summary>
public sealed class ImportedBuild
{
    public LevelChoice Choice = new();
    /// <summary>Point-buy scores (STR..CHA), the alignment and the race, from a file written at creation; else null / -1.</summary>
    public int[]? Abilities;
    public int LawChaos = -1, GoodEvil = -1, Race = -1;
    /// <summary>Entries this module's tables don't have ("feat: X"): left out of the choices.</summary>
    public List<string> Missing = new();
    /// <summary>The level of a class plan this was taken from (1 on); 0 for an ordinary build file.</summary>
    public int PlanLevel;
}

/// <summary>
/// A player's own picks for a level (class, scores, skills, feats, spells, domains, ...) as a file to keep or share.
/// Every table row is written with its number and its 2DA label; reading matches by label, so a file still works
/// where the rows moved. Files come from other people: sizes and numbers are bounded, and the rules still judge
/// the result.
/// </summary>
public static class BuildFile
{
    public const string Format = "openwinter-build";
    public const int Version = 1, MaxLength = 512 * 1024;
    const int MaxEntries = 500, MaxRanks = 127;

    static readonly string[] Alignment = { "lawChaos", "goodEvil" };

    /// <param name="table">The module's 2DA of that name.</param>
    /// <param name="name">The shown name of a row (only for the reader of the file).</param>
    public static string Export(Func<string, TwoDA> table, Func<string, int, string> name, string module, LevelChoice ch,
        int[]? abilities = null, int lawChaos = -1, int goodEvil = -1, int race = -1)
    {
        JsonObject? Row(string t, int id) => id < 0 ? null : new JsonObject { ["id"] = id, ["label"] = Label(table(t), id), ["name"] = name(t, id) };
        JsonArray Rows(string t, IEnumerable<int> ids) => new(ids.Select(i => (JsonNode?)Row(t, i)).ToArray());
        var root = new JsonObject
        {
            ["format"] = Format, ["version"] = Version, ["module"] = module,
            ["class"] = Row("classes", ch.Class), ["package"] = Row("packages", ch.Package),
            ["abilityRaised"] = ch.Ability,
            ["skills"] = new JsonArray(ch.Skills.Where(s => s.Value > 0).OrderBy(s => s.Key).Select(s =>
            {
                var row = Row("skills", s.Key)!;
                row["ranks"] = s.Value;
                return (JsonNode?)row;
            }).ToArray()),
            ["feats"] = Rows("feat", ch.Feats),
            ["spells"] = new JsonObject(ch.Spells.OrderBy(s => s.Key).Select(s => KeyValuePair.Create(s.Key.ToString(), (JsonNode?)Rows("spells", s.Value)))),
            ["domain1"] = Row("domains", ch.Domain1), ["domain2"] = Row("domains", ch.Domain2), ["school"] = Row("spellschools", ch.School),
            ["barred"] = Rows("spellschools", ch.Barred),
            ["familiar"] = ch.Familiar, ["familiarName"] = ch.FamiliarName, ["pnpFamiliar"] = ch.PnpFamiliars,
            ["companion"] = ch.Companion, ["companionName"] = ch.CompanionName,
            ["variants"] = new JsonArray(ch.Variants.Select(v => (JsonNode?)JsonValue.Create(v)).ToArray()), ["subLevel"] = ch.SubLevel,
        };
        if (abilities is { Length: 6 })
        {
            root["abilities"] = new JsonArray(abilities.Select(a => (JsonNode?)a).ToArray());
            if (lawChaos >= 0 && goodEvil >= 0) { root[Alignment[0]] = lawChaos; root[Alignment[1]] = goodEvil; }
            root["race"] = Row("racialtypes", race);
        }
        return root.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    }

    /// <summary>
    /// Reads a file. Null with <paramref name="error"/> when it isn't a build file this version can read. A class plan
    /// saved by the planner is read too when <paramref name="levelsTaken"/> says how many levels the character has (0 at
    /// creation): its level after those is the build.
    /// </summary>
    public static ImportedBuild? Import(string text, Func<string, TwoDA> table, out string error, int levelsTaken = -1)
    {
        error = "";
        if (text.Length > MaxLength) { error = "The file is too large to be a build."; return null; }
        JsonDocument doc;
        try { doc = JsonDocument.Parse(text, new JsonDocumentOptions { MaxDepth = 16 }); }
        catch (JsonException) { error = "The file is not valid JSON."; return null; }
        using (doc)
        {
            var root = doc.RootElement;
            if (levelsTaken >= 0 && root.ValueKind == JsonValueKind.Object && LevelChoice.Str(root, "format").Length == 0 && root.TryGetProperty("levels", out _))
                return FromPlan(ClassPlanFile.FromJson(root), levelsTaken, out error);
            if (root.ValueKind != JsonValueKind.Object || LevelChoice.Str(root, "format") != Format) { error = "This is not an OpenWinter build file."; return null; }
            if (LevelChoice.Int(root, "version", 0) != Version) { error = "This build file is from another version of OpenWinter."; return null; }
            var result = new ImportedBuild();
            var ch = result.Choice;

            // The row with the file's label: at the file's number if it is still there, else wherever it moved to.
            int Match(JsonElement e, string t, string kind)
            {
                if (e.ValueKind != JsonValueKind.Object) return -1;
                int id = LevelChoice.Int(e, "id", -1);
                string label = LevelChoice.Str(e, "label");
                var rows = table(t);
                if (id >= 0 && id < rows.RowCount && label.Length > 0 && Label(rows, id).Equals(label, StringComparison.OrdinalIgnoreCase)) return id;
                if (label.Length > 0)
                    for (int r = 0; r < rows.RowCount; r++)
                        if (Label(rows, r).Equals(label, StringComparison.OrdinalIgnoreCase)) return r;
                var shown = LevelChoice.Str(e, "name");
                result.Missing.Add($"{kind}: {(shown.Length > 0 ? shown : label.Length > 0 ? label : id.ToString())}");
                return -1;
            }
            int At(string property, string t, string kind) => root.TryGetProperty(property, out var e) ? Match(e, t, kind) : -1;
            IEnumerable<JsonElement> List(JsonElement parent, string property) =>
                parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(property, out var a) && a.ValueKind == JsonValueKind.Array
                    ? a.EnumerateArray().Take(MaxEntries) : Enumerable.Empty<JsonElement>();

            ch.Class = At("class", "classes", "class");
            if (ch.Class < 0) { error = result.Missing.Count > 0 ? $"This module doesn't have the build's {result.Missing[0]}." : "The build names no class."; return null; }
            ch.Package = At("package", "packages", "package");
            int raised = LevelChoice.Int(root, "abilityRaised", -1);
            ch.Ability = raised is >= 0 and < 6 ? raised : -1;
            foreach (var e in List(root, "skills"))
                if (Match(e, "skills", "skill") is var s and >= 0 && LevelChoice.Int(e, "ranks", 0) is > 0 and var ranks)
                    ch.Skills[s] = Math.Min(ranks, MaxRanks);
            foreach (var e in List(root, "feats"))
                if (Match(e, "feat", "feat") is var f and >= 0 && !ch.Feats.Contains(f)) ch.Feats.Add(f);
            if (root.TryGetProperty("spells", out var spells) && spells.ValueKind == JsonValueKind.Object)
                for (int level = 0; level <= 9; level++)
                {
                    var ids = List(spells, level.ToString()).Select(e => Match(e, "spells", "spell")).Where(i => i >= 0).Distinct().ToList();
                    if (ids.Count > 0) ch.Spells[level] = ids;
                }
            ch.Domain1 = At("domain1", "domains", "domain");
            ch.Domain2 = At("domain2", "domains", "domain");
            ch.School = At("school", "spellschools", "school");
            ch.Barred = List(root, "barred").Take(2).Select(e => Match(e, "spellschools", "school")).Where(i => i >= 0).Distinct().ToList();
            ch.Familiar = Math.Clamp(LevelChoice.Int(root, "familiar", -1), -1, 255);
            ch.PnpFamiliars = root.TryGetProperty("pnpFamiliar", out var pf) && pf.ValueKind == JsonValueKind.True;
            ch.Companion = Math.Clamp(LevelChoice.Int(root, "companion", -1), -1, 255);
            ch.FamiliarName = Short(LevelChoice.Str(root, "familiarName"));
            ch.CompanionName = Short(LevelChoice.Str(root, "companionName"));
            ch.SubLevel = Short(LevelChoice.Str(root, "subLevel"));
            ch.Variants = List(root, "variants").Where(e => e.ValueKind == JsonValueKind.String && !string.IsNullOrEmpty(e.GetString())).Select(e => Short(e.GetString()!)).Take(16).ToList();

            var scores = List(root, "abilities").Select(e => e.TryGetInt32(out int v) ? v : -1).ToArray();
            if (scores.Length == 6 && scores.All(v => v is >= 1 and <= 100)) result.Abilities = scores;
            int lc = LevelChoice.Int(root, Alignment[0], -1), ge = LevelChoice.Int(root, Alignment[1], -1);
            if (lc is >= 0 and <= 100 && ge is >= 0 and <= 100) (result.LawChaos, result.GoodEvil) = (lc, ge);
            result.Race = At("race", "racialtypes", "race");
            return result;
        }
    }

    /// <summary>The planner's level that comes after <paramref name="levelsTaken"/> as a build; a plan for a new character also gives the scores, alignment and race.</summary>
    static ImportedBuild? FromPlan(ClassPlanFile plan, int levelsTaken, out string error)
    {
        error = "";
        if (plan.Levels.Count == 0) { error = "The plan has no levels."; return null; }
        // A plan for an existing character begins after the level it had then; one for a new character at level 1.
        int index = levelsTaken - (plan.NewStart != null ? 0 : plan.ExistingLevel);
        if (index < 0) { error = "This plan starts after the character's level; its first level is already behind it."; return null; }
        if (index >= plan.Levels.Count) { error = "The plan has no level for the character's next level."; return null; }
        var result = new ImportedBuild { Choice = plan.Levels[index].Copy(), PlanLevel = index + 1 };
        if (result.Choice.Class < 0) { error = "The plan names no class for that level."; return null; }
        if (plan.NewStart is { } n && levelsTaken == 0)
        {
            if (n.Abilities.Length == 6) result.Abilities = (int[])n.Abilities.Clone();
            (result.LawChaos, result.GoodEvil) = (n.LawChaos, n.GoodEvil);
            result.Race = n.Race;
        }
        return result;
    }

    static string Short(string s) => s.Length > 32 ? s[..32] : s;
    static string Label(TwoDA t, int row) => row >= 0 && row < t.RowCount ? t.Get(row, "Label") : "";
}
