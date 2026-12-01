namespace OpenWinter.Client.Gameplay;

/// <summary>What one click on a skill's plus or minus does to the ranks added this level.</summary>
public static class SkillRankStep
{
    /// <summary>
    /// The ranks added after the click: one more or one less; with <paramref name="all"/> (Shift) as many as the cap and
    /// the points left allow, or none.
    /// </summary>
    public static int After(int added, bool up, bool all, int current, int max, int cost, int pointsLeft)
    {
        if (!up) return all ? 0 : Math.Max(0, added - 1);
        int room = Math.Max(0, Math.Min(max - current - added, cost > 0 ? pointsLeft / cost : int.MaxValue));
        return added + (all ? room : Math.Min(1, room));
    }
}
