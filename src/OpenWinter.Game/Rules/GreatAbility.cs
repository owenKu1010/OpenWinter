using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Epic Great Strength … Great Charisma (feat.2da 764–823, ten ranks each): every rank raises the ability score
/// itself by one, as the original does when the feat is taken (PRC's cohort code takes the ranks back off a copied
/// character with <c>PRC_Funcs_ModAbilityScore(-n)</c>, prc_inc_leadersh). The level-up never did, so a player's
/// seven ranks of Great Wisdom left Wisdom where it was and the dragon wild shape stayed out of reach.
/// </summary>
public static class GreatAbility
{
    public const int FirstFeat = 764, LastFeat = 823;
    /// <summary>feat.2da order of the blocks: Charisma, Constitution, Dexterity, Intelligence, Wisdom, Strength.</summary>
    static readonly int[] BlockAbility = [5, 2, 1, 3, 4, 0];

    /// <summary>A player character whose ranks are counted in its scores (so the repair below runs once).</summary>
    public const string AppliedLocal = "OW_GreatAbilityApplied";

    /// <summary>The ability (0 Str … 5 Cha) a Great Ability feat raises, or -1.</summary>
    public static int AbilityOf(int feat) =>
        feat is >= FirstFeat and <= LastFeat ? BlockAbility[(feat - FirstFeat) / 10] : -1;

    /// <summary>Raises the scores for feats the creature has just gained (true if any).</summary>
    public static bool Gain(Creature c, IEnumerable<int> gained)
    {
        bool any = false;
        foreach (int f in gained)
            if (AbilityOf(f) is var a and >= 0) { c.Abilities[a]++; any = true; }
        return any;
    }

    /// <summary>Lowers the scores again for feats a lost level takes away.</summary>
    public static void Lose(Creature c, IEnumerable<int> lost)
    {
        foreach (int f in lost)
            if (AbilityOf(f) is var a and >= 0 && c.Abilities[a] > 3) c.Abilities[a]--;
    }

    /// <summary>
    /// A player character that took ranks under an earlier version: add them to its scores once. Characters
    /// leveled since then carry <see cref="AppliedLocal"/>, so nothing is added twice.
    /// </summary>
    public static bool Repair(World w, Creature c)
    {
        if (!c.IsPC || c.Locals.Ints.ContainsKey(AppliedLocal)) return false;
        c.Locals.Ints[AppliedLocal] = 1;
        var ranks = c.Feats.Distinct().Where(f => AbilityOf(f) >= 0).ToList();
        if (ranks.Count == 0 || AlreadyCounted(w, c)) return false;
        Gain(c, ranks);
        CreatureRules.SyncHitPoints(w, c);
        w.MarkChanged(c);
        return true;
    }

    /// <summary>
    /// A character leveled in the original game already has its ranks in the stored scores. Taking the level
    /// history's increases and class stat gains back off the scores gives the starting scores; if those break the
    /// point buy (a score over the maximum, or more points than the race has), the ranks are already counted.
    /// (The level history looks the same either way, so this is the only sign; a starting build that left enough
    /// points unspent can still be counted twice.)
    /// </summary>
    static bool AlreadyCounted(World w, Creature c)
    {
        var history = c.Template.GetList("LvlStatList");
        if (history.Count == 0) return false;
        var start = (int[])c.Abilities.Clone();
        var classLevels = new Dictionary<int, int>();
        foreach (var e in history)
        {
            int cls = (int)e.GetInt("LvlStatClass");
            int lvl = classLevels[cls] = classLevels.GetValueOrDefault(cls) + 1;
            if (e.Has("LvlStatAbility") && e.GetInt("LvlStatAbility") is >= 0 and <= 5) start[e.GetInt("LvlStatAbility")]--;
            var probe = new Creature();
            Progression.ProgressionRules.ApplyStatGain(w, probe, cls, lvl);
            for (int a = 0; a < 6; a++) start[a] -= probe.Abilities[a] - 10;
        }
        int max = Progression.ProgressionRules.AbilityMax(w);
        return start.Any(s => s > max)
            || Progression.ProgressionRules.PointBuyTotal(w, start) > Progression.ProgressionRules.PointBuyBudget(w, c.Race);
    }
}
