using System.Text.Json;
using OpenWinter.Client.UI.Kit;

namespace OpenWinter.Client.UI;

/// <summary>
/// The stats the examine window shows for the player's own associates (summons, animal companion, familiar,
/// henchmen): the server adds their "character-sheet" payload as <c>sheet</c> to the examine notify. Both the
/// modern and the classic examine window show these lines.
/// </summary>
public static class ExamineStats
{
    static readonly string[] AbilityLabels = ["Strength", "Dexterity", "Constitution", "Intelligence", "Wisdom", "Charisma"];

    /// <summary>(heading, text) lines, already translated; empty without a sheet.</summary>
    public static List<(string Head, string Text)> Lines(JsonElement root)
    {
        var lines = new List<(string, string)>();
        if (!root.TryGetProperty("sheet", out var s) || s.ValueKind != JsonValueKind.Object) return lines;
        string T(string text) => UiLanguage.T(text);
        int I(JsonElement e, string n) => e.TryGetProperty(n, out var x) && x.ValueKind == JsonValueKind.Number ? x.GetInt32() : 0;
        string Signed(int n) => n >= 0 ? $"+{n}" : n.ToString();

        if (s.TryGetProperty("abilities", out var abs) && abs.ValueKind == JsonValueKind.Array)
        {
            var parts = new List<string>();
            int i = 0;
            foreach (var a in abs.EnumerateArray())
            {
                if (i >= 6) break;
                parts.Add($"{T(AbilityLabels[i++])} {I(a, "score")} ({Signed(I(a, "mod"))})");
            }
            lines.Add((T("Abilities"), string.Join("   ", parts)));
        }

        var combat = new List<string>
        {
            $"{T("Hit points")} {I(s, "hp")}/{I(s, "maxHp")}",
            $"{T("Armour class")} {I(s, "ac")}",
            $"{T("Base attack bonus")} {Signed(I(s, "bab"))}",
        };
        if (s.TryGetProperty("attackSequence", out var seq) && seq.ValueKind == JsonValueKind.Array && seq.GetArrayLength() > 0)
        {
            string attacks = string.Join("/", seq.EnumerateArray().Select(x => Signed(x.GetInt32())));
            if (s.TryGetProperty("attackSequenceOff", out var off) && off.ValueKind == JsonValueKind.Array && off.GetArrayLength() > 0)
                attacks += "; " + string.Join("/", off.EnumerateArray().Select(x => Signed(x.GetInt32())));
            combat.Add($"{T("Attack bonus")} {attacks}");
        }
        if (I(s, "spellResistance") > 0) combat.Add($"{T("Spell resistance")} {I(s, "spellResistance")}");
        lines.Add((T("Combat"), string.Join("   ", combat)));

        if (s.TryGetProperty("saves", out var sv))
            lines.Add((T("Saving throws"), $"{T("Fortitude")} {Signed(I(sv, "fortitude"))}   {T("Reflex")} {Signed(I(sv, "reflex"))}   {T("Will")} {Signed(I(sv, "will"))}"));

        // Skills it has ranks in (the full list is long and mostly untrained).
        if (s.TryGetProperty("skills", out var sk) && sk.ValueKind == JsonValueKind.Array)
        {
            var trained = sk.EnumerateArray().Where(x => I(x, "ranks") > 0)
                .Select(x => $"{NwnText.Strip(x.GetProperty("name").GetString() ?? "")} {Signed(I(x, "total"))}").ToList();
            if (trained.Count > 0) lines.Add((T("Skills"), string.Join("、", trained)));
        }
        if (s.TryGetProperty("feats", out var fs) && fs.ValueKind == JsonValueKind.Array)
        {
            var names = fs.EnumerateArray().Select(f => NwnText.Strip(f.GetProperty("name").GetString() ?? "")).Where(n => n.Length > 0).ToList();
            if (names.Count > 0) lines.Add((T("Feats"), string.Join("、", names)));
        }
        return lines;
    }
}
