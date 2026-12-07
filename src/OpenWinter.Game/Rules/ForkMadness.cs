using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 438 (MM3 Grisgol, "Incite Madness"): reading the scrolls the dead book golem was made of lays a curse on the reader (Will DC 19, the golem's
/// own; none if it makes the save). It loses 1 point of Intelligence at once and 1 more each week the curse is not lifted; the drain does not heal
/// and at Intelligence 0 it dies. Only a limited wish or something as strong lifts it (<see cref="Cure"/>, which the spell's script calls). The reading itself is
/// scripted: an item or placeable of the remains calls <see cref="Read"/> (OpenWinter.Madness). Tabletop rules only.
/// </summary>
public static class ForkMadness
{
    public const string DayLocal = "OW_MADNESS_DAY", Tag = "OW_MADNESS";
    public const int Dc = 19;

    public static bool Is(Creature c) => c.Locals.Ints.ContainsKey(DayLocal);

    /// <summary>How many points of Intelligence the curse has taken by now.</summary>
    public static int Drained(World w, Creature c) =>
        Is(c) ? 1 + (int)Math.Max(0, (w.Clock.DayNumber - c.Locals.Ints[DayLocal]) / 7) : 0;

    /// <summary>The reader goes mad unless it makes the Will save; false when it was already cursed, or the save held, or classic rules.</summary>
    public static bool Read(World w, Creature reader, int dc = Dc, GameObject? source = null)
    {
        if (!ForkRaceGaps.Tabletop(w) || reader.IsDead || Is(reader)) return false;
        if (w.System<CombatSystem>().SavingThrow(reader, NwRules.SaveWill, dc, NwRules.SaveTypeAll, source) != 0) return false;
        reader.Locals.Ints[DayLocal] = (int)w.Clock.DayNumber;
        Refresh(w, reader);
        Arm(w, reader);
        return true;
    }

    /// <summary>Sets the Intelligence the curse has taken for the time that has passed; the creature dies at 0. Called each week and when it rests.</summary>
    public static void Refresh(World w, Creature c)
    {
        if (!Is(c)) return;
        var sys = w.System<EffectSystem>();
        sys.RemoveWhere(c, e => e.Tag == Tag);
        int points = Drained(w, c);
        var k = EffectConstants.Of(w);
        var e = new Effect { Type = k["EFFECT_TYPE_ABILITY_DECREASE"], SubType = k.Supernatural, Creator = GameObject.InvalidId, SpellId = -1, Tag = Tag };
        e.Ints[0] = NwRules.AbilityInt; e.Ints[1] = points;
        sys.Apply(e, k.Permanent, c, 0);
        if (CreatureRules.AbilityScore(w, c, NwRules.AbilityInt) <= 0 && !c.IsDead) HitPoints.Damage(w, c, GameObject.InvalidId, Math.Max(1, c.MaxHitPoints) * 2 + 100, CombatK.DamageMagical);
        w.MarkChanged(c);
    }

    static void Arm(World w, Creature c)
    {
        double week = 7 * 24 * w.Clock.HourMs / 1000.0;
        w.After(week, () => { if (!Is(c) || c.IsDead) return; Refresh(w, c); Arm(w, c); }, persist: false);
    }

    /// <summary>Lifts the curse (a limited wish; the lost Intelligence still does not heal by itself: the drain is gone with the effect). False when it was not cursed.</summary>
    public static bool Cure(World w, Creature c)
    {
        if (!Is(c)) return false;
        c.Locals.Ints.Remove(DayLocal);
        w.System<EffectSystem>().RemoveWhere(c, e => e.Tag == Tag);
        w.MarkChanged(c);
        return true;
    }
}
