namespace OpenWinter.Game.Rules;

/// <summary>
/// Race data that differs between the classic and the tabletop rules. Under tabletop rules (no OW_RULES_CLASSIC) a
/// racialtypes.2da column starting ForkPnp replaces the plain one ("****" keeps the plain value, so 0 is a real
/// value), and fork_race_pnp.2da (Race, Feat, Op = remove or add) changes the feats a new character gets from its
/// race. The feats are decided when the character is made and stay in its file.
/// </summary>
public static class ForkRacePnp
{
    static bool Tabletop(World w) => w.Module.Locals.Ints.GetValueOrDefault(Skills.SkillSystem.ClassicRulesVariable) == 0;

    /// <summary>A racialtypes.2da number: the tabletop column when it applies and is filled in, else the plain column.</summary>
    public static int RaceInt(World w, int race, string column, string tabletopColumn, int fallback = 0)
    {
        var races = w.Resources.TwoDA("racialtypes");
        if (Tabletop(w) && races.GetInt(race, tabletopColumn, int.MinValue) is var own and not int.MinValue) return own;
        return races.GetInt(race, column, fallback);
    }

    /// <summary>Changes the feats the race itself gives (not those of the class or domains).</summary>
    public static void AdjustRaceFeats(World w, int race, List<int> feats)
    {
        if (!Tabletop(w)) return;
        var t = w.Resources.TwoDA("fork_race_pnp");
        for (int r = 0; r < t.RowCount; r++)
        {
            if (t.GetInt(r, "Race", -1) != race || t.GetInt(r, "Feat", -1) is not (>= 0 and var feat)) continue;
            if (t.Get(r, "Op").Equals("remove", StringComparison.OrdinalIgnoreCase)) feats.RemoveAll(f => f == feat);
            else if (t.Get(r, "Op").Equals("add", StringComparison.OrdinalIgnoreCase) && !feats.Contains(feat)) feats.Add(feat);
        }
    }
}
