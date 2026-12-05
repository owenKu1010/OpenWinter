using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 380 ④, tabletop rules only: the Duration column of fork_rage.2da (Feat Str Con Will AC Duration): a held feat makes
/// a rage last that many rounds longer. Looked at about once a second: the first time a creature is seen raging the rage's
/// effects are lengthened (once; the creature local <see cref="ExtendedLocal"/> remembers it until the rage is over). The
/// Str, Con, Will and AC columns are read through <see cref="ForkBonuses"/>. Fatigue = rounds of fatigue (-2 Str and Dex,
/// effect tag <see cref="FatigueTag"/>) when the rage ends, on top of whatever the rage script does itself. Trigger = a condition
/// (the <see cref="ForkBonuses"/> syntax: Feat:row, Class:row:levels, Focus, Wield:row) the bonuses also need: with it unmet
/// the rage gives them nothing.
/// </summary>
public static class ForkRage
{
    public const string Table = "fork_rage", ExtendedLocal = "OW_RAGE_EXTENDED", FatigueTag = "OW_RAGE_FATIGUE";
    const float Round = 6f;

    /// <summary>Whether the creature has the barbarian rage's effect on it now.</summary>
    public static bool Raging(Creature c) => c.Effects.Any(e => e.SpellId == CreatureRules.BarbarianRageSpell);

    /// <summary>
    /// Request 416 (1), tabletop rules only: the fork_rage Evasion column of a feat the creature holds, while it rages: 1 gives Evasion, 2 Improved Evasion
    /// (the Whirling Frenzy's Reflex Evasion). 0 when it is not raging or no row says; the highest of the rows.
    /// </summary>
    public static int EvasionWhileRaging(World w, Creature c)
    {
        var t = w.Resources.TwoDA(Table);
        if (t.RowCount == 0 || t.ColumnIndex("Evasion") < 0 || !Combat.ForkClassRules.Pnp(w) || !Raging(c)) return 0;
        int best = 0;
        for (int r = 0; r < t.RowCount; r++)
            if (t.GetInt(r, "Evasion", 0) is > 0 and var e && e > best && c.Feats.Contains(t.GetInt(r, "Feat", -1))) best = e;
        return Math.Min(best, 2);
    }

    public static int ExtraRounds(World w, Creature c)
    {
        var t = w.Resources.TwoDA(Table);
        int rounds = 0;
        for (int r = 0; r < t.RowCount; r++)
            if (t.GetInt(r, "Duration", 0) is > 0 and var d && t.GetInt(r, "Feat", -1) is var feat && c.Feats.Contains(feat)) rounds += d * c.Feats.Count(f => f == feat);
        return rounds;
    }

    /// <summary>Request 401: attacks a round the rage adds (fork_rage ExtraAttack, 1 = one more at the best base attack bonus), tabletop rules only,
    /// while the rage is on and the row's Trigger is met; each held feat's row counts.</summary>
    public static int ExtraAttacks(World w, Creature c)
    {
        if (!Combat.ForkClassRules.Pnp(w) || !c.Effects.Any(e => e.SpellId == CreatureRules.BarbarianRageSpell)) return 0;
        var t = w.Resources.TwoDA(Table);
        int n = 0;
        for (int r = 0; r < t.RowCount; r++)
            if (t.GetInt(r, "ExtraAttack", 0) is > 0 and var x && c.Feats.Contains(t.GetInt(r, "Feat", -1)) && ForkBonuses.MeetsTrigger(w, c, t.Get(r, "Trigger"))) n += x;
        return n;
    }

    public static void Sync(World w, Creature c)
    {
        if (c.IsDestroyed) return;
        var rage = c.Effects.Where(e => e.SpellId == CreatureRules.BarbarianRageSpell).ToList();
        if (rage.Count == 0)
        {
            if (c.Locals.Ints.Remove(ExtendedLocal)) { c.Locals.Touch(ExtendedLocal); Tire(w, c); }
            return;
        }
        if (c.Locals.Ints.ContainsKey(ExtendedLocal) || !Combat.ForkClassRules.Pnp(w)) return;
        int extra = ExtraRounds(w, c);
        c.Locals.Ints[ExtendedLocal] = 1; c.Locals.Touch(ExtendedLocal);
        if (extra <= 0) return;
        foreach (var e in rage)
            if (e.ExpiresAt > 0) e.ExpiresAt += extra * Round;
    }

    public static int FatigueRounds(World w, Creature c)
    {
        var t = w.Resources.TwoDA(Table);
        int rounds = 0;
        for (int r = 0; r < t.RowCount; r++)
            if (t.GetInt(r, "Fatigue", 0) is > 0 and var d && c.Feats.Contains(t.GetInt(r, "Feat", -1))) rounds += d;
        return rounds;
    }

    /// <summary>The rage is over: fatigue (Str and Dex -2) for the Fatigue rounds of the held feats.</summary>
    static void Tire(World w, Creature c)
    {
        int rounds = Combat.ForkClassRules.Pnp(w) ? FatigueRounds(w, c) : 0;
        if (rounds <= 0) return;
        var fx = w.System<EffectSystem>();
        fx.RemoveWhere(c, e => e.Tag == FatigueTag, includeHidden: true);
        var k = EffectConstants.Of(w);
        foreach (int ability in new[] { 0, 1 })
        {
            var e = new Effect { Type = k["EFFECT_TYPE_ABILITY_DECREASE"], SubType = k.Extraordinary, Creator = c.Id, SpellId = -1, Tag = FatigueTag };
            e.Ints[0] = ability; e.Ints[1] = 2;
            fx.Apply(e, k.Temporary, c, rounds * Round);
        }
    }
}
