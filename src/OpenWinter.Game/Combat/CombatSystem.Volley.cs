using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Several arrows in one standard action (request 17). Manyshot (PHB p.97): two arrows at one target within 30 feet,
/// three at base attack +11, four at +16; one attack roll at -4, -2 more for each arrow past two; precision damage
/// (sneak and death attacks) and a critical hit only for the first arrow. Greater Manyshot (XPH p.47): the arrows may
/// go to different targets, each has its own roll, and each deals precision damage. The arrows are shot one after
/// another with the ammunition each uses up. Whoever calls it (a feat's script, fork_maneuver) decides whether the
/// shooter may: the engine only applies the rules above. Tabletop rules only (the classic rules give no such feats).
/// </summary>
public sealed partial class CombatSystem
{
    public const int VolleyOldRules = 0, VolleyNoBow = -1, VolleyTooFar = -2, VolleyNoTarget = -3;
    const float VolleyFeet = 30f;

    /// <summary>How many arrows a Manyshot lets this shooter loose: 2, 3 at base attack +11, 4 at +16.</summary>
    public int VolleyArrows(Creature c) => CreatureRules.BaseAttackBonus(_world, c) switch { >= 16 => 4, >= 11 => 3, _ => 2 };

    /// <summary>
    /// <paramref name="c"/> looses <paramref name="arrows"/> arrows (at most what its base attack allows, at least 2) at
    /// <paramref name="targets"/>: with <paramref name="separate"/> (Greater Manyshot) the arrows go round the targets in
    /// turn, each with its own roll; without it all go to the first target on one roll. Returns the arrows that hit, or:
    /// 0 classic rules, -1 no missile weapon in hand, -2 a target farther than 30 feet, -3 no target.
    /// </summary>
    public int Volley(Creature c, IReadOnlyList<GameObject> targets, int arrows, bool separate, List<AttackOutcome>? outcomes = null)
    {
        if (!ForkClassRules.Pnp(_world)) return VolleyOldRules;
        var list = targets.Where(t => t != null && t != c && !t.IsDestroyed && !HitPoints.IsDead(t) && t.Area == c.Area).ToList();
        if (list.Count == 0 || c.Area == null) return VolleyNoTarget;
        if (Creature is not { } r || r.Weapons(c).Main is not { } bow || !r.Stats(bow).Ranged || r.Stats(bow).Thrown) return VolleyNoBow;
        if (!separate) list = [list[0]];
        float reach = VolleyFeet * CreatureRules.FeetToMeters;
        if (list.Any(t => Distance2(c, t) > reach + Radius(c) + (t is Creature tc ? Radius(tc) : 0))) return VolleyTooFar;
        int n = Math.Clamp(arrows, 2, VolleyArrows(c));
        int penalty = 4 + 2 * (n - 2), hits = 0, roll = separate ? 0 : Dice.Roll(20);
        float swing = RoundSeconds / 2f / n;
        TurnEconomy.Note(_world, c, TurnEconomy.Standard);
        for (int i = 0; i < n; i++)
        {
            var t = list[i % list.Count];
            if (HitPoints.IsDead(t) || t.IsDestroyed) continue;
            var a = Rules.Context(c, t, bow, false, Dice);
            a.Penalty += penalty;
            a.Animation = i == 0 ? null : "";
            if (!separate) { a.FixedRoll = roll; a.NoPrecision = a.NoCritical = i > 0; }
            var o = Resolve(a, swing);
            outcomes?.Add(o);
            if (o.Hit) hits++;
        }
        return hits;
    }
}
