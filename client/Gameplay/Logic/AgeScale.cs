namespace OpenWinter.Client.Gameplay;

/// <summary>
/// Request 476: the server's fork_age_scale rows (the character screen's "scales": each a list of feats and a Mult) and what they do to the
/// ages a new character may have: the biggest Mult of the rows whose feats the player has picked multiplies the age range.
/// </summary>
public static class AgeScale
{
    public readonly record struct Row(int[] Feats, int Mult);

    /// <summary>The biggest Mult (above 1) of the rows with a picked feat; 1 with none picked or no rows (an older server).</summary>
    public static int Mult(IEnumerable<Row>? rows, IEnumerable<int>? picked)
    {
        if (rows == null || picked == null) return 1;
        var have = picked.ToHashSet();
        int mult = 1;
        foreach (var r in rows)
            if (r.Mult > mult && r.Feats.Any(have.Contains)) mult = r.Mult;
        return mult;
    }

    /// <summary>An age range times the Mult (the most never below the least).</summary>
    public static (int Min, int Max, int[] Stages) Apply((int Min, int Max, int[] Stages) range, int mult) =>
        mult <= 1 ? range : (range.Min * mult, Math.Max(range.Min, range.Max) * mult, range.Stages.Select(s => s * mult).ToArray());
}
