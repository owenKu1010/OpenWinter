using OpenWinter.Game.Objects;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 628 (the metamagic feats for spell-like abilities: Empower, Maximize, Quicken and Heighten Spell-Like Ability; MM p.303-304, CAr; tabletop rules only): fork_slameta.2da, one row a feat.
/// Feat (feat.2da row); Meta (what the feat does: Empower, Maximize, Quicken, or Heighten:N for N levels higher; or the metamagic number); PerDay (the uses it gives, 3 in the book); LevelCut (the
/// levels taken off half the caster level to get the highest level of spell-like ability it may be used on: 2 for Empower, Maximize and Heighten, 4 for Quicken).
/// Each time the feat is taken (GAINMULTIPLE in feat.2da; request 634) it has one more slot, and a different spell-like ability is chosen for each (<see cref="Choose"/>, kept in the creature integer
/// <see cref="ChoiceLocal"/> + the feat for the first slot, + "_" + the slot from the second on, the spell plus 1);
/// <see cref="Cast"/> then casts the ability of a slot in the feat's metamagic form: the uses it spends are the slot's own (<see cref="UsedLocal"/>, <see cref="DayLocal"/>, a count that starts over each game day) and not those of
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

    /// <summary>How often the creature has taken the feat: its slots (the level history; 1 for a feat it got any other way, 0 without it).</summary>
    public static int Slots(World w, Creature c, int feat)
    {
        if (!CreatureRules.HasFeat(w, c, feat, ignoreUses: true)) return 0;
        int taken = CreatureRules.LevelHistory(w, c).Sum(e => e.GetList("FeatList").Count(x => (int)x.GetInt("Feat") == feat));
        return Math.Max(1, taken);
    }

    /// <summary>The first slot's name is the feat alone, as saved before there were several.</summary>
    static string Key(int feat, int slot) => slot <= 1 ? feat.ToString() : feat + "_" + slot;

    /// <summary>The spell chosen in a slot (from 1) of the feat; -1 when none.</summary>
    public static int Chosen(Creature c, int feat, int slot = 1) => c.Locals.Ints.GetValueOrDefault(ChoiceLocal + Key(feat, slot)) - 1;

    /// <summary>The slot of the feat that holds the spell; 0 when none does.</summary>
    public static int SlotOf(World w, Creature c, int feat, Func<int, bool> spell)
    {
        for (int slot = 1, n = Slots(w, c, feat); slot <= n; slot++)
            if (Chosen(c, feat, slot) is >= 0 and var chosen && spell(chosen)) return slot;
        return 0;
    }

    /// <summary>The first slot of the feat with nothing chosen; 0 when all are full.</summary>
    public static int EmptySlot(World w, Creature c, int feat)
    {
        for (int slot = 1, n = Slots(w, c, feat); slot <= n; slot++)
            if (Chosen(c, feat, slot) < 0) return slot;
        return 0;
    }

    /// <summary>
    /// Picks a spell-like ability for the feat. Slot 0: already chosen in a slot, nothing changes; else the first empty slot, or the
    /// last one when all are full. A given slot is set, unless another slot holds the spell. False when it is no such feat, the
    /// creature hasn't it (or not that many times), or the spell is no spell.
    /// </summary>
    public static bool Choose(World w, Creature c, int feat, int spell, int slot = 0)
    {
        if (!ForkRaceGaps.Tabletop(w) || Row(w, feat) < 0 || spell < 0) return false;
        int n = Slots(w, c, feat), held = SlotOf(w, c, feat, x => x == spell);
        if (n == 0 || slot < 0 || slot > n) return false;
        if (held > 0) return slot == 0 || slot == held;
        if (slot == 0) slot = EmptySlot(w, c, feat) is > 0 and var empty ? empty : n;
        string key = ChoiceLocal + Key(feat, slot);
        c.Locals.Ints[key] = spell + 1; c.Locals.Touch(key);
        return true;
    }

    /// <summary>The uses of a slot of the feat left today.</summary>
    public static int Left(World w, Creature c, int feat, int slot = 1)
    {
        int r = Row(w, feat);
        if (r < 0) return 0;
        int day = (int)w.Clock.DayNumber, perDay = w.Resources.TwoDA(Table).GetInt(r, "PerDay", 3);
        if (c.Locals.Ints.GetValueOrDefault(DayLocal + Key(feat, slot)) != day + 1) return perDay;
        return Math.Max(0, perDay - c.Locals.Ints.GetValueOrDefault(UsedLocal + Key(feat, slot)));
    }

    /// <summary>
    /// Casts the ability chosen in a slot (from 1; <paramref name="shape"/> throws another form of it instead) in the feat's form at the target or place, at the caster level and for a spell level the caller gives (the ability's own, that
    /// the DC counts). False: no feat or choice, nothing left today, the ability too high a level for the caster level, a second quickened one this round.
    /// </summary>
    public static bool Cast(World w, Creature c, int feat, GameObject? target, Location at, int casterLevel, int spellLevel, int slot = 1, int shape = -1)
    {
        int r = Row(w, feat), spell = Chosen(c, feat, slot);
        if (!ForkRaceGaps.Tabletop(w) || r < 0 || spell < 0 || slot < 1 || slot > Slots(w, c, feat) || Left(w, c, feat, slot) <= 0) return false;
        var t = w.Resources.TwoDA(Table);
        int meta = MetaOf(t.Get(r, "Meta"));
        if (meta == 0 || spellLevel > casterLevel / 2 - t.GetInt(r, "LevelCut", 2)) return false;
        bool quick = (meta & Quicken) != 0;
        long round = (long)(w.Time / 6);
        if (quick && c.Locals.Ints.GetValueOrDefault(RoundLocal) == round + 1) return false;
        int day = (int)w.Clock.DayNumber;
        string dayKey = DayLocal + Key(feat, slot), usedKey = UsedLocal + Key(feat, slot);
        if (c.Locals.Ints.GetValueOrDefault(dayKey) != day + 1) { c.Locals.Ints[dayKey] = day + 1; c.Locals.Ints[usedKey] = 0; }
        c.Locals.Ints[usedKey] = c.Locals.Ints.GetValueOrDefault(usedKey) + 1;
        c.Locals.Touch(usedKey); c.Locals.Touch(dayKey);
        if (quick) { c.Locals.Ints[RoundLocal] = (int)round + 1; c.Locals.Touch(RoundLocal); }
        int raised = (meta & ForkMetaMagic.Heighten) != 0 ? (meta >> ForkMetaMagic.HeightenShift) & 0xF : 0;
        var action = new CastSpellAction
        {
            Spell = shape >= 0 ? shape : spell, Cheat = true, Instant = quick, Copy = true, MetaMagic = meta,
            CopyClass = NwRules.ClassInvalid, CopyLevel = Math.Min(9, spellLevel + raised),
            CasterLevel = Math.Max(1, casterLevel),
        };
        if (target != null) action.Target = target.Id; else action.TargetLocation = at;
        CastSpellAction.RunAtOnce(w, c, action);
        return true;
    }
}
