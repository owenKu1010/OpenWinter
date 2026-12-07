using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 428, the soulborn cleric (Magic of Incarnum): three things a creature can spend a feat's daily use on, each a row of fork_inc_act.2da
/// (Feat, Kind, Class, Ability, Rounds, Min). Kind CHANNEL (channel soul energy, a free action once a round): essentia equal to the least of the ability's
/// modifier (at least 1) and the class level halved, added to the pool for a round. Kind TOUCH (soul touch weapon, a move action): the creature's weapons
/// count as its alignment (a neutral creature has none) and the essentia put into the receptacle <see cref="TouchReceptacle"/> is added to damage against
/// the opposed alignment, for 3 + half the class level rounds (Rounds "base" = 3 plus half, or a number). Kind SHARE (share soul energy, a standard action):
/// a spell slot of at least Min level is given up, and the creature and the allies within 30 feet have that many essentia until the end of its next turn;
/// one with no pool turns each into a hit point of healing. Uses are the feat's own (feat.2da). Tabletop rules only; the feats are data.
/// </summary>
public static class ForkSoulborn
{
    public const string Table = "fork_inc_act", TempLocal = "OW_INC_TEMP", TempUntil = "OW_INC_TEMP_UNTIL", TouchReceptacle = "SOULTOUCH",
        TouchUntil = "OW_INC_TOUCH_UNTIL", LastChannel = "OW_INC_CHANNEL_AT", Source = "ow_soultouch";

    public enum Result { Done, Off, NoFeat, NoUse, NoAction, Neutral, NoSlot, Again }

    /// <summary>The temporary essentia the creature has now (the pool counts it).</summary>
    public static int Temp(World w, Creature c) =>
        c.Locals.Ints.GetValueOrDefault(TempLocal) is var n and > 0 && c.Locals.Floats.GetValueOrDefault(TempUntil) > w.GameTime ? n : 0;

    internal static void Give(World w, Creature c, int amount, double seconds)
    {
        c.Locals.Ints[TempLocal] = amount;
        float until = (float)(w.GameTime + seconds);
        c.Locals.Floats[TempUntil] = until;
        w.After(seconds, () =>
        {
            if (c.Locals.Floats.GetValueOrDefault(TempUntil) != until) return;
            c.Locals.Ints.Remove(TempLocal); c.Locals.Floats.Remove(TempUntil);
            ForkIncarnum.Trim(w, c);
            w.MarkChanged(c);
        });
        w.MarkChanged(c);
    }

    static bool Row(World w, int feat, string kind, out int row, out OpenWinter.Aurora.Formats.TwoDA? t)
    {
        t = w.Resources.TwoDA(Table); row = -1;
        for (int r = 0; r < t.RowCount; r++)
            if (t.GetInt(r, "Feat", -1) == feat && t.Get(r, "Kind").Trim().Equals(kind, StringComparison.OrdinalIgnoreCase)) { row = r; return true; }
        return false;
    }

    static int Level(Creature c, int cls) => cls < 0 ? c.TotalLevel : CreatureRules.ClassLevel(c, cls);

    static int Mod(World w, Creature c, OpenWinter.Aurora.Formats.TwoDA t, int r) =>
        t.GetInt(r, "Ability", -1) is >= 0 and var a ? CreatureRules.AbilityModifier(w, c, a) : 0;

    /// <summary>Channels soul energy for the feat (free action, once a round): the essentia gained, or a refusal.</summary>
    public static (Result Result, int Amount) Channel(World w, Creature c, int feat)
    {
        if (!ForkClassRules.Pnp(w) || !ForkIncarnum.Enabled(w)) return (Result.Off, 0);
        if (!Row(w, feat, "CHANNEL", out int r, out var t) || t == null) return (Result.NoFeat, 0);
        if (!CreatureRules.HasFeat(w, c, feat)) return (Result.NoUse, 0);
        if (c.Locals.Floats.GetValueOrDefault(LastChannel, -100) + 6 > w.GameTime && c.Locals.Floats.ContainsKey(LastChannel)) return (Result.Again, 0);
        if (!TurnEconomy.Spend(w, c, TurnEconomy.Free)) return (Result.NoAction, 0);
        int n = Math.Max(1, Math.Min(Mod(w, c, t, r), Level(c, t.GetInt(r, "Class", -1)) / 2));
        CreatureRules.AdjustFeatUses(w, c, feat, -1);
        c.Locals.Floats[LastChannel] = (float)w.GameTime;
        Give(w, c, n, 6);
        return (Result.Done, n);
    }

    /// <summary>The opposed alignment of the creature's own (the good/evil axis first, then law/chaos), or null for a neutral one.</summary>
    static (string Own, string Opposed)? Alignment(Creature c) =>
        CreatureRules.GoodEvil(c.GoodEvil) is var ge && ge == NwRules.AlignGood ? ("Good", "Evil")
        : ge == NwRules.AlignEvil ? ("Evil", "Good")
        : CreatureRules.LawChaos(c.LawfulChaotic) is var lc && lc == NwRules.AlignLawful ? ("Lawful", "Chaotic")
        : lc == NwRules.AlignChaotic ? ("Chaotic", "Lawful") : null;

    /// <summary>The soul touch weapon (move action): the weapons count as the creature's alignment for the time, the receptacle's essentia is damage against the opposed one.</summary>
    public static (Result Result, int Rounds) Touch(World w, Creature c, int feat)
    {
        if (!ForkClassRules.Pnp(w) || !ForkIncarnum.Enabled(w)) return (Result.Off, 0);
        if (!Row(w, feat, "TOUCH", out int r, out var t) || t == null) return (Result.NoFeat, 0);
        if (!CreatureRules.HasFeat(w, c, feat)) return (Result.NoUse, 0);
        if (Alignment(c) is not { } al) return (Result.Neutral, 0);
        if (!TurnEconomy.Spend(w, c, TurnEconomy.Move)) return (Result.NoAction, 0);
        string rounds = t.Get(r, "Rounds").Trim();
        int n = int.TryParse(rounds, out int fixedRounds) ? fixedRounds : 3 + Level(c, t.GetInt(r, "Class", -1)) / 2;
        CreatureRules.AdjustFeatUses(w, c, feat, -1);
        float until = (float)(w.GameTime + 6.0 * n);
        c.Locals.Floats[TouchUntil] = until;
        c.Locals.Strings[ForkReduction.CountsAsLocal] = al.Own;
        Refresh(w, c);
        w.After(6.0 * n, () =>
        {
            if (c.Locals.Floats.GetValueOrDefault(TouchUntil) != until) return;
            c.Locals.Floats.Remove(TouchUntil);
            if (c.Locals.Strings.GetValueOrDefault(ForkReduction.CountsAsLocal) == al.Own) c.Locals.Strings.Remove(ForkReduction.CountsAsLocal);
            Refresh(w, c);
            c.Locals.Ints.Remove(ForkIncarnum.OtherPrefix + TouchReceptacle);
            ForkIncarnum.Trim(w, c);
            w.MarkChanged(c);
        });
        return (Result.Done, n);
    }

    /// <summary>Whether the soul touch weapon is on.</summary>
    public static bool TouchOn(World w, Creature c) => c.Locals.Floats.GetValueOrDefault(TouchUntil) > w.GameTime;

    /// <summary>Sets the damage bonus the soul touch weapon's essentia gives (call after the essentia is invested; the incarnum rules do).</summary>
    public static void Refresh(World w, Creature c)
    {
        int pts = TouchOn(w, c) ? ForkIncarnum.Others(c).GetValueOrDefault(TouchReceptacle) : 0;
        string against = Alignment(c)?.Opposed ?? "Evil";
        ForkBonuses.Grant(w, c, Source, $"Damage|Align:{against}", "Untyped", pts, "Keep");
    }

    /// <summary>Shares soul energy (standard action): gives up the spell slot (<paramref name="spell"/> found as cast), then essentia to the creature and to <paramref name="allies"/> until the end of its next turn. The slot's level and the essentia handed out.</summary>
    public static (Result Result, int Level) Share(World w, Creature c, int feat, int spell, IEnumerable<Creature> allies)
    {
        if (!ForkClassRules.Pnp(w) || !ForkIncarnum.Enabled(w)) return (Result.Off, 0);
        if (!Row(w, feat, "SHARE", out int r, out var t) || t == null) return (Result.NoFeat, 0);
        if (!CreatureRules.HasFeat(w, c, feat, ignoreUses: true)) return (Result.NoFeat, 0);
        var slot = Spells.SpellSlots.Find(w, c, spell, Spells.SpellSlots.MetaAny, t.GetInt(r, "Class", -1), 0, false);
        if (slot == null || slot.SlotLevel < Math.Max(1, t.GetInt(r, "Min", 1))) return (Result.NoSlot, 0);
        if (!TurnEconomy.Spend(w, c, TurnEconomy.Standard)) return (Result.NoAction, 0);
        Spells.SpellSlots.Spend(w, c, slot);
        int n = slot.SlotLevel;
        foreach (var o in new[] { c }.Concat(allies).Distinct())
        {
            if (o.IsDead) continue;
            if (ForkIncarnum.EssentiaPool(w, o) == 0) { HitPoints.Heal(w, o, n); continue; }
            Give(w, o, n, 12);
        }
        return (Result.Done, n);
    }
}
