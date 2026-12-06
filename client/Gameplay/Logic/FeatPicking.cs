namespace OpenWinter.Client.Gameplay;

/// <summary>
/// The feat step's choices, shared by both interfaces: which tab a feat is on, and which feats still fit the slots left.
/// </summary>
public static class FeatPicking
{
    /// <summary>The tabs in order: a key and its English label.</summary>
    public static readonly (string Key, string Label)[] Tabs =
    [
        ("all", "All"), ("combat", "Combat"), ("defense", "Defensive"), ("cast", "Casting"), ("meta", "Metamagic"),
        ("divine", "Divine"), ("incarnum", "Incarnum"), ("psionic", "Psionic"), ("class", "Class and racial"), ("other", "Other"),
    ];

    /// <summary>
    /// A feat's tab: the server's kind (metamagic, divine, incarnum, psionic: feat.2da has no category for them) first, a
    /// psionic name next for a server that sends none, the rest by TOOLSCATEGORIES.
    /// </summary>
    public static string TabOf(string name, string category, string kind = "")
    {
        if (kind is "meta" or "divine" or "incarnum" or "psionic") return kind;
        if (name.Contains("灵能") || name.Contains("Psionic", StringComparison.OrdinalIgnoreCase) || name.Contains("Psion", StringComparison.OrdinalIgnoreCase)) return "psionic";
        int.TryParse(category, out int cat);
        return cat switch { 1 or 2 => "combat", 3 => "defense", 4 => "cast", 5 => "class", _ => "other" };
    }

    /// <summary>
    /// Whether <paramref name="feat"/> can be taken beside the chosen ones, counted as LevelPlanner does: a feat offered
    /// only as a general or only as a bonus feat needs a slot of that kind, one offered as both takes either. A feat of a
    /// group of its own (fork_pick) fills the group's picks first and needs one unless it is also a general feat.
    /// </summary>
    public static bool Fits(int feat, IReadOnlyCollection<int> chosen, IReadOnlyCollection<int> general, IReadOnlyCollection<int> bonus, int generalSlots, int bonusSlots,
        IReadOnlyList<(int Slots, IReadOnlyCollection<int> Choices)>? groups = null)
    {
        if (chosen.Contains(feat)) return false;
        var rest = chosen.Append(feat).ToList();
        if (groups is { Count: > 0 })
        {
            var free = groups.Select(g => g.Slots).ToArray();
            int Offering(int f) => groups.Count(g => g.Choices.Contains(f));
            foreach (int f in rest.Where(f => Offering(f) > 0).OrderBy(general.Contains).ThenBy(Offering).ToList())
            {
                int i = 0;
                while (i < groups.Count && (free[i] <= 0 || !groups[i].Choices.Contains(f))) i++;
                if (i < groups.Count) { free[i]--; rest.Remove(f); }
                else if (!general.Contains(f) && !bonus.Contains(f)) return false;
            }
        }
        int onlyGeneral = 0, onlyBonus = 0;
        foreach (int f in rest)
        {
            bool g = general.Contains(f), b = bonus.Contains(f);
            if (g && !b) onlyGeneral++;
            else if (b && !g) onlyBonus++;
        }
        return rest.Count <= generalSlots + bonusSlots && onlyGeneral <= generalSlots && onlyBonus <= bonusSlots;
    }
}
