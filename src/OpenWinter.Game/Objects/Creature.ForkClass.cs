namespace OpenWinter.Game.Objects;

/// <summary>State the fork's class rules keep on a creature.</summary>
public sealed partial class Creature
{
    /// <summary>The bonuses scripts gave that aren't kept with the character (see <see cref="Rules.ForkBonuses"/>).</summary>
    public string? SessionBonuses;

    /// <summary>When another creature last hurt this one in melee, and who (Opportunistic Strike).</summary>
    public double LastMeleeHitAt = double.NegativeInfinity;
    public uint LastMeleeHitBy = InvalidId;
    /// <summary>When anyone other than <see cref="LastMeleeHitBy"/> last did.</summary>
    public double OtherMeleeHitAt = double.NegativeInfinity;

    /// <summary>Another creature hurt this one in melee.</summary>
    public void HurtInMelee(uint by, double at)
    {
        if (by != LastMeleeHitBy) OtherMeleeHitAt = LastMeleeHitAt;
        LastMeleeHitAt = at; LastMeleeHitBy = by;
    }

    /// <summary>
    /// How high above the ground the creature now is (m). Flight is the creature local <c>OW_FLY</c> (decimetres; 0 = on the
    /// ground); this eases toward it. Position keeps the ground's height, so pathing, reach and the walkmesh are unchanged;
    /// the clients are sent Position plus this.
    /// </summary>
    public float FlightAltitude;

    /// <summary>When this creature last walked (a 5-foot step doesn't count), and its 5-foot steps this round.</summary>
    public double LastWalkAt = double.NegativeInfinity, StepRoundStart = double.NegativeInfinity, StepRootUntil = double.NegativeInfinity;
    public int StepsThisRound;

    /// <summary>When this creature last cast a quickened spell (tabletop rules allow one a round).</summary>
    public double LastQuickCastAt = double.NegativeInfinity;

    /// <summary>A Dervish's dance this round: feet moved, the square just left, whether the movement has drawn its attacks of opportunity, and whether the last step failed.</summary>
    public float DanceMoved;
    public System.Numerics.Vector2 DanceFrom;
    public bool DanceProvoked, DanceMissedStep;

    /// <summary>A Thousand Cuts has doubled a round already (it ends at the next).</summary>
    public bool CutsUsed;
}
