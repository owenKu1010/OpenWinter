using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 380 ④, tabletop rules only: the Duration column of fork_rage.2da (Feat Str Con Will AC Duration): a held feat makes
/// a rage last that many rounds longer. Looked at about once a second: the first time a creature is seen raging the rage's
/// effects are lengthened (once; the creature local <see cref="ExtendedLocal"/> remembers it until the rage is over). The
/// Str, Con, Will and AC columns are read through <see cref="ForkBonuses"/>. Fatigue and Trigger have no engine meaning yet.
/// </summary>
public static class ForkRage
{
    public const string Table = "fork_rage", ExtendedLocal = "OW_RAGE_EXTENDED";
    const float Round = 6f;

    public static int ExtraRounds(World w, Creature c)
    {
        var t = w.Resources.TwoDA(Table);
        int rounds = 0;
        for (int r = 0; r < t.RowCount; r++)
            if (t.GetInt(r, "Duration", 0) is > 0 and var d && c.Feats.Contains(t.GetInt(r, "Feat", -1))) rounds += d;
        return rounds;
    }

    public static void Sync(World w, Creature c)
    {
        if (c.IsDestroyed) return;
        var rage = c.Effects.Where(e => e.SpellId == CreatureRules.BarbarianRageSpell).ToList();
        if (rage.Count == 0) { if (c.Locals.Ints.Remove(ExtendedLocal)) c.Locals.Touch(ExtendedLocal); return; }
        if (c.Locals.Ints.ContainsKey(ExtendedLocal) || !Combat.ForkClassRules.Pnp(w)) return;
        int extra = ExtraRounds(w, c);
        c.Locals.Ints[ExtendedLocal] = 1; c.Locals.Touch(ExtendedLocal);
        if (extra <= 0) return;
        foreach (var e in rage)
            if (e.ExpiresAt > 0) e.ExpiresAt += extra * Round;
    }
}
