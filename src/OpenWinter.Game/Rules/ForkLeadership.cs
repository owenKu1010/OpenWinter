using OpenWinter.Game.Objects;
using OpenWinter.Game.Society;

namespace OpenWinter.Game.Rules;

/// <summary>
/// More companions at a price: the Leadership feat of 3.5 (DMG chapter 4 "Leadership"; request 434). The tabletop sub-rule
/// <see cref="PnpRule.PartyLeadership"/> is off unless chosen (<see cref="World.PnpOptIn"/>); on, a player who has the Leadership feat (feat.2da
/// LABEL Leadership) is let in by the leadership table instead of the module's number of henchmen: Leadership score = character level + Charisma
/// modifier (at most 25 counts); one cohort (a henchman up to the table's level) and followers of levels 1–5 as many as the table gives for
/// each level. A henchman joins as the cohort if its level fits and the place is free, else as a follower; the creature int
/// <see cref="FollowerLocal"/> = 1 marks a follower (any henchman without it is a cohort, saves included). The module int
/// <see cref="MaxLocal"/> (6 when unset) caps the whole company, the cohort too. Followers do not gain levels (<see cref="HenchmanLevels"/>) and,
/// as every associate, no experience. A player without the feat keeps the module's number; a companion already in the party is never sent away.
/// </summary>
public static class ForkLeadership
{
    public const string FollowerLocal = "OW_FOLLOWER", MaxLocal = "OW_PARTY_LEADERSHIP_MAX";
    public const int DefaultMax = 6;

    // Index: score (0..25). Cohort level, then followers of level 1..5.
    static readonly int[] Cohort = { 0, 0, 1, 2, 3, 3, 4, 5, 5, 6, 7, 7, 8, 9, 10, 10, 11, 12, 12, 13, 14, 15, 15, 16, 17, 17 };
    static readonly int[][] Followers =
    {
        new int[5], new int[5], new int[5], new int[5], new int[5], new int[5], new int[5], new int[5], new int[5], new int[5],
        new[] { 5, 0, 0, 0, 0 }, new[] { 6, 0, 0, 0, 0 }, new[] { 8, 0, 0, 0, 0 }, new[] { 10, 1, 0, 0, 0 }, new[] { 15, 1, 0, 0, 0 },
        new[] { 20, 2, 1, 0, 0 }, new[] { 25, 2, 1, 0, 0 }, new[] { 30, 3, 1, 0, 0 }, new[] { 35, 3, 1, 0, 0 }, new[] { 40, 4, 2, 0, 0 },
        new[] { 50, 5, 3, 0, 0 }, new[] { 60, 6, 3, 0, 0 }, new[] { 75, 7, 4, 0, 0 }, new[] { 90, 9, 5, 0, 0 }, new[] { 110, 11, 6, 0, 0 },
        new[] { 135, 13, 7, 0, 0 },
    };

    public static int Score(World w, Creature pc) => pc.TotalLevel + CreatureRules.AbilityModifier(w, pc, NwRules.AbilityCha);
    public static int CohortLevel(int score) => score < 2 ? 0 : Cohort[Math.Min(score, 25)];
    /// <summary>How many followers of this level (1–5) the score allows.</summary>
    public static int FollowerSlots(int score, int level) => score < 0 || level is < 1 or > 5 ? 0 : Followers[Math.Clamp(score, 0, 25)][level - 1];

    /// <summary>Creature int: 1 counts as having the Leadership feat (for content without the feat row).</summary>
    public const string FeatLocal = "OW_LEADERSHIP";

    static bool HasLeadership(World w, Creature pc)
    {
        if (pc.Locals.Ints.GetValueOrDefault(FeatLocal) != 0) return true;
        var feats = w.Resources.TwoDA("feat");
        foreach (string label in new[] { "Leadership", "LEADERSHIP", "FEAT_LEADERSHIP" })
            if (feats.Find("LABEL", label) is >= 0 and var f && CreatureRules.HasFeat(w, pc, f, ignoreUses: true)) return true;
        return false;
    }

    /// <summary>The sub-rule is played for this master: a player with the feat.</summary>
    public static bool Applies(World w, Creature master) => master.IsPC && w.Pnp(PnpRule.PartyLeadership) && HasLeadership(w, master);

    public static bool IsFollower(Creature c) => c.Locals.Ints.GetValueOrDefault(FollowerLocal) != 0;

    /// <summary>A follower doesn't gain levels (only while the sub-rule is played).</summary>
    public static bool NoLevels(World w, Creature c) => IsFollower(c) && w.Pnp(PnpRule.PartyLeadership);

    /// <summary>Whether the henchman may join this master by the leadership table, and marks it a cohort or a follower when it may.</summary>
    public static bool Admit(World w, Creature master, Creature hench)
    {
        int score = Score(w, master), level = hench.TotalLevel;
        int max = w.Module.Locals.Ints.TryGetValue(MaxLocal, out int m) && m > 0 ? m : DefaultMax;
        var company = AssociateService.AllAssociates(w, master).Where(a => a.AssociateType == AssociateService.Henchman && a != hench).ToList();
        if (company.Count + 1 > max) return false;
        bool follower;
        if (level <= CohortLevel(score) && company.All(IsFollower)) follower = false;
        else if (level is >= 1 and <= 5 && company.Count(a => IsFollower(a) && a.TotalLevel == level) < FollowerSlots(ScoreFor(w, master, hench, score), level)) follower = true;
        else return false;
        Mark(hench, follower);
        return true;
    }

    // Request 730 (the thieves' court): the Charisma modifier counts twice toward followers who are rogues or bards.
    static int ScoreFor(World w, Creature master, Creature follower, int score) =>
        follower.Classes.Any(c => c.Class is NwRules.ClassRogue or NwRules.ClassBard && c.Level > 0) && ForkLegendLoc.LeadsRogues(w, master)
            ? score + Math.Max(0, CreatureRules.AbilityModifier(w, master, NwRules.AbilityCha)) : score;

    public static void Mark(Creature c, bool follower)
    {
        if (follower) c.Locals.Ints[FollowerLocal] = 1;
        else if (!c.Locals.Ints.Remove(FollowerLocal)) return;
        c.Locals.Touch(FollowerLocal);
    }
}
