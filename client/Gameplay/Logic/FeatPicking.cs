namespace OpenWinter.Client.Gameplay;

/// <summary>
/// The feat step's choices, shared by both interfaces: which tab a feat is on, and which feats still fit the slots left.
/// </summary>
public static class FeatPicking
{
    /// <summary>The tabs in order: a key and its English label.</summary>
    public static readonly (string Key, string Label)[] Tabs =
    [
        ("all", "All"), ("combat", "Combat"), ("defense", "Defensive"), ("cast", "Casting"),
        ("psionic", "Psionic"), ("class", "Class and racial"), ("other", "Other"),
    ];

    /// <summary>A feat's tab: psionic feats go by their name (feat.2da has no category for them), the rest by TOOLSCATEGORIES.</summary>
    public static string TabOf(string name, string category)
    {
        if (name.Contains("灵能") || name.Contains("Psionic", StringComparison.OrdinalIgnoreCase) || name.Contains("Psion", StringComparison.OrdinalIgnoreCase)) return "psionic";
        int.TryParse(category, out int cat);
        return cat switch { 1 or 2 => "combat", 3 => "defense", 4 => "cast", 5 => "class", _ => "other" };
    }

    /// <summary>
    /// Whether <paramref name="feat"/> can be taken beside the chosen ones, counted as LevelPlanner does: a feat offered
    /// only as a general or only as a bonus feat needs a slot of that kind, one offered as both takes either.
    /// </summary>
    public static bool Fits(int feat, IReadOnlyCollection<int> chosen, IReadOnlyCollection<int> general, IReadOnlyCollection<int> bonus, int generalSlots, int bonusSlots)
    {
        if (chosen.Contains(feat)) return false;
        int onlyGeneral = 0, onlyBonus = 0;
        foreach (int f in chosen.Append(feat))
        {
            bool g = general.Contains(f), b = bonus.Contains(f);
            if (g && !b) onlyGeneral++;
            else if (b && !g) onlyBonus++;
        }
        return chosen.Count < generalSlots + bonusSlots && onlyGeneral <= generalSlots && onlyBonus <= bonusSlots;
    }
}
