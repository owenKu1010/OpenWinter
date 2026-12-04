using System.Numerics;
using OpenWinter.Game.Combat;

namespace OpenWinter.Game.Rules;

/// <summary>
/// How exactly a teleport lands (request 117; PHB p.292 Teleport, p.262 Plane Shift; XPH Psionic Teleport and Psionic
/// Plane Shift are "as the spell", so they share this). How well the traveller knows the place decides a percentile
/// roll: on target, off target (a distance short or beyond, by 2d10 x 2d10 percent of the trip, in one of eight
/// directions), a similar area, or a mishap (1d10 damage to all, then the roll again as a false destination, which is
/// 1d20+80). Plane Shift lands 5 to 500 miles (five percentile dice) from where it was aimed. Under the classic rules
/// there is no table: every teleport is on target. The dice are passed in so tests can fix them.
/// </summary>
public static class ForkTeleport
{
    public const int VeryFamiliar = 0, StudiedCarefully = 1, SeenCasually = 2, ViewedOnce = 3, FalseDestination = 4;
    public const int OnTarget = 0, OffTarget = 1, SimilarArea = 2, Mishap = 3;
    public const float MetresPerMile = 1609.344f;

    // The highest roll that is on target, off target and a similar area; above the last is a mishap (PHB Teleport table).
    static readonly int[][] Table =
    {
        new[] { 97, 99, 100 },   // very familiar
        new[] { 94, 97, 99 },    // studied carefully
        new[] { 88, 94, 98 },    // seen casually
        new[] { 76, 88, 96 },    // viewed once
        new[] { 0, 0, 92 },      // false destination (1d20+80: 81-92 similar, 93-100 mishap)
    };

    /// <summary>One roll on the table: the outcome. A familiarity outside 0–4 counts as a false destination.</summary>
    public static int Roll(IDice dice, int familiarity)
    {
        int f = familiarity is >= 0 and <= 4 ? familiarity : FalseDestination;
        int roll = f == FalseDestination ? 80 + dice.Roll(20) : dice.Roll(100);
        var row = Table[f];
        return roll <= row[0] ? OnTarget : roll <= row[1] ? OffTarget : roll <= row[2] ? SimilarArea : Mishap;
    }

    /// <summary>
    /// The whole teleport: a mishap hurts everyone 1d10 and is rolled again as a false destination, until it is not a
    /// mishap. The final outcome, how many mishaps there were and the damage each traveller takes. Classic rules: on target.
    /// </summary>
    public static (int Outcome, int Mishaps, int Damage) Settle(IDice dice, int familiarity, bool classic)
    {
        if (classic) return (OnTarget, 0, 0);
        int outcome = Roll(dice, familiarity), mishaps = 0, damage = 0;
        while (outcome == Mishap && mishaps < 100)
        {
            mishaps++;
            damage += dice.Roll(10);
            outcome = Roll(dice, FalseDestination);
        }
        return (outcome, mishaps, damage);
    }

    /// <summary>
    /// Off target: roll 2d10 and multiply the two dice; that is the error as a percentage of the trip. Returns the
    /// percentage and the miles it comes to.
    /// </summary>
    public static (int Percent, float Miles) OffTargetMiles(IDice dice, float tripMiles)
    {
        int percent = dice.Roll(10) * dice.Roll(10);
        return (percent, tripMiles * percent / 100f);
    }

    /// <summary>A direction from 1d8 (1 north, 2 north-east, ... clockwise) as a unit step on the ground (x east, y north).</summary>
    public static Vector3 Direction(IDice dice)
    {
        double a = (dice.Roll(8) - 1) * Math.PI / 4;
        return new Vector3((float)Math.Round(Math.Sin(a), 4), (float)Math.Round(Math.Cos(a), 4), 0);
    }

    /// <summary>How far off a teleport lands, as a step in metres: the miles asked for in a random direction.</summary>
    public static (int Percent, Vector3 Offset) OffTargetStep(IDice dice, float tripMiles)
    {
        var (percent, miles) = OffTargetMiles(dice, tripMiles);
        return (percent, Direction(dice) * miles * MetresPerMile);
    }

    /// <summary>Plane Shift: miles from where it was aimed, five percentile dice (5–500). Classic rules: 0, it lands where aimed.</summary>
    public static int PlaneShiftMiles(IDice dice, bool classic)
    {
        if (classic) return 0;
        int sum = 0;
        for (int i = 0; i < 5; i++) sum += dice.Roll(100);
        return sum;
    }

    /// <summary>The farthest a Teleport can go: 100 miles per caster level.</summary>
    public static int RangeMiles(int casterLevel) => 100 * Math.Max(0, casterLevel);

    /// <summary>How many creatures a Teleport takes besides the caster: one per three levels (a Large one counts as two, and so on).</summary>
    public static int Companions(int casterLevel) => Math.Max(0, casterLevel) / 3;
}
