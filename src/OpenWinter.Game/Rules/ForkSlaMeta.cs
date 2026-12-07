using OpenWinter.Game.Objects;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 628 (the metamagic feats for spell-like abilities: Empower, Maximize, Quicken and Heighten Spell-Like Ability; MM p.303-304, CAr; tabletop rules only): fork_slameta.2da, one row a feat.
/// Feat (feat.2da row); Meta (what the feat does: Empower, Maximize, Quicken, or Heighten:N for N levels higher; or the metamagic number); PerDay (the uses it gives, 3 in the book); LevelCut (the
/// levels taken off half the caster level to get the highest level of spell-like ability it may be used on: 2 for Empower, Maximize and Heighten, 4 for Quicken).
/// Each time the feat is taken, one spell-like ability is chosen for it (<see cref="Choose"/>, kept in the creature integer <see cref="ChoiceLocal"/> + the feat, the spell plus 1);
/// <see cref="Cast"/> then casts that ability in the feat's metamagic form: the uses it spends are the feat's own (<see cref="UsedLocal"/>, <see cref="DayLocal"/>, a count that starts over each game day) and not those of
/// the ability. A quickened one is done at once (no standard action) and only one a round. The metamagic goes to the spell's script as that of a spell cast with it, so a native handler sees it in
/// <c>NativeSpell.Meta</c>; the DC counts the added levels.
/// </summary>
public static class ForkSlaMeta
{
    public const string Table = "fork_slameta", ChoiceLocal = "OW_SLAMETA_", UsedLocal = "OW_SLAMETA_USED_", DayLocal = "OW_SLAMETA_DAY_", RoundLocal = "OW_SLAMETA_QROUND";
    const int Empower = 1, Maximize = 4, Quicken = 8;

    static int Row(World w, int feat)
    {
        var t = w.Resources.TwoDA(Table);
        for (int r = 0; r < t.RowCount; r++) if (t.GetInt(r, "Feat", -1) == feat) return r;
        return -1;
    }

    /// <summary>The metamagic number the row stands for; 0 when it names none.</summary>
    public static int MetaOf(string cell)
    {
        cell = cell.Trim();
        if (int.TryParse(cell, out int n)) return n;
        if (cell.StartsWith("Heighten", StringComparison.OrdinalIgnoreCase))
        {
            int colon = cell.IndexOf(':');
            return ForkMetaMagic.HeightenMeta(colon >= 0 && int.TryParse(cell[(colon + 1)..], out int lv) ? Math.Clamp(lv, 1, 9) : 2);
        }
        return cell.ToLowerInvariant() switch { "empower" => Empower, "maximize" => Maximize, "quicken" => Quicken, _ => 0 };
    }

    /// <summary>The spell chosen for the feat; -1 when none.</summary>
    public static int Chosen(Creature c, int feat) => c.Locals.Ints.GetValueOrDefault(ChoiceLocal + feat) - 1;

    /// <summary>Picks the spell-like ability the feat is for. False when it is no such feat, the creature hasn't it, or the spell is no spell.</summary>
    public static bool Choose(World w, Creature c, int feat, int spell)
    {
        if (!ForkRaceGaps.Tabletop(w) || Row(w, feat) < 0 || spell < 0 || !CreatureRules.HasFeat(w, c, feat, ignoreUses: true)) return false;
        c.Locals.Ints[ChoiceLocal + feat] = spell + 1; c.Locals.Touch(ChoiceLocal + feat);
        return true;
    }

    /// <summary>The uses of the feat left today.</summary>
    public static int Left(World w, Creature c, int feat)
    {
        int r = Row(w, feat);
        if (r < 0) return 0;
        int day = (int)w.Clock.DayNumber;
        if (c.Locals.Ints.GetValueOrDefault(DayLocal + feat) != day + 1) return w.Resources.TwoDA(Table).GetInt(r, "PerDay", 3);
        return Math.Max(0, w.Resources.TwoDA(Table).GetInt(r, "PerDay", 3) - c.Locals.Ints.GetValueOrDefault(UsedLocal + feat));
    }

    /// <summary>
    /// Casts the chosen ability in the feat's form at the target or place, at the caster level and for a spell level the caller gives (the ability's own, that
    /// the DC counts). False: no feat or choice, nothing left today, the ability too high a level for the caster level, a second quickened one this round.
    /// </summary>
    public static bool Cast(World w, Creature c, int feat, GameObject? target, Location at, int casterLevel, int spellLevel)
    {
        int r = Row(w, feat), spell = Chosen(c, feat);
        if (!ForkRaceGaps.Tabletop(w) || r < 0 || spell < 0 || !CreatureRules.HasFeat(w, c, feat, ignoreUses: true) || Left(w, c, feat) <= 0) return false;
        var t = w.Resources.TwoDA(Table);
        int meta = MetaOf(t.Get(r, "Meta"));
        if (meta == 0 || spellLevel > casterLevel / 2 - t.GetInt(r, "LevelCut", 2)) return false;
        bool quick = (meta & Quicken) != 0;
        long round = (long)(w.Time / 6);
        if (quick && c.Locals.Ints.GetValueOrDefault(RoundLocal) == round + 1) return false;
        int day = (int)w.Clock.DayNumber;
        if (c.Locals.Ints.GetValueOrDefault(DayLocal + feat) != day + 1) { c.Locals.Ints[DayLocal + feat] = day + 1; c.Locals.Ints[UsedLocal + feat] = 0; }
        c.Locals.Ints[UsedLocal + feat]++;
        c.Locals.Touch(UsedLocal + feat); c.Locals.Touch(DayLocal + feat);
        if (quick) { c.Locals.Ints[RoundLocal] = (int)round + 1; c.Locals.Touch(RoundLocal); }
        int raised = (meta & ForkMetaMagic.Heighten) != 0 ? (meta >> ForkMetaMagic.HeightenShift) & 0xF : 0;
        var action = new CastSpellAction
        {
            Spell = spell, Cheat = true, Instant = quick, Copy = true, MetaMagic = meta,
            CopyClass = NwRules.ClassInvalid, CopyLevel = Math.Min(9, spellLevel + raised),
            CasterLevel = Math.Max(1, casterLevel),
        };
        if (target != null) action.Target = target.Id; else action.TargetLocation = at;
        CastSpellAction.RunAtOnce(w, c, action);
        return true;
    }
}
