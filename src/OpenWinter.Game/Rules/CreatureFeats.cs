using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>Feats: ownership (incl. bonus feats from items and effects) and uses per day.</summary>
public static partial class CreatureRules
{
    /// <summary>Feats granted by equipped items (ITEM_PROPERTY_BONUS_FEAT) and EffectBonusFeat.</summary>
    public static IEnumerable<int> BonusFeats(World w, Creature c)
    {
        foreach (var e in Effects(c))
            if (e.Type == NwRules.EffectBonusFeat) yield return e.Ints[0];
        var table = w.Resources.TwoDA("iprp_feats");
        foreach (var (_, _, p) in EquippedProperties(c))
            if (p.Type == NwRules.IpBonusFeat && table.GetInt(p.SubType, "FeatIndex", -1) is int f && f >= 0) yield return f;
        foreach (var f in Combat.ForkRogueClassRules.BonusFeats(w, c)) yield return f;
        if (PrcDruidShifting.GrantsTrueForm(w, c)) yield return PrcDruidShifting.FeatTrueForm;
        foreach (var f in ForkRaceChoice.Feats(w, c)) yield return f;
        foreach (var f in ForkTemplatePick.Feats(w, c)) yield return f;   // request 591: what a template's picks give   // request 457: what the race's picks give
    }

    /// <summary>Every feat the creature has, own and bonus, without duplicates.</summary>
    public static IEnumerable<int> AllFeats(World w, Creature c)
    {
        var seen = new HashSet<int>();
        // Maneuvers are in the book, not here (ManeuverFeats).
        foreach (var f in c.Feats) if (seen.Add(f) && !ManeuverFeats.BookDecides(w, c, f)) yield return f;
        foreach (var f in BonusFeats(w, c)) if (seen.Add(f) && !ManeuverFeats.BookDecides(w, c, f)) yield return f;
    }

    // Stock UTCs can store only the highest rank. Missing intermediate ranks do not
    // break SUCCESSOR inheritance, and every alias consumes the highest rank's pool.
    internal static int HighestOwnedFeat(World w, Creature c, int feat)
    {
        if (ManeuverFeats.BookDecides(w, c, feat)) return ManeuverFeats.Known(w, c, feat) ? feat : -1;
        var table = w.Resources.TwoDA("feat");
        HashSet<int>? bonus = null;
        int highest = -1;
        for (int rank = feat, guard = 0; rank >= 0 && guard < table.RowCount; guard++)
        {
            if (c.Feats.Contains(rank) || (bonus ??= BonusFeats(w, c).ToHashSet()).Contains(rank)) highest = rank;
            rank = table.GetInt(rank, "SUCCESSOR", -1);
        }
        return highest;
    }

    public static bool OwnsFeat(World w, Creature c, int feat) => HighestOwnedFeat(w, c, feat) >= 0;

    /// <summary>
    /// How many times the creature took the feat (request 774): 0 without it, 1 for one that can be taken once. For a
    /// feat.2da GAINMULTIPLE feat, which the feat list holds once, the levels whose history lists it.
    /// </summary>
    public static int FeatCount(World w, Creature c, int feat)
    {
        if (feat < 0 || !OwnsFeat(w, c, feat)) return 0;
        if (w.Resources.TwoDA("feat").GetInt(feat, "GAINMULTIPLE") != 1) return 1;
        int levels = c.Template.GetList("LvlStatList").Count(e => e.GetList("FeatList").Any(f => f.GetInt("Feat") == feat));
        return Math.Max(1, Math.Max(levels, c.Feats.Count(f => f == feat)));
    }

    /// <summary>GetHasFeat: owns the feat and, unless <paramref name="ignoreUses"/>, has a use left.</summary>
    public static bool HasFeat(World w, Creature c, int feat, bool ignoreUses = false)
    {
        if (ForkRacePact.Lost(w, c, feat) || ForkPowerTheft.FeatLost(c, feat) || ForkFallen.Lost(w, c, feat) || ForkTemplates.Strips(w, c, feat)) return false;
        // NWNX_ON_HAS_FEAT (whitelisted by feat, on by default). The original checks once, and when the creature has
        // it twice more while counting its uses; a skip's result stands for the check (nwnx_events_creature).
        if (HasFeatEvent(w, c, feat, out bool skipped) is bool has)
        {
            if (!has || ignoreUses) return has;
            bool again = HasFeatEvent(w, c, feat, out bool s2) != false;
            bool third = HasFeatEvent(w, c, feat, out bool s3) != false;
            if (skipped || s2 || s3) return again && third;
            return RemainingFeatUses(w, c, feat) > 0;
        }
        if (!OwnsFeat(w, c, feat)) return false;
        if (ignoreUses) return true;
        return RemainingFeatUses(w, c, feat) > 0;
    }

    /// <summary>One NWNX_ON_HAS_FEAT check, or null when nobody listens for this feat.</summary>
    static bool? HasFeatEvent(World w, Creature c, int feat, out bool skipped)
    {
        skipped = false;
        if (_hasFeatDepth >= 4 || Nwnx.NwnxEvent.Begin(w, "NWNX_ON_HAS_FEAT", c, "NWNX_ON_HAS_FEAT", feat) is not { } ev) return null;
        _hasFeatDepth++;
        try
        {
            bool owns = OwnsFeat(w, c, feat);
            ev.Add("FEAT_ID", feat).Add("HAS_FEAT", owns);
            skipped = ev.Before();
            bool result = skipped ? ev.Result.Length > 0 && ev.Result != "0" : owns;
            ev.After();
            return result;
        }
        finally { _hasFeatDepth--; }
    }

    [ThreadStatic] static int _hasFeatDepth;

    /// <summary>
    /// Uses per day of a feat, or -1 for unlimited. feat.2da USESPERDAY, following the SUCCESSOR
    /// chain to the highest successor the creature has; engine-computed uses for turn undead,
    /// stunning fist and bard song.
    /// </summary>
    public static int MaxFeatUses(World w, Creature c, int feat)
    {
        if (!Combat.ForkClassRules.DomainFeatAllowed(w, c, feat)) return 0;
        if (Combat.ForkStack.ArmourForbids(w, c, feat)) return 0;
        var feats = w.Resources.TwoDA("feat");
        int f = HighestOwnedFeat(w, c, feat);
        if (f < 0) return 0;
        if (LegacyAbilities.Blocked(w, c, f)) return 0;      // request 694: an exchanged legacy ability
        if (ForkRaceFeats.DevilUses(w, c, f) is >= 0 and var devil) return devil;
        // A rank supplied only by EffectBonusFeat/item bonus feats has unlimited uses.
        if (!c.Feats.Contains(f)) return -1;
        var raw = feats.Get(f, "USESPERDAY");
        if (raw.Length == 0) return -1;
        if (ForkDeadFeats.Unlimited(w, c, f)) return -1;
        int uses = feats.GetInt(f, "USESPERDAY");
        if (f == ForkDeadFeats.FeatKiDamage) uses = ForkDeadFeats.KiUses(w, c, uses);
        int family = HighestOwnedFeat(w, c, NwRules.FeatBardSongs) == f ? NwRules.FeatBardSongs : feat;
        switch (family)
        {
            case NwRules.FeatTurnUndead:
                uses = Ruleset.Int(w, "TURN_UNDEAD_BASE_USES_PER_DAY", uses) + AbilityModifier(w, c, NwRules.AbilityCha);
                if (OwnsFeat(w, c, NwRules.FeatExtraTurning)) uses += Ruleset.Int(w, "FEAT_EXTRA_TURNING_BONUS_TURNS", 6);
                uses += Combat.HunterOfTheDeadRules.TurningUses(w, c);
                break;
            case NwRules.FeatStunningFist:
            {
                int monk = ClassLevel(c, NwRules.ClassMonk);
                uses = monk > 0 ? monk + (c.TotalLevel - monk) / 4 : c.TotalLevel / 4;
                if (OwnsFeat(w, c, NwRules.FeatExtraStunning)) uses += Ruleset.Int(w, "FEAT_EXTRA_STUNNING_ATTACK_USES", 3);
                uses = Math.Max(1, uses);
                break;
            }
            case NwRules.FeatBardSongs:
                if (OwnsFeat(w, c, NwRules.FeatExtraMusic)) uses += Ruleset.Int(w, "EXTRA_MUSIC_BONUS_USES", 4);
                uses += ForkSongs.BardSongBonus(w, c);   // fork_songpool: other singing classes' levels (PnP)
                break;
        }
        if (uses > 0) uses = ForkClassCounts.Uses(w, c, feat, uses);   // smite, remove disease, fork_extenduses (request 251)
        if (uses > 0) uses += ForkDeadFeats.SmiteUses(w, c, f);   // Extra Smiting
        if (uses > 0 && feats.Get(f, "LABEL").Contains("Smite", StringComparison.OrdinalIgnoreCase)) uses += ForkBonuses.Extra(w, c, "SmiteUses");   // request 630
        if (uses > 0) uses = Math.Max(1, uses + Progression.ForkVariants.UsesAdjustment(w, c, feat));   // fork_variant UsesAdj (request 453): a row naming any rank of the feat counts
        if (uses > 0 && (f == Combat.ForkClassRules.FeatBarbarianRage || f is >= 326 and <= 331)) uses += Combat.ForkClassRules.RageUsesBonus(w, c);
        if (uses > 0) uses = Combat.ForkClassRules.LevelUses(w, c, feat, uses);
        if (uses > 0) uses += ForkFeatLevels.ExtraUses(w, c, feat);
        if (uses > 0) uses += ForkShiftForms.ExtraUses(w, c, feat);   // request 658: Extra Wild Shape
        if (uses > 0) uses += ForkFeatLevels.FromFeats(w, c, feat, f);   // request 646
        if (uses > 0) uses = Combat.AntiPaladinRules.TurnUses(w, c, f, uses);
        if (uses > 0) uses = ForkIncantatrix.AbilityUses(w, c, feat, uses);
        if (uses > 0) uses = ForkRaceGaps.DailyUses(w, c, f, uses);
        if (uses > 0) uses += LegacyAbilities.ExtraFeatUses(w, c, f);   // request 694: the champion's extra use
        uses = Math.Max(uses, ForkTemplates.FeatUsesPerDay(w, c, feat, f));   // request 731, 7
        if (uses < 0) return -1;
        return Math.Min(uses, 100);
    }

    /// <summary>Remaining uses: int.MaxValue for unlimited feats, 0 when the creature lacks the feat.</summary>
    public static int RemainingFeatUses(World w, Creature c, int feat)
    {
        EnsureInit(w, c);
        if (!OwnsFeat(w, c, feat)) return 0;
        int max = MaxFeatUses(w, c, feat);
        if (max < 0) return int.MaxValue;
        int rank = HighestOwnedFeat(w, c, feat);
        if (ForkClassCounts.Weekly(w, c, rank)) return Math.Max(0, max - ForkClassCounts.WeekUsed(w, c, rank));   // comes back by the week, not at rest
        return c.FeatUses.TryGetValue(rank, out int left) ? Math.Clamp(left, 0, max) : max;
    }

    public static void AdjustFeatUses(World w, Creature c, int feat, int delta)
    {
        EnsureInit(w, c);
        if (delta < 0 && ForkCheat.NoCost(c)) return;
        int rank = HighestOwnedFeat(w, c, feat);
        if (rank < 0) return;
        // Native IncrementRemainingFeatUses requires the exact feat to be granted;
        // decrement accepts inherited aliases, as actual ActionUseFeat does.
        if (delta > 0 && !c.Feats.Contains(feat) && !BonusFeats(w, c).Contains(feat)) return;
        int max = MaxFeatUses(w, c, feat);
        if (max < 0) return;
        bool weekly = ForkClassCounts.Weekly(w, c, rank);
        int left = weekly ? Math.Max(0, max - ForkClassCounts.WeekUsed(w, c, rank)) : c.FeatUses.TryGetValue(rank, out int l) ? Math.Clamp(l, 0, max) : max;
        // NWNX_ON_DECREMENT_REMAINING_FEAT_USES: REMAINING_USES before, one less after; a skip keeps the use.
        var ev = delta < 0 ? Nwnx.NwnxEvent.Begin(w, "NWNX_ON_DECREMENT_REMAINING_FEAT_USES", c)?.Add("FEAT_ID", feat).Add("REMAINING_USES", left) : null;
        if (ev?.Before() == true) { ev.After(); return; }
        int now = Math.Clamp(left + delta, 0, max);
        if (weekly) ForkClassCounts.WeekAdjust(w, c, rank, now - left, max);
        else c.FeatUses[rank] = now;
        ev?.Add("REMAINING_USES", now).After();
        if (delta < 0 && now < left) LegacyAbilities.FeatUsed(w, c, feat);   // request 694: Curative Legacy on PRC8's own abilities
    }

    /// <summary>Restores every limited feat to its maximum uses.</summary>
    public static void RestoreFeatUses(World w, Creature c)
    {
        EnsureInit(w, c);
        c.FeatUses.Clear();
    }
}
